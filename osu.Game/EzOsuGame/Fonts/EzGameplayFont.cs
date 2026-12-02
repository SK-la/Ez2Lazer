// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics;

namespace osu.Game.EzOsuGame.Fonts
{
    public static class EzGameplayFont
    {
        private static bool systemFontRegistered;
        private static bool boldOverride;
        private static bool italicOverride;

        public static FontUsage GetFont(float size = OsuFont.DEFAULT_FONT_SIZE, bool fixedWidth = false)
            => systemFontRegistered
                ? new FontUsage(EzSystemFontVariantRegistry.GetLookupId(EzUiFontIds.GAMEPLAY, boldOverride ? FontWeight.Bold : FontWeight.Regular, italicOverride), size, fixedWidth: fixedWidth)
                : OsuFont.GetBuiltInFont(Typeface.TorusAlternate, size, boldOverride ? FontWeight.Bold : FontWeight.Regular, italicOverride, fixedWidth);

        internal static void Configure(bool registered, bool bold, bool italic)
        {
            systemFontRegistered = registered;
            boldOverride = bold;
            italicOverride = italic;
        }
    }
}
