// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Loads playable beatmaps, hit events and ruleset statistics for Ez V2 results HUD components.
    /// </summary>
    public class EzResultsScoreDataLoader
    {
        private static readonly ConcurrentDictionary<LoadKey, InflightLoad> inflight_loads = new ConcurrentDictionary<LoadKey, InflightLoad>(LoadKeyComparer.INSTANCE);

        private readonly BeatmapManager? beatmapManager;
        private readonly ScoreManager? scoreManager;
        private readonly IEzReplaySession? replaySession;

        public EzResultsScoreDataLoader(BeatmapManager beatmapManager, ScoreManager? scoreManager = null, IEzReplaySession? replaySession = null)
            : this(beatmapManager, scoreManager, replaySession, true)
        {
        }

        internal EzResultsScoreDataLoader(BeatmapManager? beatmapManager, ScoreManager? scoreManager, IEzReplaySession? replaySession, bool _)
        {
            this.beatmapManager = beatmapManager;
            this.scoreManager = scoreManager;
            this.replaySession = replaySession;
        }

        internal static int InflightLoadCount => inflight_loads.Count;

        internal static int InflightWaiterCount
        {
            get
            {
                int total = 0;

                foreach (var load in inflight_loads.Values)
                {
                    lock (load.Sync)
                        total += load.Waiters;
                }

                return total;
            }
        }

        public async Task<EzResultsScoreSnapshot> LoadAsync(ScoreInfo score, bool requirePlayableBeatmap, CancellationToken cancellationToken)
        {
            var key = new LoadKey(score, beatmapManager, scoreManager, replaySession, requirePlayableBeatmap, score.HitEvents.Count, score.HealthGraph.Count);

            while (true)
            {
                var load = inflight_loads.GetOrAdd(key, _ => new InflightLoad());

                lock (load.Sync)
                {
                    if (load.CancelRequested || (load.Task != null && (load.Task.IsCompleted || isCancellationRequested(load))))
                    {
                        inflight_loads.TryRemove(new KeyValuePair<LoadKey, InflightLoad>(key, load));
                        continue;
                    }

                    if (load.Task == null)
                    {
                        load.Task = loadCoreAsync(score, requirePlayableBeatmap, load.Cancellation.Token);
                        _ = load.Task.ContinueWith(_ => cleanupLoad(key, load), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                    }

                    load.Waiters++;
                }

                try
                {
                    return await load.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    releaseWaiter(key, load);
                }
            }
        }

        private async Task<EzResultsScoreSnapshot> loadCoreAsync(ScoreInfo score, bool requirePlayableBeatmap, CancellationToken cancellationToken)
        {
            IReadOnlyList<HitEvent> hitEvents = score.HitEvents.ToList();
            IBeatmap? playableBeatmap = null;

            if (requirePlayableBeatmap || hitEvents.Count == 0)
                playableBeatmap = await LoadPlayableBeatmapAsync(score, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            if (hitEvents.Count == 0 && playableBeatmap != null)
                hitEvents = await GenerateHitEventsAsync(score, playableBeatmap, cancellationToken).ConfigureAwait(false) ?? hitEvents;

            cancellationToken.ThrowIfCancellationRequested();

            StatisticItem[] statistics = Array.Empty<StatisticItem>();

            if (playableBeatmap != null)
            {
                try
                {
                    statistics = score.Ruleset.CreateInstance().CreateStatisticsForScore(createStatisticsScore(score, hitEvents), playableBeatmap);
                }
                catch
                {
                    statistics = Array.Empty<StatisticItem>();
                }
            }

            IReadOnlyList<HealthValue> healthGraph = score.HealthGraph.Count > 0
                ? score.HealthGraph.ToList()
                : EzResultsHealthSeries.Simulate(hitEvents);

            return new EzResultsScoreSnapshot(
                score,
                playableBeatmap,
                hitEvents,
                healthGraph,
                statistics);
        }

        private static ScoreInfo createStatisticsScore(ScoreInfo score, IReadOnlyList<HitEvent> hitEvents)
        {
            if (score.HitEvents.Count > 0 || hitEvents.Count == 0)
                return score;

            var clone = score.DeepClone();
            clone.HitEvents = hitEvents as List<HitEvent> ?? hitEvents.ToList();
            return clone;
        }

        internal virtual async Task<IBeatmap?> LoadPlayableBeatmapAsync(ScoreInfo score, CancellationToken cancellationToken)
        {
            if (beatmapManager == null || score.BeatmapInfo == null)
                return null;

            try
            {
                var workingBeatmap = beatmapManager.GetWorkingBeatmap(score.BeatmapInfo);
                IReadOnlyList<Mod> mods = score.Mods;
                return await Task.Run(() => workingBeatmap.GetPlayableBeatmap(score.Ruleset, mods, cancellationToken), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to load playable beatmap for results score {score.ID}.");
                return null;
            }
        }

        internal virtual async Task<List<HitEvent>?> GenerateHitEventsAsync(ScoreInfo score, IBeatmap playableBeatmap, CancellationToken cancellationToken)
        {
            if (scoreManager == null || replaySession == null)
                return null;

            try
            {
                var databasedScore = scoreManager.GetScore(score);

                if (databasedScore == null)
                    return null;

                return await replaySession.RunHitEventsAsync(databasedScore, playableBeatmap, ReplayRunPurpose.ForStored, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to generate hit events for results score {score.ID}.");
                return null;
            }
        }

        private static void releaseWaiter(LoadKey key, InflightLoad load)
        {
            bool shouldCancel = false;

            lock (load.Sync)
            {
                load.Waiters--;

                if (load.Waiters == 0 && load.Task != null && !load.Task.IsCompleted)
                {
                    load.CancelRequested = true;
                    inflight_loads.TryRemove(new KeyValuePair<LoadKey, InflightLoad>(key, load));
                    shouldCancel = true;
                }
            }

            if (!shouldCancel)
                return;

            try
            {
                load.Cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private static void cleanupLoad(LoadKey key, InflightLoad load)
        {
            inflight_loads.TryRemove(new KeyValuePair<LoadKey, InflightLoad>(key, load));

            try
            {
                load.Cancellation.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private static bool isCancellationRequested(InflightLoad load)
        {
            try
            {
                return load.Cancellation.IsCancellationRequested;
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
        }

        private readonly record struct LoadKey(ScoreInfo Score, BeatmapManager? BeatmapManager, ScoreManager? ScoreManager, IEzReplaySession? ReplaySession, bool RequirePlayableBeatmap, int HitEventCount, int HealthGraphCount);

        private sealed class InflightLoad
        {
            public readonly object Sync = new object();
            public readonly CancellationTokenSource Cancellation = new CancellationTokenSource();
            public Task<EzResultsScoreSnapshot>? Task;
            public int Waiters;
            public bool CancelRequested;
        }

        private sealed class LoadKeyComparer : IEqualityComparer<LoadKey>
        {
            public static readonly LoadKeyComparer INSTANCE = new LoadKeyComparer();

            public bool Equals(LoadKey x, LoadKey y) =>
                ReferenceEquals(x.Score, y.Score)
                && ReferenceEquals(x.BeatmapManager, y.BeatmapManager)
                && ReferenceEquals(x.ScoreManager, y.ScoreManager)
                && ReferenceEquals(x.ReplaySession, y.ReplaySession)
                && x.RequirePlayableBeatmap == y.RequirePlayableBeatmap && x.HitEventCount == y.HitEventCount && x.HealthGraphCount == y.HealthGraphCount;

            public int GetHashCode(LoadKey obj) => HashCode.Combine(
                RuntimeHelpers.GetHashCode(obj.Score),
                obj.BeatmapManager == null ? 0 : RuntimeHelpers.GetHashCode(obj.BeatmapManager),
                obj.ScoreManager == null ? 0 : RuntimeHelpers.GetHashCode(obj.ScoreManager),
                obj.ReplaySession == null ? 0 : RuntimeHelpers.GetHashCode(obj.ReplaySession),
                obj.RequirePlayableBeatmap,
                obj.HitEventCount,
                obj.HealthGraphCount);
        }
    }
}
