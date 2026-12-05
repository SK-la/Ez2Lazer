// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using osu.Framework.Text;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Probes installed faces for emoji fallback and font-settings listing.
    /// </summary>
    internal static class EzSystemEmojiFace
    {
        internal static readonly int[] PROBE_CODEPOINTS =
        {
            0x1F600,
            0x1F602,
            0x1F44D,
            0x1F389,
            0x1F525,
        };

        public static bool HasProbeCodepoints(string path, int faceIndex)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;

            return OutlineFont.TryHasAnyCodepoint(path, faceIndex, PROBE_CODEPOINTS);
        }

        public static bool IsOutlineUsable(string path, int faceIndex)
            => HasProbeCodepoints(path, faceIndex) && EzOutlineFontProbe.CanRenderProbeEmojiFromFile(path, faceIndex);

        public static EzSystemFontEntry? TryCreateListEntry(string path, int faceIndex, string? displayNameOverride = null)
        {
            if (!HasProbeCodepoints(path, faceIndex))
                return null;

            string? family = OutlineFont.TryGetFamilyName(path, faceIndex);

            if (string.IsNullOrWhiteSpace(family))
                family = Path.GetFileNameWithoutExtension(path);

            string display = string.IsNullOrWhiteSpace(displayNameOverride) ? family : displayNameOverride;
            return new EzSystemFontEntry(family, display, path, faceIndex);
        }

        public static EzSystemFontEntry? TryCreateEntry(string path, int faceIndex)
        {
            if (!IsOutlineUsable(path, faceIndex))
                return null;

            return TryCreateListEntry(path, faceIndex);
        }
    }
}
