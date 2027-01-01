// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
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
    public class BmsDifficultyTableGroupingTest
    {
        private string root = string.Empty;
        private string library = string.Empty;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-table-grouping-{Guid.NewGuid():N}");
            library = Path.Combine(root, "library");
            Directory.CreateDirectory(library);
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
        public void GroupingToggleHidesAndShowsSelectedTables()
        {
            var context = createContext();
            var table = sampleTable("4UE Difficulty Table", "4UE", "4UE1", "4UE2");
            var navigator = createNavigator(context, table);

            Assert.That(navigator.SourceBars.OfType<BmsTableBar>().Select(bar => bar.Title), Is.EqualTo(new[] { "4UE Difficulty Table" }));

            context.TableGrouping.SetEnabled(false);
            navigator.ReloadPreservingLocation();
            Assert.That(navigator.SourceBars.OfType<BmsTableBar>(), Is.Empty);

            context.TableGrouping.SetEnabled(true);
            navigator.ReloadPreservingLocation();
            Assert.That(navigator.SourceBars.OfType<BmsTableBar>().ToList(), Has.Count.EqualTo(1));
        }

        [Test]
        public void PerTableAndPerLevelSelectionFiltersVisibleGroups()
        {
            var context = createContext();
            var first = sampleTable("4UE Difficulty Table", "4UE", "4UE1", "4UE2", "4UE3");
            var second = sampleTable("Satellite", "sl", "0", "1");
            var provider = new MultiTableProvider(first, second);
            var navigator = new BmsSongSelectNavigator(context, provider);
            navigator.Reset();

            context.TableGrouping.SetLevelSelected(first, "4UE2", false);
            context.TableGrouping.DeselectAllLevels(second);
            navigator.ReloadPreservingLocation();

            var visible = navigator.SourceBars.OfType<BmsTableBar>().ToList();
            Assert.That(visible, Has.Count.EqualTo(1));
            Assert.That(visible[0].Table.Levels.Select(level => level.Name), Is.EqualTo(new[] { "4UE1", "4UE3" }));

            navigator.SelectSourceIndex(navigator.SourceBars.ToList().FindIndex(bar => bar is BmsTableBar));
            navigator.ActivateSource();
            Assert.That(navigator.SourceBars.OfType<BmsHashBar>().Select(bar => bar.Title), Is.EqualTo(new[] { "4UE1", "4UE3" }));
        }

        [Test]
        public void SelectAllAndDeselectAllToggleEveryLevelOfTheCurrentTable()
        {
            var table = sampleTable("4UE Difficulty Table", "4UE", "4UE1", "4UE2");
            var grouping = new BmsDifficultyTableGroupingState();

            Assert.That(grouping.AreAllLevelsSelected(table), Is.True);

            grouping.ToggleAllLevels(table);
            Assert.That(grouping.AreAllLevelsSelected(table), Is.False);
            Assert.That(grouping.IsTableSelected(table), Is.False);
            Assert.That(grouping.FilterTable(table), Is.Null);

            grouping.ToggleAllLevels(table);
            Assert.That(grouping.AreAllLevelsSelected(table), Is.True);
            Assert.That(grouping.GetSelectedLevelNames(table), Is.EqualTo(new[] { "4UE1", "4UE2" }));
        }

        [Test]
        public void RootListShowsLocalFoldersBeforeDifficultyTables()
        {
            var context = createContext();
            addChartToLibrary(context);
            var table = sampleTable("Satellite", "sl", "0");
            var navigator = createNavigator(context, table);

            int folderIndex = navigator.SourceBars.ToList().FindIndex(bar => bar is BmsFolderBar);
            int tableIndex = navigator.SourceBars.ToList().FindIndex(bar => bar is BmsTableBar);

            Assert.That(folderIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(tableIndex, Is.GreaterThan(folderIndex));
            Assert.That(navigator.SourceBars.OfType<BmsSectionLabelBar>().Select(bar => bar.Title).First(), Does.Contain("曲库文件夹").Or.Contain("Library folders"));
        }

        [Test]
        public void EmptyOrDisabledGroupsStayHiddenUntilTheyHaveContent()
        {
            var context = createContext();
            var emptyProvider = new BmsEmptyDifficultyTableProvider();
            var navigator = new BmsSongSelectNavigator(context, emptyProvider);
            navigator.Reset();

            Assert.That(navigator.SourceBars.OfType<BmsTableBar>(), Is.Empty);
            Assert.That(navigator.SourceBars.OfType<BmsSectionLabelBar>().Any(bar => bar.Title.Contains("难度表") || bar.Title.Contains("Difficulty tables")), Is.False);
            Assert.That(navigator.SourceBars.OfType<BmsCommandBar>(), Is.Empty);
            Assert.That(navigator.SourceBars.OfType<BmsContainerBar>(), Is.Empty);
            Assert.That(context.IsFilterOrMiscGroupingActive, Is.False);

            context.ClassificationFilter.SetSourceSelected(BmsChartSourceKind.Bmson, false);
            navigator.RefreshFilters();
            Assert.That(context.IsClassificationFilterActive, Is.True);
            Assert.That(navigator.SourceBars.OfType<BmsCommandBar>(), Is.Empty, "empty misc groups stay hidden even when the filter is active");

            context.TableGrouping.SetEnabled(true);
            var table = sampleTable("4UE Difficulty Table", "4UE", "4UE1");
            navigator = createNavigator(context, table);
            context.TableGrouping.DeselectAllLevels(table);
            navigator.ReloadPreservingLocation();
            Assert.That(navigator.SourceBars.OfType<BmsTableBar>(), Is.Empty);
        }

        [Test]
        public void KeyModeInferenceRecognisesNamedTables()
        {
            Assert.That(BmsDifficultyTableKeyModeResolver.Infer(sampleTable("4UE Difficulty Table", "4UE", "4UE1")), Is.EqualTo(BmsDifficultyTableKeyMode.FourKey));
            Assert.That(BmsDifficultyTableKeyModeResolver.Infer(sampleTable("5UE", "5", "1")), Is.EqualTo(BmsDifficultyTableKeyMode.FivePlusOne));
            Assert.That(BmsDifficultyTableKeyModeResolver.Infer(sampleTable("6UE", "6UE", "1")), Is.EqualTo(BmsDifficultyTableKeyMode.SixKey));
            Assert.That(BmsDifficultyTableKeyModeResolver.Infer(sampleTable("Satellite", "sl", "0")), Is.EqualTo(BmsDifficultyTableKeyMode.SevenPlusOne));
            Assert.That(BmsDifficultyTableKeyModeResolver.Infer(sampleTable("24K", "24", "1")), Is.EqualTo(BmsDifficultyTableKeyMode.Other));
            Assert.That(BmsDifficultyTableKeyModeResolver.Infer(sampleTable("48K", "48", "1")), Is.EqualTo(BmsDifficultyTableKeyMode.Other));
            Assert.That(BmsDifficultyTableKeyModeResolver.Infer(sampleTable("14K Insane", "14", "1")), Is.EqualTo(BmsDifficultyTableKeyMode.FourteenPlusTwo));
        }

        [Test]
        public void RefreshCompletionKeepsNewerOrClearedSelection()
        {
            var original = sampleTable("4UE Difficulty Table", "4UE", "4UE1");
            var other = sampleTable("Satellite", "sl", "0");
            var reloaded = sampleTable("4UE Difficulty Table Reloaded", "4UE", "4UE1");

            Assert.That(BmsDifficultyTableSettingsPopup.ResolveSelectedTableAfterRefresh(original, original, reloaded), Is.SameAs(reloaded));
            Assert.That(BmsDifficultyTableSettingsPopup.ResolveSelectedTableAfterRefresh(original, original, null), Is.SameAs(original));
            Assert.That(BmsDifficultyTableSettingsPopup.ResolveSelectedTableAfterRefresh(other, original, reloaded), Is.SameAs(other));
            Assert.That(BmsDifficultyTableSettingsPopup.ResolveSelectedTableAfterRefresh(null, original, reloaded), Is.Null);
            Assert.That(BmsDifficultyTableSettingsPopup.ResolveSelectedTableAfterRefresh(other, original, null), Is.SameAs(other));
        }

        [Test]
        public void GroupingStateRoundTripsThroughJson()
        {
            var table = sampleTable("4UE Difficulty Table", "4UE", "4UE1", "4UE2");
            table = new BmsDifficultyTable
            {
                Name = table.Name,
                Tag = table.Tag,
                SourcePath = Path.Combine(root, "4ue.json"),
                Levels = table.Levels,
            };

            var grouping = new BmsDifficultyTableGroupingState();
            grouping.SetEnabled(false);
            grouping.SetLevelSelected(table, "4UE2", false);

            string path = Path.Combine(root, "table-grouping.json");
            grouping.Save(path);

            var loaded = new BmsDifficultyTableGroupingState();
            loaded.Load(path);

            Assert.That(loaded.Enabled, Is.False);
            Assert.That(loaded.IsLevelSelected(table, "4UE1"), Is.True);
            Assert.That(loaded.IsLevelSelected(table, "4UE2"), Is.False);
        }

        [Test]
        public void LibraryFolderRootWithoutChartsStaysHidden()
        {
            var context = createContext();
            var navigator = createNavigator(context, sampleTable("Satellite", "sl", "0"));

            Assert.That(navigator.SourceBars.OfType<BmsFolderBar>(), Is.Empty);
            Assert.That(navigator.SourceBars.OfType<BmsSectionLabelBar>().Any(bar => bar.Title.Contains("曲库文件夹") || bar.Title.Contains("Library folders")), Is.False);

            addChartToLibrary(context);
            navigator.ReloadPreservingLocation();
            Assert.That(navigator.SourceBars.OfType<BmsFolderBar>().ToList(), Has.Count.EqualTo(1));
        }

        private void addChartToLibrary(BmsBarContext context)
        {
            string songFolder = Path.Combine(library, "Song");
            Directory.CreateDirectory(songFolder);
            File.WriteAllText(Path.Combine(songFolder, "chart.bms"), "#TITLE Song\n#ARTIST Artist\n#BPM 130\n#PLAYLEVEL 3\n#RANK 2\n#00111:0101\n");
            context.BeatmapManager.ScanLibraryAsync(library).GetAwaiter().GetResult();
        }

        private BmsSongSelectNavigator createNavigator(BmsBarContext context, BmsDifficultyTable table)
        {
            var navigator = new BmsSongSelectNavigator(context, new MultiTableProvider(table));
            navigator.Reset();
            return navigator;
        }

        private BmsBarContext createContext()
        {
            var manager = new BMSBeatmapManager(root);
            manager.SetRootPaths(new[] { library });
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

        private static BmsDifficultyTable sampleTable(string name, string tag, params string[] levels) => new BmsDifficultyTable
        {
            Name = name,
            Tag = tag,
            SourcePath = name,
            Levels = levels.Select(level => new BmsTableLevel
            {
                Name = level,
                Entries = new[] { new BmsTableEntry { Md5 = level, Title = level } },
            }).ToArray(),
        };

        private sealed class MultiTableProvider : IBmsDifficultyTableProvider
        {
            private readonly IReadOnlyList<BmsTableBar> tables;

            public MultiTableProvider(params BmsDifficultyTable[] tables)
            {
                this.tables = tables.Select(table => new BmsTableBar(table)).ToList();
            }

            public IReadOnlyList<BmsTableBar> GetTables() => tables;
        }
    }
}
