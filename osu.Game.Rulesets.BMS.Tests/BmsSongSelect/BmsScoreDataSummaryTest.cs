// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsScoreDataSummaryTest
    {
        [Test]
        public void TestNoLocalDataHasNoRecord()
        {
            var summary = BmsScoreDataSummary.FromLocalData(null, 0, null, 500);

            Assert.That(summary.HasRecord, Is.False);
            Assert.That(summary.ExScore, Is.Null);
            Assert.That(summary.PlayCount, Is.Null);
        }

        [Test]
        public void TestBestScoreUsesExScoreMissRateAndSavedPlayCount()
        {
            // 300 PGREAT + 150 GREAT + 30 GOOD + 20 MISS = 500 notes. EX = 750, max = 1000, rate = 75% -> A (AA starts at 7/9).
            var score = new ScoreInfo
            {
                TotalScore = 750,
                Statistics = new Dictionary<HitResult, int>
                {
                    [HitResult.Perfect] = 300,
                    [HitResult.Great] = 150,
                    [HitResult.Good] = 30,
                    [HitResult.Miss] = 20,
                },
            };

            var summary = BmsScoreDataSummary.FromLocalData(score, 3, null, 500);

            Assert.Multiple(() =>
            {
                Assert.That(summary.HasRecord, Is.True);
                Assert.That(summary.ExScore, Is.EqualTo(750));
                Assert.That(summary.MaxExScore, Is.EqualTo(1000));
                Assert.That(summary.ExRate, Is.EqualTo(0.75).Within(1e-9));
                Assert.That(summary.DjLevel, Is.EqualTo(BmsScoreRank.A));
                Assert.That(summary.MissCount, Is.EqualTo(20));
                Assert.That(summary.PlayCount, Is.EqualTo(3));
            });
        }

        [Test]
        public void TestScoreWithoutStatisticsFallsBackToTotalScoreAndOmitsMiss()
        {
            var score = new ScoreInfo { TotalScore = 400 };

            var summary = BmsScoreDataSummary.FromLocalData(score, 1, null, 500);

            Assert.Multiple(() =>
            {
                Assert.That(summary.ExScore, Is.EqualTo(400));
                Assert.That(summary.ExRate, Is.EqualTo(0.4).Within(1e-9));
                Assert.That(summary.DjLevel, Is.EqualTo(BmsScoreRank.D));
                Assert.That(summary.MissCount, Is.Null);
            });
        }

        [Test]
        public void TestLampRecordUsedOnlyWhenNoSavedScoreAndPlayCountOmitted()
        {
            var lamp = new BmsLampRecord(System.Guid.NewGuid(), BmsClearLamp.Normal, MissCount: 5, GreatCount: 100, GoodCount: 0, BadCount: 0, PerfectGreatCount: 395, TotalNotes: 500, UpdatedAtUnixMs: 0);

            var summary = BmsScoreDataSummary.FromLocalData(null, 0, lamp, 0);

            Assert.Multiple(() =>
            {
                Assert.That(summary.HasRecord, Is.True);
                Assert.That(summary.ExScore, Is.EqualTo(890));
                Assert.That(summary.MaxExScore, Is.EqualTo(1000));
                Assert.That(summary.DjLevel, Is.EqualTo(BmsScoreRank.AAA));
                Assert.That(summary.MissCount, Is.EqualTo(5));
                Assert.That(summary.PlayCount, Is.Null);
            });
        }

        [TestCase(0.0, BmsScoreRank.F)]
        [TestCase(2d / 9, BmsScoreRank.E)]
        [TestCase(3d / 9, BmsScoreRank.D)]
        [TestCase(4d / 9, BmsScoreRank.C)]
        [TestCase(5d / 9, BmsScoreRank.B)]
        [TestCase(6d / 9, BmsScoreRank.A)]
        [TestCase(7d / 9, BmsScoreRank.AA)]
        [TestCase(8d / 9, BmsScoreRank.AAA)]
        [TestCase(1.0, BmsScoreRank.AAA)]
        public void TestDjLevelThresholdsMatchBmsRankScheme(double rate, BmsScoreRank expected)
        {
            Assert.That(BmsScoreRankExtensions.FromExRate(rate), Is.EqualTo(expected));
        }
    }
}
