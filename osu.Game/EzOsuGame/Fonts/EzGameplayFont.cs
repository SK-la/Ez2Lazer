// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics;

namespace osu.Game.EzOsuGame.Fonts
{
    public static class EzGameplayFont
    {
        private static bool systemFontRegistered;

        public static FontUsage GetFont(float size = OsuFont.DEFAULT_FONT_SIZE, bool fixedWidth = false)
            => systemFontRegistered
                ? new FontUsage(EzUiFontIds.GAMEPLAY, size, fixedWidth: fixedWidth)
                : OsuFont.GetFont(Typeface.TorusAlternate, size, FontWeight.Regular, fixedWidth: fixedWidth);

        internal static void SetSystemFontRegistered(bool registered)
            => systemFontRegistered = registered;
    }
}
