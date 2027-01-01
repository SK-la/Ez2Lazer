// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsSongSelectShellTest
    {
        private string root = string.Empty;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-songselect-shell-{Guid.NewGuid():N}");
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

        private (BmsSongSelectShell shell, BmsBarContext context, BmsSongSelectNavigator navigator) createShell()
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
            var navigator = new BmsSongSelectNavigator(context, new BmsEmptyDifficultyTableProvider());
            navigator.Reset();

            return (new BmsSongSelectShell(navigator, context), context, navigator);
        }

        [Test]
        public void TestRootSourcesRenderInRightThirdListWithoutLeftLibraryColumn()
        {
            var (shell, _, navigator) = createShell();
            Type type = typeof(BmsSongSelectShell);

            var listPanel = (Container)type.GetField("listPanel", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shell)!;
            var listFlow = (FillFlowContainer)type.GetField("listFlow", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shell)!;

            Assert.Multiple(() =>
            {
                Assert.That(type.GetField("sourcePanel", BindingFlags.Instance | BindingFlags.NonPublic), Is.Null);
                Assert.That(type.GetField("detailPanel", BindingFlags.Instance | BindingFlags.NonPublic), Is.Null);

                Assert.That(listPanel.Anchor, Is.EqualTo(Anchor.TopRight));
                Assert.That(listPanel.Origin, Is.EqualTo(Anchor.TopRight));
                Assert.That(listPanel.Width, Is.InRange(0.30f, 0.36f));

                Assert.That(listFlow.Direction, Is.EqualTo(FillDirection.Vertical));
                Assert.That(listFlow.RelativeSizeAxes, Is.EqualTo(Axes.X));
                Assert.That(listFlow.AutoSizeAxes, Is.EqualTo(Axes.Y));
                Assert.That(listFlow.Count, Is.EqualTo(navigator.SourceBars.Count));
                Assert.That(listFlow.Children.OfType<BmsSongListBarRow>().Count(), Is.EqualTo(navigator.SourceBars.Count));
            });
        }

        [Test]
        public void TestDefaultPanelPlacement()
        {
            var (shell, _, _) = createShell();
            Type type = typeof(BmsSongSelectShell);

            var scoreData = (BmsScoreDataPanel)type.GetProperty("ScoreDataPanel", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shell)!;
            var gradeLamp = (BmsGradeLampPanel)type.GetProperty("GradeLampPanel", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shell)!;
            var leaderboard = (BmsScoreLeaderboardPanel)type.GetProperty("LeaderboardPanel", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shell)!;
            var analysis = (BmsChartAnalysisPanel)type.GetProperty("ChartAnalysisPanel", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shell)!;

            Assert.Multiple(() =>
            {
                Assert.That(analysis, Is.Not.Null);
                const float viewport_height = BmsSongSelectShell.REFERENCE_HEIGHT;
                float analysisTop = viewport_height / 2 + analysis.Y - analysis.Height / 2;
                float scoreTop = viewport_height + scoreData.Y - scoreData.Height;
                Assert.That(gradeLamp.Y + gradeLamp.Height, Is.LessThanOrEqualTo(analysisTop));
                Assert.That(analysisTop + analysis.Height, Is.LessThanOrEqualTo(scoreTop));
                Assert.That(gradeLamp.Margin, Is.EqualTo(new MarginPadding()));
                Assert.That(scoreData.Margin, Is.EqualTo(new MarginPadding()));
                Assert.That(leaderboard.Margin, Is.EqualTo(new MarginPadding()));
            });
        }

        [Test]
        public void TestHeaderFilterBarSelectsSortMode()
        {
            var (shell, context, _) = createShell();
            Type type = typeof(BmsSongSelectShell);

            var header = (BmsSongHeaderPanel)type.GetField("songHeaderPanel", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shell)!;

            header.SelectOption(BmsSortMode.Level);
            Assert.That(context.SortPolicy.Mode, Is.EqualTo(BmsSortMode.Level));
            Assert.That(header.ActiveMode, Is.EqualTo(BmsSortMode.Level));
            Assert.That(context.GroupMode, Is.EqualTo(BmsGroupMode.Level));

            header.SelectOption(BmsSortMode.Folder);
            Assert.That(context.SortPolicy.Mode, Is.EqualTo(BmsSortMode.Folder));
            Assert.That(header.ActiveMode, Is.EqualTo(BmsSortMode.Folder));

            header.SelectOption(BmsSortMode.Title);
            Assert.That(context.SortPolicy.Mode, Is.EqualTo(BmsSortMode.Title));
            Assert.That(header.ActiveMode, Is.EqualTo(BmsSortMode.Title));
        }
    }
}

