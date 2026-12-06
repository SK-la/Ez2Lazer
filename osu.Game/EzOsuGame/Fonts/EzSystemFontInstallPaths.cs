// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using osu.Framework;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// OS font install locations and a small set of default colour-emoji file paths (fast path only).
    /// </summary>
    internal static class EzSystemFontInstallPaths
    {
        public static IEnumerable<string> EnumerateFontDirectories()
        {
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

            if (!string.IsNullOrEmpty(fonts))
                yield return fonts;

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            if (!string.IsNullOrEmpty(local))
                yield return Path.Combine(local, "Microsoft", "Windows", "Fonts");

            if (RuntimeInfo.IsApple)
            {
                yield return "/System/Library/Fonts";
                yield return "/Library/Fonts";

                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

                if (!string.IsNullOrEmpty(home))
                    yield return Path.Combine(home, "Library", "Fonts");
            }

            if (RuntimeInfo.OS == RuntimeInfo.Platform.Linux)
            {
                yield return "/usr/share/fonts";
                yield return "/usr/local/share/fonts";

                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

                if (!string.IsNullOrEmpty(home))
                {
                    yield return Path.Combine(home, ".fonts");
                    yield return Path.Combine(home, ".local", "share", "fonts");
                }
            }
        }

        /// <summary>
        /// Well-known colour emoji files for auto-detect before a full directory scan. Linux has no fixed path here.
        /// </summary>
        public static IEnumerable<(string Path, int FaceIndex)> EnumerateDefaultColourEmojiFiles()
        {
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

            if (RuntimeInfo.OS == RuntimeInfo.Platform.Windows && !string.IsNullOrEmpty(fonts))
            {
                yield return (Path.Combine(fonts, "seguiemj.ttf"), 0);
                yield return (Path.Combine(fonts, "seguisym.ttf"), 0);
            }

            if (RuntimeInfo.IsApple)
            {
                yield return ("/System/Library/Fonts/Apple Color Emoji.ttc", 0);
                yield return ("/Library/Fonts/Apple Color Emoji.ttc", 0);
                yield return ("/System/Library/Fonts/Supplemental/Apple Color Emoji.ttc", 0);
            }
        }

        public static IEnumerable<string> EnumerateDefaultColourEmojiFamilyNames()
        {
            yield return "Segoe UI Emoji";
            yield return "Segoe UI Symbol";
            yield return "Apple Color Emoji";
        }
    }
}
