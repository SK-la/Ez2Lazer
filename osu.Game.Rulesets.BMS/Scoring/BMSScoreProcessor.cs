// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// Score processor for BMS ruleset.
    /// Uses EX SCORE style scoring (PGREAT=2, GREAT=1, etc.)
    /// </summary>
    public partial class BMSScoreProcessor : ManiaScoreProcessor
    {
        public override void ApplyBeatmap(IBeatmap beatmap)
        {
            // BeatmapDifficultyCache uses decoded BMS charts from GetPlayableBeatmap(bms) while the difficulty calculator
            // runs on a mania-converted adapter. Convert here so ManiaScoreProcessor autoplay sees ManiaHitObject instances.
            base.ApplyBeatmap(convertForManiaJudging(beatmap));
        }

        private static IBeatmap convertForManiaJudging(IBeatmap beatmap)
        {
            if (beatmap.HitObjects.Count > 0 && beatmap.HitObjects.All(h => h is ManiaHitObject))
                return beatmap;

            if (beatmap is BMSBeatmap || beatmap.HitObjects.Any(h => h is BMSHitObject))
                return ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(beatmap);

            return beatmap;
        }

        protected override double ComputeTotalScore(double comboProgress, double accuracyProgress, double bonusPortion)
        {
            return GetScoreProcessorStatistics().BaseScore;
        }

        protected override double ComputeTheoreticalPerfectJudgedTotalScore(double comboProgress, double accuracyProgress, double bonusPortion)
        {
            return GetScoreProcessorStatistics().AccuracyJudgementCount * GetBaseScoreForResult(HitResult.Perfect);
        }

        public override int GetBaseScoreForResult(HitResult result)
        {
            switch (result)
            {
                case HitResult.Perfect:
                    return 2;

                case HitResult.Great:
                    return 1;

                default:
                    return 0;
            }
        }
    }
}
