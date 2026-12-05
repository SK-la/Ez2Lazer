// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace osu.Game.EzOsuGame.Fonts
{
    public static partial class EzSystemFontCatalog
    {
        /// <summary>
        /// Resolves the platform colour emoji font for global glyph fallback when settings leave emoji on auto-detect.
        /// </summary>
        public static EzSystemFontEntry? FindSystemEmojiFont()
        {
            foreach (var candidate in EzSystemFontInstallPaths.EnumerateDefaultColourEmojiFiles())
            {
                var entry = EzSystemEmojiFace.TryCreateEntry(candidate.Path, candidate.FaceIndex);

                if (entry != null)
                    return entry;
            }

            foreach (string family in EzSystemFontInstallPaths.EnumerateDefaultColourEmojiFamilyNames())
            {
                var resolved = TryResolveFamily(family);
                var entry = resolved == null ? null : EzSystemEmojiFace.TryCreateEntry(resolved.Value.Path, resolved.Value.FaceIndex);

                if (entry != null)
                    return entry;
            }

            return null;
        }

        /// <summary>
        /// Installed fonts that can render common emoji and load at UI sizes (font settings emoji list).
        /// </summary>
        public static IReadOnlyList<EzSystemFontEntry> GetEmojiEntries(bool forceRefresh = false)
        {
            lock (cache_lock)
            {
                if (CachedEmoji != null && !forceRefresh)
                    return CachedEmoji;

                var byFamily = new Dictionary<string, EzSystemFontEntry>(StringComparer.OrdinalIgnoreCase);

                foreach (var candidate in EzSystemFontInstallPaths.EnumerateDefaultColourEmojiFiles())
                    tryAddEmojiEntry(byFamily, candidate.Path, candidate.FaceIndex);

                foreach (var entry in GetEntries())
                {
                    if (!looksLikeEmojiFont(entry.Family, entry.Path))
                        continue;

                    tryAddEmojiEntry(byFamily, entry.Path, entry.FaceIndex);
                }

                foreach (string family in EzSystemFontInstallPaths.EnumerateDefaultColourEmojiFamilyNames())
                {
                    if (byFamily.ContainsKey(family))
                        continue;

                    var resolved = TryResolveFamily(family);

                    if (resolved != null)
                        tryAddEmojiEntry(byFamily, resolved.Value.Path, resolved.Value.FaceIndex);
                }

                if (nameCacheStorage != null)
                    EzBundledEmojiCatalog.AppendEntries(byFamily, nameCacheStorage);

                CachedEmoji = byFamily.Values
                                      .OrderBy(e => e.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                                      .ToList();

                return CachedEmoji;
            }
        }

        private static void tryAddEmojiEntry(Dictionary<string, EzSystemFontEntry> byFamily, string path, int faceIndex)
        {
            var entry = EzSystemEmojiFace.TryCreateListEntry(path, faceIndex);

            if (entry == null)
                return;

            byFamily.TryAdd(entry.Value.Family, entry.Value);
        }

        private static bool looksLikeEmojiFont(string family, string path)
        {
            string haystack = family + " " + Path.GetFileNameWithoutExtension(path);

            return haystack.Contains("emoji", StringComparison.OrdinalIgnoreCase)
                   || haystack.Contains("seguiemj", StringComparison.OrdinalIgnoreCase)
                   || haystack.Contains("seguisym", StringComparison.OrdinalIgnoreCase)
                   || haystack.Contains("joypixels", StringComparison.OrdinalIgnoreCase)
                   || haystack.Contains("openmoji", StringComparison.OrdinalIgnoreCase)
                   || haystack.Contains("blobmoji", StringComparison.OrdinalIgnoreCase)
                   || haystack.Contains("hmos", StringComparison.OrdinalIgnoreCase)
                   || haystack.Contains("harmony", StringComparison.OrdinalIgnoreCase);
        }
    }
}
