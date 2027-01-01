// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Localisation;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>Chart source or file format used by the dedicated BMS song-select classification filter.</summary>
    public enum BmsChartSourceKind
    {
        [Description("BMS")]
        Bms,

        [Description("BMSON")]
        Bmson,

        [Description("Course")]
        Course,

        [Description("Backbeat")]
        Backbeat,
    }

    /// <summary>BMS <c>#DIFFICULTY</c> tier used by the dedicated song-select classification filter.</summary>
    public enum BmsChartDifficultyTier
    {
        [Description("Undetermined")]
        Undetermined = 0,

        [Description("Beginner")]
        Beginner = 1,

        [Description("Normal")]
        Normal = 2,

        [Description("Hyper")]
        Hyper = 3,

        [Description("Another")]
        Another = 4,

        [Description("Insane")]
        Insane = 5,
    }

    /// <summary>Resolves source, format, lamp, key-mode and difficulty-tier metadata for classification filtering.</summary>
    public static class BmsChartClassification
    {
        public const string BMSON_EXTENSION = ".bmson";

        public static readonly BmsChartSourceKind[] ALL_SOURCES = Enum.GetValues<BmsChartSourceKind>();

        public static readonly BmsClearLamp[] ALL_LAMPS = Enum.GetValues<BmsClearLamp>();

        public static readonly BmsChartDifficultyTier[] ALL_DIFFICULTY_TIERS = Enum.GetValues<BmsChartDifficultyTier>();

        public static readonly BmsMode[] SUPPORTED_KEY_MODES =
        {
            BmsMode.Beat5K,
            BmsMode.SP,
            BmsMode.PMS,
            BmsMode.Beat10K,
            BmsMode.DP,
        };

        // TODO: Enable 4K when the BMS ruleset supports that key mode.
        // public const string unsupported_key_mode_4k = "4K";
        // TODO: Enable 6K when the BMS ruleset supports that key mode.
        // public const string unsupported_key_mode_6k = "6K";
        // TODO: Enable 8K when the BMS ruleset supports that key mode.
        // public const string unsupported_key_mode_8k = "8K";
        // TODO: Enable 10K when the BMS ruleset supports that key mode.
        // public const string unsupported_key_mode_10k = "10K";
        // TODO: Enable 24+2K when the BMS ruleset supports that key mode.
        // public const string unsupported_key_mode_24k = "24+2K";
        // TODO: Enable 48+4K when the BMS ruleset supports that key mode.
        // public const string unsupported_key_mode_48k = "48+4K";

        public static LocalisableString GetKeyModeLabel(BmsMode mode) => mode.GetDescription();

        public static LocalisableString GetLampLabel(BmsClearLamp lamp) => lamp.GetDescription();

        public static Color4 GetDifficultyTierColour(BmsChartDifficultyTier tier) => tier switch
        {
            BmsChartDifficultyTier.Beginner => Color4Extensions.FromHex("4CD063"),
            BmsChartDifficultyTier.Normal => Color4Extensions.FromHex("3FA6FF"),
            BmsChartDifficultyTier.Hyper => Color4Extensions.FromHex("F0E040"),
            BmsChartDifficultyTier.Another => Color4Extensions.FromHex("E05050"),
            BmsChartDifficultyTier.Insane => Color4Extensions.FromHex("C58CE0"),
            _ => Color4Extensions.FromHex("8A8F98"),
        };

        public static BmsChartDifficultyTier TierFromHeader(int difficulty) => difficulty switch
        {
            1 => BmsChartDifficultyTier.Beginner,
            2 => BmsChartDifficultyTier.Normal,
            3 => BmsChartDifficultyTier.Hyper,
            4 => BmsChartDifficultyTier.Another,
            5 => BmsChartDifficultyTier.Insane,
            _ => BmsChartDifficultyTier.Undetermined,
        };

        public static HashSet<BmsChartSourceKind> ResolveSources(BmsChartSummary summary, string? backbeatBundleId, BmsBarContext context)
        {
            var sources = new HashSet<BmsChartSourceKind>();

            if (isCourseChart(summary, backbeatBundleId, context))
                sources.Add(BmsChartSourceKind.Course);
            else if (!string.IsNullOrEmpty(backbeatBundleId) || context.LibrarySourceKind == BmsLibrarySource.Backbeat)
                sources.Add(BmsChartSourceKind.Backbeat);
            else if (firstNonEmpty(summary.FileName, summary.ChartPath, summary.PathKey).EndsWith(BMSON_EXTENSION, StringComparison.OrdinalIgnoreCase))
                sources.Add(BmsChartSourceKind.Bmson);
            else
                sources.Add(BmsChartSourceKind.Bms);

            return sources;
        }

        public static BmsChartDifficultyTier ResolveDifficultyTier(BmsChartSummary summary, BmsBarContext context)
        {
            string cacheKey = firstNonEmpty(summary.ChartPath, summary.PathKey, summary.FileName);

            if (!string.IsNullOrEmpty(cacheKey) && context.DifficultyTierCache.TryGetValue(cacheKey, out BmsChartDifficultyTier cached))
                return cached;

            BmsChartDifficultyTier tier = readDifficultyTier(summary);
            if (!string.IsNullOrEmpty(cacheKey))
                context.DifficultyTierCache[cacheKey] = tier;

            return tier;
        }

        public static BmsClearLamp ResolveLamp(BmsChartSummary summary, BmsBarContext context)
            => context.LampStore.GetLamp(summary.BeatmapId);

        public static bool MatchesKeyMode(int keyCount, IReadOnlySet<BmsMode> selectedModes)
        {
            if (selectedModes.Count == 0)
                return false;

            if (selectedModes.Count == SUPPORTED_KEY_MODES.Length && SUPPORTED_KEY_MODES.All(selectedModes.Contains))
                return true;

            BmsMode? mode = BmsModeExtensions.FromKeyCount(keyCount);
            return mode is BmsMode resolved && selectedModes.Contains(resolved);
        }

        public static bool MatchesSources(IReadOnlySet<BmsChartSourceKind> chartSources, IReadOnlySet<BmsChartSourceKind> selectedSources)
        {
            if (selectedSources.Count == 0)
                return false;

            if (selectedSources.Count == ALL_SOURCES.Length && ALL_SOURCES.All(selectedSources.Contains))
                return true;

            return chartSources.Any(selectedSources.Contains);
        }

        private static bool isCourseChart(BmsChartSummary summary, string? backbeatBundleId, BmsBarContext context)
        {
            context.EnsureCourseChartKeys();

            if (!string.IsNullOrEmpty(backbeatBundleId) && context.CourseChartKeys.Contains(backbeatBundleId))
                return true;

            if (context.CourseChartKeys.Contains(summary.PathKey) || context.CourseChartKeys.Contains(summary.FileName))
                return true;

            string path = firstNonEmpty(summary.FolderPath, summary.ChartPath, summary.PathKey);
            return path.Contains(BmsFileExtensions.BACKBEAT_COURSE, StringComparison.OrdinalIgnoreCase)
                   || path.Contains("/course/", StringComparison.OrdinalIgnoreCase)
                   || path.Contains("\\course\\", StringComparison.OrdinalIgnoreCase);
        }

        private static BmsChartDifficultyTier readDifficultyTier(BmsChartSummary summary)
        {
            foreach (string candidate in new[] { summary.ChartPath, summary.PathKey })
            {
                if (string.IsNullOrEmpty(candidate) || !File.Exists(candidate))
                    continue;

                try
                {
                    using var stream = File.OpenRead(candidate);
                    byte[] buffer = new byte[Math.Min(stream.Length, 16384)];
                    int read = stream.Read(buffer, 0, buffer.Length);
                    string text = System.Text.Encoding.UTF8.GetString(buffer, 0, read);

                    foreach (string line in text.Split('\n'))
                    {
                        string trimmed = line.Trim();
                        if (!trimmed.StartsWith("#DIFFICULTY", StringComparison.OrdinalIgnoreCase))
                            continue;

                        string value = trimmed.Substring("#DIFFICULTY".Length).Trim();
                        if (int.TryParse(value, out int difficulty))
                            return TierFromHeader(difficulty);

                        break;
                    }
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

            return BmsChartDifficultyTier.Undetermined;
        }

        private static string firstNonEmpty(params string?[] values)
        {
            foreach (string? value in values)
            {
                if (!string.IsNullOrEmpty(value))
                    return value;
            }

            return string.Empty;
        }
    }
}
