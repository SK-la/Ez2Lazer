// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.Osu.Skinning.EzStylePro
{
    public class OsuEzStyleProSkinTransformer : SkinTransformer
    {
        public OsuEzStyleProSkinTransformer(ISkin skin)
            : base(skin)
        {
        }

        public override Drawable? GetDrawableComponent(ISkinComponentLookup lookup)
        {
            if (lookup is OsuSkinComponentLookup { Component: OsuSkinComponents.SliderBody })
                return new EzProSliderBody();

            return base.GetDrawableComponent(lookup);
        }
    }
}
