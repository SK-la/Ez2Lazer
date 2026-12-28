// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsGradeLampSummaryTest
    {
        [Test]
        public void TestNoChartKeepsSongsCount()
        {
            var summary = BmsGradeLampSummary.NoChart(12);

            Assert.That(summary.HasChart, Is.False);
            Assert.That(summary.SongsCount, Is.EqualTo(12));
            Assert.That(summary.Grade, Is.Null);
            Assert.That(summary.OtherDifficulties, Is.Empty);
        }

        [Test]
        public void TestOtherDifficultiesExcludeSelected()
        {
            Assert.That(BmsGradeLampSummary.PickOtherDifficultyIndices(4, 1), Is.EqualTo(new[] { 0, 2, 3 }));
            Assert.That(BmsGradeLampSummary.PickOtherDifficultyIndices(1, 0), Is.Empty);
            Assert.That(BmsGradeLampSummary.PickOtherDifficultyIndices(0, 0), Is.Empty);
        }

        [Test]
        public void TestOtherDifficultiesKeepNearestThreeInListOrder()
        {
            Assert.That(BmsGradeLampSummary.PickOtherDifficultyIndices(6, 0), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(BmsGradeLampSummary.PickOtherDifficultyIndices(6, 5), Is.EqualTo(new[] { 2, 3, 4 }));
            Assert.That(BmsGradeLampSummary.PickOtherDifficultyIndices(7, 3), Is.EqualTo(new[] { 1, 2, 4 }));
        }

        [TestCase(BmsClearLamp.Normal, "NORMAL")]
        [TestCase(BmsClearLamp.ExHard, "EX HARD")]
        [TestCase(BmsClearLamp.FullCombo, "FULL COMBO")]
        [TestCase(BmsClearLamp.NoPlay, "NO PLAY")]
        [TestCase(BmsClearLamp.LightAssistEasy, "LIGHT ASSIST EASY")]
        public void TestLampDisplayName(BmsClearLamp lamp, string expected)
        {
            Assert.That(BmsGradeLampSummary.GetLampDisplayName(lamp), Is.EqualTo(expected));
        }
    }
}