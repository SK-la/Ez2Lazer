// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using osu.Framework.Logging;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars
{
    /// <summary>
    /// Lists installed Backbeat bundles straight from the read-only store. Matching, ordering and the key mode
    /// filter are applied to the whole result set before paging, so every page is a stable window.
    /// </summary>
    internal sealed class BmsBackbeatLibraryBar : BmsDirectoryBar
    {
        private const int list_page_size = 150;

        private static readonly IReadOnlyDictionary<string, int> no_key_counts = new Dictionary<string, int>();

        private IReadOnlyList<BackbeatBundleEntry>? bundles;
        private IReadOnlyDictionary<string, int>? keyCounts;

        public BmsBackbeatLibraryBar(string? searchText = null)
        {
            SearchText = searchText;
            Title = string.IsNullOrWhiteSpace(searchText) ? "Backbeat" : $"Backbeat search: {searchText}";
        }

        public string? SearchText { get; }

        public override string Title { get; }

        public override bool IsSortable => false;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
            => GetPage(context, null, list_page_size).Bars;

        public override BmsBarPage GetPage(BmsBarContext context, BmsBarPageCursor? after, int limit)
        {
            if (context.BackbeatContentSource == null)
                return new BmsBarPage(Array.Empty<BmsBar>(), null);

            try
            {
                bundles ??= context.BackbeatContentSource.EnumerateBmsBundles();
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Backbeat library enumeration failed: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                return new BmsBarPage(Array.Empty<BmsBar>(), null);
            }

            int offset = int.TryParse(after?.FilterCursor, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;
            string? filter = string.IsNullOrWhiteSpace(SearchText) ? context.ListFilterText : SearchText;
            IReadOnlyCollection<int>? keyMode = context.KeyModeFilter.ToKeyCounts();

            if (keyMode != null)
                keyCounts ??= lookupKeyCounts(context, bundles) ?? no_key_counts;

            (IReadOnlyList<BackbeatBundleEntry> page, int? nextOffset) = BuildPage(
                orderBundles(bundles, context.SortPolicy.Mode),
                filter,
                offset,
                limit,
                keyMode == null ? null : id => keyCounts!.TryGetValue(id, out int count) ? count : null,
                keyMode);

            IReadOnlyDictionary<string, int> pageKeyCounts = keyCounts ?? lookupKeyCounts(context, page) ?? no_key_counts;

            BmsBar[] bars = page.Select(bundle => (BmsBar)createSongBar(bundle, pageKeyCounts)).ToArray();
            BmsBarPageCursor? next = nextOffset == null
                ? null
                : new BmsBarPageCursor(null, nextOffset.Value.ToString(CultureInfo.InvariantCulture));

            return new BmsBarPage(bars, next);
        }

        internal static (IReadOnlyList<BackbeatBundleEntry> Page, int? NextOffset) BuildPage(
            IEnumerable<BackbeatBundleEntry> orderedBundles,
            string? filter,
            int offset,
            int limit,
            Func<string, int?>? keyCountOf,
            IReadOnlyCollection<int>? keyMode)
        {
            IEnumerable<BackbeatBundleEntry> query = orderedBundles;

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(bundle => bundle.Description.Contains(filter, StringComparison.OrdinalIgnoreCase)
                                              || bundle.BundleId.Contains(filter, StringComparison.OrdinalIgnoreCase)
                                              || bundle.Extension.Contains(filter, StringComparison.OrdinalIgnoreCase));
            }

            if (keyMode != null)
                query = query.Where(bundle => keyCountOf?.Invoke(bundle.BundleId) is int count && keyMode.Contains(count));

            BackbeatBundleEntry[] matched = query.ToArray();
            int pageOffset = Math.Clamp(offset, 0, matched.Length);

            return (matched.Skip(pageOffset).Take(limit).ToArray(), pageOffset + limit < matched.Length ? pageOffset + limit : null);
        }

        internal static int ParseLevel(string title)
        {
            const string lv_marker = "Lv.";
            const string level_marker = "level ";

            int marker = title.LastIndexOf(lv_marker, StringComparison.OrdinalIgnoreCase);
            int markerLength = lv_marker.Length;

            if (marker < 0)
            {
                marker = title.LastIndexOf(level_marker, StringComparison.OrdinalIgnoreCase);
                markerLength = level_marker.Length;
            }

            if (marker < 0)
                return 0;

            int digitsStart = marker + markerLength;
            int end = digitsStart;

            while (end < title.Length && char.IsAsciiDigit(title[end]))
                end++;

            return end > digitsStart && int.TryParse(title.AsSpan(digitsStart, end - digitsStart), out int level) ? level : 0;
        }

        private static IEnumerable<BackbeatBundleEntry> orderBundles(IReadOnlyList<BackbeatBundleEntry> source, BmsSortMode mode)
        {
            IOrderedEnumerable<BackbeatBundleEntry> ordered = mode == BmsSortMode.Level
                ? source.OrderBy(bundle => ParseLevel(bundle.Description)).ThenBy(bundle => bundle.Description, StringComparer.OrdinalIgnoreCase)
                : source.OrderBy(bundle => bundle.Description, StringComparer.OrdinalIgnoreCase);

            return ordered.ThenBy(bundle => bundle.BundleId, StringComparer.Ordinal);
        }

        private static IReadOnlyDictionary<string, int>? lookupKeyCounts(BmsBarContext context, IReadOnlyCollection<BackbeatBundleEntry> targets)
        {
            try
            {
                return context.BackbeatKeyCountLookup?.Invoke(targets.Select(bundle => bundle.BundleId).ToArray());
            }
            catch (Exception ex)
            {
                // Key counts only decorate rows; a failing lookup must not take the song select down.
                Logger.Log($"[BMS] Backbeat key count lookup failed: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                return null;
            }
        }

        private static BmsSongBar createSongBar(BackbeatBundleEntry bundle, IReadOnlyDictionary<string, int> keyCounts)
            => createSongBar(bundle, keyCounts.TryGetValue(bundle.BundleId, out int count) ? count : BmsChartKeyCounter.FALLBACK_KEY_COUNT);

        internal static BmsSongBar CreateSongBarForDifficultyTable(BackbeatBundleEntry bundle, BmsBarContext context)
        {
            int keyCount = BmsChartKeyCounter.FALLBACK_KEY_COUNT;

            try
            {
                if (context.BackbeatKeyCountLookup?.Invoke(new[] { bundle.BundleId }).TryGetValue(bundle.BundleId, out int projectedKeyCount) == true)
                    keyCount = projectedKeyCount;
            }
            catch
            {
                // Key counts only decorate the bar; source resolution must remain available.
            }

            return createSongBar(bundle, keyCount);
        }

        private static BmsSongBar createSongBar(BackbeatBundleEntry bundle, int keyCount)
        {
            string title = string.IsNullOrWhiteSpace(bundle.Description) ? bundle.BundleId : bundle.Description;

            var summary = new BmsChartSummary(
                BackbeatVirtualLibrary.CreateBeatmapId(bundle.BundleId),
                BackbeatVirtualLibrary.CreateSetId(bundle.BundleId),
                $"backbeat:{bundle.BundleId}",
                BackbeatVirtualLibrary.GetVirtualChartPath(bundle.BundleId, bundle.Extension),
                string.Empty,
                BackbeatVirtualLibrary.GetChartFilename(bundle.BundleId, bundle.Extension),
                title,
                "Backbeat",
                ParseLevel(title),
                keyCount,
                0,
                -1,
                -1);

            return new BmsSongBar(summary, bundle.BundleId);
        }
    }
}
