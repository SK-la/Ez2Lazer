// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// #417 step 5: finds the existing picture shown on the right of a dedicated song-list bar.
    /// A folder banner (<c>banner</c> / <c>bn</c>) is preferred; otherwise the chart background already used by
    /// the dedicated screen (declared <c>#STAGEFILE</c> / <c>#BACKBMP</c>, then folder fallbacks) is used.
    /// Nothing is generated: when neither file exists the bar thumbnail stays empty.
    /// </summary>
    internal static class BmsSongListArtwork
    {
        private static readonly string[] banner_stems = { "banner", "bn" };
        private static readonly string[] image_extensions = { ".png", ".jpg", ".jpeg", ".bmp" };

        private static readonly Dictionary<string, string?> path_cache = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Texture?> texture_cache = new Dictionary<string, Texture?>(StringComparer.OrdinalIgnoreCase);
        private static readonly object cache_lock = new object();

        /// <summary>
        /// Resolves the artwork file for a chart on disk, or null when the chart has no banner or background image.
        /// </summary>
        public static string? ResolveArtworkPath(string? chartPath, string? folderPath)
        {
            string folder = folderPath ?? string.Empty;

            if (string.IsNullOrWhiteSpace(folder) && !string.IsNullOrWhiteSpace(chartPath))
                folder = Path.GetDirectoryName(chartPath) ?? string.Empty;

            if (string.IsNullOrWhiteSpace(folder))
                return null;

            string key = folder + "|" + (chartPath ?? string.Empty);

            lock (cache_lock)
            {
                if (path_cache.TryGetValue(key, out string? cached))
                    return cached;
            }

            string? resolved = resolveUncached(chartPath, folder);

            lock (cache_lock)
                path_cache[key] = resolved;

            return resolved;
        }

        private static string? resolveUncached(string? chartPath, string folder)
        {
            try
            {
                if (!Directory.Exists(folder))
                    return null;

                foreach (string stem in banner_stems)
                {
                    foreach (string extension in image_extensions)
                    {
                        string candidate = Path.Combine(folder, stem + extension);

                        if (File.Exists(candidate))
                            return candidate;
                    }
                }

                if (!string.IsNullOrWhiteSpace(chartPath))
                {
                    string? background = BMSWorkingBeatmap.ResolveChartBackgroundFile(chartPath);

                    if (!string.IsNullOrEmpty(background))
                    {
                        string combined = Path.Combine(folder, background);

                        if (File.Exists(combined))
                            return combined;
                    }
                }
            }
            catch
            {
                // Unreadable folders simply leave the thumbnail empty.
            }

            return null;
        }

        /// <summary>
        /// Loads (and caches) the texture for an artwork file. Must run on the update thread.
        /// </summary>
        public static Texture? GetTexture(IRenderer renderer, string path)
        {
            lock (cache_lock)
            {
                if (texture_cache.TryGetValue(path, out Texture? cached))
                    return cached;
            }

            Texture? texture = null;

            try
            {
                using Stream stream = File.OpenRead(path);
                texture = Texture.FromStream(renderer, stream);
            }
            catch
            {
                texture = null;
            }

            lock (cache_lock)
                texture_cache[path] = texture;

            return texture;
        }
    }
}
