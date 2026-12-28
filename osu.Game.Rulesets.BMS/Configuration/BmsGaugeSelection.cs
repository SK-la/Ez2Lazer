// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;
using osu.Game.Rulesets.BMS.Scoring.Lamp;

namespace osu.Game.Rulesets.BMS.Configuration
{
    /// <summary>
    /// User-selectable BMS groove gauge for normal play (LR2 / IIDX).
    /// </summary>
    public enum BmsGaugeSelection
    {
        [Description("Easy")]
        Easy = 0,

        [Description("Normal")]
        Normal = 1,

        [Description("Hard")]
        Hard = 2,

        [Description("Ex-Hard")]
        ExHard = 3,
    }

    public static class BmsGaugeSelectionExtensions
    {
        public static BmsGaugeType ToGaugeType(this BmsGaugeSelection selection) => selection switch
        {
            BmsGaugeSelection.Easy => BmsGaugeType.Easy,
            BmsGaugeSelection.Hard => BmsGaugeType.Hard,
            BmsGaugeSelection.ExHard => BmsGaugeType.ExHard,
            _ => BmsGaugeType.Normal,
        };
    }

    /// <summary>
    /// BMS-owned access to the selected gauge for code paths that have no ruleset config injection.
    /// </summary>
    public static class BmsGaugeSelectionState
    {
        private static BMSRulesetConfigManager? config;

        public static void Attach(BMSRulesetConfigManager manager) => config = manager;

        public static BmsGaugeSelection Current
        {
            get
            {
                if (config == null)
                    return BmsGaugeSelection.Normal;

                var selection = config.Get<BmsGaugeSelection>(BMSRulesetSetting.BmsGaugeSelection);
                return Enum.IsDefined(selection) ? selection : BmsGaugeSelection.Normal;
            }
        }
    }
}
