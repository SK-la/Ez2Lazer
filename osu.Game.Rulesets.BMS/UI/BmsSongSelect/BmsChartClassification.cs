// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;
using osu.Framework.Extensions;
using osu.Framework.Localisation;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring.Lamp;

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

    /// <summary>Resolves source, format, lamp and key-mode metadata for classification filtering.</summary>
    public static class BmsChartClassification
    {
        public const string BMSON_EXTENSION = ".bmson";

        public static readonly BmsChartSourceKind[] ALL_SOURCES = Enum.GetValues<BmsChartSourceKind>();

        public static readonly BmsClearLamp[] ALL_LAMPS = Enum.GetValues<BmsClearLamp>();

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
