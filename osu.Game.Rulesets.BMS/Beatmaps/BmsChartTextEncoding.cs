// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text;
using System.Text.RegularExpressions;
using osu.Game.Beatmaps.ExternalLibraries;
using osu.Game.IO;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// BMS-facing wrapper over <see cref="LegacyChartTextEncoding"/>.
    /// </summary>
    /// <remarks>
    /// BMS charts in the wild are commonly Shift-JIS or GBK, and a chart's <c>#WAV</c>/<c>#BMP</c>
    /// definitions must decode to byte-identical filenames to match the files on disk. Keeping a
    /// ruleset-local entry point means the shared implementation can evolve without pulling surprises
    /// into BMS behaviour.
    /// </remarks>
    public static class BmsChartTextEncoding
    {
        public static readonly string[] CHART_EXTENSIONS = { ".bms", ".bme", ".bml", ".pms" };

        private const int reference_hit_score = 50;
        private const int reference_miss_penalty = 10;
        private const int artifact_penalty = 4;
        private const int max_artifact_penalty = 120;
        private const int replacement_penalty = 200;
        private const int valid_utf8_bonus = 100;
        private const int kana_bonus = 4;
        private const int max_kana_bonus = 20;
        private const int system_codepage_bonus = 10;

        private static readonly Encoding encoding_utf8_lossy = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);
        private static readonly object provider_lock = new object();
        private static bool provider_registered;
        private static int system_ansi_code_page = 1252;

        private static readonly Regex referenced_file_pattern = new Regex(
            @"^\s*\d+\s+(.+\.(?:mp3|ogg|wav|flac|jpg|jpeg|png|bmp|mpg|mpeg|avi|mp4|wmv))\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex bare_file_pattern = new Regex(
            @"[^\s<>""|?*]+\.(?:mp3|ogg|wav|flac|jpg|jpeg|png|bmp|mpg|mpeg|avi|mp4|wmv)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        static BmsChartTextEncoding()
        {
            ensureCodePages();
        }

        public static bool IsChartPath(string? path)
        {
            if (string.IsNullOrEmpty(path))
                return false;

            string extension = Path.GetExtension(path);

            foreach (string candidate in CHART_EXTENSIONS)
            {
                if (string.Equals(extension, candidate, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Decodes a chart file, using its own folder for reference-resolution scoring.
        /// </summary>
        public static string DecodeFile(string path) => LegacyChartTextEncoding.DecodeFile(path);

        public static string DecodeBytes(byte[] bytes, string songFolder = "") => LegacyChartTextEncoding.DecodeBytes(bytes, songFolder);

        /// <summary>
        /// Decodes raw chart bytes using a virtual asset path list (Backbeat) as reference-resolution evidence.
        /// Mirrors <see cref="LegacyChartTextEncoding"/> candidate scoring while resolving references against
        /// the Backbeat asset map instead of a filesystem folder.
        /// </summary>
        public static string DecodeBytesWithAssetReferences(byte[] bytes, IReadOnlyCollection<string>? assetPaths)
        {
            if (bytes.Length == 0)
                return string.Empty;

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return stripByteOrderMark(encoding_utf8_lossy.GetString(bytes));

            if (!hasNonAscii(bytes))
                return Encoding.ASCII.GetString(bytes);

            if (isValidForEncoding(bytes, encoding_utf8_lossy))
                return stripByteOrderMark(encoding_utf8_lossy.GetString(bytes));

            ensureCodePages();
            AssetReferenceIndex? index = assetPaths is { Count: > 0 } ? new AssetReferenceIndex(assetPaths) : null;
            string? bestText = null;
            int bestScore = int.MinValue;

            foreach (Encoding encoding in getCandidates(bytes))
            {
                string text;

                try
                {
                    text = stripByteOrderMark(encoding.GetString(bytes));
                }
                catch
                {
                    continue;
                }

                int score = scoreDecodedText(text, index, bytes, encoding);

                if (score <= bestScore)
                    continue;

                bestScore = score;
                bestText = text;
            }

            return bestText ?? encoding_utf8_lossy.GetString(bytes);
        }

        public static string[] SplitLines(string text) => LegacyChartStreamDecode.SplitLines(text);

        /// <summary>
        /// Whether the bytes need legacy CJK candidate scoring (and therefore asset-reference evidence).
        /// UTF-8 (with or without BOM) and pure ASCII are already unambiguous.
        /// </summary>
        public static bool RequiresAssetReferenceScoring(byte[] bytes)
        {
            if (bytes.Length == 0)
                return false;

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return false;

            if (!hasNonAscii(bytes))
                return false;

            return !isValidForEncoding(bytes, encoding_utf8_lossy);
        }

        public static string? ResolveExistingRelativePath(string contentRoot, string? relativePath)
            => LegacyChartTextEncoding.ResolveExistingRelativePath(contentRoot, relativePath);

        /// <summary>
        /// Tries to decode an in-flight chart stream, falling back to the reader's own lines when the
        /// underlying stream is unreachable (e.g. non-seekable).
        /// </summary>
        public static IEnumerable<string> ReadLines(LineBufferedReader reader)
        {
            if (LegacyChartStreamDecode.TryDecode(reader, out LegacyChartStreamDecode.Result result))
                return SplitLines(result.Text);

            var lines = new List<string>();
            string? line;

            while ((line = reader.ReadLine()) != null)
                lines.Add(line);

            return lines;
        }

        private static IEnumerable<Encoding> getCandidates(byte[] bytes)
        {
            var seen = new HashSet<int>();
            bool validUtf8 = hasNonAscii(bytes) && isValidForEncoding(bytes, encoding_utf8_lossy);

            if (validUtf8 && seen.Add(encoding_utf8_lossy.CodePage))
                yield return encoding_utf8_lossy;

            foreach (int codePage in new[] { 936, 932 })
            {
                Encoding? encoding = tryGetEncoding(codePage);

                if (encoding != null && seen.Add(encoding.CodePage))
                    yield return encoding;
            }

            Encoding? ansi = tryGetEncoding(system_ansi_code_page);

            if (ansi != null && seen.Add(ansi.CodePage))
                yield return ansi;

            if (seen.Add(encoding_utf8_lossy.CodePage))
                yield return encoding_utf8_lossy;
        }

        private static int scoreDecodedText(string text, AssetReferenceIndex? index, byte[] bytes, Encoding encoding)
        {
            int score = 0;
            int artifacts = 0;
            int kana = 0;
            bool hasReplacement = false;

            foreach (char c in text)
            {
                if (c == '\uFFFD')
                    hasReplacement = true;
                else if (c is (>= '\uFF61' and <= '\uFF9F') or (>= '\uE000' and <= '\uF8FF'))
                    artifacts++;
                else if (c is (>= '\u3041' and <= '\u3096') or (>= '\u30A1' and <= '\u30FA'))
                    kana++;
            }

            if (hasReplacement)
                score -= replacement_penalty;

            score -= Math.Min(artifacts * artifact_penalty, max_artifact_penalty);
            score += Math.Min(kana * kana_bonus, max_kana_bonus);

            if (encoding.CodePage == encoding_utf8_lossy.CodePage && !hasReplacement && isValidForEncoding(bytes, encoding) && hasNonAscii(bytes))
                score += valid_utf8_bonus;

            if (isCjkCodePage(system_ansi_code_page) && encoding.CodePage == system_ansi_code_page)
                score += system_codepage_bonus;

            if (index == null)
                return score;

            int existing = 0;
            int referenced = 0;

            foreach (string relative in enumerateReferencedPaths(text))
            {
                referenced++;

                if (index.Contains(relative))
                    existing++;
            }

            if (referenced > 0)
                score += existing * reference_hit_score - (referenced - existing) * reference_miss_penalty;

            return score;
        }

        private static IEnumerable<string> enumerateReferencedPaths(string text)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (Match match in referenced_file_pattern.Matches(text))
            {
                string relative = match.Groups[1].Value.Trim().TrimEnd('\0', '\r', '\n');

                if (seen.Add(relative))
                    yield return relative;
            }

            foreach (Match match in bare_file_pattern.Matches(text))
            {
                string relative = match.Value.Trim().TrimEnd('\0', '\r', '\n');

                if (relative.Length == 0 || relative.Contains("://", StringComparison.Ordinal))
                    continue;

                if (seen.Add(relative))
                    yield return relative;
            }
        }

        private static bool isCjkCodePage(int codePage) => codePage is 936 or 932 or 949 or 950;

        private static string stripByteOrderMark(string text)
            => text.Length > 0 && text[0] == '\uFEFF' ? text.Substring(1) : text;

        private static void ensureCodePages()
        {
            lock (provider_lock)
            {
                if (provider_registered)
                    return;

                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

                try
                {
                    system_ansi_code_page = Encoding.GetEncoding(0).CodePage;
                }
                catch
                {
                    system_ansi_code_page = 1252;
                }

                provider_registered = true;
            }
        }

        private static Encoding? tryGetEncoding(int codePage)
        {
            try
            {
                return Encoding.GetEncoding(codePage);
            }
            catch
            {
                return null;
            }
        }

        private static bool isValidForEncoding(byte[] bytes, Encoding encoding)
        {
            try
            {
                Encoding strict = Encoding.GetEncoding(encoding.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                _ = strict.GetString(bytes);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool hasNonAscii(byte[] bytes)
        {
            foreach (byte b in bytes)
            {
                if (b >= 0x80)
                    return true;
            }

            return false;
        }

        private sealed class AssetReferenceIndex
        {
            private readonly Dictionary<string, string> byRelativePath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, string> byFileName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            public AssetReferenceIndex(IReadOnlyCollection<string> paths)
            {
                foreach (string path in paths)
                {
                    string relative = normalise(path);

                    if (relative.Length == 0)
                        continue;

                    byRelativePath.TryAdd(relative, relative);

                    string name = fileNameOf(relative);

                    if (!string.IsNullOrEmpty(name))
                        byFileName.TryAdd(name, relative);
                }
            }

            public bool Contains(string? relativePath) => Resolve(relativePath) != null;

            public string? Resolve(string? relativePath)
            {
                if (string.IsNullOrWhiteSpace(relativePath))
                    return null;

                string normalised = normalise(relativePath);

                if (byRelativePath.TryGetValue(normalised, out string? exact))
                    return exact;

                string fileName = fileNameOf(normalised);

                if (!string.IsNullOrEmpty(fileName) && byFileName.TryGetValue(fileName, out string? byName))
                    return byName;

                return null;
            }

            private static string normalise(string path)
            {
                string normalised = path.Replace('\\', '/').Trim();

                while (normalised.StartsWith("./", StringComparison.Ordinal))
                    normalised = normalised.Substring(2);

                return normalised.TrimStart('/');
            }

            private static string fileNameOf(string normalisedPath)
            {
                int separator = normalisedPath.LastIndexOf('/');
                return separator < 0 ? normalisedPath : normalisedPath.Substring(separator + 1);
            }
        }
    }
}
