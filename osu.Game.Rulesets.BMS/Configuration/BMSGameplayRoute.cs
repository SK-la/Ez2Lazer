// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.Rulesets.BMS.Localization;

namespace osu.Game.Rulesets.BMS.Configuration
{
    /// <summary>
    /// Routing strategy used when entering BMS gameplay.
    /// </summary>
    public enum BMSGameplayRoute
    {
        /// <summary>
        /// Convert the BMS beatmap to a Mania beatmap and run on the Mania ruleset pipeline.
        /// </summary>
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_MANIA_COMPATIBILITY))]
        ManiaCompatibility,

        /// <summary>
        /// Run on the native BMS ruleset pipeline (experimental).
        /// </summary>
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_BMS_NATIVE))]
        BmsNative,
    }
}
