// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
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

        public BmsBackbeatLibraryBar(string? searchText = null)
        {
            SearchText = searchText;
            Title = string.IsNullOrWhiteSpace(searchText) ? "Backbeat" : $"Backbeat search: {searchText}";
        }

        public string? SearchText { get; }

        public int TotalMatchedBundleCount { get; private set; }

        public override string Title { get; }

        public override bool IsSortable => false;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
            => GetPage(context, null, list_page_size).Bars;

        public override BmsBarPage GetPage(BmsBarContext context, BmsBarPageCursor? after, int limit)
        {
            if (context.BackbeatContentSource == null)
                return new BmsBarPage(Array.Empty<BmsBar>(), null);

            int offset = int.TryParse(after?.FilterCursor, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;
            string? filter = string.IsNullOrWhiteSpace(SearchText) ? context.ListFilterText : SearchText;
            string normalizedFilter = string.IsNullOrWhiteSpace(filter) ? string.Empty : filter.Trim();
            IReadOnlyCollection<int>? keyMode = context.KeyModeFilter.ToKeyCounts();
            BmsBackbeatCatalog catalog = context.GetBackbeatCatalog();
            IReadOnlyList<BackbeatBundleEntry> matched = catalog.GetMatched(context.SortPolicy.Mode, normalizedFilter, keyMode);

            TotalMatchedBundleCount = matched.Count;
            int pageOffset = Math.Clamp(offset, 0, matched.Count);
            int take = Math.Max(1, limit);
            int pageCount = Math.Min(take, matched.Count - pageOffset);
            var page = new BackbeatBundleEntry[pageCount];

            for (int i = 0; i < pageCount; i++)
                page[i] = matched[pageOffset + i];

            int? nextOffset = pageOffset + take < matched.Count ? pageOffset + take : null;
            catalog.EnsureKeyCounts(page);
            catalog.EnsureMetadata(page);
            BmsBar[] bars = page.Select(bundle => (BmsBar)createSongBar(bundle, catalog.GetKeyCount(bundle.BundleId), catalog.GetMetadata(bundle.BundleId))).ToArray();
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

        internal static BmsSongBar CreateSongBarForDifficultyTable(BmsBackbeatChartProjection projection)
            => createSongBar(projection.Bundle, projection.KeyCount);

        internal static BmsSongBar CreateSongBarForDifficultyTable(BmsBarContext context, BmsBackbeatChartProjection projection)
        {
            BmsChartMetadata? metadata = null;

            if (context.BackbeatContentSource != null)
            {
                BmsBackbeatCatalog catalog = context.GetBackbeatCatalog();
                catalog.EnsureMetadata(new[] { projection.Bundle });
                metadata = catalog.GetMetadata(projection.Bundle.BundleId);
            }

            return createSongBar(projection.Bundle, projection.KeyCount, metadata);
        }

        private static BmsSongBar createSongBar(BackbeatBundleEntry bundle, int keyCount, BmsChartMetadata? metadata = null)
        {
            string fallbackTitle = string.IsNullOrWhiteSpace(bundle.Description) ? bundle.BundleId : bundle.Description;
            string title = metadata != null ? metadata.Title : fallbackTitle;
            string artist = metadata != null ? metadata.Artist : "Backbeat";
            int playLevel = metadata != null ? metadata.PlayLevel : ParseLevel(fallbackTitle);
            int summaryKeyCount = metadata != null ? metadata.KeyCount : keyCount;
            double bpm = metadata?.Bpm ?? 0;
            int totalNotes = metadata?.TotalNotes ?? -1;
            int previewTime = metadata?.PreviewTime ?? -1;

            var summary = new BmsChartSummary(
                BackbeatVirtualLibrary.CreateBeatmapId(bundle.BundleId),
                BackbeatVirtualLibrary.CreateSetId(bundle.BundleId),
                $"backbeat:{bundle.BundleId}",
                BackbeatVirtualLibrary.GetVirtualChartPath(bundle.BundleId, bundle.Extension),
                string.Empty,
                BackbeatVirtualLibrary.GetChartFilename(bundle.BundleId, bundle.Extension),
                title,
                artist,
                playLevel,
                summaryKeyCount,
                bpm,
                totalNotes,
                previewTime);

            return new BmsSongBar(summary, bundle.BundleId);
        }
    }
}
