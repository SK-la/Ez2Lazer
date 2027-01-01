// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Beatmaps
{
    public abstract partial class WorkingBeatmap
    {
        /// <summary>
        /// Binding scope of an instance that every consumer may share, and that no consumer may write to.
        /// </summary>
        public const int SHARED_PLAYABLE_SCOPE = 0;

        /// <summary>How many distinct mod sets a single working beatmap may keep converted at once.</summary>
        public const int MAX_PLAYABLE_ENTRIES = 4;

        /// <summary>
        /// Secondary bound for unusually large charts: the entry just converted is always kept, older ones are
        /// dropped to get back under the budget.
        /// </summary>
        public const long MAX_PLAYABLE_HIT_OBJECTS = 40_000;

        private readonly object playableConversionGate = new object();
        private readonly object playableCacheGate = new object();
        private readonly Dictionary<PlayableCacheKey, PlayableCacheEntry> playableEntries = new Dictionary<PlayableCacheKey, PlayableCacheEntry>();
        private long playableAccessStamp;

        private static readonly ConditionalWeakTable<IBeatmap, SharedPlayableMarker> shared_playable_markers = new ConditionalWeakTable<IBeatmap, SharedPlayableMarker>();

        private static long lastGaugePublish;

        /// <summary>
        /// Whether converted beatmaps from this working beatmap may be stored in the shared or bound caches.
        /// Live or otherwise aliased instances must opt out.
        /// </summary>
        protected virtual bool CanCachePlayableBeatmap => true;

        /// <summary>
        /// Whether <paramref name="beatmap"/> was returned from a shared playable cache and is therefore read-only.
        /// </summary>
        public static bool IsSharedPlayableInstance(IBeatmap beatmap)
            => shared_playable_markers.TryGetValue(beatmap, out _);

        /// <summary>
        /// Drops every cached playable entry on this working beatmap.
        /// </summary>
        public void InvalidatePlayableCache()
        {
            lock (playableCacheGate)
                playableEntries.Clear();
        }

        public IBeatmap GetSharedPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod>? mods = null)
            => getCachedPlayableBeatmap(ruleset, mods, SHARED_PLAYABLE_SCOPE, null, null);

        public IBeatmap GetSharedPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod>? mods, CancellationToken cancellationToken)
            => getCachedPlayableBeatmap(ruleset, mods, SHARED_PLAYABLE_SCOPE, null, cancellationToken);

        public IBeatmap GetBoundPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod>? mods, int bindingScope, Action<IBeatmap> bind, CancellationToken? cancellationToken = null)
        {
            ArgumentNullException.ThrowIfNull(bind);
            ArgumentOutOfRangeException.ThrowIfLessThan(bindingScope, 1);

            return getCachedPlayableBeatmap(ruleset, mods, bindingScope, bind, cancellationToken);
        }

        private IBeatmap getCachedPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod>? mods, int scope, Action<IBeatmap>? bind, CancellationToken? token)
        {
            ArgumentNullException.ThrowIfNull(ruleset);

            token?.ThrowIfCancellationRequested();

            if (!CanCachePlayableBeatmap)
            {
                IBeatmap uncached = convertPlayableBeatmap(ruleset, mods, token);
                bind?.Invoke(uncached);
                return uncached;
            }

            Mod[] snapshot = EzModSignature.SnapshotForConversion(mods);
            var key = new PlayableCacheKey(BeatmapInfo.Hash, ruleset.ShortName, EzModSignature.Compute(snapshot), scope, snapshot);

            if (tryGetPlayableEntry(key, out IBeatmap? cached))
            {
                markIfShared(cached, scope);
                publishGauges();
                return cached;
            }

            lock (playableConversionGate)
            {
                if (tryGetPlayableEntry(key, out cached))
                {
                    markIfShared(cached, scope);
                    publishGauges();
                    return cached;
                }

                EzModConversionPerf.RecordCacheMiss();
                IBeatmap converted = convertPlayableBeatmap(ruleset, snapshot, token);
                bind?.Invoke(converted);
                markIfShared(converted, scope);
                storePlayableEntry(key, converted);
                publishGauges();
                return converted;
            }
        }

        private IBeatmap convertPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod>? mods, CancellationToken? token)
        {
            long start = EzModConversionPerf.Enabled ? Stopwatch.GetTimestamp() : 0;
            long allocatedBefore = EzModConversionPerf.Enabled ? EzModConversionPerf.CurrentThreadAllocatedBytes : 0;

            // 未提供 token 时走上游无 token 重载，保留默认 10 秒有界等待。
            IBeatmap converted = token is CancellationToken cancellation
                ? GetPlayableBeatmap(ruleset, mods, cancellation)
                : GetPlayableBeatmap(ruleset, mods);

            if (EzModConversionPerf.Enabled)
            {
                EzModConversionPerf.RecordConversion(
                    Stopwatch.GetTimestamp() - start,
                    EzModConversionPerf.CurrentThreadAllocatedBytes - allocatedBefore,
                    converted.HitObjects.Count);
            }

            return converted;
        }

        private bool tryGetPlayableEntry(PlayableCacheKey key, [NotNullWhen(true)] out IBeatmap? beatmap)
        {
            lock (playableCacheGate)
            {
                if (playableEntries.TryGetValue(key, out var entry))
                {
                    entry.LastAccess = ++playableAccessStamp;
                    beatmap = entry.Beatmap;
                    return true;
                }
            }

            beatmap = null;
            return false;
        }

        private void storePlayableEntry(PlayableCacheKey key, IBeatmap beatmap)
        {
            lock (playableCacheGate)
            {
                if (playableEntries.ContainsKey(key))
                    return;

                playableEntries.Add(key, new PlayableCacheEntry(beatmap, ++playableAccessStamp));

                long hitObjectCount = 0;
                foreach (var pair in playableEntries)
                    hitObjectCount += pair.Value.Beatmap.HitObjects.Count;

                while (playableEntries.Count > MAX_PLAYABLE_ENTRIES
                       || (playableEntries.Count > 1 && hitObjectCount > MAX_PLAYABLE_HIT_OBJECTS))
                {
                    evictOldestPlayableEntry();
                    hitObjectCount = 0;
                    foreach (var pair in playableEntries)
                        hitObjectCount += pair.Value.Beatmap.HitObjects.Count;
                }
            }
        }

        private void evictOldestPlayableEntry()
        {
            PlayableCacheKey oldestKey = default;
            PlayableCacheEntry? oldestEntry = null;

            foreach (var pair in playableEntries)
            {
                if (oldestEntry == null || pair.Value.LastAccess < oldestEntry.LastAccess)
                {
                    oldestKey = pair.Key;
                    oldestEntry = pair.Value;
                }
            }

            if (oldestEntry == null)
                return;

            playableEntries.Remove(oldestKey);
            EzModConversionPerf.RecordEviction();
        }

        private static void markIfShared(IBeatmap beatmap, int scope)
        {
            if (scope == SHARED_PLAYABLE_SCOPE)
                shared_playable_markers.TryAdd(beatmap, SharedPlayableMarker.INSTANCE);
        }

        private void publishGauges()
        {
            if (!EzModConversionPerf.Enabled)
                return;

            long now = Stopwatch.GetTimestamp();
            long last = Volatile.Read(ref lastGaugePublish);

            if (now - last < Stopwatch.Frequency)
                return;

            if (Interlocked.CompareExchange(ref lastGaugePublish, now, last) != last)
                return;

            int shared = 0;
            int bound = 0;
            long hitObjects = 0;

            lock (playableCacheGate)
            {
                foreach (var pair in playableEntries)
                {
                    if (pair.Key.Scope == SHARED_PLAYABLE_SCOPE)
                        shared++;
                    else
                        bound++;

                    hitObjects += pair.Value.Beatmap.HitObjects.Count;
                }
            }

            EzModConversionPerf.UpdateCacheGauges(shared, bound, (int)Math.Min(hitObjects, int.MaxValue));
            EzModConversionPerf.MaybeLog();
        }

        private readonly struct PlayableCacheKey : IEquatable<PlayableCacheKey>
        {
            private readonly string? beatmapHash;
            private readonly string? rulesetShortName;
            private readonly int modsSignature;
            private readonly Mod[] orderedMods;

            public readonly int Scope;

            public PlayableCacheKey(string? beatmapHash, string? rulesetShortName, int modsSignature, int scope, Mod[] orderedMods)
            {
                this.beatmapHash = beatmapHash;
                this.rulesetShortName = rulesetShortName;
                this.modsSignature = modsSignature;
                Scope = scope;
                this.orderedMods = orderedMods;
            }

            public bool Equals(PlayableCacheKey other)
                => Scope == other.Scope
                   && modsSignature == other.modsSignature
                   && string.Equals(beatmapHash, other.beatmapHash, StringComparison.Ordinal)
                   && string.Equals(rulesetShortName, other.rulesetShortName, StringComparison.Ordinal)
                   && EzModSignature.SequenceEqual(orderedMods, other.orderedMods);

            public override bool Equals(object? obj) => obj is PlayableCacheKey other && Equals(other);

            public override int GetHashCode()
            {
                var hashCode = new HashCode();
                hashCode.Add(beatmapHash);
                hashCode.Add(rulesetShortName);
                hashCode.Add(modsSignature);
                hashCode.Add(Scope);
                return hashCode.ToHashCode();
            }
        }

        private sealed class PlayableCacheEntry
        {
            public readonly IBeatmap Beatmap;
            public long LastAccess;

            public PlayableCacheEntry(IBeatmap beatmap, long lastAccess)
            {
                Beatmap = beatmap;
                LastAccess = lastAccess;
            }
        }

        private sealed class SharedPlayableMarker
        {
            public static readonly SharedPlayableMarker INSTANCE = new SharedPlayableMarker();

            private SharedPlayableMarker()
            {
            }
        }
    }
}
