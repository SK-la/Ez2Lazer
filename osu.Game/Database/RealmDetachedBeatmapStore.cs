// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Online.Multiplayer;
using osu.Game.Performance;
using osu.Game.Screens.Play;
using Realms;

namespace osu.Game.Database
{
    public partial class RealmDetachedBeatmapStore : BeatmapStore
    {
        private readonly ManualResetEventSlim loaded = new ManualResetEventSlim();

        private readonly BindableList<BeatmapSetInfo> detachedBeatmapSets = new BindableList<BeatmapSetInfo>();

        private IDisposable? realmSubscription;

        private readonly Queue<OperationArgs> pendingOperations = new Queue<OperationArgs>();

        private int pendingStructuralOperations;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private DetachedBeatmapStoreSyncPolicy? syncPolicy { get; set; }

        [Resolved(CanBeNull = true)]
        private ILocalUserPlayInfo? localUserPlayInfo { get; set; }

        [Resolved(CanBeNull = true)]
        private IHighPerformanceSessionManager? highPerformanceSessionManager { get; set; }

        public override IBindableList<BeatmapSetInfo> GetBeatmapSets(CancellationToken? cancellationToken)
        {
            loaded.Wait(cancellationToken ?? CancellationToken.None);
            lock (detachedBeatmapSets)
                return detachedBeatmapSets.GetBoundCopy();
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            realmSubscription = realm.RegisterForNotifications(r => r.All<BeatmapSetInfo>().Where(s => !s.DeletePending && !s.Protected), beatmapSetsChanged);
        }

        private void beatmapSetsChanged(IRealmCollection<BeatmapSetInfo> sender, ChangeSet? changes)
        {
            if (changes == null)
            {
                if (sender is RealmResetEmptySet<BeatmapSetInfo>)
                {
                    // Usually we'd reset stuff here, but doing so triggers a silly flow which ends up deadlocking realm.
                    // Additionally, user should not be at song select when realm is blocking all operations in the first place.
                    //
                    // Note that due to the catch-up logic below, once operations are restored we will still be in a roughly
                    // correct state. The only things that this return will change is the carousel will not empty *during* the blocking
                    // operation.
                    return;
                }

                // Detaching beatmaps takes some time, so let's make sure it doesn't run on the update thread.
                var frozenSets = sender.Freeze();

                Task.Factory.StartNew(() =>
                {
                    try
                    {
                        // operations purposefully not wrapped in `Realm.Run()`.
                        // `frozenSets` is, as the name suggests, frozen, and thus documented as safe to access from any thread for reading.
                        // using `Realm.Run()` would only be misdirection here as it would take out a *second, non-frozen* realm instance.
                        var detached = frozenSets.Detach();

                        lock (detachedBeatmapSets)
                        {
                            detachedBeatmapSets.Clear();
                            detachedBeatmapSets.AddRange(detached);
                        }
                    }
                    finally
                    {
                        loaded.Set();

                        // Freezing a collection incurs a full freeze of the realm too,
                        // which wraps a separate new `SharedRealmHandle` representing the frozen realm:
                        // https://github.com/realm/realm-dotnet/blob/113c01264fc00f6cedf3c829caa9cfb30b963914/Realm/Realm/DatabaseTypes/RealmCollectionBase.cs#L180-L191
                        // (note suppressed CA2000 inspection above!)
                        // https://github.com/realm/realm-dotnet/blob/113c01264fc00f6cedf3c829caa9cfb30b963914/Realm/Realm/Handles/SharedRealmHandle.cs#L650-L655
                        // https://github.com/realm/realm-core/blob/f8752e180b7f288feadffafdef818068755efe0a/src/realm/object-store/impl/realm_coordinator.cpp#L296-L313
                        //
                        // The freezing API on the .NET side does not expose a direct way to eagerly clean up that frozen handle.
                        // It appears that handle is simply allowed to fall out of scope and eventually get picked up by GC.
                        // This is a problem when considering interactions with the `BlockAllOperations()` API,
                        // which is designed to support moving the realm to custom locations.
                        // Not eagerly disposing the realm associated with the frozen collection as below can cause `BlockAllOperations()` to time out and crash.
                        //
                        // If freezing objects and/or collections is going to be more widely used in the repository,
                        // this should be extracted to an extension method and the direct usage of the freezing APIs banned in kind via `BannedSymbols.txt`.
                        frozenSets.Realm.Dispose();
                    }
                }, TaskCreationOptions.LongRunning).FireAndForget();

                return;
            }

            if (changes.InsertedIndices.Length == 1 && changes.DeletedIndices.Length == 1)
            {
                lock (detachedBeatmapSets)
                {
                    int deletedIndex = changes.DeletedIndices[0];
                    int insertedIndex = changes.InsertedIndices[0];

                    if (CanUseMoveAndReplaceFastPath(loaded.IsSet, pendingOperations.Count, pendingStructuralOperations, deletedIndex, detachedBeatmapSets.Count, insertedIndex, sender.Count))
                    {
                        var deletedSet = detachedBeatmapSets[deletedIndex];
                        var insertedSet = sender[insertedIndex];

                        // Preserve selection when a beatmap update replaces a set with one that has the same online ID.
                        if (deletedSet.OnlineID == insertedSet.OnlineID)
                        {
                            pendingStructuralOperations++;
                            pendingOperations.Enqueue(new OperationArgs
                            {
                                Type = OperationType.MoveAndReplace,
                                BeatmapSet = insertedSet.Detach(),
                                Index = deletedIndex,
                                NewIndex = insertedIndex,
                            });

                            return;
                        }
                    }
                }
            }

            foreach (int i in changes.DeletedIndices.OrderDescending())
            {
                pendingStructuralOperations++;
                pendingOperations.Enqueue(new OperationArgs
                {
                    Type = OperationType.Remove,
                    Index = i,
                });
            }

            foreach (int i in changes.InsertedIndices)
            {
                pendingStructuralOperations++;
                pendingOperations.Enqueue(new OperationArgs
                {
                    Type = OperationType.Insert,
                    BeatmapSet = sender[i].Detach(),
                    Index = i,
                });
            }

            foreach (int i in changes.NewModifiedIndices)
            {
                pendingOperations.Enqueue(new OperationArgs
                {
                    Type = OperationType.Update,
                    BeatmapSet = sender[i].Detach(),
                    Index = i,
                });
            }
        }

        internal static bool CanUseMoveAndReplaceFastPath(bool initialListLoaded,
                                                          int pendingOperationCount,
                                                          int pendingStructuralOperationCount,
                                                          int deletedIndex,
                                                          int detachedCount,
                                                          int insertedIndex,
                                                          int senderCount) =>
            initialListLoaded
            && pendingStructuralOperationCount <= pendingOperationCount
            && pendingStructuralOperationCount == 0
            && deletedIndex >= 0
            && deletedIndex < detachedCount
            && insertedIndex >= 0
            && insertedIndex < senderCount;

        protected override void Update()
        {
            base.Update();

            // We can't start processing operations until we have finished detaching the initial list.
            if (!loaded.IsSet)
                return;

            if (pendingOperations.Count == 0)
                return;

            if (syncPolicy != null && !syncPolicy.AllowDrain(Clock.CurrentTime, localUserPlayInfo, highPerformanceSessionManager))
                return;

            int maxOps = syncPolicy?.DrainMaxOpsPerFrame ?? DetachedBeatmapStoreFrameBudget.MAX_OPS_PER_FRAME;
            double timeBudgetMs = syncPolicy?.DrainTimeBudgetMilliseconds ?? 0;

            lock (detachedBeatmapSets)
            {
                // BackgroundDataStoreProcessor Ez/SR backfill can enqueue thousands of Replace ops.
                // Unbounded drain stalls SongSelect Update for frames; cap per frame and catch up over time.
                DetachedBeatmapStoreFrameBudget.DrainForTimeBudget(pendingOperations, maxOps, timeBudgetMs, op =>
                {
                    if (op.Type != OperationType.Update)
                        pendingStructuralOperations--;

                    switch (op.Type)
                    {
                        case OperationType.Insert:
                            detachedBeatmapSets.Insert(op.Index, op.BeatmapSet!);
                            break;

                        case OperationType.Update:
                            detachedBeatmapSets.ReplaceRange(op.Index, 1, new[] { op.BeatmapSet! });
                            break;

                        case OperationType.MoveAndReplace:
                            detachedBeatmapSets.Move(op.Index, op.NewIndex!.Value);
                            detachedBeatmapSets.ReplaceRange(op.NewIndex!.Value, 1, [op.BeatmapSet!]);
                            break;

                        case OperationType.Remove:
                            detachedBeatmapSets.RemoveAt(op.Index);
                            break;
                    }
                });
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            loaded.Set();
            loaded.Dispose();
            realmSubscription?.Dispose();
        }

        private record OperationArgs
        {
            public OperationType Type;
            public BeatmapSetInfo? BeatmapSet;
            public int Index;
            public int? NewIndex;
        }

        private enum OperationType
        {
            Insert,
            Update,
            Remove,
            MoveAndReplace,
        }
    }
}
