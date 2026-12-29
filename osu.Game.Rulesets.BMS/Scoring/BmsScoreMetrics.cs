// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// BMS score statistics computed from judgement counts.
    /// </summary>
    public static class BmsScoreMetrics
    {
        /// <summary>Gets a judgement count, or zero when it is absent.</summary>
        public static int GetCount(IReadOnlyDictionary<HitResult, int> statistics, HitResult result)
            => statistics.GetValueOrDefault(result, 0);

        /// <summary>Computes EX score by awarding two points for each PGREAT and one for each GREAT.</summary>
        public static int ComputeExScore(IReadOnlyDictionary<HitResult, int> statistics)
            => GetCount(statistics, HitResult.Perfect) * 2 + GetCount(statistics, HitResult.Great);

        /// <summary>
        /// BP (BAD + POOR): BAD (<see cref="HitResult.Meh"/>) + missed POOR (<see cref="HitResult.Miss"/>) + empty POOR (<see cref="HitResult.Poor"/>).
        /// </summary>
        public static int ComputeBp(IReadOnlyDictionary<HitResult, int> statistics)
            => GetCount(statistics, HitResult.Meh) + GetCount(statistics, HitResult.Miss) + GetCount(statistics, HitResult.Poor);

        /// <summary>
        /// Total judged chart notes, excluding empty POOR (<see cref="HitResult.Poor"/>) which is a penalty outside the chart note count.
        /// </summary>
        public static int ComputeJudgedNotes(IReadOnlyDictionary<HitResult, int> statistics)
            => GetCount(statistics, HitResult.Perfect)
               + GetCount(statistics, HitResult.Great)
               + GetCount(statistics, HitResult.Good)
               + GetCount(statistics, HitResult.Ok)
               + GetCount(statistics, HitResult.Meh)
               + GetCount(statistics, HitResult.Miss);

        /// <summary>Computes maximum EX score, using judged-note count when chart metadata is unavailable.</summary>
        public static int ComputeMaxExScore(int chartNoteCount, IReadOnlyDictionary<HitResult, int> statistics)
            => Math.Max(Math.Max(0, chartNoteCount), ComputeJudgedNotes(statistics)) * 2;

        /// <summary>Computes EX score as a percentage of the maximum for the judged notes.</summary>
        public static double ComputeExScoreRate(IReadOnlyDictionary<HitResult, int> statistics)
        {
            int maxEx = ComputeMaxExScore(0, statistics);
            return maxEx > 0 ? (double)ComputeExScore(statistics) / maxEx : 0;
        }
    }
}
