// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.Rulesets.BMS.Localization;

namespace osu.Game.Rulesets.BMS.Configuration
{
    /// <summary>
    /// Combined BMS play mode. One setting switches judgement and gauge together.
    /// This is not <see cref="osu.Game.Rulesets.BMS.Beatmaps.BmsMode"/>, which is the key mode.
    /// </summary>
    public enum BmsPlayMode
    {
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_LR2))]
        LR2 = 0,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_IIDX))]
        IIDX = 1,
    }

    /// <summary>
    /// BMS-owned access to the current play mode for code paths that have no ruleset config injection.
    /// </summary>
    public static class BmsPlayModeState
    {
        private static BMSRulesetConfigManager? config;

        public static void Attach(BMSRulesetConfigManager manager) => config = manager;

        public static BmsPlayMode Current
        {
            get
            {
                if (config == null)
                    return BmsPlayMode.LR2;

                var mode = config.Get<BmsPlayMode>(BMSRulesetSetting.BmsPlayMode);
                return Enum.IsDefined(mode) ? mode : BmsPlayMode.LR2;
            }
        }
    }
}
