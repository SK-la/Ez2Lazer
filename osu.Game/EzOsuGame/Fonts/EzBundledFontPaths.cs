// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Resource lookup paths for fonts shipped in <c>osu.Game.Resources/Fonts/</c>.
    /// Must stay in sync with <c>ez2lazer-resources</c> <c>Fonts/SOURCES.md</c>.
    /// </summary>
    internal static class EzBundledFontPaths
    {
        public const string TORUS_LIGHT_NUMERIC = @"Fonts/Torus/Torus-Light-Numeric";
        public const string HARMONY_SANS_SC = @"Fonts/HarmonyOS_Sans_SC";
        public const string HARMONY_SYMBOL_VF = @"Fonts/HMSymbolVF";
        public const string HMOS_EMOJI_COMPAT = @"Fonts/HMOSColorEmojiCompat";
        public const string HMOS_EMOJI_FLAGS = @"Fonts/HMOSColorEmojiFlags";
        public const string NOTO_EMOJI_REGULAR = @"Fonts/NotoEmoji-Regular";
        public const string TWEMOJI_MOZILLA = @"Fonts/Twemoji.Mozilla";

        /// <summary>Colour emoji assets listed in font settings when outline-raster probe passes.</summary>
        public static readonly string[] SETTINGS_EMOJI_ASSETS =
        {
            HMOS_EMOJI_COMPAT,
            HMOS_EMOJI_FLAGS,
        };

        /// <summary>Outline emoji fallbacks in the global store after <see cref="EzUiFontIds.EMOJI"/>.</summary>
        public static readonly string[] PACKAGED_OUTLINE_FALLBACKS =
        {
            HMOS_EMOJI_COMPAT,
            HMOS_EMOJI_FLAGS,
            TWEMOJI_MOZILLA,
            NOTO_EMOJI_REGULAR,
        };
    }
}
