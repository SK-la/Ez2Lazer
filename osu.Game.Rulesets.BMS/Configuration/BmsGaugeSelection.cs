// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring.Lamp;

namespace osu.Game.Rulesets.BMS.Configuration
{
    /// <summary>
    /// User-selectable LR2 gauge. Gauge selection remains independent from the chart judgement rank.
    /// </summary>
    public enum BmsGaugeSelection
    {
        /// <summary>LR2 Easy gauge.</summary>
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_EASY))]
        Easy = 0,

        /// <summary>LR2 Normal gauge.</summary>
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_NORMAL))]
        Normal = 1,

        /// <summary>LR2 Hard gauge.</summary>
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_HARD))]
        Hard = 2,

        /// <summary>LR2 Ex-Hard gauge.</summary>
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_EX_HARD))]
        ExHard = 3,

        /// <summary>LR2 Assist Easy gauge with its own chart-mode-specific recovery and damage values.</summary>
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_ASSIST_EASY))]
        LightAssistEasy = 4,

        /// <summary>LR2 Hazard gauge, which clears only when the survival gauge remains above zero.</summary>
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_HAZARD))]
        Hazard = 5,

        /// <summary>LR2 Class course gauge.</summary>
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_CLASS))]
        Class = 6,

        /// <summary>LR2 Ex-Class course gauge.</summary>
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_EX_CLASS))]
        ExClass = 7,

        /// <summary>LR2 Ex-Hard Class course gauge.</summary>
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_EX_HARD_CLASS))]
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
