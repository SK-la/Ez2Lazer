// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using osu.Framework.IO.Stores;
using osu.Framework.Text;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Probes installed faces for emoji fallback: must contain probe codepoints and survive UI-sized outline load.
    /// </summary>
    internal static class EzSystemEmojiFace
    {
        private static readonly int[] probe_codepoints =
        {
            0x1F600,
            0x1F602,
            0x1F44D,
            0x1F389,
            0x1F525,
        };

        public static bool IsUsable(string path, int faceIndex)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;

            if (!OutlineFont.TryHasAnyCodepoint(path, faceIndex, probe_codepoints))
                return false;

            try
            {
                using var store = new OutlineGlyphStore(path, "__ez_emoji_probe__", faceIndex);
                store.LoadFontAsync().GetAwaiter().GetResult();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static EzSystemFontEntry? TryCreateEntry(string path, int faceIndex)
        {
            if (!IsUsable(path, faceIndex))
                return null;

            string? family = OutlineFont.TryGetFamilyName(path, faceIndex);

            if (string.IsNullOrWhiteSpace(family))
                family = Path.GetFileNameWithoutExtension(path);

            return new EzSystemFontEntry(family, family, path, faceIndex);
        }
    }
}
