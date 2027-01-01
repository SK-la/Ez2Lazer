
// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.Overlays;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsPhase2FilterAndTableTest
    {
        private string root = string.Empty;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-phase2-{Guid.NewGuid():N}");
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
            }
        }

        private BmsBarContext createContext()
        {
            var manager = new BMSBeatmapManager(root);
            return new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = BmsFolderTree.Build(manager.RootPaths),
                SqlQuery = new BmsSqlSongQuery(Path.Combine(root, "filter.db"), manager),
                FilterDatabasePath = Path.Combine(root, "filter.db"),
                FilterPresetsPath = Path.Combine(root, "presets.json"),
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics.db")),
                LampStore = new BmsLampStore(),
                Realm = null!,
            };
        }

        [Test]
        public void Multi_dimensional_filter_evaluates_ownership_lamp_bpm_notes_and_star()
        {
            var context = createContext();

            var songA = new BmsChartSummary(
                Guid.NewGuid(), Guid.NewGuid(), "/a.bms", "/a.bms", "/", "a.bms",
                "Alpha", "Artist A", 10, 7, 180, 1200, 0);
            var songB = new BmsChartSummary(
                Guid.NewGuid(), Guid.NewGuid(), "/b.bms", "/b.bms", "/", "b.bms",
                "Beta", "Artist B", 5, 7, 120, 400, 0);

            context.Analytics.Upsert(new BmsAnalyticsRecord { PathKey = songA.PathKey, SunnySR = 8.4, Pp = 320 });
            context.Analytics.Upsert(new BmsAnalyticsRecord { PathKey = songB.PathKey, SunnySR = 3.2, Pp = 80 });
            context.LampStore.ReportPlay(new BeatmapInfo { ID = songA.BeatmapId }, new BmsLampContext(true, BmsGaugeType.Hard, 1, 100, 0, 0, 1099, 1200));
            context.LampStore.ReportPlay(new BeatmapInfo { ID = songB.BeatmapId }, new BmsLampContext(false, BmsGaugeType.Normal, 50, 100, 0, 0, 250, 400));

            var barA = new BmsSongBar(songA);
            var barB = new BmsSongBar(songB);
            var missing = new BmsMissingChartBar(new BmsTableEntry { Title = "Missing", Url = "https://example.com/chart" }, "★10");

            // Ownership filtering
            context.MultiFilter.Ownership = BmsOwnershipFilter.OwnedOnly;
            Assert.That(context.MultiFilter.MatchesBar(barA, context), Is.True);
            Assert.That(context.MultiFilter.MatchesBar(missing, context), Is.False);

            context.MultiFilter.Ownership = BmsOwnershipFilter.UnownedOnly;
            Assert.That(context.MultiFilter.MatchesBar(barA, context), Is.False);
            Assert.That(context.MultiFilter.MatchesBar(missing, context), Is.True);

            // Lamp + Metric combined filtering
            context.MultiFilter.Ownership = BmsOwnershipFilter.All;
            context.MultiFilter.MinClearLamp = BmsClearLamp.Normal;
            context.MetricFilter.MinStar = 7.0;
            context.MetricFilter.MinBpm = 150;
            context.MetricFilter.MinNoteCount = 1000;

            Assert.That(context.MultiFilter.MatchesBar(barA, context), Is.True);
            Assert.That(context.MultiFilter.MatchesBar(barB, context), Is.False);
            Assert.That(context.MultiFilter.MatchesBar(missing, context), Is.False);
        }

        [Test]
        public void Filter_preset_store_persists_and_applies_presets()
        {
            var context = createContext();
            var store = new BmsFilterPresetStore(context.FilterPresetsPath);

            context.KeyModeFilter.SetMode(BmsKeyMode.Keys7);
            context.SortPolicy.SetMode(BmsSortMode.StarRating);
            context.GroupMode = BmsGroupMode.ClearLamp;
            context.MultiFilter.Ownership = BmsOwnershipFilter.OwnedOnly;
            context.MultiFilter.MinClearLamp = BmsClearLamp.Hard;
            context.MetricFilter.MinStar = 6.5;
            context.MetricFilter.MaxBpm = 210;

            store.Save(BmsFilterPreset.Capture("High 7K", context));

            var loaded = store.LoadAll();
            Assert.That(loaded.Count, Is.EqualTo(1));
            Assert.That(loaded[0].Name, Is.EqualTo("High 7K"));

            // Reset context and re-apply preset
            context.KeyModeFilter.SetMode(BmsKeyMode.Any);
            context.SortPolicy.SetMode(BmsSortMode.Title);
            context.GroupMode = BmsGroupMode.None;
            context.MultiFilter.Clear();
            context.MetricFilter.Clear();

            loaded[0].ApplyTo(context);

            Assert.Multiple(() =>
            {
                Assert.That(context.KeyModeFilter.Current, Is.EqualTo(BmsKeyMode.Keys7));
                Assert.That(context.SortPolicy.Mode, Is.EqualTo(BmsSortMode.StarRating));
                Assert.That(context.GroupMode, Is.EqualTo(BmsGroupMode.ClearLamp));
                Assert.That(context.MultiFilter.Ownership, Is.EqualTo(BmsOwnershipFilter.OwnedOnly));
                Assert.That(context.MultiFilter.MinClearLamp, Is.EqualTo(BmsClearLamp.Hard));
                Assert.That(context.MetricFilter.MinStar, Is.EqualTo(6.5));
                Assert.That(context.MetricFilter.MaxBpm, Is.EqualTo(210));
            });

            Assert.That(store.Delete("High 7K"), Is.True);
            Assert.That(store.LoadAll(), Is.Empty);
        }

        [Test]
        public void Sort_policy_and_grouper_support_star_lamp_bpm_notes_and_section_headers()
        {
            var context = createContext();

            var song1 = new BmsChartSummary(
                Guid.NewGuid(), Guid.NewGuid(), "/s1.bms", "/s1.bms", "/", "s1.bms",
                "Slow Low", "A", 4, 7, 110, 300, 0);
            var song2 = new BmsChartSummary(
                Guid.NewGuid(), Guid.NewGuid(), "/s2.bms", "/s2.bms", "/", "s2.bms",
                "Fast High", "B", 11, 7, 200, 1500, 0);

            context.Analytics.Upsert(new BmsAnalyticsRecord { PathKey = song1.PathKey, SunnySR = 3.5 });
            context.Analytics.Upsert(new BmsAnalyticsRecord { PathKey = song2.PathKey, SunnySR = 9.1 });
            context.LampStore.ReportPlay(new BeatmapInfo { ID = song1.BeatmapId }, new BmsLampContext(true, BmsGaugeType.Easy, 5, 50, 0, 0, 245, 300));
            context.LampStore.ReportPlay(new BeatmapInfo { ID = song2.BeatmapId }, new BmsLampContext(true, BmsGaugeType.Normal, 0, 100, 0, 0, 1400, 1500));

            var bars = new BmsBar[] { new BmsSongBar(song1), new BmsSongBar(song2) };

            context.SortPolicy.SetMode(BmsSortMode.StarRating);
            context.SortPolicy.SetDirection(SortDirection.Descending);
            Assert.That(context.SortPolicy.Sort(bars, context).First().Title, Is.EqualTo("Fast High"));

            context.SortPolicy.SetMode(BmsSortMode.ClearLamp);
            Assert.That(context.SortPolicy.Sort(bars, context).First().Title, Is.EqualTo("Fast High"));

            context.SortPolicy.SetDirection(SortDirection.Ascending);
            context.SortPolicy.SetMode(BmsSortMode.Bpm);
            Assert.That(context.SortPolicy.Sort(bars, context).First().Title, Is.EqualTo("Slow Low"));

            context.SortPolicy.SetMode(BmsSortMode.NoteCount);
            Assert.That(context.SortPolicy.Sort(bars, context).First().Title, Is.EqualTo("Slow Low"));

            var grouped = BmsBarGrouper.Group(bars, BmsGroupMode.ClearLamp, context);
            Assert.That(grouped.OfType<BmsSectionLabelBar>().Count(), Is.EqualTo(2));
        }

        [Test]
        public void Table_progress_summary_counts_missing_and_downloadable_entries()
        {
            var context = createContext();

            var table = new BmsDifficultyTable
            {
                Name = "Test Table",
                Tag = "★",
                Levels = new[]
                {
                    new BmsTableLevel
                    {
                        Name = "★1",
                        Entries = new[]
                        {
                            new BmsTableEntry { Md5 = "aaaa", Title = "Missing With URL", Url = "https://example.com/1" },
                            new BmsTableEntry { Md5 = "bbbb", Title = "Missing No URL" },
                        },
                    },
                },
            };

            var summary = BmsTableProgressSummary.ComputeForTable(table, context);

            Assert.Multiple(() =>
            {
                Assert.That(summary.TotalEntries, Is.EqualTo(2));
                Assert.That(summary.OwnedCount, Is.EqualTo(0));
                Assert.That(summary.MissingCount, Is.EqualTo(2));
                Assert.That(summary.DownloadableMissingCount, Is.EqualTo(1));
                Assert.That(summary.FormatCompactBadge(), Does.Contain("0/2 owned"));
                Assert.That(summary.FormatCompactBadge(), Does.Contain("1 dl"));
            });
        }

        [Test]
        public void Bms_adapters_implement_generic_song_select_extension_points()
        {
            var context = createContext();
            var song = new BmsChartSummary(
                Guid.NewGuid(), Guid.NewGuid(), "/ext.bms", "/ext.bms", "/", "ext.bms",
                "Extension Test", "Artist", 12, 7, 190, 1600, 0);

            context.Analytics.Upsert(new BmsAnalyticsRecord { PathKey = song.PathKey, SunnySR = 9.2, Pp = 410 });
            context.LampStore.ReportPlay(new BeatmapInfo { ID = song.BeatmapId }, new BmsLampContext(true, BmsGaugeType.ExHard, 0, 50, 0, 0, 1550, 1600));

            var providers = new BmsSongSelectProviders(context);
            var entry = BmsSongSelectEntry.FromSummary(song);

            Assert.Multiple(() =>
            {
                Assert.That(entry, Is.InstanceOf<IEzSongSelectEntry>());
                Assert.That(providers, Is.InstanceOf<IEzSongSelectMetricsProvider<BmsSongSelectEntry>>());
                Assert.That(providers, Is.InstanceOf<IEzSongSelectClearStatusProvider<BmsSongSelectEntry>>());

                EzSongSelectMetrics metrics = providers.GetMetrics(entry);
                Assert.That(metrics.StarRating, Is.EqualTo(9.2));
                Assert.That(metrics.Performance, Is.EqualTo(410));
                Assert.That(metrics.Bpm, Is.EqualTo(190));
                Assert.That(metrics.NoteCount, Is.EqualTo(1600));

                EzSongSelectClearStatus clear = providers.GetClearStatus(entry);
                Assert.That(clear.IsCleared, Is.True);
                Assert.That(clear.Rank, Is.EqualTo((int)BmsClearLamp.FullCombo));
            });

            var collectionSource = new BmsTableCollectionSource(new BmsEmptyDifficultyTableProvider(), context);
            Assert.That(collectionSource, Is.InstanceOf<IEzSongSelectCollectionSource<BmsTableBar, BmsBar>>());
            Assert.That(collectionSource.GetCollections(), Is.Empty);
        }

        [Test]
        public void Filter_preset_capture_and_apply_restores_keyword()
        {
            var context = createContext();
            context.ListFilterText = "boss chart";

            var preset = BmsFilterPreset.Capture("Keyword", context);
            Assert.That(preset.Keyword, Is.EqualTo("boss chart"));

            context.ListFilterText = "other";
            preset.ApplyTo(context);

            Assert.That(context.ListFilterText, Is.EqualTo("boss chart"));
        }
    }
}
