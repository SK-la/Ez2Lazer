// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Configuration;

namespace osu.Game.Rulesets.BMS.Scoring.Lamp
{
    /// <summary>
    /// Resolves the clear lamp for a completed BMS play using the configured gauge rules.
    /// </summary>
    public static class BmsLampRules
    {
        /// <summary>Resolves the clear lamp for one completed play.</summary>
        public static BmsClearLamp ResolveLamp(BmsLampContext context, BmsPlayMode playMode)
        {
            if (!context.Cleared)
                return BmsClearLamp.Failed;

            // LR2's empty POOR does not break note combo. IIDX mode counts it in BP.
            bool fullCombo = playMode == BmsPlayMode.IIDX
                ? context.Bp == 0 && context.TotalNotes > 0
                : context.IsLr2FullCombo;

            if (fullCombo)
                return BmsClearLamp.FullCombo;

            return context.Gauge switch
            {
                BmsGaugeType.Assist => BmsClearLamp.AssistEasy,
                BmsGaugeType.LightAssistEasy => BmsClearLamp.LightAssistEasy,
                BmsGaugeType.Easy => BmsClearLamp.Easy,
                BmsGaugeType.Normal or BmsGaugeType.PNormal => BmsClearLamp.Normal,
                BmsGaugeType.Hard or BmsGaugeType.PHard => BmsClearLamp.Hard,
                BmsGaugeType.ExHard or BmsGaugeType.PExHard => BmsClearLamp.ExHard,
                BmsGaugeType.FullCombo => BmsClearLamp.FullCombo,
                BmsGaugeType.Class => BmsClearLamp.Normal,
                BmsGaugeType.ExClass => BmsClearLamp.Hard,
                BmsGaugeType.ExHardClass => BmsClearLamp.ExHard,
                _ => BmsClearLamp.Normal,
            };
        }
    }
}
