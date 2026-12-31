// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring;

namespace osu.Game.Rulesets.BMS.Configuration
{
    public enum BmsJudgementOverride
    {
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_CHART_RANK))]
        ChartRank,
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_EASY))]
        Easy,
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_NORMAL))]
        Normal,
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_HARD))]
        Hard,
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_EX_HARD))]
        ExHard,
    }

    public static class BmsJudgementOverrideExtensions
    {
        public static int ResolveJudgePercent(this BmsJudgementOverride selection, int chartJudgePercent) => selection switch
        {
            BmsJudgementOverride.Easy => BmsJudgeRankProfile.Lr2Compatible.ResolveRankPercent(3),
            BmsJudgementOverride.Normal => BmsJudgeRankProfile.Lr2Compatible.ResolveRankPercent(2),
            BmsJudgementOverride.Hard => BmsJudgeRankProfile.Lr2Compatible.ResolveRankPercent(1),
            BmsJudgementOverride.ExHard => BmsJudgeRankProfile.Lr2Compatible.ResolveRankPercent(0),
            _ => chartJudgePercent,
        };
    }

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

                var selection = config.Get<BmsJudgementOverride>(BMSRulesetSetting.BmsJudgementOverride);
                return Enum.IsDefined(selection) ? selection : BmsJudgementOverride.ChartRank;
            }
        }
    }
}
