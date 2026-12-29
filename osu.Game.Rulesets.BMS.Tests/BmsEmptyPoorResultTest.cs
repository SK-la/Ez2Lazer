// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsEmptyPoorResultTest
    {
        [TestCase(false, false, false)]
        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        [TestCase(true, true, true)]
        public void TestEmptyPoorRequiresEnabledModeAndAnEarlyWindowCandidate(bool enabled, bool hasCandidate, bool expected)
        {
            Assert.That(BmsLr2LongNoteRules.CanEmitEmptyPoor(enabled, hasCandidate), Is.EqualTo(expected));
        }

        [Test]
        public void TestEmptyPoorIsScoredWithoutAddingAnAccuracyJudgement()
        {
            var scoreProcessor = new BMSScoreProcessor();
            var healthProcessor = new BMSNoFailHealthProcessor(0);
            var beatmap = new BMSBeatmap();
            scoreProcessor.ApplyBeatmap(beatmap);
            healthProcessor.ApplyBeatmap(beatmap);

            int accuracyJudgementsBefore = scoreProcessor.GetScoreProcessorStatistics().AccuracyJudgementCount;

            BmsEmptyPoorResult.Apply(scoreProcessor, healthProcessor, 1000, 1);

            Assert.That(scoreProcessor.Statistics[HitResult.Poor], Is.EqualTo(1));
            Assert.That(scoreProcessor.HitEvents, Has.Count.EqualTo(1));
            Assert.That(scoreProcessor.HitEvents[0].HitObject, Is.InstanceOf<BmsEmptyPoorHitObject>());
            Assert.That(scoreProcessor.JudgedHits, Is.Zero);
            Assert.That(scoreProcessor.GetScoreProcessorStatistics().AccuracyJudgementCount, Is.EqualTo(accuracyJudgementsBefore));
            Assert.That(healthProcessor.Health.Value, Is.EqualTo(0.14).Within(1e-10));
        }
    }
}
