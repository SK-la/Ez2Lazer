// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Extensions.Color4Extensions;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Skinning.Default;
using osu.Game.Utils;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Skinning.Legacy
{
    internal partial class LegacyDrawableSliderPath : DrawableSliderPath
    {
        public SliderBodyTexture? BodyTexture { get; set; }

        protected override Color4 ColourAt(float position)
        {
            if (BodyTexture != null && AccentColour.A != 0)
                // SmoothPath samples from the outer edge to the centre, while the strip is stored centre-to-edge.
                return BodyTexture.ColourAt(1 - position, AccentColour);

            Color4 shadow = new Color4(0, 0, 0, 0.25f);
            Color4 outerColour = AccentColour.Darken(0.1f);
            Color4 innerColour = lighten(AccentColour, 0.5f);

            // https://github.com/peppy/osu-stable-reference/blob/3ea48705eb67172c430371dcfc8a16a002ed0d3d/osu!/Graphics/Renderers/MmSliderRendererGL.cs#L59-L70
            const float shadow_portion = 1 - (OsuLegacySkinTransformer.LEGACY_CIRCLE_RADIUS / OsuHitObject.OBJECT_RADIUS);
            const float border_portion = 0.1875f;

            if (position <= shadow_portion)
                return LegacyUtils.InterpolateNonLinear(position, Color4.Black.Opacity(0f), shadow, 0, shadow_portion);

            if (position <= border_portion)
                return BorderColour;

            return LegacyUtils.InterpolateNonLinear(position, outerColour, innerColour, border_portion, 1);
        }

        private static Color4 lighten(Color4 color, float amount)
        {
            amount *= 0.5f;
            return new Color4(
                Math.Min(1, color.R * (1 + 0.5f * amount) + 1 * amount),
                Math.Min(1, color.G * (1 + 0.5f * amount) + 1 * amount),
                Math.Min(1, color.B * (1 + 0.5f * amount) + 1 * amount),
                color.A);
        }
    }
}
