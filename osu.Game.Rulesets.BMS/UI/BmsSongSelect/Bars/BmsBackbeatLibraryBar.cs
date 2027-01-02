// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using System.Text.Json;
using osu.Framework.Logging;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Localization;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars
{
    /// <summary>
    /// Lists installed Backbeat bundles straight from the read-only store. Matching, ordering and the key mode
    /// filter are applied to the whole result set before paging, so every page is a stable window.
    /// </summary>
    internal sealed class BmsBackbeatLibraryBar : BmsDirectoryBar
    {
        private const int list_page_size = 150;

        private IReadOnlyList<BackbeatBundleEntry>? bundles;
        private readonly Dictionary<BmsSortMode, IReadOnlyList<BackbeatBundleEntry>> orderedBundles = new Dictionary<BmsSortMode, IReadOnlyList<BackbeatBundleEntry>>();
        private readonly Dictionary<BackbeatPageQuery, IReadOnlyList<BackbeatBundleEntry>> matchedBundles = new Dictionary<BackbeatPageQuery, IReadOnlyList<BackbeatBundleEntry>>();
        private readonly Dictionary<string, int> keyCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> keyCountsLookedUp = new HashSet<string>(StringComparer.Ordinal);

        public BmsBackbeatLibraryBar(string? searchText = null)
        {
            SearchText = searchText;
            Title = string.IsNullOrWhiteSpace(searchText) ? BmsStrings.SONG_SELECT_BACKBEAT_LIBRARY_FOLDER.ToString() : searchText.Trim();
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
            string normalizedFilter = string.IsNullOrWhiteSpace(filter) ? string.Empty : filter.Trim();
            IReadOnlyCollection<int>? keyMode = context.KeyModeFilter.ToKeyCounts();
            string keyModeKey = keyMode == null ? string.Empty : string.Join(",", keyMode.OrderBy(count => count));
            var query = new BackbeatPageQuery(context.SortPolicy.Mode, normalizedFilter, keyModeKey);
            IReadOnlyList<BackbeatBundleEntry> matched;

            if (!matchedBundles.TryGetValue(query, out matched!))
            {
                if (!orderedBundles.TryGetValue(context.SortPolicy.Mode, out IReadOnlyList<BackbeatBundleEntry>? ordered))
                {
                    ordered = orderBundles(bundles, context.SortPolicy.Mode).ToArray();
                    orderedBundles.Add(context.SortPolicy.Mode, ordered);
                }

                if (keyMode != null)
                    loadKeyCounts(context, bundles);

                IEnumerable<BackbeatBundleEntry> results = ordered;

                if (!string.IsNullOrEmpty(normalizedFilter))
                {
                    results = results.Where(bundle => bundle.Description.Contains(normalizedFilter, StringComparison.OrdinalIgnoreCase)
                                                      || bundle.BundleId.Contains(normalizedFilter, StringComparison.OrdinalIgnoreCase)
                                                      || bundle.Extension.Contains(normalizedFilter, StringComparison.OrdinalIgnoreCase));
                }

                if (keyMode != null)
                    results = results.Where(bundle => keyCounts.TryGetValue(bundle.BundleId, out int count) && keyMode.Contains(count));

                matched = results.ToArray();
                matchedBundles.Add(query, matched);
            }

            int pageOffset = Math.Clamp(offset, 0, matched.Count);
            IReadOnlyList<BackbeatBundleEntry> page = matched.Skip(pageOffset).Take(Math.Max(1, limit)).ToArray();
            int? nextOffset = pageOffset + limit < matched.Count ? pageOffset + limit : null;
            loadKeyCounts(context, page);
            BmsBar[] bars = page.Select(bundle => (BmsBar)createSongBar(bundle, keyCounts)).ToArray();
            BmsBarPageCursor? next = nextOffset == null
                ? null
                : new BmsBarPageCursor(null, nextOffset.Value.ToString(CultureInfo.InvariantCulture));

            return new BmsBarPage(bars, next);
        }

        private void loadKeyCounts(BmsBarContext context, IReadOnlyCollection<BackbeatBundleEntry> targets)
        {
            string[] missing = targets.Select(bundle => bundle.BundleId)
                                      .Where(id => !keyCountsLookedUp.Contains(id))
                                      .Distinct(StringComparer.Ordinal)
                                      .ToArray();

            if (missing.Length == 0)
                return;

            IReadOnlyDictionary<string, int>? found = lookupKeyCounts(context, missing);

            foreach (string id in missing)
            {
                keyCountsLookedUp.Add(id);
                if (found != null && found.TryGetValue(id, out int count))
                    keyCounts[id] = count;
            }
        }

        public override BmsChartSummary? GetRandom(BmsBarContext context, IReadOnlyDictionary<string, JsonElement>? filter)
            => string.IsNullOrWhiteSpace(SearchText)
                ? context.ActiveSource.GetRandomChart(context)
                : context.ActiveSource.GetRandomSearch(context, SearchText, filter);

        private readonly record struct BackbeatPageQuery(BmsSortMode SortMode, string Filter, string KeyMode);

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

        private static IReadOnlyDictionary<string, int>? lookupKeyCounts(BmsBarContext context, IReadOnlyCollection<string> bundleIds)
        {
            try
            {
                return context.BackbeatKeyCountLookup?.Invoke(bundleIds);
            }
            catch (Exception ex)
            {
                // Key counts only decorate rows; a failing lookup must not take the song select down.
                Logger.Log($"[BMS] Backbeat key count lookup failed: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                return null;
            }
        }

        private static BmsSongBar createSongBar(BackbeatBundleEntry bundle, IReadOnlyDictionary<string, int> keyCounts)
            => createSongBar(bundle, keyCounts.GetValueOrDefault(bundle.BundleId, BmsChartKeyCounter.FALLBACK_KEY_COUNT));

        internal static BmsSongBar CreateSongBarForDifficultyTable(BmsBackbeatChartProjection projection)
            => createSongBar(projection.Bundle, projection.KeyCount);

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
                string.Empty,
                ParseLevel(title),
                keyCount,
                0,
                -1,
                -1);

            return new BmsSongBar(summary, bundle.BundleId);
        }
    }
}
