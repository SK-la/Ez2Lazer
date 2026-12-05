// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Resource lookup paths for TTF shipped in <c>osu.Game.Resources/Fonts/</c> (flat directory).
    /// Must stay in sync with <c>ez2lazer-resources</c> <c>Fonts/SOURCES.md</c>.
    /// </summary>
    internal static class EzBundledFontPaths
    {
        public const string harmony_sans_sc = @"Fonts/HarmonyOS_Sans_SC";
        public const string harmony_symbol_vf = @"Fonts/HMSymbolVF";
        public const string hmos_emoji_compat = @"Fonts/HMOSColorEmojiCompat";
        public const string hmos_emoji_flags = @"Fonts/HMOSColorEmojiFlags";
        public const string twemoji_mozilla = @"Fonts/Twemoji.Mozilla";
        public const string noto_emoji_regular = @"Fonts/NotoEmoji-Regular";

        /// <summary>Packaged outline fonts added after UI VF setup (emoji + optional fallbacks).</summary>
        public static readonly string[] packaged_outline_fallbacks =
        {
            hmos_emoji_compat,
            hmos_emoji_flags,
            twemoji_mozilla,
            noto_emoji_regular,
        };
    }
}
