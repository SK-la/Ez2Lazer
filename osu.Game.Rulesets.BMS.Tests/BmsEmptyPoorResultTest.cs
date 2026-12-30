// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsEmptyPoorResultTest
    {
        [TestCase(EzEnumJudgeMode.LR2_HD, false, false, false)]
        [TestCase(EzEnumJudgeMode.LR2_HD, true, false, false)]
        [TestCase(EzEnumJudgeMode.LR2_HD, true, true, true)]
        [TestCase(EzEnumJudgeMode.IIDX_HD, false, false, false)]
        [TestCase(EzEnumJudgeMode.IIDX_HD, true, false, true)]
        [TestCase(EzEnumJudgeMode.IIDX_HD, true, true, true)]
        [TestCase(EzEnumJudgeMode.Lazer, true, true, false)]
        public void TestEmptyPoorFallbackFollowsJudgeMode(EzEnumJudgeMode judgeMode, bool enabled, bool hasEarlyCandidate, bool expected)
        {
            Assert.That(BmsJudgeModeJudgement.CanEmitEmptyPoorFallback(judgeMode, enabled, hasEarlyCandidate), Is.EqualTo(expected));
        }

        [TestCase(-1000, false)]
        [TestCase(-999.9, true)]
        [TestCase(-200, false)]
        [TestCase(-200.1, true)]
        public void TestLr2EarlyPoorCandidateWindow(double timeOffset, bool expected)
        {
            var windows = new BmsHitWindows(100, longNoteEnd: false);
            Assert.That(BmsJudgeModeJudgement.IsEarlyEmptyPoorCandidate(windows, timeOffset), Is.EqualTo(expected));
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
