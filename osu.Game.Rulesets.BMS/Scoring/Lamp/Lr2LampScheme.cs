// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osuTK.Graphics;
using osu.Game.Rulesets.BMS.Configuration;

namespace osu.Game.Rulesets.BMS.Scoring.Lamp
{
    /// <summary>
    /// LR2 default clear lamp scheme.
    /// Does not promote plays to beatoraja-only <see cref="BmsClearLamp.Perfect"/> or
    /// <see cref="BmsClearLamp.Max"/> tiers: the highest LR2 clear lamp is
    /// <see cref="BmsClearLamp.FullCombo"/> (zero MISS and zero BAD), followed by
    /// ExHard / Hard / Normal / Easy / AssistEasy / Failed / NoPlay.
    /// </summary>
    public class Lr2LampScheme : IBmsLampScheme
    {
        public virtual string DisplayName => "LR2";

        public virtual BmsClearLamp ResolveLamp(BmsLampContext context)
            => resolveLamp(context, BmsPlayMode.LR2);

        public virtual BmsClearLamp ResolveLamp(BmsLampContext context, BmsPlayMode playMode)
            => resolveLamp(context, playMode);

        private static BmsClearLamp resolveLamp(BmsLampContext context, BmsPlayMode playMode)
        {
            if (!context.HasPlayed)
                return BmsClearLamp.NoPlay;

            if (!context.Cleared)
                return BmsClearLamp.Failed;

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

        public virtual Color4 GetLampColour(BmsClearLamp lamp) => BmsLampPalette.GetDefaultColour(lamp);

        public virtual Color4 GetLampTextColour(BmsClearLamp lamp) => BmsLampPalette.GetDefaultTextColour(lamp);
    }
}
