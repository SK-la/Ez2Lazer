// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;
using osu.Game.Rulesets.BMS.Scoring.Lamp;

namespace osu.Game.Rulesets.BMS.Configuration
{
    /// <summary>
    /// User-selectable LR2 gauge. Gauge selection remains independent from the chart judgement rank.
    /// </summary>
    public enum BmsGaugeSelection
    {
        /// <summary>LR2 Easy gauge.</summary>
        [Description("Easy")]
        Easy = 0,

        /// <summary>LR2 Normal gauge.</summary>
        [Description("Normal")]
        Normal = 1,

        /// <summary>LR2 Hard gauge.</summary>
        [Description("Hard")]
        Hard = 2,

        /// <summary>LR2 Ex-Hard gauge.</summary>
        [Description("Ex-Hard")]
        ExHard = 3,

        /// <summary>LR2 Assist Easy gauge with its own chart-mode-specific recovery and damage values.</summary>
        [Description("Assist Easy")]
        LightAssistEasy = 4,

        /// <summary>LR2 Hazard gauge, which clears only when the survival gauge remains above zero.</summary>
        [Description("Hazard")]
        Hazard = 5,

        /// <summary>LR2 Class course gauge.</summary>
        [Description("Class")]
        Class = 6,

        /// <summary>LR2 Ex-Class course gauge.</summary>
        [Description("Ex-Class")]
        ExClass = 7,

        /// <summary>LR2 Ex-Hard Class course gauge.</summary>
        [Description("Ex-Hard Class")]
        ExHardClass = 8,
    }

    public static class BmsGaugeSelectionExtensions
    {
        public static BmsGaugeType ToGaugeType(this BmsGaugeSelection selection) => selection switch
        {
            BmsGaugeSelection.Easy => BmsGaugeType.Easy,
            BmsGaugeSelection.Normal => BmsGaugeType.Normal,
            BmsGaugeSelection.Hard => BmsGaugeType.Hard,
            BmsGaugeSelection.ExHard => BmsGaugeType.ExHard,
            BmsGaugeSelection.LightAssistEasy => BmsGaugeType.LightAssistEasy,
            BmsGaugeSelection.Hazard => BmsGaugeType.FullCombo,
            BmsGaugeSelection.Class => BmsGaugeType.Class,
            BmsGaugeSelection.ExClass => BmsGaugeType.ExClass,
            BmsGaugeSelection.ExHardClass => BmsGaugeType.ExHardClass,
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
