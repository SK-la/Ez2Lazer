// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Overlays;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsSongSelectSortGroupTest
    {
        [Test]
        public void CatalogMapsEveryDropdownOptionToLabelAndIcon()
        {
            foreach (BmsSortMode mode in BmsSongSelectListCatalog.DROPDOWN_ORDER)
            {
                Assert.That(BmsSongSelectListCatalog.GetLabel(mode).ToString(), Is.Not.Empty, mode.ToString());
                Assert.That(BmsSongSelectListCatalog.GetIcon(mode).Icon, Is.Not.EqualTo('\0'), mode.ToString());
                Assert.That(BmsSongSelectListCatalog.ToGroupMode(mode), Is.Not.EqualTo(BmsGroupMode.None), mode.ToString());
            }
        }

        [Test]
        public void DefaultQuickSlotsMatchCatalogCountAndStayBindable()
        {
            var hud = new BmsSongHeaderHudComponent();

            Assert.That(hud.GetQuickSlots(), Is.EqualTo(BmsSongSelectListCatalog.DEFAULT_QUICK_SLOTS));

            hud.QuickSlot1.Value = BmsSortMode.Bpm;
            hud.QuickSlot5.Value = BmsSortMode.NoteCount;

            Assert.That(hud.GetQuickSlots()[0], Is.EqualTo(BmsSortMode.Bpm));
            Assert.That(hud.GetQuickSlots()[4], Is.EqualTo(BmsSortMode.NoteCount));
            Assert.That(hud.GetQuickSlots(), Has.Count.EqualTo(BmsSongSelectListCatalog.QUICK_SLOT_COUNT));
        }

        [Test]
        public void HeaderPanelKeepsBorderOnMaskedBackgroundChild()
        {
            var panel = new BmsSongHeaderPanel();

            Assert.That(panel.Masking, Is.False);
            Assert.That(panel.BorderThickness, Is.EqualTo(0));
            Assert.That(panel.CornerRadius, Is.EqualTo(0));
        }

        [Test]
        public void HeaderPanelAppliesQuickSlotBindingsToButtons()
        {
            var panel = new BmsSongHeaderPanel();
            panel.SetQuickSlots(new[]
            {
                BmsSortMode.ClearLamp,
                BmsSortMode.Bpm,
                BmsSortMode.NoteCount,
                BmsSortMode.PlayCount,
                BmsSortMode.LastPlayed,
            });

            Assert.That(panel.GetQuickSlots(), Is.EqualTo(new[]
            {
                BmsSortMode.ClearLamp,
                BmsSortMode.Bpm,
                BmsSortMode.NoteCount,
                BmsSortMode.PlayCount,
                BmsSortMode.LastPlayed,
            }));
        }

        [Test]
        public void SortPolicyOrdersByTitleArtistLevelAndHonoursDirection()
        {
            var bars = new BmsBar[]
            {
                song("b.bms", "Beta", "Zed", 8, 180, 900, 120000, 240),
                song("a.bms", "Alpha", "Ann", 3, 120, 400, 90000, 180),
            };

            var policy = new BmsSortPolicy();
            Assert.That(policy.Sort(bars).Select(b => b.Title), Is.EqualTo(new[] { "Alpha", "Beta" }));

            policy.SetMode(BmsSortMode.Artist);
            Assert.That(policy.Sort(bars).Select(b => ((BmsSongBar)b).Summary.Artist), Is.EqualTo(new[] { "Ann", "Zed" }));

            policy.SetMode(BmsSortMode.Level);
            policy.SetDirection(SortDirection.Descending);
            Assert.That(policy.Sort(bars).Select(b => ((BmsSongBar)b).Summary.PlayLevel), Is.EqualTo(new[] { 8, 3 }));
        }

        [Test]
        public void SortPolicyOrdersByIndexedChartMetrics()
        {
            var shortChart = song("short.bms", "Short", "A", 4, 100, 300, 60000, 160);
            var longChart = song("long.bms", "Long", "A", 4, 190, 1400, 240000, 320);
            var bars = new BmsBar[] { longChart, shortChart };
            var policy = new BmsSortPolicy();

            policy.SetMode(BmsSortMode.Bpm);
            Assert.That(policy.Sort(bars).Select(b => b.Title), Is.EqualTo(new[] { "Short", "Long" }));

            policy.SetMode(BmsSortMode.NoteCount);
            Assert.That(policy.Sort(bars).Select(b => b.Title), Is.EqualTo(new[] { "Short", "Long" }));

            policy.SetMode(BmsSortMode.Length);
            Assert.That(policy.Sort(bars).Select(b => b.Title), Is.EqualTo(new[] { "Short", "Long" }));

            policy.SetMode(BmsSortMode.HpTotal);
            Assert.That(policy.Sort(bars).Select(b => b.Title), Is.EqualTo(new[] { "Short", "Long" }));

            policy.SetDirection(SortDirection.Descending);
            Assert.That(policy.Sort(bars).Select(b => b.Title), Is.EqualTo(new[] { "Long", "Short" }));
        }

        [Test]
        public void PlayStatsSnapshotCountsAndLastPlayedDriveSortOrder()
        {
            var first = song("one.bms", "One", "A", 4, 140, 500, 100000, 200);
            var second = song("two.bms", "Two", "A", 4, 140, 500, 100000, 200);
            var snapshot = new BmsPlayStatsSnapshot(
                new Dictionary<string, BmsPlayStatsSnapshot.PlayStats>(),
                new Dictionary<Guid, BmsPlayStatsSnapshot.PlayStats>
                {
                    [first.BeatmapId] = new BmsPlayStatsSnapshot.PlayStats(1, 10),
                    [second.BeatmapId] = new BmsPlayStatsSnapshot.PlayStats(7, 50),
                });

            var firstEntry = BmsSongSelectEntry.FromBar(first);
            var secondEntry = BmsSongSelectEntry.FromBar(second);

            Assert.That(snapshot.GetPlayCount(firstEntry), Is.EqualTo(1));
            Assert.That(snapshot.GetPlayCount(secondEntry), Is.EqualTo(7));
            Assert.That(snapshot.GetLastPlayedUnixMs(secondEntry), Is.GreaterThan(snapshot.GetLastPlayedUnixMs(firstEntry)));

            var playCount = BmsSortPolicy.CreateDescriptor(BmsSortMode.PlayCount, null, SortDirection.Ascending, snapshot);
            Assert.That(playCount.Comparison(firstEntry, secondEntry), Is.LessThan(0));

            var lastPlayed = BmsSortPolicy.CreateDescriptor(BmsSortMode.LastPlayed, null, SortDirection.Descending, snapshot);
            Assert.That(lastPlayed.Comparison(firstEntry, secondEntry), Is.GreaterThan(0));
        }

        [Test]
        public void GrouperCreatesTitleAndDifficultySections()
        {
            string root = Path.Combine(Path.GetTempPath(), $"bms-sort-group-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);

            try
            {
                var manager = new BMSBeatmapManager(root);
                var context = new BmsBarContext
                {
                    BeatmapManager = manager,
                    FolderTree = BmsFolderTree.Build(manager.RootPaths),
                    SqlQuery = new BmsSqlSongQuery(Path.Combine(root, "filter.db"), manager),
                    FilterDatabasePath = Path.Combine(root, "filter.db"),
                    Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics.db")),
                    LampStore = new BmsLampStore(),
                    Realm = null!,
                };

                var bars = new BmsBar[]
                {
                    song("a.bms", "Alpha", "Ann", 3, 120, 400, 90000, 180),
                    song("b.bms", "Beta", "Zed", 8, 180, 900, 120000, 240),
                };

                var titleGroups = BmsBarGrouper.Group(bars, BmsGroupMode.Title, context);
                Assert.That(titleGroups.OfType<BmsSectionLabelBar>().Select(b => b.Title), Is.EqualTo(new[] { "A", "B" }));

                var levelGroups = BmsBarGrouper.Group(bars, BmsGroupMode.Level, context);
                Assert.That(levelGroups.OfType<BmsSectionLabelBar>().Select(b => b.Title), Is.EqualTo(new[] { "LV.3", "LV.8" }));
            }
            finally
            {
                try
                {
                    Directory.Delete(root, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void FolderGroupingAndSortingUseChartPoolFolder()
        {
            var bars = new BmsBar[]
            {
                song("a.bms", "Alpha", "Ann", 3, 120, 400, 90000, 180, "D:/BMS/PoolB/SongA"),
                song("b.bms", "Beta", "Zed", 8, 180, 900, 120000, 240, "D:/BMS/PoolA/SongB"),
                song("c.bms", "Gamma", "Ann", 5, 150, 600, 100000, 200, "D:\\BMS\\PoolA\\SongC\\"),
            };

            Assert.That(BmsSongSelectEntry.FromBar(bars[0]).GroupPath, Is.EqualTo("D:/BMS/PoolB"));
            Assert.That(BmsSongSelectEntry.FromBar(bars[2]).GroupPath, Is.EqualTo("D:/BMS/PoolA"));

            var policy = new BmsSortPolicy();
            policy.SetMode(BmsSortMode.Folder);
            Assert.That(policy.Sort(bars).Select(b => b.Title), Is.EqualTo(new[] { "Beta", "Gamma", "Alpha" }));

            string root = Path.Combine(Path.GetTempPath(), "bms-folder-group-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                var context = createContext(root);
                var groups = BmsBarGrouper.Group(policy.Sort(bars), BmsGroupMode.Folder, context);
                Assert.That(groups.OfType<BmsSectionLabelBar>().Select(b => b.Title), Is.EqualTo(new[] { "D:/BMS/POOLA", "D:/BMS/POOLB" }));
            }
            finally
            {
                deleteDirectory(root);
            }
        }

        [Test]
        public void TitleGroupingUsesPinyinInitialsAlongsideLatinLetters()
        {
            var bars = new BmsBar[]
            {
                song("a.bms", "Apple", "Ann", 3, 120, 400, 90000, 180),
                song("b.bms", "北京", "Ann", 3, 120, 400, 90000, 180),
                song("c.bms", "上海", "Ann", 3, 120, 400, 90000, 180),
                song("d.bms", "star", "Ann", 3, 120, 400, 90000, 180),
                song("e.bms", "月亮", "Ann", 3, 120, 400, 90000, 180),
                song("f.bms", "123", "Ann", 3, 120, 400, 90000, 180),
            };

            string root = Path.Combine(Path.GetTempPath(), "bms-title-group-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var previousCulture = System.Globalization.CultureInfo.CurrentUICulture;

            try
            {
                var context = createContext(root);

                foreach (string culture in new[] { "zh-CN", "en-US" })
                {
                    System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo(culture);
                    var groups = BmsBarGrouper.Group(bars, BmsGroupMode.Title, context);
                    Assert.That(groups.OfType<BmsSectionLabelBar>().Select(b => b.Title), Is.EqualTo(new[] { "A", "B", "S", "Y", "#" }), culture);
                }
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentUICulture = previousCulture;
                deleteDirectory(root);
            }
        }

        private static BmsBarContext createContext(string root)
        {
            var manager = new BMSBeatmapManager(root);

            return new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = BmsFolderTree.Build(manager.RootPaths),
                SqlQuery = new BmsSqlSongQuery(Path.Combine(root, "filter.db"), manager),
                FilterDatabasePath = Path.Combine(root, "filter.db"),
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics.db")),
                LampStore = new BmsLampStore(),
                Realm = null!,
            };
        }

        private static void deleteDirectory(string root)
        {
            try
            {
                Directory.Delete(root, true);
            }
            catch
            {
            }
        }

        [Test]
        public void CycleNextWalksDropdownOrder()
        {
            Assert.That(BmsSongSelectListCatalog.CycleNext(BmsSortMode.Title), Is.EqualTo(BmsSortMode.Artist));
            Assert.That(BmsSongSelectListCatalog.CycleNext(BmsSortMode.StarRating), Is.EqualTo(BmsSortMode.Title));
        }

        private static BmsSongBar song(string fileName, string title, string artist, int level, double bpm, int notes, double duration, double totalGauge, string folder = "/")
        {
            var summary = new BmsChartSummary(
                Guid.NewGuid(),
                Guid.NewGuid(),
                fileName,
                fileName,
                folder,
                fileName,
                title,
                artist,
                level,
                7,
                bpm,
                notes,
                0,
                fileName,
                duration,
                totalGauge);

            return new BmsSongBar(summary);
        }
    }
}
