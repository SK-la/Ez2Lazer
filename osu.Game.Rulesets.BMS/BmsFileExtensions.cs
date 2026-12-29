// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS
{
    /// <summary>
    /// Central definition of file extensions used by the BMS ruleset.
    /// Each ordered list preserves the lookup and fallback priority of its consumers.
    /// </summary>
    public static class BmsFileExtensions
    {
        public const string PMS = ".pms";

        public const string BMT = ".bmt";
        public const string JSON = ".json";

        public const string BACKBEAT_TABLE = "bbtable";
        public const string BACKBEAT_PACK = "bbpack";
        public const string BACKBEAT_COURSE = "bbcourse";

        private const string bmp = ".bmp";
        private const string png = ".png";
        private const string jpg = ".jpg";
        private const string jpeg = ".jpeg";

        private const string wav = ".wav";
        private const string ogg = ".ogg";
        private const string mp3 = ".mp3";
        private const string flac = ".flac";

        private static readonly string pms_without_dot = PMS.TrimStart('.');

        public static readonly IReadOnlyList<string> CHART_EXTENSIONS = readOnly(".bms", ".bme", ".bml", PMS);

        /// <summary>
        /// Chart extensions as stored by Backbeat, without the leading dot.
        /// </summary>
        public static readonly IReadOnlyList<string> CHART_EXTENSIONS_WITHOUT_DOT = Array.AsReadOnly(CHART_EXTENSIONS.Select(e => e.TrimStart('.')).ToArray());

        public static readonly IReadOnlyList<string> AUDIO_EXTENSIONS = readOnly(wav, ogg, mp3, flac);

        /// <summary>
        /// Sample index lookup order: try the extensionless name before audio extensions.
        /// </summary>
        public static readonly IReadOnlyList<string> SAMPLE_LOOKUP_EXTENSIONS = Array.AsReadOnly(new[] { string.Empty }.Concat(AUDIO_EXTENSIONS).ToArray());

        /// <summary>
        /// Fallback order used by chart resource providers.
        /// </summary>
        public static readonly IReadOnlyList<string> RESOURCE_AUDIO_EXTENSIONS = readOnly(wav, flac, ogg, mp3);

        /// <summary>
        /// Search patterns for picking any audio track from a chart folder.
        /// </summary>
        public static readonly IReadOnlyList<string> FOLDER_AUDIO_SEARCH_PATTERNS = Array.AsReadOnly(new[] { ogg, mp3, wav, flac }.Select(e => "*" + e).ToArray());

        public static readonly IReadOnlyList<string> IMAGE_EXTENSIONS = readOnly(png, jpg, jpeg, bmp);

        public static readonly IReadOnlyList<string> BGA_IMAGE_EXTENSIONS = readOnly(bmp, png, jpg, jpeg, ".gif", ".tga");

        public static readonly IReadOnlyList<string> VIDEO_EXTENSIONS = readOnly(".mp4", ".wmv", ".m4v", ".webm", ".mpg", ".mpeg", ".m1v", ".m2v", ".avi");

        public static readonly IReadOnlyList<string> BGA_FALLBACK_EXTENSIONS = Array.AsReadOnly(VIDEO_EXTENSIONS.Concat(BGA_IMAGE_EXTENSIONS).ToArray());

        public static readonly IReadOnlyList<string> TABLE_EXTENSIONS = readOnly(BMT, JSON);

        public static readonly IReadOnlyList<string> BACKBEAT_DATABASE_EXTENSIONS = readOnly(".db");

        private static readonly HashSet<string> chart_extension_set = new HashSet<string>(CHART_EXTENSIONS, StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> audio_extension_set = new HashSet<string>(AUDIO_EXTENSIONS, StringComparer.OrdinalIgnoreCase);

        public static readonly IReadOnlySet<string> CHART_EXTENSION_SET = chart_extension_set.AsReadOnly();
        public static readonly IReadOnlySet<string> AUDIO_EXTENSION_SET = audio_extension_set.AsReadOnly();

        public static bool IsChartPath(string? path)
            => !string.IsNullOrEmpty(path) && chart_extension_set.Contains(Path.GetExtension(path));

        public static bool HasChartExtensionSuffix(string path) => hasSuffix(path, CHART_EXTENSIONS);

        public static bool IsPmsPath(string path)
            => string.Equals(Path.GetExtension(path), PMS, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Checks a PMS extension given with or without leading dots.
        /// </summary>
        public static bool IsPmsExtension(string? extension)
            => string.Equals(extension?.TrimStart('.'), pms_without_dot, StringComparison.OrdinalIgnoreCase);

        public static bool IsAudioExtension(string? extension)
            => extension != null && audio_extension_set.Contains(extension);

        public static bool IsAudioPath(string? path)
            => !string.IsNullOrWhiteSpace(path) && audio_extension_set.Contains(Path.GetExtension(path));

        public static bool IsVideoPath(string path)
            => VIDEO_EXTENSIONS.Contains(Path.GetExtension(path).ToLowerInvariant());

        public static bool IsDifficultyTablePath(string path) => hasSuffix(path, TABLE_EXTENSIONS);

        private static bool hasSuffix(string path, IReadOnlyList<string> extensions)
        {
            foreach (string extension in extensions)
            {
                if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static IReadOnlyList<string> readOnly(params string[] extensions) => Array.AsReadOnly(extensions);
    }
}
