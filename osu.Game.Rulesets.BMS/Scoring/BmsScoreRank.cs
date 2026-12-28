// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

// ReSharper disable InconsistentNaming

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// BMS DJ LEVEL grade, from lowest to highest. Higher ordinal means a better grade,
    /// so UI code can compare grades directly instead of matching grade strings.
    /// </summary>
    /// <remarks>
    /// The thresholds match <see cref="BMSRuleset.CreateScoreRankScheme"/>:
    /// AAA &gt;= 8/9, AA &gt;= 7/9, A &gt;= 6/9, B &gt;= 5/9, C &gt;= 4/9, D &gt;= 3/9, E &gt;= 2/9, otherwise F.
    /// </remarks>
    public enum BmsScoreRank
    {
        F = 0,
        E = 1,
        D = 2,
        C = 3,
        B = 4,
        A = 5,
        AA = 6,
        AAA = 7,
    }

    public static class BmsScoreRankExtensions
    {
        /// <summary>DJ LEVEL scale from lowest to highest, for grade bars.</summary>
        public static readonly BmsScoreRank[] SCALE =
        {
            BmsScoreRank.F,
            BmsScoreRank.E,
            BmsScoreRank.D,
            BmsScoreRank.C,
            BmsScoreRank.B,
            BmsScoreRank.A,
            BmsScoreRank.AA,
            BmsScoreRank.AAA,
        };

        /// <summary>
        /// DJ LEVEL for an EX SCORE rate (0..1).
        /// </summary>
        public static BmsScoreRank FromExRate(double rate)
        {
            if (rate >= 8d / 9) return BmsScoreRank.AAA;
            if (rate >= 7d / 9) return BmsScoreRank.AA;
            if (rate >= 6d / 9) return BmsScoreRank.A;
            if (rate >= 5d / 9) return BmsScoreRank.B;
            if (rate >= 4d / 9) return BmsScoreRank.C;
            if (rate >= 3d / 9) return BmsScoreRank.D;
            if (rate >= 2d / 9) return BmsScoreRank.E;

            return BmsScoreRank.F;
        }

        /// <summary>
        /// Display label of the grade, derived from the enum member name.
        /// </summary>
        public static string GetDisplayName(this BmsScoreRank rank) => rank.ToString();
    }
}
