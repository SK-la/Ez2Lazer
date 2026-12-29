// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// The #417 step 1 "SCORE DATA" figures for one chart, built only from data the local BMS stores actually hold.
    /// A null field means the local data does not record it, and the panel leaves that field out instead of guessing.
    /// </summary>
    /// <param name="HasRecord">Whether any local play of the chart is known.</param>
    /// <param name="ExScore">EX SCORE (PGREAT * 2 + GREAT) of the best local score.</param>
    /// <param name="MaxExScore">Maximum possible EX SCORE (notes * 2), when the note count is known.</param>
    /// <param name="ExRate">EX SCORE divided by the maximum, when both are known.</param>
    /// <param name="DjLevel">DJ LEVEL grade from <see cref="ExRate"/>, using the BMS ruleset rank thresholds.</param>
    /// <param name="MissCount">Miss count of the play the figures come from.</param>
    /// <param name="Bp">BP of the best saved score, when its judgement statistics are available.</param>
    /// <param name="MinBp">Lowest BP stored by the lamp repository.</param>
    /// <param name="ScoreMode">LR2 or IIDX mode embedded in the best saved score.</param>
    /// <param name="PlayCount">Number of locally saved scores for the chart.</param>
    internal readonly record struct BmsScoreDataSummary(
        bool HasRecord,
        int? ExScore,
        int? MaxExScore,
        double? ExRate,
        BmsScoreRank? DjLevel,
        int? MissCount,
        int? Bp,
        int? MinBp,
        BmsPlayMode? ScoreMode,
        int? PlayCount)
    {
        public static BmsScoreDataSummary NoRecord => default;

        /// <summary>
        /// Builds the summary for the selected chart.
        /// </summary>
        /// <param name="bestScore">Best locally saved score (highest total score), if any.</param>
        /// <param name="localScoreCount">How many local scores are saved for the chart.</param>
        /// <param name="lampRecord">Best lamp record, used only when no saved score exists.</param>
        /// <param name="chartNotes">Note count of the chart, or 0 when unknown.</param>
        public static BmsScoreDataSummary FromLocalData(ScoreInfo? bestScore, int localScoreCount, BmsLampRecord? lampRecord, int chartNotes)
        {
            int? playCount = localScoreCount > 0 ? localScoreCount : null;

            if (bestScore != null)
            {
                var stats = bestScore.Statistics;
                int perfect = stats.GetValueOrDefault(HitResult.Perfect);
                int great = stats.GetValueOrDefault(HitResult.Great);
                int judged = perfect + great
                                     + stats.GetValueOrDefault(HitResult.Good) + stats.GetValueOrDefault(HitResult.Ok)
                                     + stats.GetValueOrDefault(HitResult.Meh) + stats.GetValueOrDefault(HitResult.Poor)
                                     + stats.GetValueOrDefault(HitResult.Miss);

                // BMSScoreProcessor stores the EX SCORE as the total score (PGREAT = 2, GREAT = 1).
                int exScore = judged > 0 ? perfect * 2 + great : (int)bestScore.TotalScore;
                int? miss = judged > 0 ? stats.GetValueOrDefault(HitResult.Miss) : null;
                int? bp = judged > 0 ? BmsLr2ScoreMetrics.ComputeBp(stats) : null;
                int? minBp = lampRecord is { MinBp: >= 0 } stored ? stored.MinBp : null;
                int notes = chartNotes > 0 ? chartNotes : judged;

                return build(exScore, notes, miss, bp, minBp, BmsScoreLeaderboardQuery.PlayModeOf(bestScore), playCount);
            }

            if (lampRecord is { } lamp && (lamp.Lamp != Scoring.Lamp.BmsClearLamp.NoPlay || lamp.TotalNotes > 0))
            {
                // No saved score, but the lamp store kept the judgement counts of the play that set the best lamp.
                int exScore = lamp.PerfectGreatCount * 2 + lamp.GreatCount;
                int notes = chartNotes > 0 ? chartNotes : lamp.TotalNotes;
                int? miss = lamp.TotalNotes > 0 ? lamp.MissCount : null;
                int? bp = null;
                int? minBp = lamp.MinBp >= 0 ? lamp.MinBp : bp;

                return build(exScore, notes, miss, bp, minBp, lamp.PlayMode, playCount);
            }

            return NoRecord;
        }

        private static BmsScoreDataSummary build(int exScore, int notes, int? miss, int? bp, int? minBp, BmsPlayMode? scoreMode, int? playCount)
        {
            int? maxEx = notes > 0 ? notes * 2 : null;
            double? rate = maxEx is > 0 ? Math.Clamp(exScore / (double)maxEx.Value, 0, 1) : null;

            return new BmsScoreDataSummary(
                HasRecord: true,
                ExScore: exScore,
                MaxExScore: maxEx,
                ExRate: rate,
                DjLevel: rate == null ? null : BmsScoreRankExtensions.FromExRate(rate.Value),
                MissCount: miss,
                Bp: bp,
                MinBp: minBp,
                ScoreMode: scoreMode,
                PlayCount: playCount);
        }
    }
}
