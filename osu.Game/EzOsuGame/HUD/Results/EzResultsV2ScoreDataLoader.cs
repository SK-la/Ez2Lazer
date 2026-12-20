// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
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
    public sealed class EzResultsV2ScoreDataLoader
    {
        private static readonly ConcurrentDictionary<ScoreInfo, Lazy<Task<EzResultsV2ScoreSnapshot>>> inflight_loads = new ConcurrentDictionary<ScoreInfo, Lazy<Task<EzResultsV2ScoreSnapshot>>>(ScoreReferenceComparer.INSTANCE);

        private readonly BeatmapManager beatmapManager;
        private readonly ScoreManager? scoreManager;
        private readonly IEzReplaySession? replaySession;

        public EzResultsV2ScoreDataLoader(BeatmapManager beatmapManager, ScoreManager? scoreManager = null, IEzReplaySession? replaySession = null)
        {
            this.beatmapManager = beatmapManager;
            this.scoreManager = scoreManager;
            this.replaySession = replaySession;
        }

        public async Task<EzResultsV2ScoreSnapshot> LoadAsync(ScoreInfo score, bool requirePlayableBeatmap, CancellationToken cancellationToken)
        {
            _ = requirePlayableBeatmap;

            var lazy = inflight_loads.GetOrAdd(score, _ => new Lazy<Task<EzResultsV2ScoreSnapshot>>(() => loadCoreAsync(score), LazyThreadSafetyMode.ExecutionAndPublication));

            try
            {
                return await lazy.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (lazy.IsValueCreated && lazy.Value.IsCompleted)
                    inflight_loads.TryRemove(new KeyValuePair<ScoreInfo, Lazy<Task<EzResultsV2ScoreSnapshot>>>(score, lazy));
            }
        }

        private async Task<EzResultsV2ScoreSnapshot> loadCoreAsync(ScoreInfo score)
        {
            IReadOnlyList<HitEvent> hitEvents = score.HitEvents.ToList();
            IBeatmap? playableBeatmap = await loadPlayableBeatmap(score, CancellationToken.None).ConfigureAwait(false);

            if (hitEvents.Count == 0 && playableBeatmap != null)
                hitEvents = await generateHitEvents(score, playableBeatmap, CancellationToken.None).ConfigureAwait(false) ?? hitEvents;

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
                : EzResultsV2HealthSeries.Simulate(hitEvents);

            return new EzResultsV2ScoreSnapshot(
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

        private async Task<IBeatmap?> loadPlayableBeatmap(ScoreInfo score, CancellationToken cancellationToken)
        {
            if (score.BeatmapInfo == null)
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
            catch
            {
                return null;
            }
        }

        private async Task<List<HitEvent>?> generateHitEvents(ScoreInfo score, IBeatmap playableBeatmap, CancellationToken cancellationToken)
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
            catch
            {
                return null;
            }
        }

        private sealed class ScoreReferenceComparer : IEqualityComparer<ScoreInfo>
        {
            public static readonly ScoreReferenceComparer INSTANCE = new ScoreReferenceComparer();

            public bool Equals(ScoreInfo? x, ScoreInfo? y) => ReferenceEquals(x, y);

            public int GetHashCode(ScoreInfo obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }
}
