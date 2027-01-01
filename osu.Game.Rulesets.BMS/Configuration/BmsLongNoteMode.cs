// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.Rulesets.BMS.Localization;

namespace osu.Game.Rulesets.BMS.Configuration
{
    /// <summary>
    /// Player-selected long note mode matching lr2oraja <c>lntype</c> (0=LN, 1=CN, 2=HCN).
    /// </summary>
    public enum BmsLongNoteMode
    {
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_LONG_NOTE))]
        LongNote = 0,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_CHARGE_NOTE))]
        ChargeNote = 1,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SETTINGS_ENUM_HELL_CHARGE_NOTE))]
        HellChargeNote = 2,
    }

    public static class BmsLongNoteModeState
    {
        private static BMSRulesetConfigManager? config;

        public static void Attach(BMSRulesetConfigManager? manager) => config = manager;

        public static BmsLongNoteMode Current
        {
            get
            {
                if (config == null)
                    return BmsLongNoteMode.LongNote;

                var mode = config.Get<BmsLongNoteMode>(BMSRulesetSetting.BmsLongNoteMode);
                return Enum.IsDefined(mode) ? mode : BmsLongNoteMode.LongNote;
            }
        }

        /// <summary>
        /// Resolves the active long-note mode for a note.
        /// Explicit chart note types (1=LN, 2=CN, 3=HCN, e.g. from BMSON) take precedence;
        /// unspecified notes (0, including standard BMS charts where lr2oraja resets #LNMODE to 0)
        /// follow the player's configured mode. Under IIDX play mode, unspecified LN falls back to CN.
        /// </summary>
        public static BmsLongNoteMode ResolveEffectiveMode(int explicitChartLnMode, BmsPlayMode playMode)
            => ResolveEffectiveMode(explicitChartLnMode, playMode, Current);

        public static BmsLongNoteMode ResolveEffectiveMode(int explicitChartLnMode, BmsPlayMode playMode, BmsLongNoteMode configuredMode)
        {
            BmsLongNoteMode resolved = explicitChartLnMode switch
            {
                1 => BmsLongNoteMode.LongNote,
                2 => BmsLongNoteMode.ChargeNote,
                3 => BmsLongNoteMode.HellChargeNote,
                _ => Enum.IsDefined(configuredMode) ? configuredMode : BmsLongNoteMode.LongNote,
            };

            if (playMode == BmsPlayMode.IIDX && explicitChartLnMode == 0 && resolved == BmsLongNoteMode.LongNote)
                return BmsLongNoteMode.ChargeNote;

            return resolved;
        }
    }
}