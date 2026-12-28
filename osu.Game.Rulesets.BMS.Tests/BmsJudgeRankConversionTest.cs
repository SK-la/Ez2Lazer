// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsJudgeRankConversionTest
    {
        [TestCase(0, 25)]
        [TestCase(1, 50)]
        [TestCase(2, 75)]
        [TestCase(3, 100)]
        [TestCase(4, 75)]
        [TestCase(-1, 75)]
        [TestCase(5, 75)]
        public void TestBmsRankUsesLr2PercentageMapping(int rank, int expectedPercentage)
        {
            var beatmap = new BMSBeatmap { Rank = rank };
            beatmap.HitObjects.Add(new BMSNote { StartTime = 1000, Column = 0 });
            BmsManiaBeatmap converted = (BmsManiaBeatmap)ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(beatmap);
            var windows = BmsJudgeWindows.ForLr2Rank(converted.Rank);

            Assert.That(converted.Rank, Is.EqualTo(rank));
            Assert.That(BmsJudgeWindows.ResolveLr2Rank(converted.Rank), Is.EqualTo(expectedPercentage));
            Assert.That(windows.Perfect, Is.EqualTo(expectedPercentage switch
            {
                25 => 8,
                50 => 15,
                75 => 18,
                _ => 21,
            }));
        }
    }
}
