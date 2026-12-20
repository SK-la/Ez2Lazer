// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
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
            IBeatmap? playableBeatmap = null;

            if (requirePlayableBeatmap || score.HitEvents.Count == 0)
                playableBeatmap = await loadPlayableBeatmap(score, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            if (score.HitEvents.Count == 0 && playableBeatmap != null)
                await tryPopulateHitEvents(score, playableBeatmap, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            StatisticItem[] statistics = Array.Empty<StatisticItem>();

            if (playableBeatmap != null)
            {
                try
                {
                    statistics = score.Ruleset.CreateInstance().CreateStatisticsForScore(score, playableBeatmap);
                }
                catch
                {
                    statistics = Array.Empty<StatisticItem>();
                }
            }

            return new EzResultsV2ScoreSnapshot(
                score,
                playableBeatmap,
                score.HitEvents.ToList(),
                EzResultsV2HealthSeries.Resolve(score),
                statistics);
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

        private async Task tryPopulateHitEvents(ScoreInfo score, IBeatmap playableBeatmap, CancellationToken cancellationToken)
        {
            if (scoreManager == null || replaySession == null)
                return;

            try
            {
                var databasedScore = scoreManager.GetScore(score);

                if (databasedScore == null)
                    return;

                var generated = await replaySession.RunHitEventsAsync(databasedScore, playableBeatmap, ReplayRunPurpose.ForStored, cancellationToken).ConfigureAwait(false);

                if (generated != null)
                    score.HitEvents = generated;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
            }
        }
    }
}
