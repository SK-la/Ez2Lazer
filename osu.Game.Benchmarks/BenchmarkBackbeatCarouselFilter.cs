// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BenchmarkDotNet.Attributes;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Benchmarks
{
    public class BenchmarkBackbeatCarouselFilter : BenchmarkTest
    {
        [Params(1_000, 10_000, 100_000)]
        public int BundleCount { get; set; }

        private BackbeatBundleEntry[] bundles = null!;
        private BmsBarContext context = null!;
        private BmsBarContext filteredContext = null!;
        private BmsBackbeatLibraryBar cachedBar = null!;
        private BmsBackbeatLibraryBar filteredBar = null!;
        private BmsBarPageCursor? cursor;

        public override void SetUp()
        {
            bundles = Enumerable.Range(0, BundleCount)
                                .Select(index => new BackbeatBundleEntry(
                                    $"b-{index:x64}",
                                    index % 100 == 0 ? $"Target chart Lv.{index % 30}" : $"Chart {index:000000} Lv.{index % 30}",
                                    "bms"))
                                .ToArray();
            context = createContext(string.Empty, false);
            filteredContext = createContext("Target", true);
            cachedBar = new BmsBackbeatLibraryBar();
            filteredBar = new BmsBackbeatLibraryBar();
            cursor = null;
        }

        [Benchmark]
        public BmsBarPage CachedSequentialPages()
        {
            BmsBarPage page = cachedBar.GetPage(context, cursor, 150);
            cursor = page.NextCursor;
            return page;
        }

        [Benchmark]
        public BmsBarPage CachedNarrowSearchWithKeyFilter()
            => filteredBar.GetPage(filteredContext, null, 150);

        [Benchmark]
        public IReadOnlyList<BackbeatBundleEntry> ReorderAndFilterEachPage()
        {
            const string filter = "Target";
            IEnumerable<BackbeatBundleEntry> ordered = bundles
                                                       .OrderBy(bundle => BmsBackbeatLibraryBar.ParseLevel(bundle.Description))
                                                       .ThenBy(bundle => bundle.Description, StringComparer.OrdinalIgnoreCase)
                                                       .ThenBy(bundle => bundle.BundleId, StringComparer.Ordinal);
            int[] keyMode = { 7, 9 };
            BackbeatBundleEntry[] matched = ordered.Where(bundle => (bundle.Description.Contains(filter, StringComparison.OrdinalIgnoreCase)
                                                                     || bundle.BundleId.Contains(filter, StringComparison.OrdinalIgnoreCase))
                                                                    && keyMode.Contains(getKeyCount(bundle))).ToArray();
            return matched.Take(150).ToArray();
        }

        [Benchmark]
        public IReadOnlyList<BackbeatBundleEntry> NarrowSearchWithKeyFilter()
            => BmsBackbeatLibraryBar.BuildPage(
                bundles.OrderBy(bundle => bundle.Description, StringComparer.OrdinalIgnoreCase),
                "Target",
                0,
                150,
                id => getKeyCount(id),
                new[] { 7, 9 }).Page;

        private BmsBarContext createContext(string filter, bool filterByKeys)
        {
            var result = new BmsBarContext
            {
                BeatmapManager = null!,
                FolderTree = null!,
                SqlQuery = null!,
                FilterDatabasePath = string.Empty,
                Analytics = null!,
                LampStore = null!,
                Realm = null!,
                BackbeatContentSource = new BenchmarkSource(bundles),
                BackbeatKeyCountLookup = ids => ids.ToDictionary(id => id, getKeyCount, StringComparer.Ordinal),
                ListFilterText = filter,
            };

            if (filterByKeys)
            {
                result.KeyModeFilter.CycleNext();
                result.KeyModeFilter.CycleNext();
            }

            result.SortPolicy.CycleNext();
            return result;
        }

        private static int getKeyCount(string bundleId)
        {
            int index = int.Parse(bundleId.AsSpan(bundleId.Length - 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return index % 2 == 0 ? 7 : 5;
        }

        private static int getKeyCount(BackbeatBundleEntry bundle) => getKeyCount(bundle.BundleId);

        private sealed class BenchmarkSource : IBackbeatContentSource
        {
            private readonly IReadOnlyList<BackbeatBundleEntry> entries;

            public BenchmarkSource(IReadOnlyList<BackbeatBundleEntry> entries)
            {
                this.entries = entries;
            }

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles() => entries;

            public BackbeatBmsChart? TryOpenChart(string bundleId) => null;
        }
    }
}
