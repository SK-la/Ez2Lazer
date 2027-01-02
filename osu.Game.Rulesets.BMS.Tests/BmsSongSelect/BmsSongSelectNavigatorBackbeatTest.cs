// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsSongSelectNavigatorBackbeatTest
    {
        private string root = string.Empty;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-songselect-backbeat-{Guid.NewGuid():N}");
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

            Assert.Multiple(() =>
            {
                Assert.That(navigate(createContext(null)).SourceBars.OfType<BmsBackbeatLibraryBar>(), Is.Empty);
                Assert.That(navigate(createContext(source)).SourceBars.OfType<BmsBackbeatLibraryBar>().ToList(), Has.Count.EqualTo(1));
            });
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
                Assert.That(navigator.Breadcrumb, Is.EqualTo(BmsStrings.SONG_SELECT_BACKBEAT_LIBRARY_FOLDER.ToString()));
                Assert.That(navigator.ListBars, Has.Count.EqualTo(150));
                Assert.That(navigator.ListBars.Cast<BmsSongBar>().All(song => song.BackbeatBundleId != null), Is.True);
                Assert.That(navigator.HasNextListPage, Is.True);
                Assert.That(navigator.HasPreviousListPage, Is.False);
            });

            navigator.MoveToNextListPage();

            Assert.Multiple(() =>
            {
                Assert.That(navigator.ListBars, Has.Count.EqualTo(10));
                Assert.That(navigator.ListPageIndex, Is.EqualTo(1));
                Assert.That(navigator.HasNextListPage, Is.False);
                Assert.That(navigator.HasPreviousListPage, Is.True);
                Assert.That(navigator.GetSelectedSong()!.BackbeatBundleId, Is.EqualTo(bundleId(150)));
                Assert.That(navigator.DifficultyBars, Has.Count.EqualTo(1), "a Backbeat row has no local siblings");
            });

            navigator.MoveToPreviousListPage();

            Assert.Multiple(() =>
            {
                Assert.That(navigator.ListBars, Has.Count.EqualTo(150));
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
                Assert.That(navigator.ListBars, Has.Count.EqualTo(150));
                Assert.That(navigator.HasNextListPage, Is.True);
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
                Assert.That(navigator.SourceKind, Is.EqualTo(BmsSongSelectSourceKind.Search));
                Assert.That(navigator.Breadcrumb, Is.EqualTo("Search: gamma"));
                Assert.That(navigator.ListBars.Cast<BmsSongBar>().Select(song => song.BackbeatBundleId), Is.EqualTo(new[] { bundleId(3) }));
                Assert.That(navigator.SourceBars.OfType<BmsBackbeatLibraryBar>().ToList(), Has.Count.EqualTo(1), "the source pane keeps the Backbeat entry");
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
                Assert.That(lookups, Is.EqualTo(2));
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
        public void TestBackbeatRootKeepsTheFolderSectionAndFilterGroups()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Alpha"));
            source.Bundles.Add(bundle(2, "Beta"));
            BmsBarContext context = createContext(source);
            BmsSongSelectNavigator navigator = navigate(context);

            Assert.Multiple(() =>
            {
                Assert.That(navigator.SourceBars.OfType<BmsSectionLabelBar>().Select(bar => bar.Title), Has.Some.Contain("曲库文件夹").Or.Some.Contain("Library folders"));
                Assert.That(navigator.SourceBars.OfType<BmsSectionLabelBar>().Any(bar => bar.Title.Contains("Backbeat")), Is.False);
                Assert.That(navigator.SourceBars.OfType<BmsBackbeatLibraryBar>().ToList(), Has.Count.EqualTo(1));
            });

            context.ClassificationFilter.SetSourceSelected(BmsChartSourceKind.Bmson, false);
            navigator.RefreshFilters();

            Assert.That(navigator.SourceBars.Any(bar => bar is BmsCommandBar or BmsContainerBar), Is.False, "empty filter groups stay hidden");

            context.LampStore.ReportPlay(
                new BeatmapInfo { ID = BackbeatVirtualLibrary.CreateBeatmapId(bundleId(1)) },
                new BmsLampContext(true, BmsGaugeType.Normal, 1, 100, 0, 0, 900, 1000));
            navigator.RefreshFilters();

            Assert.Multiple(() =>
            {
                Assert.That(context.IsFilterOrMiscGroupingActive, Is.True);
                Assert.That(navigator.SourceBars.OfType<BmsSectionLabelBar>().Select(bar => bar.Title), Has.Some.Contain("过滤").Or.Some.Contain("Filters"));
                Assert.That(navigator.SourceBars.Any(bar => bar is BmsCommandBar or BmsContainerBar), Is.True, "filter groups with matching Backbeat charts stay visible");
            });
        }

        [Test]
        public void TestBackbeatFilterCommandsMatchTheBackbeatCharts()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Alpha"));
            source.Bundles.Add(bundle(2, "Beta"));
            BmsBarContext context = createContext(source);
            var backbeat = (BmsBackbeatLibrarySource)context.ActiveSource;

            Assert.Multiple(() =>
            {
                Assert.That(backbeat.ExecuteCommand(context, "level >= 0", false, null, 150).Bars.OfType<BmsSongBar>().Select(song => song.BackbeatBundleId), Is.EquivalentTo(new[] { bundleId(1), bundleId(2) }));
                Assert.That(backbeat.ExecuteCommand(context, "score.clear >= 8", false, null, 150).Bars, Is.Empty, "unplayed charts are not Full Combo");
                Assert.That(backbeat.CountCommandMatches(context, "level >= 0", false), Is.EqualTo(2));
            });
        }

        [Test]
        public void TestFailedEnumerationReportsZeroChartsAndKeepsThePoolEntry()
        {
            var source = new FakeBackbeatSource { ThrowOnEnumerate = true };
            BmsBarContext context = createContext(source);
            var backbeat = (BmsBackbeatLibrarySource)context.ActiveSource;
            BmsSongSelectNavigator navigator = navigate(context);

            Assert.Multiple(() =>
            {
                Assert.That(backbeat.CountCharts(context), Is.EqualTo(0));
                Assert.That(navigator.SourceBars.OfType<BmsBackbeatLibraryBar>().ToList(), Has.Count.EqualTo(1));
            });
        }

        [Test]
        public void TestFailedKeyCountLookupIsRetriedOnTheNextCount()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Alpha"));
            int lookups = 0;
            BmsBarContext context = createContext(source, keyCounts: ids =>
            {
                lookups++;

                if (lookups == 1)
                    throw new InvalidOperationException("projection pending");

                return ids.ToDictionary(id => id, _ => 5, StringComparer.Ordinal);
            });
            context.KeyModeFilter.SetMode(BmsKeyMode.Keys5);
            var backbeat = (BmsBackbeatLibrarySource)context.ActiveSource;

            Assert.That(backbeat.CountCharts(context), Is.EqualTo(0), "a failed lookup falls back to the unprojected key count");
            Assert.That(backbeat.CountCharts(context), Is.EqualTo(1));
            Assert.That(lookups, Is.EqualTo(2));
        }

        [Test]
        public void TestDensityFilterRebuildsAfterAnalyticsUpdate()
        {
            var source = new FakeBackbeatSource();
            source.Bundles.Add(bundle(1, "Alpha"));
            BmsBarContext context = createContext(source);
            var backbeat = (BmsBackbeatLibrarySource)context.ActiveSource;

            Assert.That(backbeat.CountCommandMatches(context, "density >= 10", false), Is.EqualTo(0));

            context.Analytics.Upsert(new BmsAnalyticsRecord
            {
                PathKey = $"backbeat:{bundleId(1)}",
                AvgKps = 12,
                MaxKps = 20,
                SunnySR = 4,
            });

            Assert.That(backbeat.CountCommandMatches(context, "density >= 10", false), Is.EqualTo(1));
        }

        [Test]
        public void TestFailedCommandQueryRebuildDoesNotReuseThePreviousRevision()
        {
            BmsBarContext context = createContext(null);
            var query = new BmsBackbeatCommandQuery();
            BmsBackbeatIndexedBundle original = indexedBundle(1, "rev-a");
            BmsBackbeatIndexedBundle updated = indexedBundle(1, "rev-b");
            var first = new EnumerationProbeList([original]);
            // The revision check no longer enumerates the bundle list, so the first (and only) enumeration is the failed build.
            var failing = new EnumerationProbeList([updated]) { ThrowOnEnumeration = 1 };

            Assert.That(query.Execute(first, "level >= 0", null, context), Has.Count.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => query.Execute(failing, "level >= 0", null, context));
            Assert.That(query.Execute([original], "level >= 0", null, context).Select(bundle => bundle.Revision), Is.EqualTo(["rev-a"]));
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
            var folderTree = BmsFolderTree.Build(manager.RootPaths);
            string filterPath = Path.Combine(root, "filter.db");
            var sqlQuery = new BmsSqlSongQuery(filterPath, manager);
            IBmsLibrarySource activeSource = backbeat != null
                ? new BmsBackbeatLibrarySource(manager, null, backbeat, isEnabled: true)
                : new BmsLocalLibrarySource(manager, folderTree, sqlQuery);

            return new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = folderTree,
                SqlQuery = sqlQuery,
                FilterDatabasePath = filterPath,
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics.db")),
                LampStore = new BmsLampStore(),
                Realm = null!,
                BackbeatContentSource = backbeat,
                BackbeatKeyCountLookup = keyCounts,
                ActiveSource = activeSource,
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
            navigator.SelectSourceIndex(navigator.SourceBars.ToList().FindIndex(bar => bar is BmsBackbeatLibraryBar));
            navigator.ActivateSource();
            return navigator;
        }

        private static string bundleId(int index) => "b-" + index.ToString("x64", CultureInfo.InvariantCulture);

        private static BackbeatBundleEntry bundle(int index, string description) => new BackbeatBundleEntry(bundleId(index), description, "bms");

        private static BmsBackbeatIndexedBundle indexedBundle(int index, string revision) => new BmsBackbeatIndexedBundle(
            bundleId(index),
            string.Empty,
            $"Chart {index}",
            string.Empty,
            $"Chart {index}",
            "bms",
            7,
            0,
            string.Empty,
            string.Empty,
            revision,
            0);

        private sealed class FakeBackbeatSource : IBackbeatContentSource
        {
            public List<BackbeatBundleEntry> Bundles { get; } = new List<BackbeatBundleEntry>();

            public bool ThrowOnEnumerate { get; set; }

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles()
                => ThrowOnEnumerate ? throw new InvalidOperationException("store offline") : Bundles;

            public BackbeatBmsChart? TryOpenChart(string bundleId) => null;
        }

        private sealed class EnumerationProbeList(IReadOnlyList<BmsBackbeatIndexedBundle> inner) : IReadOnlyList<BmsBackbeatIndexedBundle>
        {
            private int enumerations;

            public int ThrowOnEnumeration { get; init; }

            public int Count => inner.Count;

            public BmsBackbeatIndexedBundle this[int index] => inner[index];

            public IEnumerator<BmsBackbeatIndexedBundle> GetEnumerator()
            {
                enumerations++;

                if (enumerations == ThrowOnEnumeration)
                    throw new InvalidOperationException("projection failed");

                return inner.GetEnumerator();
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
