// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;

namespace osu.Game.Rulesets.BMS.Tests.Raja
{
    [TestFixture]
    public class BmsSongSelectNavigatorBackbeatTest
    {
        private string root = string.Empty;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-raja-backbeat-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                Directory.Delete(root, true);
            }
            catch
            {
                // SQLite handles can outlive the fixture on Windows; the temp folder is disposable either way.
            }
        }

        [Test]
        public void TestBackbeatSourceIsListedOnlyWhenTheLibraryIsEnabled()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Alpha"));

            BmsSongSelectNavigator disabled = navigate(createContext(null));
            BmsSongSelectNavigator enabled = navigate(createContext(source));
            BmsRajaRootCategoryBar[] disabledRoots = disabled.SourceBars.OfType<BmsRajaRootCategoryBar>().ToArray();
            BmsRajaRootCategoryBar[] enabledRoots = enabled.SourceBars.OfType<BmsRajaRootCategoryBar>().ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(disabledRoots.Select(bar => bar.Title), Is.EqualTo(new[] { "曲库", "Backbeat 曲库", "难度表集合", "收藏夹集合" }));
                Assert.That(enabledRoots.Select(bar => bar.Title), Is.EqualTo(new[] { "曲库", "Backbeat 曲库", "难度表集合", "收藏夹集合" }));
                Assert.That(enabledRoots[1].Subtitle, Does.Contain("1"));
                Assert.That(disabledRoots[1].GetChildren(null!).Single(), Is.TypeOf<BmsPlaceholderHintBar>());
                Assert.That(enabledRoots[1].GetChildren(null!).Single(), Is.TypeOf<BmsBackbeatLibraryBar>());
            });
        }

        [Test]
        public void TestEscapeBacksOutOneBrowseLayerAtATime()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Alpha"));
            BmsSongSelectNavigator navigator = openBackbeat(createContext(source));

            Assert.That(navigator.BrowseBars.Single(), Is.TypeOf<BmsSongBar>());
            navigator.FocusDifficulty();
            Assert.That(navigator.TryGoBack(), Is.True, "Escape from the detail difficulty picker first returns focus to the song row");
            Assert.That(navigator.FocusPane, Is.EqualTo(BmsSongSelectFocusPane.List));
            Assert.That(navigator.BrowseBars.Single(), Is.TypeOf<BmsSongBar>());
            Assert.That(navigator.TryGoBack(), Is.True);
            Assert.That(navigator.BrowseBars.Select(bar => bar.Title), Is.EqualTo(new[] { "曲库", "Backbeat 曲库", "难度表集合", "收藏夹集合" }));
            Assert.That(navigator.TryGoBack(), Is.False);
        }

        [Test]
        public void TestRootSearchFiltersCategoriesWithoutMergingThem()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Alpha"));
            BmsSongSelectNavigator navigator = navigate(createContext(source));

            Assert.That(navigator.BrowseBars.Select(bar => bar.Title), Is.EqualTo(new[] { "曲库", "Backbeat 曲库", "难度表集合", "收藏夹集合" }));

            navigator.SetListFilter("backbeat");

            Assert.That(navigator.BrowseBars.Select(bar => bar.Title), Is.EqualTo(new[] { "Backbeat 曲库" }));

            navigator.SetListFilter(string.Empty);

            Assert.That(navigator.BrowseBars.Select(bar => bar.Title), Is.EqualTo(new[] { "曲库", "Backbeat 曲库", "难度表集合", "收藏夹集合" }));
        }

        [Test]
        public void TestBackbeatListPagesThroughTheStoreAndReturnsToSource()
        {
            var source = new FakeBackbeatSource();

            for (int i = 0; i < 160; i++)
                source.Bundles.Add(bundle(i, $"Chart {i:000}"));

            BmsSongSelectNavigator navigator = openBackbeat(createContext(source));

            Assert.Multiple(() =>
            {
                Assert.That(navigator.SourceKind, Is.EqualTo(BmsSongSelectSourceKind.Backbeat));
                Assert.That(navigator.Breadcrumb, Is.EqualTo("Backbeat"));
                Assert.That(navigator.ListBars, Has.Count.EqualTo(100));
                Assert.That(navigator.ListBars.Cast<BmsSongBar>().All(song => song.BackbeatBundleId != null), Is.True);
                Assert.That(navigator.HasNextListPage, Is.True);
                Assert.That(navigator.HasPreviousListPage, Is.False);
            });

            navigator.MoveToNextListPage();

            Assert.Multiple(() =>
            {
                Assert.That(navigator.ListBars, Has.Count.EqualTo(60));
                Assert.That(navigator.ListPageIndex, Is.EqualTo(1));
                Assert.That(navigator.HasNextListPage, Is.False);
                Assert.That(navigator.HasPreviousListPage, Is.True);
                Assert.That(navigator.GetSelectedSong()!.BackbeatBundleId, Is.EqualTo(bundleId(100)));
                Assert.That(navigator.DifficultyBars, Has.Count.EqualTo(1), "a Backbeat row has no local siblings");
            });

            navigator.MoveToPreviousListPage();

            Assert.Multiple(() =>
            {
                Assert.That(navigator.ListBars, Has.Count.EqualTo(100));
                Assert.That(navigator.ListPageIndex, Is.Zero);
                Assert.That(navigator.HasPreviousListPage, Is.False);
                Assert.That(navigator.HasNextListPage, Is.True);
            });

            navigator.TryGoBack();
            navigator.TryGoBack();

            Assert.Multiple(() =>
            {
                Assert.That(navigator.SourceKind, Is.EqualTo(BmsSongSelectSourceKind.TablesRoot));
                Assert.That(navigator.ListBars, Is.Empty);
                Assert.That(navigator.HasNextListPage, Is.False);
            });
        }

        [Test]
        public void TestTypedFilterSearchesTheWholeStoreAndRestartsOnTheFirstPage()
        {
            var source = new FakeBackbeatSource();

            for (int i = 0; i < 160; i++)
                source.Bundles.Add(bundle(i, $"Chart {i:000}"));

            source.Bundles.Add(bundle(160, "Zeta special"));
            BmsBarContext context = createContext(source);
            BmsSongSelectNavigator navigator = openBackbeat(context);
            navigator.MoveToNextListPage();

            navigator.SetListFilter("SPECIAL");

            Assert.Multiple(() =>
            {
                Assert.That(context.ListFilterText, Is.EqualTo("SPECIAL"));
                Assert.That(navigator.ListBars.Cast<BmsSongBar>().Select(song => song.BackbeatBundleId), Is.EqualTo(new[] { bundleId(160) }));
                Assert.That(navigator.ListPageIndex, Is.Zero);
                Assert.That(navigator.HasNextListPage, Is.False);
            });

            navigator.SetListFilter(string.Empty);

            Assert.Multiple(() =>
            {
                Assert.That(navigator.ListBars, Has.Count.EqualTo(100));
                Assert.That(navigator.HasNextListPage, Is.True);
            });
        }

        [Test]
        public void TestPageSizeOptionsResizeBackbeatPagesFromTheFirstPage()
        {
            var source = new FakeBackbeatSource();

            for (int i = 0; i < 1200; i++)
                source.Bundles.Add(bundle(i, $"Chart {i:0000}"));

            BmsSongSelectNavigator navigator = openBackbeat(createContext(source));

            Assert.Multiple(() =>
            {
                Assert.That(navigator.ListPageSize, Is.EqualTo(100));
                Assert.That(navigator.ListBars, Has.Count.EqualTo(100));
                Assert.That(navigator.HasNextListPage, Is.True);
            });

            navigator.MoveToNextListPage();
            Assert.That(navigator.ListBars.Cast<BmsSongBar>().First().BackbeatBundleId, Is.EqualTo(bundleId(100)));

            navigator.SetListPageSize(500);

            Assert.Multiple(() =>
            {
                Assert.That(navigator.ListPageSize, Is.EqualTo(500));
                Assert.That(navigator.ListBars, Has.Count.EqualTo(500));
                Assert.That(navigator.ListBars.Cast<BmsSongBar>().First().BackbeatBundleId, Is.EqualTo(bundleId(0)));
                Assert.That(navigator.ListPageIndex, Is.Zero);
                Assert.That(navigator.HasPreviousListPage, Is.False);
                Assert.That(navigator.HasNextListPage, Is.True);
            });

            navigator.SetListPageSize(1000);
            Assert.That(navigator.ListBars, Has.Count.EqualTo(1000));

            navigator.MoveToNextListPage();

            Assert.Multiple(() =>
            {
                Assert.That(navigator.ListBars, Has.Count.EqualTo(200));
                Assert.That(navigator.ListPageIndex, Is.EqualTo(1));
                Assert.That(navigator.HasNextListPage, Is.False);
            });

            navigator.SetListPageSize(250);
            Assert.That(navigator.ListPageSize, Is.EqualTo(1000), "unsupported page sizes are ignored");
        }

        [Test]
        public void TestResetReusesTheSharedBackbeatCatalog()
        {
            var source = new FakeBackbeatSource();

            for (int i = 0; i < 10; i++)
                source.Bundles.Add(bundle(i, $"Chart {i}"));

            BmsBarContext context = createContext(source);
            BmsSongSelectNavigator navigator = openBackbeat(context);
            navigator.Reset();
            openBackbeat(navigator);

            Assert.Multiple(() =>
            {
                Assert.That(navigator.ListBars, Has.Count.EqualTo(10));
                Assert.That(source.EnumerateCalls, Is.EqualTo(1), "reopening the source reuses the snapshot on the context");
            });
        }

        [Test]
        public void TestSearchStartedInsideBackbeatStaysInBackbeat()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Alpha"));
            source.Bundles.Add(bundle(2, "Beta"));
            source.Bundles.Add(bundle(3, "Gamma"));
            BmsSongSelectNavigator navigator = openBackbeat(createContext(source));

            navigator.AddSearch("gamma");

            Assert.Multiple(() =>
            {
                Assert.That(navigator.SourceKind, Is.EqualTo(BmsSongSelectSourceKind.Backbeat));
                Assert.That(navigator.Breadcrumb, Is.EqualTo("Backbeat search: gamma"));
                Assert.That(navigator.ListBars.Cast<BmsSongBar>().Select(song => song.BackbeatBundleId), Is.EqualTo(new[] { bundleId(3) }));
                Assert.That(navigator.SourceBars.OfType<BmsRajaRootCategoryBar>().Select(bar => bar.Category), Does.Contain(BmsRajaRootCategory.Backbeat), "the root keeps the Backbeat category available");
            });
        }

        [Test]
        public void TestKeyModeFollowsTheProjectedKeyCounts()
        {
            var source = new FakeBackbeatSource();

            for (int i = 0; i < 10; i++)
                source.Bundles.Add(bundle(i, $"Chart {i}"));

            var fiveKeyBundles = new HashSet<string>(new[] { bundleId(1), bundleId(3), bundleId(5), bundleId(7), bundleId(9) });
            int lookups = 0;
            BmsBarContext context = createContext(source, keyCounts: ids =>
            {
                lookups++;
                return ids.Where(fiveKeyBundles.Contains).ToDictionary(id => id, _ => 5);
            });
            context.KeyModeFilter.CycleNext();

            BmsSongSelectNavigator navigator = openBackbeat(context);

            Assert.That(navigator.ListBars, Has.Count.EqualTo(5));

            context.KeyModeFilter.CycleNext();
            navigator.Reset();
            openBackbeat(navigator);

            Assert.Multiple(() =>
            {
                Assert.That(navigator.ListBars, Is.Empty, "nothing is projected as 7K");
                Assert.That(lookups, Is.EqualTo(1), "the shared catalog keeps key counts across resets");
            });
        }

        [Test]
        public void TestUnavailableStoreShowsAnEmptyListWithoutThrowing()
        {
            var source = new FakeBackbeatSource { ThrowOnEnumerate = true };
            BmsSongSelectNavigator navigator = openBackbeat(createContext(source));

            Assert.Multiple(() =>
            {
                Assert.That(navigator.SourceKind, Is.EqualTo(BmsSongSelectSourceKind.Backbeat));
                Assert.That(navigator.ListBars, Is.Empty);
                Assert.That(navigator.HasNextListPage, Is.False);
            });
        }

        [Test]
        public void TestLocalFolderKeepsItsSingleWindowBehaviour()
        {
            string library = Path.Combine(root, "library");
            Directory.CreateDirectory(library);
            BMSBeatmapManager manager = createManager();

            var chart = new BMSChartCache
            {
                FolderPath = library,
                FileName = "a.bms",
                Title = "Local",
                KeyCount = 7,
                PlayLevel = 3,
                TotalNotes = 10,
                Duration = 1000,
            };

            var index = new BmsLibraryIndexRepository(Path.Combine(root, BmsStoragePaths.INDEX_DATABASE_FILE));
            index.UpsertSong(new BMSSongCache { FolderPath = library, Title = "Local" });
            index.UpsertChart(chart, Guid.NewGuid(), BmsPathKeys.ComputeChartPathKey(chart.FullPath));
            manager.SetRootPaths(new[] { library });

            BmsSongSelectNavigator navigator = navigate(createContext(null, manager));
            openCategory(navigator, BmsRajaRootCategory.Library);
            navigator.SelectSourceIndex(navigator.SourceBars.ToList().FindIndex(bar => bar is BmsFolderBar));
            navigator.ActivateSource();

            Assert.Multiple(() =>
            {
                Assert.That(navigator.SourceKind, Is.EqualTo(BmsSongSelectSourceKind.Folder));
                Assert.That(navigator.ListBars.OfType<BmsSongPackBar>().ToList(), Has.Count.EqualTo(1));
                Assert.That(navigator.HasNextListPage, Is.False);
            });
        }

        private BMSBeatmapManager createManager() => new BMSBeatmapManager(root);

        private BmsBarContext createContext(
            IBackbeatContentSource? backbeat,
            BMSBeatmapManager? manager = null,
            Func<IReadOnlyCollection<string>, IReadOnlyDictionary<string, int>>? keyCounts = null)
        {
            manager ??= createManager();

            return new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = BmsFolderTree.Build(manager.RootPaths),
                SqlQuery = new BmsSqlSongQuery(Path.Combine(root, "filter.db"), manager),
                FilterDatabasePath = Path.Combine(root, "filter.db"),
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics.db")),
                LampStore = new BmsLampStore(new BeatorajaLampScheme()),
                Realm = null!,
                BackbeatContentSource = backbeat,
                BackbeatKeyCountLookup = keyCounts,
            };
        }

        private static BmsSongSelectNavigator navigate(BmsBarContext context)
        {
            var navigator = new BmsSongSelectNavigator(context, new BmsEmptyDifficultyTableProvider());
            navigator.Reset();
            return navigator;
        }

        private static BmsSongSelectNavigator openBackbeat(BmsBarContext context) => openBackbeat(navigate(context));

        private static BmsSongSelectNavigator openBackbeat(BmsSongSelectNavigator navigator)
        {
            openCategory(navigator, BmsRajaRootCategory.Backbeat);
            return navigator;
        }

        private static void openCategory(BmsSongSelectNavigator navigator, BmsRajaRootCategory category)
        {
            navigator.SelectSourceIndex(navigator.SourceBars.ToList().FindIndex(bar => bar is BmsRajaRootCategoryBar root && root.Category == category));
            navigator.ActivateSource();
        }

        private static string bundleId(int index) => "b-" + index.ToString("x64", CultureInfo.InvariantCulture);

        private static BackbeatBundleEntry bundle(int index, string description) => new BackbeatBundleEntry(bundleId(index), description, "bms");

        private sealed class FakeBackbeatSource : IBackbeatContentSource
        {
            public List<BackbeatBundleEntry> Bundles { get; } = new List<BackbeatBundleEntry>();

            public int EnumerateCalls { get; private set; }

            public bool ThrowOnEnumerate { get; set; }

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles()
            {
                EnumerateCalls++;
                return ThrowOnEnumerate ? throw new InvalidOperationException("store offline") : Bundles;
            }

            public BackbeatBmsChart? TryOpenChart(string bundleId) => null;
        }
    }
}
