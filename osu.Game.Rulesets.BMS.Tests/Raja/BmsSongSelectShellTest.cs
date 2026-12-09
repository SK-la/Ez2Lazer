// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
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
    public class BmsSongSelectShellTest
    {
        private string root = string.Empty;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-raja-shell-{Guid.NewGuid():N}");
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
        public void TestEmptyNavigatorInitialisesDetailsAndThreePaneFlows()
        {
            var manager = new BMSBeatmapManager(root);
            var context = new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = BmsFolderTree.Build(manager.RootPaths),
                SqlQuery = new BmsSqlSongQuery(Path.Combine(root, "filter.db"), manager),
                FilterDatabasePath = Path.Combine(root, "filter.db"),
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics.db")),
                LampStore = new BmsLampStore(new BeatorajaLampScheme()),
                Realm = null!,
            };
            var navigator = new BmsSongSelectNavigator(context, new BmsEmptyDifficultyTableProvider());
            navigator.Reset();

            var shell = new BmsSongSelectShell(navigator, context);
            Type type = typeof(BmsSongSelectShell);

            Assert.Multiple(() =>
            {
                Assert.That(type.GetField("detailTitle", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shell), Is.Not.Null);
                Assert.That(type.GetField("detailMeta", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shell), Is.Not.Null);
                Assert.That(type.GetField("detailResult", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shell), Is.Not.Null);
                Assert.That(type.GetField("detailAnalytics", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shell), Is.Not.Null);

                foreach (string name in new[] { "sourceFlow", "listFlow", "difficultyFlow" })
                {
                    var flow = (FillFlowContainer)type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shell)!;
                    Assert.That(flow.Direction, Is.EqualTo(FillDirection.Vertical));
                    Assert.That(flow.RelativeSizeAxes, Is.EqualTo(Axes.X));
                    Assert.That(flow.AutoSizeAxes, Is.EqualTo(Axes.Y));
                }
            });
        }
    }
}
