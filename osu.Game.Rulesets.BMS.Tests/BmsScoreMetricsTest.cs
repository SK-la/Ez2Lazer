// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsScoreMetricsTest
    {
        [Test]
        public void TestMetricsUseJudgementStatistics()
        {
            var statistics = new Dictionary<HitResult, int>
            {
                [HitResult.Perfect] = 10,
                [HitResult.Great] = 2,
                [HitResult.Miss] = 3,
                [HitResult.Poor] = 5,
            };

            Assert.That(BmsScoreMetrics.GetCount(statistics, HitResult.Ok), Is.Zero);
            Assert.That(BmsScoreMetrics.ComputeExScore(statistics), Is.EqualTo(22));
            Assert.That(BmsScoreMetrics.ComputeBp(statistics), Is.EqualTo(8));
            Assert.That(BmsScoreMetrics.ComputeJudgedNotes(statistics), Is.EqualTo(15));
            Assert.That(BmsScoreMetrics.ComputeMaxExScore(100, statistics), Is.EqualTo(200));
            Assert.That(BmsScoreMetrics.ComputeMaxExScore(0, statistics), Is.EqualTo(30));
            Assert.That(BmsScoreMetrics.ComputeExScoreRate(statistics), Is.EqualTo(22.0 / 30));
        }
    }
}
