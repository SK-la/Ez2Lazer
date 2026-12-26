// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Extensions.Color4Extensions;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Skinning;
using osu.Game.Rulesets.Osu.Skinning.Default;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Skinning.Legacy
{
    public partial class LegacySliderBody : PlaySliderBody
    {
        protected SliderBodyTexture? BodyTexture { get; private set; }

        public LegacySliderBody()
        {
        }

        public LegacySliderBody(SliderBodyTexture? bodyTexture)
        {
            SetBodyTexture(bodyTexture);
        }

        protected override DrawableSliderPath CreateSliderPath() => new LegacyDrawableSliderPath
        {
            BodyTexture = BodyTexture,
        };

        protected void SetBodyTexture(SliderBodyTexture? bodyTexture)
        {
            if (BodyTexture == bodyTexture)
                return;

            BodyTexture = bodyTexture;
            RecyclePath();
        }

        protected override Color4 GetBorderColour(ISkinSource skin)
            => skin.GetConfig<SkinCustomColourLookup, Color4>(new SkinCustomColourLookup(OsuSkinColour.SliderBorder))?.Value ?? Color4.White;

        protected override Color4 GetBodyAccentColour(ISkinSource skin, Color4 hitObjectAccentColour)
            // legacy skins use a constant value for slider track alpha, regardless of the source colour.
            => (skin.GetConfig<SkinCustomColourLookup, Color4>(new SkinCustomColourLookup(OsuSkinColour.SliderTrackOverride))?.Value ?? hitObjectAccentColour).Opacity(0.7f);
    }
}
