// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.Tests.Raja
{
    [TestFixture]
    public class BmsSongPackBarTest
    {
        [Test]
        public void TestPackUsesSharedTitleAndOrdersDifficultiesByLevel()
        {
            var easy = summary("E:\\bms\\song", "easy.bms", "Song", 3);
            var hyper = summary("E:\\bms\\song", "hyper.bms", "Song", 12);
            var pack = new BmsSongPackBar(@"E:\bms\song", "song", new[] { hyper, easy });

            Assert.Multiple(() =>
            {
                Assert.That(pack.Title, Is.EqualTo("Song"));
                Assert.That(pack.Subtitle, Does.Contain("2 diffs"));
                Assert.That(pack.Difficulties[0].PlayLevel, Is.EqualTo(3));
                Assert.That(pack.Difficulties[1].PlayLevel, Is.EqualTo(12));
            });
        }

        [Test]
        public void TestSongRowsDoNotShowChartFileName()
        {
            const string fileName = "chart-b7d3b97de941ebd7aa71249a5adf167fbd6f9d85c62d629b0fc3bdc15ab67f78b.bme";
            var song = new BmsSongBar(summary(@"E:\bms\song", fileName, string.Empty, 14));

            BmsRajaRowInfo info = BmsSongSelectShell.describeBar(song);
            string difficulty = BmsSongSelectShell.formatDifficultyRow(song, BmsClearLamp.NoPlay);

            Assert.Multiple(() =>
            {
                Assert.That(info.Title, Does.Not.Contain(fileName));
                Assert.That(info.Subtitle, Does.Not.Contain(fileName));
                Assert.That(info.FormatLabel, Does.Not.Contain(fileName));
                Assert.That(info.Title, Is.EqualTo(BmsStrings.RAJA_PLACEHOLDER_DASH.ToString()));
                Assert.That(info.Subtitle, Is.EqualTo("Artist"));
                Assert.That(info.PlayLevel, Is.EqualTo(14));
                Assert.That(info.KeyCount, Is.EqualTo(7));
                Assert.That(info.FormatLabel, Is.EqualTo("BME"));
                Assert.That(info.IsSong, Is.True);
                Assert.That(info.ShowsBottomStats, Is.True);
                Assert.That(difficulty, Does.Not.Contain(fileName));
                Assert.That(difficulty, Does.Contain("Lv.14"));
                Assert.That(difficulty, Does.Contain("7K"));
            });
        }

        [Test]
        public void TestSongRowUsesChartTitleWhenAvailable()
        {
            var song = new BmsSongBar(summary(@"E:\bms\song", "chart.bme", "Song title", 8));

            BmsRajaRowInfo info = BmsSongSelectShell.describeBar(song);

            Assert.That(info.Title, Is.EqualTo("Song title"));
        }

        [Test]
        public void TestNonSongRowsDoNotShowBottomStats()
        {
            var song = new BmsSongBar(summary(@"E:\bms\song", "chart.bme", "Song title", 8));
            var category = new BmsRajaRootCategoryBar(BmsRajaRootCategory.Library, "曲库", "1 首本地歌曲", new BmsBar[] { song });
            var pack = new BmsSongPackBar(@"E:\bms\song", "song", new[] { summary(@"E:\bms\song", "chart.bme", "Song title", 8) });

            Assert.Multiple(() =>
            {
                Assert.That(BmsSongSelectShell.describeBar(category).IsSong, Is.False);
                Assert.That(BmsSongSelectShell.describeBar(category).ShowsBottomStats, Is.False);
                Assert.That(BmsSongSelectShell.describeBar(pack).IsSong, Is.False);
                Assert.That(BmsSongSelectShell.describeBar(pack).ShowsBottomStats, Is.False);
            });
        }

        [Test]
        public void TestSortPolicyOrdersPacksWithSongs()
        {
            var pack = new BmsSongPackBar(@"E:\bms\b-pack", "b-pack", new[] { summary(@"E:\bms\b-pack", "a.bms", "Beta", 8) });
            var song = new BmsSongBar(summary(@"E:\bms\a-song", "z.bms", "Alpha", 4));
            var policy = new BmsSortPolicy();

            var sorted = policy.Sort(new BmsBar[] { pack, song });

            Assert.That(sorted[0].Title, Is.EqualTo("Alpha"));
            Assert.That(sorted[1].Title, Is.EqualTo("Beta"));
        }

        private static BmsChartSummary summary(string folder, string fileName, string title, int level)
        {
            return new BmsChartSummary(
                Guid.NewGuid(),
                Guid.NewGuid(),
                fileName,
                Path.Combine(folder, fileName),
                folder,
                fileName,
                title,
                "Artist",
                level,
                7,
                140,
                100,
                -1);
        }
    }
}
