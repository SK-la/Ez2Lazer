// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public readonly record struct BmsChartImageHeaders(string? Banner, string? StageFile, string? BackBmp);

    /// <summary>
    /// Shared artwork lookup rules for local BMS folders and Backbeat bundles. Given the available file paths
    /// of a resource provider, resolves a relative image path using the same candidate order on both sides,
    /// including <c>#BANNER</c>, <c>banner</c>/<c>bn</c> names, stage/backbmp headers, folder-name fallbacks and
    /// image extension fallbacks (e.g. declared .bmp stored as .jpg).
    /// </summary>
    public static class BmsArtworkResolver
    {
        private const int max_chart_header_bytes = 8 * 1024 * 1024;

        private static readonly string[] banner_stems = { "banner", "bn" };
        private static readonly string[] background_stems = { "stagefile", "stage", "bg", "backbmp", "back" };

        private static readonly IReadOnlyList<string> image_extensions = BmsFileExtensions.BGA_IMAGE_EXTENSIONS;

        public static BmsChartImageHeaders ReadImageHeaders(Stream chartStream)
        {
            using var memory = new MemoryStream();

            byte[] buffer = new byte[16384];
            int read;

            while (memory.Length < max_chart_header_bytes && (read = chartStream.Read(buffer, 0, buffer.Length)) > 0)
                memory.Write(buffer, 0, read);

            string text = BmsChartTextEncoding.DecodeBytes(memory.ToArray());
            string? banner = null, stageFile = null, backBmp = null;

            foreach (string rawLine in BmsChartTextEncoding.SplitLines(text))
            {
                string line = rawLine.Trim();

                if (line.Length < 3 || line[0] != '#')
                    continue;

                if (tryReadCommand(line, "BANNER", out string bannerValue))
                    banner = bannerValue;
                else if (tryReadCommand(line, "STAGEFILE", out string stageValue))
                    stageFile = stageValue;
                else if (tryReadCommand(line, "BACKBMP", out string backValue))
                    backBmp = backValue;
            }

            return new BmsChartImageHeaders(banner, stageFile, backBmp);
        }

        /// <summary>
        /// Artwork for list thumbnails: banner/header art takes priority, matching local <c>banner</c>/<c>bn</c> first convention.
        /// </summary>
        public static string? ResolveListArtwork(IBmsChartResourceProvider provider)
        {
            BmsChartImageHeaders headers = readHeaders(provider);
            IReadOnlyList<string> paths = provider.GetAvailableResources();

            return findDeclaredImage(paths, headers.Banner)
                   ?? findStemImage(paths, banner_stems)
                   ?? findDeclaredImage(paths, headers.StageFile)
                   ?? findDeclaredImage(paths, headers.BackBmp)
                   ?? findStemImage(paths, background_stems);
        }

        /// <summary>
        /// Full-screen stage background: declared stage/backbmp first, folder fallbacks, with banner as a final fallback.
        /// </summary>
        public static string? ResolveStageBackground(IBmsChartResourceProvider provider, string? declaredBackgroundFile = null)
        {
            bool hasDeclared = !string.IsNullOrWhiteSpace(declaredBackgroundFile);
            BmsChartImageHeaders headers = hasDeclared ? default : readHeaders(provider);
            string? stage = hasDeclared ? declaredBackgroundFile : headers.StageFile;
            IReadOnlyList<string> paths = provider.GetAvailableResources();

            return findDeclaredImage(paths, stage)
                   ?? findDeclaredImage(paths, headers.BackBmp)
                   ?? findStemImage(paths, background_stems)
                   ?? findDeclaredImage(paths, headers.Banner);
        }

        private static BmsChartImageHeaders readHeaders(IBmsChartResourceProvider provider)
        {
            try
            {
                using Stream? stream = provider.OpenChartStream();
                return stream == null ? default : ReadImageHeaders(stream);
            }
            catch
            {
                return default;
            }
        }

        private static string? findDeclaredImage(IReadOnlyList<string> paths, string? declared)
        {
            if (string.IsNullOrWhiteSpace(declared))
                return null;

            string normalized = declared.Trim().Replace('\\', '/').TrimStart('/', '.');
            string? exact = findExact(paths, normalized);

            if (exact != null)
                return exact;

            // Declared extension may not match the stored file extension (e.g. .bmp vs .jpg).
            string extension = Path.GetExtension(normalized);
            if (!string.IsNullOrEmpty(extension))
            {
                string stem = normalized[..^extension.Length];
                string? byStem = findExactByStem(paths, stem);

                if (byStem != null)
                    return byStem;
            }

            string basename = Path.GetFileName(normalized);
            return findByBasename(paths, basename, allowAmbiguous: true);
        }

        private static string? findStemImage(IReadOnlyList<string> paths, IEnumerable<string> stems)
        {
            foreach (string stem in stems)
            {
                // Prefer root-level banner.ext / bn.ext just like the local folder lookup.
                foreach (string extension in image_extensions)
                {
                    string? rootMatch = findExact(paths, stem + extension);
                    if (rootMatch != null)
                        return rootMatch;
                }

                string? basenameMatch = findStemInAnyFolder(paths, stem);
                if (basenameMatch != null)
                    return basenameMatch;
            }

            return null;
        }

        private static string? findExact(IReadOnlyList<string> paths, string normalizedRelative)
        {
            for (int i = 0; i < paths.Count; i++)
            {
                string candidate = normalizePath(paths[i]);

                if (string.Equals(candidate, normalizedRelative, StringComparison.OrdinalIgnoreCase))
                    return paths[i];
            }

            // A declared path may be relative to a subfolder reference; try matching by unique suffix.
            string suffix = "/" + normalizedRelative;
            string? match = null;

            for (int i = 0; i < paths.Count; i++)
            {
                string candidate = normalizePath(paths[i]);

                if (candidate.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    if (match != null)
                        return null;
                    match = paths[i];
                }
            }

            return match;
        }

        private static string? findExactByStem(IReadOnlyList<string> paths, string normalizedStem)
        {
            string? match = null;

            for (int i = 0; i < paths.Count; i++)
            {
                string candidate = normalizePath(paths[i]);
                string extension = Path.GetExtension(candidate);

                if (extension.Length == 0 || !candidate.StartsWith(normalizedStem, StringComparison.OrdinalIgnoreCase) || candidate.Length != normalizedStem.Length + extension.Length)
                    continue;

                if (!IsImageExtension(extension))
                    continue;

                if (string.Equals(candidate, normalizedStem + extension, StringComparison.OrdinalIgnoreCase))
                {
                    if (string.Equals(extension, image_extensions[0], StringComparison.OrdinalIgnoreCase))
                        return paths[i];
                    match ??= paths[i];
                }
            }

            return match;
        }

        private static string? findStemInAnyFolder(IReadOnlyList<string> paths, string stem)
        {
            string? best = null;
            int bestRank = int.MaxValue;

            for (int i = 0; i < paths.Count; i++)
            {
                string path = paths[i];
                string normalized = normalizePath(path);

                if (!IsImageExtension(Path.GetExtension(normalized)))
                    continue;

                string baseName = Path.GetFileName(normalized);
                string fileStem = Path.GetFileNameWithoutExtension(baseName);

                if (!string.Equals(fileStem, stem, StringComparison.OrdinalIgnoreCase))
                    continue;

                string ext = Path.GetExtension(normalized);
                int extensionIndex = -1;

                for (int e = 0; e < image_extensions.Count; e++)
                {
                    if (string.Equals(image_extensions[e], ext, StringComparison.OrdinalIgnoreCase))
                    {
                        extensionIndex = e;
                        break;
                    }
                }
                bool isRoot = !normalized.Contains('/');
                int rank = (isRoot ? 0 : 100) + (extensionIndex < 0 ? 50 : extensionIndex);

                if (rank < bestRank)
                {
                    bestRank = rank;
                    best = path;
                }
            }

            return best;
        }

        private static string? findByBasename(IReadOnlyList<string> paths, string basename, bool allowAmbiguous)
        {
            string? rootMatch = null;
            string? singleMatch = null;
            int count = 0;

            for (int i = 0; i < paths.Count; i++)
            {
                string path = paths[i];
                string normalized = normalizePath(path);

                if (!string.Equals(Path.GetFileName(normalized), basename, StringComparison.OrdinalIgnoreCase))
                    continue;

                count++;

                if (!normalized.Contains('/'))
                    rootMatch ??= path;

                singleMatch ??= path;
            }

            if (rootMatch != null)
                return rootMatch;

            if (count == 1 || allowAmbiguous)
                return singleMatch;

            return null;
        }

        private static bool IsImageExtension(string extension)
            => image_extensions.Contains(extension.ToLowerInvariant());

        private static string normalizePath(string path) => path.Replace('\\', '/').TrimStart('/', '.');

        private static bool tryReadCommand(string line, string command, out string value)
        {
            value = string.Empty;

            // Header line must be "#COMMAND value" (space or tab after command), not an indexed "#BANNER01" token.
            int prefixLength = command.Length + 1;

            if (line.Length <= prefixLength + 1)
                return false;

            if (!line.AsSpan(1, command.Length).Equals(command.AsSpan(), StringComparison.OrdinalIgnoreCase))
                return false;

            char separator = line[prefixLength];
            if (separator != ' ' && separator != '\t')
                return false;

            value = line[(prefixLength + 1)..].Trim().Replace('\\', '/');
            return value.Length > 0;
        }
    }
}
