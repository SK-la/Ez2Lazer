// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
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
    public class BmsFolderBarListingTest
    {
        private string root = null!;
        private string library = null!;
        private BMSBeatmapManager manager = null!;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "ez2lazer-bms-folder-listing-" + Guid.NewGuid().ToString("N"));
            library = Path.Combine(root, "library");
            Directory.CreateDirectory(library);

            manager = new BMSBeatmapManager(root);
            var index = new BmsLibraryIndexRepository(Path.Combine(root, BmsStoragePaths.INDEX_DATABASE_FILE));

            // library/
            //   loose.bms                      (chart directly in the opened folder)
            //   pack/ easy.bms, hard.bms       (pack with direct charts)
            //   group/ nested/ n.bms           (grouping folder: no direct charts, has child folders)
            //   group/ leafish/ deep/ d.bms    (grouping folder two levels down)
            //   flat/ only/                    (song folder without charts anywhere below)
            addSong(index, library);
            addChart(index, library, "loose.bms", "Loose", 7, 2);
            addChart(index, Path.Combine(library, "pack"), "easy.bms", "Pack Easy", 7, 1);
            addChart(index, Path.Combine(library, "pack"), "hard.bms", "Pack Hard", 14, 5);
            addChart(index, Path.Combine(library, "group", "nested"), "n.bms", "Nested", 7, 3);
            addChart(index, Path.Combine(library, "group", "leafish", "deep"), "d.bms", "Deep", 7, 4);
            addSong(index, Path.Combine(library, "flat", "only"));

            manager.SetRootPaths(new[] { library });
            manager.LoadCache();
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
                // not important for the test outcome
            }
        }

        [Test]
        public void TestRootListingClassifiesPacksAndGroupingFolders()
        {
            var bars = new BmsFolderBar("crc", "library", library).GetPage(createContext(), null, 150).Bars;

            Assert.Multiple(() =>
            {
                Assert.That(bars.OfType<BmsFolderBar>().Select(f => f.Title), Is.EquivalentTo(new[] { "flat", "group" }));
                Assert.That(bars.OfType<BmsSongPackBar>().Select(p => p.Title), Is.EquivalentTo(new[] { "pack", "Loose" }));
            });

            var pack = bars.OfType<BmsSongPackBar>().Single(p => p.Title == "pack");
            Assert.That(pack.Difficulties.Select(d => d.FileName), Is.EqualTo(new[] { "easy.bms", "hard.bms" }));
        }

        [Test]
        public void TestGroupingFolderListingKeepsNestedStructure()
        {
            string group = Path.Combine(library, "group");
            var bars = new BmsFolderBar("crc", "group", group).GetPage(createContext(), null, 150).Bars;

            Assert.Multiple(() =>
            {
                Assert.That(bars.OfType<BmsFolderBar>().Select(f => f.Title), Is.EquivalentTo(new[] { "leafish" }));
                Assert.That(bars.OfType<BmsSongPackBar>().Select(p => p.Difficulties.Single().Title), Is.EquivalentTo(new[] { "Nested" }));
            });
        }

        [Test]
        public void TestKeyModeFilterAppliesToPacksAndDirectCharts()
        {
            var context = createContext();
            context.KeyModeFilter.SetMode(BmsKeyMode.Keys14);

            var bars = new BmsFolderBar("crc", "library", library).GetPage(context, null, 150).Bars;
            var packs = bars.OfType<BmsSongPackBar>().ToList();

            Assert.Multiple(() =>
            {
                Assert.That(packs, Has.Count.EqualTo(1));
                Assert.That(packs[0].Difficulties.Select(d => d.FileName), Is.EqualTo(new[] { "hard.bms" }));
                Assert.That(bars.OfType<BmsFolderBar>().Select(f => f.Title), Is.EquivalentTo(new[] { "flat", "group" }), "grouping folders are listed regardless of key mode");
            });
        }

        [Test]
        public void TestLargeFolderListingStaysFast()
        {
            string big = Path.Combine(root, "big");
            var index = new BmsLibraryIndexRepository(Path.Combine(root, BmsStoragePaths.INDEX_DATABASE_FILE));

            for (int i = 0; i < 150; i++)
            {
                string child = Path.Combine(big, $"child{i:D3}");

                if (i % 3 == 0)
                    addChart(index, child, "a.bms", $"Song {i}", 7, i % 10);
                else
                    addChart(index, Path.Combine(child, "inner"), "b.bms", $"Inner {i}", 7, i % 10);
            }

            var folder = new BmsFolderBar("crc", "big", big);
            var context = createContext();
            folder.GetPage(context, null, 150);

            var stopwatch = Stopwatch.StartNew();
            var bars = folder.GetPage(context, null, 150).Bars;
            stopwatch.Stop();

            TestContext.WriteLine($"150 child folders listed in {stopwatch.Elapsed.TotalMilliseconds:F1} ms");
            Assert.That(bars, Has.Count.EqualTo(150));
            Assert.That(stopwatch.Elapsed.TotalMilliseconds, Is.LessThan(500), "folder listing must not run hundreds of synchronous queries");
        }

        private BmsBarContext createContext()
        {
            var folderTree = BmsFolderTree.Build(manager.RootPaths);
            string filterPath = Path.Combine(root, "filter.db");

            return new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = folderTree,
                SqlQuery = new BmsSqlSongQuery(filterPath, manager),
                FilterDatabasePath = filterPath,
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics.db")),
                LampStore = new BmsLampStore(),
                Realm = null!,
            };
        }

        private static void addSong(BmsLibraryIndexRepository index, string folder)
        {
            Directory.CreateDirectory(folder);
            index.UpsertSong(new BMSSongCache { FolderPath = folder, Title = Path.GetFileName(folder) });
        }

        private static void addChart(BmsLibraryIndexRepository index, string folder, string fileName, string title, int keyCount, int level)
        {
            Directory.CreateDirectory(folder);
            var chart = new BMSChartCache
            {
                FolderPath = folder,
                FileName = fileName,
                Title = title,
                Artist = "Artist",
                KeyCount = keyCount,
                PlayLevel = level,
                TotalNotes = 10,
                Duration = 1000,
            };
            index.UpsertSong(new BMSSongCache { FolderPath = folder, Title = Path.GetFileName(folder) });
            index.UpsertChart(chart, Guid.NewGuid(), BmsPathKeys.ComputeChartPathKey(chart.FullPath));
        }
    }
}
