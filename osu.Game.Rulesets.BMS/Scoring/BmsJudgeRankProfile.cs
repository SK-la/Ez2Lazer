// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// A judgement rule profile that decides which <c>#RANK</c> enum values are valid and what its own Normal
    /// judge percentage is. Out-of-range fallback always uses <see cref="NormalPercent"/> of the active profile,
    /// never a globally hardcoded value, so future profiles (for example PMS, Normal 70%) can be added separately.
    /// </summary>
    public sealed class BmsJudgeRankProfile
    {
        /// <summary>
        /// LR2-compatible profile. Valid <c>#RANK</c> values are 0..4 (VERY HARD, HARD, NORMAL, EASY, NORMAL extension).
        /// <c>#RANK 4</c> is a later extension and deliberately maps to NORMAL, not VERY EASY.
        /// Values follow lr2oraja-endlessdream <c>JudgeProperty.JudgeWindowRule.LR2</c>: { 25, 50, 75, 100, 75 }.
        /// </summary>
        public static BmsJudgeRankProfile Lr2Compatible { get; } = new BmsJudgeRankProfile(
            "LR2-compatible",
            minValidRank: 0,
            maxValidRank: 4,
            rankPercents: new[] { 25, 50, 75, 100, 75 },
            normalPercent: 75);

        public string Name { get; }

        public int MinValidRank { get; }

        /// <summary>Inclusive upper bound of valid <c>#RANK</c> enum values.</summary>
        public int MaxValidRank { get; }

        /// <summary>Judge percentage of this profile's NORMAL rank.</summary>
        public int NormalPercent { get; }

        private readonly int[] rankPercents;

        private BmsJudgeRankProfile(string name, int minValidRank, int maxValidRank, int[] rankPercents, int normalPercent)
        {
            Name = name;
            MinValidRank = minValidRank;
            MaxValidRank = maxValidRank;
            this.rankPercents = rankPercents;
            NormalPercent = normalPercent;
        }

        public bool IsValidRank(int rawRank) => rawRank >= MinValidRank && rawRank <= MaxValidRank;

        /// <summary>
        /// Maps a raw <c>#RANK</c> enum value to this profile's judge percentage.
        /// Values below <see cref="MinValidRank"/> or above <see cref="MaxValidRank"/> fall back to <see cref="NormalPercent"/>.
        /// </summary>
        public int ResolveRankPercent(int rawRank)
            => IsValidRank(rawRank) ? rankPercents[rawRank - MinValidRank] : NormalPercent;

        /// <summary>
        /// Converts a <c>#DEFEXRANK</c> percentage into a judge percentage.
        /// </summary>
        /// <remarks>
        /// lr2oraja-endlessdream <c>BMSPlayerRule.validate</c>: <c>judgerank * windowrule.judgerank[2] / 100</c>,
        /// that is DEFEXRANK scaled by this profile's Normal. DEFEXRANK 100 therefore equals NORMAL, matching the
        /// BMS command memo ("100 corresponds to #RANK 2 (NORMAL)"). It is a percentage and is not clipped by the
        /// enum rank limits.
        /// </remarks>
        public int ResolveDefExRankPercent(int defExRank)
            => defExRank > 0 ? (int)((long)defExRank * NormalPercent / 100) : NormalPercent;
    }

    /// <summary>
    /// Which chart command decided the judge rank.
    /// </summary>
    public enum BmsJudgeRankSource
    {
        /// <summary>No valid <c>#RANK</c> or <c>#DEFEXRANK</c>; the default <c>#RANK 2</c> applies.</summary>
        Default,

        /// <summary>An accepted <c>#RANK</c> (reference parser accepts 0..4).</summary>
        Rank,

        /// <summary>An accepted <c>#DEFEXRANK</c> (reference parser accepts values &gt;= 1).</summary>
        DefExRank,
    }

    /// <summary>
    /// LR2-compatible rank resolver: turns the chart's raw rank commands into the LR2 judge percentage.
    /// </summary>
    public static class BmsLr2RankResolver
    {
        public static BmsJudgeRankProfile Profile => BmsJudgeRankProfile.Lr2Compatible;

        /// <summary>
        /// Resolves the judge percentage for a chart.
        /// </summary>
        /// <param name="judgementRank">The last <c>#RANK</c> accepted by the reference parser (0..4), default 2.</param>
        /// <param name="defExRank">The last accepted <c>#DEFEXRANK</c>, if any.</param>
        /// <param name="source">Which command was accepted last.</param>
        public static int ResolveJudgePercent(int judgementRank, int? defExRank, BmsJudgeRankSource source)
        {
            if (source == BmsJudgeRankSource.DefExRank && defExRank.HasValue)
                return Profile.ResolveDefExRankPercent(defExRank.Value);

            return Profile.ResolveRankPercent(judgementRank);
        }
    }
}
