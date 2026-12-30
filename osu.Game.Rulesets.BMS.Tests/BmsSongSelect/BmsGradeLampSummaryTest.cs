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
            Assert.That(summary.Difficulties, Is.Empty);
        }

        [Test]
        public void TestSlotLabelIncludesDifficultyAndLevel()
        {
            var withName = new BmsGradeLampSlot(18, BmsClearLamp.Hard, BmsClearLamp.NoPlay, "ANOTHER", IsSelected: true);
            var levelOnly = new BmsGradeLampSlot(18, BmsClearLamp.NoPlay, BmsClearLamp.NoPlay);

            Assert.That(withName.Label, Is.EqualTo("ANOTHER LV 18"));
            Assert.That(withName.IsSelected, Is.True);
            Assert.That(withName.BestLamp, Is.EqualTo(BmsClearLamp.Hard));
            Assert.That(levelOnly.Label, Is.EqualTo("LV 18"));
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
