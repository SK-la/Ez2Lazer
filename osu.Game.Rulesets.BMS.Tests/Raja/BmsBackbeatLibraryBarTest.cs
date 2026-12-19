// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.Tests.Raja
{
    [TestFixture]
    public class BmsBackbeatLibraryBarTest
    {
        [Test]
        public void TestListsWholeStoreInTitleOrderWithStablePages()
        {
            var source = new FakeBackbeatSource();

            for (int i = 0; i < 160; i++)
                source.Bundles.Add(bundle(i, i % 2 == 0 ? $"Song {i:000}" : $"song {i:000}"));

            var context = contextFor(source);
            var bar = new BmsBackbeatLibraryBar();

            BmsBarPage first = bar.GetPage(context, null, 150);
            BmsBarPage second = bar.GetPage(context, first.NextCursor, 150);
            BmsBarPage beyondEnd = bar.GetPage(context, new BmsBarPageCursor(null, "500"), 150);

            Assert.Multiple(() =>
            {
                Assert.That(first.Bars, Has.Count.EqualTo(150));
                Assert.That(second.Bars, Has.Count.EqualTo(10));
                Assert.That(second.NextCursor, Is.Null, "the last page must not offer another page");
                Assert.That(beyondEnd.Bars, Is.Empty);
                Assert.That(beyondEnd.NextCursor, Is.Null);
                Assert.That(first.NextCursor?.FilterCursor, Is.EqualTo("150"));
                Assert.That(first.Bars.Concat(second.Bars).Cast<BmsSongBar>().Select(song => song.BackbeatBundleId),
                    Is.EqualTo(Enumerable.Range(0, 160).Select(bundleId)));
                Assert.That(source.EnumerateCalls, Is.EqualTo(1), "the store is read once per open source");
            });
        }

        [Test]
        public void TestRepeatedPagesReuseSortedAndKeyCountResults()
        {
            var source = new FakeBackbeatSource();
            for (int i = 0; i < 320; i++)
                source.Bundles.Add(bundle(i, $"Chart {i:000}"));

            int lookups = 0;
            var context = contextFor(source, ids =>
            {
                lookups++;
                return ids.ToDictionary(id => id, _ => 7);
            });
            var bar = new BmsBackbeatLibraryBar();
            BmsBarPage first = bar.GetPage(context, null, 150);
            BmsBarPage second = bar.GetPage(context, first.NextCursor, 150);
            int lookupsAfterPages = lookups;

            bar.GetPage(context, null, 150);
            bar.GetPage(context, first.NextCursor, 150);

            Assert.Multiple(() =>
            {
                Assert.That(first.Bars, Has.Count.EqualTo(150));
                Assert.That(second.Bars, Has.Count.EqualTo(150));
                Assert.That(source.EnumerateCalls, Is.EqualTo(1));
                Assert.That(lookups, Is.EqualTo(lookupsAfterPages), "cached page rows should not repeat key-count lookups");
            });
        }

        [Test]
        public void TestChildrenMatchTheFirstPage()
        {
            var source = new FakeBackbeatSource();

            for (int i = 0; i < 160; i++)
                source.Bundles.Add(bundle(i, $"Chart {i:000}"));

            var bar = new BmsBackbeatLibraryBar();
            var context = contextFor(source);

            Assert.That(bar.GetChildren(context).Cast<BmsSongBar>().Select(song => song.BackbeatBundleId),
                Is.EqualTo(bar.GetPage(context, null, 150).Bars.Cast<BmsSongBar>().Select(song => song.BackbeatBundleId)));
        }

        [TestCase("ALPHA", 1)]
        [TestCase("chart 00", 9)]
        public void TestTypedFilterAppliesToTheWholeStore(string filter, int expected)
        {
            var source = new FakeBackbeatSource();

            for (int i = 0; i < 160; i++)
                source.Bundles.Add(bundle(i, i == 0 ? "Alpha" : $"Chart {i:000}"));

            var context = contextFor(source);
            context.ListFilterText = filter;

            Assert.That(new BmsBackbeatLibraryBar().GetChildren(context), Has.Count.EqualTo(expected));
        }

        [Test]
        public void TestBuildPageMatchesDescriptionBundleIdAndExtension()
        {
            BackbeatBundleEntry[] bundles =
            {
                new BackbeatBundleEntry(bundleId(1), "Alpha Lv.3", "bms"),
                new BackbeatBundleEntry(bundleId(2), "Beta", "bme"),
                new BackbeatBundleEntry(bundleId(3), "gamma song", "bms"),
            };

            Assert.Multiple(() =>
            {
                Assert.That(BmsBackbeatLibraryBar.BuildPage(bundles, "SONG", 0, 150, null, null).Page.Select(b => b.BundleId), Is.EqualTo(new[] { bundleId(3) }));
                Assert.That(BmsBackbeatLibraryBar.BuildPage(bundles, bundleId(2)[^10..], 0, 150, null, null).Page.Select(b => b.BundleId), Is.EqualTo(new[] { bundleId(2) }));
                Assert.That(BmsBackbeatLibraryBar.BuildPage(bundles, "BME", 0, 150, null, null).Page.Select(b => b.BundleId), Is.EqualTo(new[] { bundleId(2) }));
                Assert.That(BmsBackbeatLibraryBar.BuildPage(bundles, "   ", 0, 150, null, null).Page, Has.Count.EqualTo(3));
                Assert.That(BmsBackbeatLibraryBar.BuildPage(bundles, null, 0, 2, null, null).NextOffset, Is.EqualTo(2));
            });
        }

        [Test]
        public void TestBuildPageAppliesKeyModeBeforePaging()
        {
            BackbeatBundleEntry[] bundles =
            {
                new BackbeatBundleEntry(bundleId(1), "Seven keys", "bms"),
                new BackbeatBundleEntry(bundleId(2), "Five keys", "bms"),
                new BackbeatBundleEntry(bundleId(3), "Not projected", "bms"),
            };

            var page = BmsBackbeatLibraryBar.BuildPage(bundles, null, 0, 150, id => id == bundleId(1) ? 7 : id == bundleId(2) ? 5 : null, new[] { 5, 8 });

            Assert.That(page.Page.Select(b => b.BundleId), Is.EqualTo(new[] { bundleId(2) }));
        }

        [Test]
        public void TestKeyModeRestrictsWholeStoreAndReadsKeyCountsOnce()
        {
            var source = new FakeBackbeatSource();

            for (int i = 0; i < 6; i++)
                source.Bundles.Add(bundle(i, $"Chart {i}"));

            int lookups = 0;
            var context = contextFor(source, ids =>
            {
                lookups++;
                return ids.Where(id => bundleId(1) == id || bundleId(3) == id || bundleId(5) == id).ToDictionary(id => id, _ => 5);
            });
            context.KeyModeFilter.CycleNext();

            var bar = new BmsBackbeatLibraryBar();
            BmsBarPage first = bar.GetPage(context, null, 2);
            BmsBarPage second = bar.GetPage(context, first.NextCursor, 2);

            Assert.Multiple(() =>
            {
                Assert.That(first.Bars.Cast<BmsSongBar>().Select(song => song.BackbeatBundleId), Is.EqualTo(new[] { bundleId(1), bundleId(3) }));
                Assert.That(second.Bars.Cast<BmsSongBar>().Select(song => song.BackbeatBundleId), Is.EqualTo(new[] { bundleId(5) }));
                Assert.That(second.NextCursor, Is.Null);
                Assert.That(lookups, Is.EqualTo(1));
            });
        }

        [Test]
        public void TestLevelSortOrdersByParsedLevel()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Zeta Lv.12"));
            source.Bundles.Add(bundle(2, "Alpha Lv.3"));
            source.Bundles.Add(bundle(3, "No level here"));

            var context = contextFor(source);
            context.SortPolicy.CycleNext();

            Assert.That(new BmsBackbeatLibraryBar().GetChildren(context).Cast<BmsSongBar>().Select(song => song.BackbeatBundleId),
                Is.EqualTo(new[] { bundleId(3), bundleId(2), bundleId(1) }));
        }

        [Test]
        public void TestRowsCarryBackbeatIdentityAndProjectedKeyCounts()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Projected Lv.9"));
            source.Bundles.Add(bundle(2, "Not projected"));

            var context = contextFor(source, ids => new Dictionary<string, int> { [bundleId(1)] = 14 });
            List<BmsSongBar> rows = new BmsBackbeatLibraryBar().GetChildren(context).Cast<BmsSongBar>().ToList();
            BmsSongBar projected = rows.Single(song => song.BackbeatBundleId == bundleId(1));
            BmsSongBar unprojected = rows.Single(song => song.BackbeatBundleId == bundleId(2));

            Assert.Multiple(() =>
            {
                Assert.That(projected.BeatmapId, Is.EqualTo(BackbeatVirtualLibrary.CreateBeatmapId(bundleId(1))));
                Assert.That(projected.Summary.KeyCount, Is.EqualTo(14));
                Assert.That(projected.Summary.PlayLevel, Is.EqualTo(9));
                Assert.That(projected.Subtitle, Does.Contain("14K"));
                Assert.That(projected.Summary.ChartPath, Is.EqualTo(BackbeatVirtualLibrary.GetVirtualChartPath(bundleId(1), "bms")));
                Assert.That(projected.Summary.FolderPath, Is.Empty, "Backbeat rows never resolve siblings from the local index");
                Assert.That(unprojected.Summary.KeyCount, Is.EqualTo(BmsChartKeyCounter.FALLBACK_KEY_COUNT));
                Assert.That(rows.Select(row => row.Summary.Artist), Is.All.EqualTo("Backbeat"));
                Assert.That(new BmsSongBar(projected.Summary).BackbeatBundleId, Is.Null, "plain rows stay local");
            });
        }

        [Test]
        public void TestRowsUseParsedChartMetadataWhenAvailable()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Bundle description Lv.99"));
            source.Metadata[bundleId(1)] = new BmsChartMetadata
            {
                Title = "Real Title",
                Artist = "Real Artist",
                PlayLevel = 12,
                KeyCount = 7,
                Bpm = 180,
                TotalNotes = 1234,
                PreviewTime = 4500,
            };

            BmsSongBar row = new BmsBackbeatLibraryBar().GetChildren(contextFor(source)).Cast<BmsSongBar>().Single();

            Assert.Multiple(() =>
            {
                Assert.That(row.Summary.Title, Is.EqualTo("Real Title"));
                Assert.That(row.Summary.Artist, Is.EqualTo("Real Artist"));
                Assert.That(row.Summary.PlayLevel, Is.EqualTo(12));
                Assert.That(row.Summary.KeyCount, Is.EqualTo(7));
                Assert.That(row.Summary.Bpm, Is.EqualTo(180));
                Assert.That(row.Summary.TotalNotes, Is.EqualTo(1234));
                Assert.That(row.Summary.PreviewTime, Is.EqualTo(4500));
            });
        }

        [Test]
        public void TestProjectedLaneCountsAreNormalisedForKeyModeFiltering()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Seven key chart"));

            var context = contextFor(source, ids => ids.ToDictionary(id => id, _ => 8));
            context.KeyModeFilter.CycleNext(); // Keys5
            context.KeyModeFilter.CycleNext(); // Keys7

            List<BmsSongBar> rows = new BmsBackbeatLibraryBar().GetChildren(context).Cast<BmsSongBar>().ToList();

            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].Summary.KeyCount, Is.EqualTo(7), "8 jbms lanes are presented as a 7-key chart like the local library");
        }

        [Test]
        public void TestSearchVariantFiltersByItsOwnQuery()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Alpha"));
            source.Bundles.Add(bundle(2, "Beta"));

            var context = contextFor(source);
            context.ListFilterText = "alpha";

            Assert.That(new BmsBackbeatLibraryBar("beta").GetChildren(context).Cast<BmsSongBar>().Select(song => song.BackbeatBundleId), Is.EqualTo(new[] { bundleId(2) }));
        }

        [Test]
        public void TestUnavailableStoreYieldsEmptyPage()
        {
            var source = new FakeBackbeatSource { ThrowOnEnumerate = true };
            source.Bundles.Add(bundle(1, "Alpha"));
            var context = contextFor(source);
            var bar = new BmsBackbeatLibraryBar();

            Assert.Multiple(() =>
            {
                Assert.That(bar.GetChildren(context), Is.Empty);
                Assert.That(bar.GetPage(context, null, 150).NextCursor, Is.Null);
                Assert.That(bar.GetPage(context, new BmsBarPageCursor(null, "150"), 150).Bars, Is.Empty);
            });
        }

        [Test]
        public void TestFailingKeyCountLookupDoesNotTakeTheListDown()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Alpha"));
            source.Bundles.Add(bundle(2, "Beta"));

            var anyKeyContext = contextFor(source, _ => throw new InvalidOperationException("realm unavailable"));
            var fiveKeyContext = contextFor(source, _ => throw new InvalidOperationException("realm unavailable"));
            fiveKeyContext.KeyModeFilter.CycleNext();

            Assert.Multiple(() =>
            {
                Assert.That(new BmsBackbeatLibraryBar().GetChildren(anyKeyContext).Cast<BmsSongBar>().Select(song => song.Summary.KeyCount),
                    Is.All.EqualTo(BmsChartKeyCounter.FALLBACK_KEY_COUNT));
                Assert.That(new BmsBackbeatLibraryBar().GetChildren(fiveKeyContext), Is.Empty);
            });
        }

        [TestCase("Title Lv.12", 12)]
        [TestCase("Title level 7", 7)]
        [TestCase("Lv.12ab", 12)]
        [TestCase("Lv.", 0)]
        [TestCase("No level", 0)]
        public void TestParseLevel(string title, int expected)
        {
            Assert.That(BmsBackbeatLibraryBar.ParseLevel(title), Is.EqualTo(expected));
        }

        private static string bundleId(int index) => "b-" + index.ToString("x64", CultureInfo.InvariantCulture);

        private static BackbeatBundleEntry bundle(int index, string description) => new BackbeatBundleEntry(bundleId(index), description, "bms");

        // The bar only touches the Backbeat members, the sort policy and the key mode filter of its context.
        private static BmsBarContext contextFor(
            IBackbeatContentSource source,
            Func<IReadOnlyCollection<string>, IReadOnlyDictionary<string, int>>? keyCounts = null)
            => new BmsBarContext
            {
                BeatmapManager = null!,
                FolderTree = null!,
                SqlQuery = null!,
                FilterDatabasePath = string.Empty,
                Analytics = null!,
                LampStore = null!,
                Realm = null!,
                BackbeatContentSource = source,
                BackbeatKeyCountLookup = keyCounts,
            };

        private sealed class FakeBackbeatSource : IBackbeatContentSource, IBackbeatChartMetadataSource
        {
            public List<BackbeatBundleEntry> Bundles { get; } = new List<BackbeatBundleEntry>();

            public Dictionary<string, BmsChartMetadata> Metadata { get; } = new Dictionary<string, BmsChartMetadata>();

            public int EnumerateCalls { get; private set; }

            public bool ThrowOnEnumerate { get; set; }

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles()
            {
                EnumerateCalls++;

                return ThrowOnEnumerate ? throw new InvalidOperationException("store offline") : Bundles;
            }

            public BackbeatBmsChart? TryOpenChart(string bundleId) => null;

            public IReadOnlyDictionary<string, BmsChartMetadata> ReadChartMetadata(IReadOnlyCollection<string> bundleIds)
                => bundleIds.Where(Metadata.ContainsKey).ToDictionary(id => id, id => Metadata[id]);
        }
    }
}
