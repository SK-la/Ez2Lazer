// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mania.EzMania.Statistics;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Mania.Tests.EzMania.Statistics
{
    [TestFixture]
    public class EzManiaColumnAccuracyTest
    {
        [Test]
        public void TestAccuracyUsesScoreJudgeMode()
        {
            var hitEvents = new[]
            {
                createHitEvent(new Note(), HitResult.Great)
            };

            Assert.That(
                EzManiaScoreHitResultCountGraph.CalculateColumnAccuracy(hitEvents, EzEnumJudgeMode.Lazer),
                Is.EqualTo(300d / 305).Within(0.000001));

            Assert.That(
                EzManiaScoreHitResultCountGraph.CalculateColumnAccuracy(hitEvents, EzEnumJudgeMode.StableClassic),
                Is.EqualTo(1));
        }

        [Test]
        public void TestMaximumJudgementContributesToLazerDenominator()
        {
            var hitEvents = new[]
            {
                createHitEvent(new HeadNote(), HitResult.IgnoreHit),
                createHitEvent(new Note(), HitResult.Great)
            };

            Assert.That(
                EzManiaScoreHitResultCountGraph.CalculateColumnAccuracy(hitEvents, EzEnumJudgeMode.Lazer),
                Is.EqualTo(300d / (305 * 2)).Within(0.000001));
        }

        [Test]
        public void TestStableClassicIncludesLongNoteTailAsSingleAccuracySlot()
        {
            var hitEvents = new[]
            {
                createHitEvent(new Note(), HitResult.Miss),
                createHitEvent(new HeadNote(), HitResult.IgnoreHit),
                createHitEvent(new TailNote(), HitResult.Great)
            };

            Assert.That(
                EzManiaScoreHitResultCountGraph.CalculateColumnAccuracy(hitEvents, EzEnumJudgeMode.StableClassic),
                Is.EqualTo(0.5));
        }

        [Test]
        public void TestNoAccuracyJudgementsReturnsNull()
        {
            var ignoredNote = new Note();
            ignoredNote.SetJudgement(new IgnoreJudgement());

            Assert.That(
                EzManiaScoreHitResultCountGraph.CalculateColumnAccuracy(
                    new[] { createHitEvent(ignoredNote, HitResult.IgnoreHit) },
                    EzEnumJudgeMode.Lazer),
                Is.Null);
        }

        private static HitEvent createHitEvent(ManiaHitObject hitObject, HitResult result)
            => new HitEvent(0, 1, result, hitObject, null, null);
    }
}
