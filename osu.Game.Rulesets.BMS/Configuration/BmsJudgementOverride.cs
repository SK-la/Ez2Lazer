// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;
using osu.Game.Rulesets.BMS.Scoring;

namespace osu.Game.Rulesets.BMS.Configuration
{
    /// <summary>
    /// Judgement override for the LR2 judgement family. The default keeps the chart's own
    /// <c>#RANK</c> / <c>#DEFEXRANK</c>. A fixed value replaces the chart rank with that LR2 rank.
    /// The fixed values are LR2 ranks, so they only apply while <see cref="BmsPlayMode"/> is LR2.
    /// IIDX keeps its fixed window table regardless of this setting.
    /// </summary>
    public enum BmsJudgementOverride
    {
        [Description("Chart rank")]
        ChartRank = 0,

        [Description("LR2 Very Hard")]
        Lr2VeryHard = 1,

        [Description("LR2 Hard")]
        Lr2Hard = 2,

        [Description("LR2 Normal")]
        Lr2Normal = 3,

        [Description("LR2 Easy")]
        Lr2Easy = 4,
    }

    /// <summary>
    /// BMS-owned access to the current judgement override for code paths that have no ruleset config injection.
    /// </summary>
    public static class BmsJudgementOverrideState
    {
        private static BMSRulesetConfigManager? config;

        public static void Attach(BMSRulesetConfigManager manager) => config = manager;

        public static BmsJudgementOverride Current
        {
            get
            {
                if (config == null)
                    return BmsJudgementOverride.ChartRank;

                var value = config.Get<BmsJudgementOverride>(BMSRulesetSetting.BmsJudgementOverride);
                return Enum.IsDefined(value) ? value : BmsJudgementOverride.ChartRank;
            }
        }

        /// <summary>
        /// Returns the LR2 judge percentage that gameplay uses for a chart percentage.
        /// </summary>
        /// <param name="chartJudgePercent">The chart's resolved LR2 judge percentage.</param>
        /// <param name="mode">The active BMS mode. IIDX ignores the override.</param>
        /// <param name="judgementOverride">The configured override.</param>
        public static int ResolveLr2JudgePercent(int chartJudgePercent, BmsPlayMode mode, BmsJudgementOverride judgementOverride)
        {
            if (mode == BmsPlayMode.IIDX)
                return chartJudgePercent;

            return judgementOverride switch
            {
                BmsJudgementOverride.Lr2VeryHard => BmsJudgeRankProfile.Lr2Compatible.ResolveRankPercent(0),
                BmsJudgementOverride.Lr2Hard => BmsJudgeRankProfile.Lr2Compatible.ResolveRankPercent(1),
                BmsJudgementOverride.Lr2Normal => BmsJudgeRankProfile.Lr2Compatible.ResolveRankPercent(2),
                BmsJudgementOverride.Lr2Easy => BmsJudgeRankProfile.Lr2Compatible.ResolveRankPercent(3),
                _ => chartJudgePercent,
            };
        }

        /// <summary>
        /// Whether a fixed LR2 rank is selected and applies to the given mode.
        /// </summary>
        public static bool IsFixedLr2OverrideActive(BmsPlayMode mode, BmsJudgementOverride judgementOverride)
            => mode != BmsPlayMode.IIDX
               && judgementOverride is BmsJudgementOverride.Lr2VeryHard or BmsJudgementOverride.Lr2Hard
                   or BmsJudgementOverride.Lr2Normal or BmsJudgementOverride.Lr2Easy;
    }
}
