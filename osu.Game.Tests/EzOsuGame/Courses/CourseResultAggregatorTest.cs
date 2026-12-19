// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseResultAggregatorTest
    {
        private static readonly DateTimeOffset date = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.FromHours(8));

        private static CourseDefinition createDefinition(string contentHash = "hash") => new CourseDefinition
        {
            CourseId = Guid.Parse("33333333-3333-3333-3333-333333333333"),
            Name = "聚合卡组",
            ContentHash = contentHash,
        };

        private static CourseTrackResult track(int order, long totalScore, double endHealth, params (HitResult Result, int Count)[] statistics)
        {
            var stats = new Dictionary<HitResult, int>();

            foreach (var (result, count) in statistics)
                stats[result] = count;

            return new CourseTrackResult
            {
                Order = order,
                TotalScore = totalScore,
                EndHealth = endHealth,
                Statistics = stats,
                MaximumStatistics = new Dictionary<HitResult, int> { { HitResult.Perfect, 20 } },
            };
        }

        /// <summary>自定义 MaximumStatistics 的变体；传 <see langword="null"/> 表示存档缺 MaximumStatistics。</summary>
        private static CourseTrackResult trackWith(int order, long totalScore, double endHealth, (HitResult Result, int Count)[] statistics, (HitResult Result, int Count)[]? maximumStatistics)
        {
            var result = track(order, totalScore, endHealth, statistics);
            result.MaximumStatistics = new Dictionary<HitResult, int>();

            foreach (var (hitResult, count) in maximumStatistics ?? Array.Empty<(HitResult, int)>())
                result.MaximumStatistics[hitResult] = count;

            return result;
        }

        [Test]
        public void TotalScoreIsSumOfTrackScores()
        {
            var run = CourseResultAggregator.Aggregate(createDefinition(), new[]
            {
                track(1, 900_000, 1.0, (HitResult.Perfect, 10)),
                track(2, 450_000, 0.8, (HitResult.Great, 10)),
            }, date);

            Assert.That(run.Aggregate.TotalScore, Is.EqualTo(1_350_000));
            Assert.That(run.CourseId, Is.EqualTo(createDefinition().CourseId));
            Assert.That(run.CourseName, Is.EqualTo("聚合卡组"));
            Assert.That(run.ContentHash, Is.EqualTo("hash"));
        }

        [Test]
        public void FullPerfectReachesRankXWithAccuracyOne()
        {
            var run = CourseResultAggregator.Aggregate(createDefinition(), new[]
            {
                track(1, 1_000_000, 1.0, (HitResult.Perfect, 20)),
            }, date);

            Assert.That(run.Aggregate.OverallAccuracy, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(run.Aggregate.Rank, Is.EqualTo(ScoreRank.X));
        }

        [Test]
        public void GreatOnlyRunStillReachesRankX()
        {
            // Mania 的 300g 基础分 300，满分 305：全 Great 准度 ≈ 0.9836，但按 Mania 的 S→X 细分仍评 X。
            var run = CourseResultAggregator.Aggregate(createDefinition(), new[]
            {
                track(1, 1_000_000, 1.0, (HitResult.Great, 20)),
            }, date);

            Assert.That(run.Aggregate.OverallAccuracy, Is.EqualTo(300.0 / 305).Within(1e-9));
            Assert.That(run.Aggregate.Rank, Is.EqualTo(ScoreRank.X));
        }

        [Test]
        public void MixedJudgementsAreWeightedByObjectCount()
        {
            // 2 Perfect + 1 Meh + 1 Miss：分子 = 2*305 + 50 = 660，MaximumStatistics 对齐实际物量 4 → acc = 660 / (4*305)。
            var run = CourseResultAggregator.Aggregate(createDefinition(), new[]
            {
                trackWith(1, 100, 1.0,
                    new[] { (HitResult.Perfect, 2), (HitResult.Meh, 1), (HitResult.Miss, 1) },
                    new (HitResult, int)[] { (HitResult.Perfect, 4) }),
            }, date);

            Assert.That(run.Aggregate.OverallAccuracy, Is.EqualTo(660.0 / 1220).Within(1e-9));
            Assert.That(run.Aggregate.Rank, Is.EqualTo(ScoreRank.D));

            Assert.That(run.Aggregate.Statistics[HitResult.Perfect], Is.EqualTo(2));
            Assert.That(run.Aggregate.Statistics[HitResult.Meh], Is.EqualTo(1));
            Assert.That(run.Aggregate.Statistics[HitResult.Miss], Is.EqualTo(1));
            Assert.That(run.Aggregate.MaximumStatistics[HitResult.Perfect], Is.EqualTo(4));
        }

        [TestCase(19, 0, 1, ScoreRank.S)]    // 19*305 / 6100 = 0.95 整，有 Miss → S
        [TestCase(18, 1, 1, ScoreRank.A)]    // (18*305 + 100) / 6100 ≈ 0.9164
        [TestCase(16, 2, 2, ScoreRank.B)]    // (16*305 + 200) / 6100 ≈ 0.8328
        [TestCase(14, 2, 4, ScoreRank.C)]    // (14*305 + 200) / 6100 ≈ 0.7328
        [TestCase(2, 1, 17, ScoreRank.D)]    // (2*305 + 100) / 6100 ≈ 0.1164
        public void RankFollowsManiaThresholds(int perfectCount, int okCount, int missCount, ScoreRank expectedRank)
        {
            var statistics = new List<(HitResult, int)> { (HitResult.Perfect, perfectCount), (HitResult.Ok, okCount), (HitResult.Miss, missCount) };

            var run = CourseResultAggregator.Aggregate(createDefinition(), new[]
            {
                track(1, 0, 1.0, statistics.ToArray()),
            }, date);

            Assert.That(run.Aggregate.Rank, Is.EqualTo(expectedRank));
        }

        [Test]
        public void EndHealthComesFromLastTrackByOrder()
        {
            var run = CourseResultAggregator.Aggregate(createDefinition(), new[]
            {
                track(2, 100, 0.3, (HitResult.Perfect, 10)),
                track(1, 200, 0.7, (HitResult.Perfect, 10)),
            }, date);

            Assert.That(run.Aggregate.EndHealth, Is.EqualTo(0.3).Within(1e-9));
        }

        [Test]
        public void NonAccuracyJudgementsDoNotDragAccuracy()
        {
            // IgnoreHit / IgnoreMiss / Poor 不影响准确率：修前会进分母把准度拉到 660/990 ≈ 0.667（D），
            // 修后分母按 MaximumStatistics 只含 Perfect → acc = 1.0 → X。
            var run = CourseResultAggregator.Aggregate(createDefinition(), new[]
            {
                trackWith(1, 100, 1.0,
                    new[] { (HitResult.Perfect, 10), (HitResult.IgnoreHit, 5), (HitResult.IgnoreMiss, 3), (HitResult.Poor, 2) },
                    new (HitResult, int)[] { (HitResult.Perfect, 10), (HitResult.IgnoreHit, 5) }),
            }, date);

            Assert.That(run.Aggregate.OverallAccuracy, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(run.Aggregate.Rank, Is.EqualTo(ScoreRank.X));
        }

        [Test]
        public void TickDenominatorUsesMaximumStatistics()
        {
            // 分子 = 8*305 + 2*30 = 2500；分母 = 10*305 + 2*30 = 3110 → acc ≈ 0.8039 → B。
            var run = CourseResultAggregator.Aggregate(createDefinition(), new[]
            {
                trackWith(1, 100, 1.0,
                    new[] { (HitResult.Perfect, 8), (HitResult.LargeTickHit, 2) },
                    new (HitResult, int)[] { (HitResult.Perfect, 10), (HitResult.LargeTickHit, 2) }),
            }, date);

            Assert.That(run.Aggregate.OverallAccuracy, Is.EqualTo(2500.0 / 3110).Within(1e-9));
            Assert.That(run.Aggregate.Rank, Is.EqualTo(ScoreRank.B));
        }

        [Test]
        public void FallbackDenominatorWithoutMaximumStatistics()
        {
            // 无有效 MaximumStatistics：分母回退 = 10（仅准确率物量，IgnoreHit 不计）* 305 → acc = 1.0。
            var run = CourseResultAggregator.Aggregate(createDefinition(), new[]
            {
                trackWith(1, 100, 1.0,
                    new[] { (HitResult.Perfect, 10), (HitResult.IgnoreHit, 5) },
                    null),
            }, date);

            Assert.That(run.Aggregate.OverallAccuracy, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(run.Aggregate.Rank, Is.EqualTo(ScoreRank.X));
        }

        [Test]
        public void EmptyRunIsSafe()
        {
            var run = CourseResultAggregator.Aggregate(createDefinition(), Array.Empty<CourseTrackResult>(), date);

            Assert.That(run.Aggregate.TotalScore, Is.EqualTo(0));
            Assert.That(run.Aggregate.OverallAccuracy, Is.EqualTo(0));
            Assert.That(run.Aggregate.Rank, Is.EqualTo(ScoreRank.D));
            Assert.That(run.Aggregate.EndHealth, Is.EqualTo(0));
        }
    }
}
