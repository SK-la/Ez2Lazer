// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Localization;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars
{
    internal sealed class BmsBackbeatLibraryBar : BmsDirectoryBar
    {
        private readonly string? searchText;

        public BmsBackbeatLibraryBar(string? searchText = null)
        {
            this.searchText = searchText;
            Title = string.IsNullOrWhiteSpace(searchText)
                ? BmsStrings.BACKBEAT_SOURCE_BACKBEAT.ToString()
                : $"Search: {searchText}";
        }

        public override string Title { get; }

        public override bool IsSortable => true;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
        {
            if (context.BackbeatStore == null)
                return Array.Empty<BmsBar>();

            string? query = string.IsNullOrWhiteSpace(searchText) ? context.ListFilterText : searchText;
            return createPageBars(context.BackbeatStore, query, 0, includePrevious: false);
        }

        public override BmsBarPage GetPage(BmsBarContext context, BmsBarPageCursor? after, int limit)
        {
            if (context.BackbeatStore == null)
                return new BmsBarPage(Array.Empty<BmsBar>(), null);

            string? query = string.IsNullOrWhiteSpace(searchText) ? context.ListFilterText : searchText;
            int offset = int.TryParse(after?.FilterCursor, out int parsedOffset) ? Math.Max(0, parsedOffset) : 0;
            BmsBackbeatBundlePage page = context.BackbeatStore.GetInstalledBmsBundlePage(offset, limit, query);
            var bars = page.Bundles
                            .Select(bundle => (BmsBar)new BmsSongBar(BmsBackbeatChartSummaryFactory.FromBundle(bundle)))
                            .ToList();
            BmsBarPageCursor? next = page.NextOffset == null
                ? null
                : new BmsBarPageCursor(null, page.NextOffset.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));

            return new BmsBarPage(bars, next);
        }

        internal static IReadOnlyList<BmsBar> createPageBars(BmsBackbeatStoreRepository repository, string? query, int offset, bool includePrevious)
        {
            const int page_size = 150;
            BmsBackbeatBundlePage page = repository.GetInstalledBmsBundlePage(offset, page_size, query);
            var bars = new List<BmsBar>(page_size + 2);

            if (includePrevious && offset > 0)
                bars.Add(new BmsBackbeatLibraryPageBar(query, Math.Max(0, offset - page_size), isPrevious: true));

            bars.AddRange(page.Bundles.Select(bundle => (BmsBar)new BmsSongBar(BmsBackbeatChartSummaryFactory.FromBundle(bundle))));

            if (page.NextOffset is int nextOffset)
                bars.Add(new BmsBackbeatLibraryPageBar(query, nextOffset, isPrevious: false));

            return bars;
        }
    }

    internal sealed class BmsBackbeatLibraryPageBar : BmsDirectoryBar
    {
        private readonly string? query;
        private readonly int offset;
        private readonly bool isPrevious;

        public BmsBackbeatLibraryPageBar(string? query, int offset, bool isPrevious)
        {
            this.query = query;
            this.offset = offset;
            this.isPrevious = isPrevious;
            Title = isPrevious ? "Previous page" : "Next page";
        }

        public override string Title { get; }

        public override bool IsSortable => false;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
            => context.BackbeatStore == null
                ? Array.Empty<BmsBar>()
                : BmsBackbeatLibraryBar.createPageBars(context.BackbeatStore, query ?? context.ListFilterText, offset, includePrevious: true);
    }
}
