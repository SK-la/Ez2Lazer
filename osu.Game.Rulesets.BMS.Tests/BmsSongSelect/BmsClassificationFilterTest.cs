// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsClassificationFilterTest
    {
        private string root = string.Empty;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-classification-{Guid.NewGuid():N}");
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

        [Test]
        public void DefaultStateLeavesClassificationInactive()
        {
            var context = createContext();

            Assert.That(context.ClassificationFilter.IsActive, Is.False);
            Assert.That(context.IsClassificationFilterActive, Is.False);
            Assert.That(context.IsFilterOrMiscGroupingActive, Is.False);
            Assert.That(context.ClassificationFilter.MatchesBar(song("local.bms", "Local", 7, 8, 160, 10), context), Is.True);
        }

        [Test]
        public void SourceFilterKeepsMatchingFormatsAndHonoursSelectAll()
        {
            var context = createContext();
            var bms = song("alpha.bms", "Alpha", 7, 8, 150, 8);
            var bmson = song("beta.bmson", "Beta", 7, 8, 150, 8);
            var backbeat = new BmsSongBar(summary("gamma.bms", "Gamma", 7, 8, 150, 8), "bundle-1");
            context.CourseChartKeys.Add("course-1");
            var course = new BmsSongBar(summary("delta.bms", "Delta", 7, 8, 150, 8), "course-1");

            context.ClassificationFilter.DeselectAllSources();
            Assert.That(context.ClassificationFilter.MatchesBar(bms, context), Is.False);

            context.ClassificationFilter.SetSourceSelected(BmsChartSourceKind.Bms, true);
            Assert.That(context.ClassificationFilter.MatchesBar(bms, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(bmson, context), Is.False);
            Assert.That(context.ClassificationFilter.MatchesBar(backbeat, context), Is.False);

            context.ClassificationFilter.DeselectAllSources();
            context.ClassificationFilter.SetSourceSelected(BmsChartSourceKind.Bmson, true);
            Assert.That(context.ClassificationFilter.MatchesBar(bmson, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(bms, context), Is.False);

            context.ClassificationFilter.DeselectAllSources();
            context.ClassificationFilter.SetSourceSelected(BmsChartSourceKind.Backbeat, true);
            Assert.That(context.ClassificationFilter.MatchesBar(backbeat, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(bms, context), Is.False);

            context.ClassificationFilter.DeselectAllSources();
            context.ClassificationFilter.SetSourceSelected(BmsChartSourceKind.Course, true);
            Assert.That(context.ClassificationFilter.MatchesBar(course, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(bms, context), Is.False);

            context.ClassificationFilter.ToggleAllSources();
            Assert.That(context.ClassificationFilter.AreAllSourcesSelected, Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(bms, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(bmson, context), Is.True);
        }

        [Test]
        public void LampFilterUsesStoredClearLampAndSelectAll()
        {
            var context = createContext();
            var unplayed = song("none.bms", "None", 7, 5, 140, 6);
            var hard = song("hard.bms", "Hard", 7, 10, 180, 12);
            context.LampStore.ReportPlay(new BeatmapInfo { ID = hard.BeatmapId }, new BmsLampContext(true, BmsGaugeType.Hard, 1, 100, 0, 0, 1099, 1200));

            context.ClassificationFilter.DeselectAllLamps();
            context.ClassificationFilter.SetLampSelected(BmsClearLamp.Hard, true);

            Assert.That(context.ClassificationFilter.MatchesBar(hard, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(unplayed, context), Is.False);

            context.ClassificationFilter.SelectAllLamps();
            Assert.That(context.ClassificationFilter.MatchesBar(unplayed, context), Is.True);
        }

        [Test]
        public void KeyModeFilterMatchesSupportedLaneCounts()
        {
            var context = createContext();
            var five = song("five.bms", "Five", 6, 4, 120, 5);
            var seven = song("seven.bms", "Seven", 8, 7, 130, 7);
            var nine = song("nine.pms", "Nine", 9, 6, 140, 9);
            var ten = song("ten.bms", "Ten", 12, 9, 150, 10);
            var fourteen = song("fourteen.bms", "Fourteen", 16, 11, 160, 14);

            context.KeyModeFilter.DeselectAllSupportedModes();
            Assert.That(context.ClassificationFilter.MatchesBar(seven, context), Is.False);

            context.KeyModeFilter.SetModeSelected(BmsMode.SP, true);
            Assert.That(context.ClassificationFilter.MatchesBar(seven, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(five, context), Is.False);
            Assert.That(context.KeyModeFilter.ToKeyCounts(), Is.EquivalentTo(new[] { 7, 8 }));

            context.KeyModeFilter.SetModeSelected(BmsMode.PMS, true);
            Assert.That(context.ClassificationFilter.MatchesBar(nine, context), Is.True);

            context.KeyModeFilter.SelectAllSupportedModes();
            Assert.That(context.ClassificationFilter.MatchesBar(five, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(ten, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(fourteen, context), Is.True);
            Assert.That(context.KeyModeFilter.ToKeyCounts(), Is.Null);
        }

        [Test]
        public void DifficultyTierFilterReadsHeaderAndSelectAll()
        {
            var context = createContext();
            string beginnerPath = writeChart("beginner.bms", 1);
            string anotherPath = writeChart("another.bms", 4);
            var unknown = song("plain.bms", "Plain", 7, 3, 110, 4);
            var beginner = song(beginnerPath, "Beginner", 7, 3, 110, 4);
            var another = song(anotherPath, "Another", 7, 12, 190, 12);

            context.ClassificationFilter.DeselectAllDifficultyTiers();
            context.ClassificationFilter.SetDifficultyTierSelected(BmsChartDifficultyTier.Another, true);

            Assert.That(context.ClassificationFilter.MatchesBar(another, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(beginner, context), Is.False);
            Assert.That(context.ClassificationFilter.MatchesBar(unknown, context), Is.False);

            context.ClassificationFilter.SetDifficultyTierSelected(BmsChartDifficultyTier.Undetermined, true);
            Assert.That(context.ClassificationFilter.MatchesBar(unknown, context), Is.True);

            context.ClassificationFilter.ToggleAllDifficultyTiers();
            Assert.That(context.ClassificationFilter.AreAllDifficultyTiersSelected, Is.True);
        }

        [Test]
        public void NumericRangesFilterLevelBpmNpsAndPeakNps()
        {
            var context = createContext();
            var low = song("low.bms", "Low", 7, 4, 90, 4);
            var high = song("high.bms", "High", 7, 18, 200, 18);
            context.Analytics.Upsert(new BmsAnalyticsRecord { PathKey = low.PathKey, AvgKps = 4.5, MaxKps = 8 });
            context.Analytics.Upsert(new BmsAnalyticsRecord { PathKey = high.PathKey, AvgKps = 12.0, MaxKps = 22 });

            context.ClassificationFilter.LevelRangeEnabled = true;
            context.ClassificationFilter.MinLevel = 15;
            context.ClassificationFilter.MaxLevel = 20;
            Assert.That(context.ClassificationFilter.MatchesBar(high, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(low, context), Is.False);

            context.ClassificationFilter.LevelRangeEnabled = false;
            context.ClassificationFilter.BpmRangeEnabled = true;
            context.ClassificationFilter.MinBpm = 60;
            context.ClassificationFilter.MaxBpm = 120;
            Assert.That(context.ClassificationFilter.MatchesBar(low, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(high, context), Is.False);

            context.ClassificationFilter.BpmRangeEnabled = false;
            context.ClassificationFilter.NpsRangeEnabled = true;
            context.ClassificationFilter.MinNps = 10;
            context.ClassificationFilter.MaxNps = 14;
            Assert.That(context.ClassificationFilter.MatchesBar(high, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(low, context), Is.False);

            context.ClassificationFilter.NpsRangeEnabled = false;
            context.ClassificationFilter.PeakNpsRangeEnabled = true;
            context.ClassificationFilter.MinPeakNps = 7;
            context.ClassificationFilter.MaxPeakNps = 10;
            Assert.That(context.ClassificationFilter.MatchesBar(low, context), Is.True);
            Assert.That(context.ClassificationFilter.MatchesBar(high, context), Is.False);
        }

        [Test]
        public void CombinedFiltersAndGroupingHooksStayIndependentOfSearchText()
        {
            var context = createContext();
            var match = song("match.bms", "Match", 8, 16, 180, 16);
            var other = song("other.bms", "Other", 6, 4, 100, 5);
            context.LampStore.ReportPlay(new BeatmapInfo { ID = match.BeatmapId }, new BmsLampContext(true, BmsGaugeType.Normal, 0, 100, 0, 0, 1400, 1500));
            context.Analytics.Upsert(new BmsAnalyticsRecord { PathKey = match.PathKey, AvgKps = 11, MaxKps = 18 });

            context.ClassificationFilter.DeselectAllSources();
            context.ClassificationFilter.SetSourceSelected(BmsChartSourceKind.Bms, true);
            context.ClassificationFilter.DeselectAllLamps();
            context.ClassificationFilter.SetLampSelected(BmsClearLamp.FullCombo, true);
            context.KeyModeFilter.DeselectAllSupportedModes();
            context.KeyModeFilter.SetModeSelected(BmsMode.SP, true);
            context.ClassificationFilter.LevelRangeEnabled = true;
            context.ClassificationFilter.MinLevel = 15;
            context.ClassificationFilter.MaxLevel = 20;
            context.ClassificationFilter.BpmRangeEnabled = true;
            context.ClassificationFilter.MinBpm = 160;
            context.ClassificationFilter.MaxBpm = 200;
            context.ClassificationFilter.NpsRangeEnabled = true;
            context.ClassificationFilter.MinNps = 10;
            context.ClassificationFilter.MaxNps = 12;

            Assert.That(context.MultiFilter.MatchesBar(match, context), Is.True);
            Assert.That(context.MultiFilter.MatchesBar(other, context), Is.False);
            Assert.That(context.IsClassificationFilterActive, Is.True);

            context.ListFilterText = "Match";
            context.GroupMode = BmsGroupMode.Level;
            Assert.That(context.IsFilterOrMiscGroupingActive, Is.True);

            var cloned = context.ClassificationFilter.Clone();
            Assert.That(cloned.LevelRangeEnabled, Is.True);

            context.ClassificationFilter.Clear();
            context.KeyModeFilter.SelectAllSupportedModes();
            context.ListFilterText = string.Empty;
            context.GroupMode = BmsGroupMode.None;
            Assert.That(context.IsClassificationFilterActive, Is.False);
            Assert.That(context.IsFilterOrMiscGroupingActive, Is.False);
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

        private string writeChart(string fileName, int difficulty)
        {
            string path = Path.Combine(root, fileName);
            File.WriteAllText(path, $"#TITLE {fileName}\n#DIFFICULTY {difficulty}\n#BPM 150\n");
            return path;
        }

        private static BmsSongBar song(string path, string title, int keyCount, int playLevel, double bpm, int unused)
            => new BmsSongBar(summary(path, title, keyCount, playLevel, bpm, unused));

        private static BmsChartSummary summary(string path, string title, int keyCount, int playLevel, double bpm, int unused)
        {
            _ = unused;
            string fileName = Path.GetFileName(path);
            return new BmsChartSummary(
                Guid.NewGuid(),
                Guid.NewGuid(),
                path,
                path,
                "/",
                fileName,
                title,
                "Artist",
                playLevel,
                keyCount,
                bpm,
                800,
                0);
        }
    }
}
