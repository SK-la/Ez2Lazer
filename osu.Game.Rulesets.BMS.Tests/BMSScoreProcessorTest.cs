// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BMSScoreProcessorTest
    {
        [Test]
        public void TestTotalScoreAccumulatesBaseResultScores()
        {
            var scoreProcessor = new BMSScoreProcessor();

            applyResult(scoreProcessor, HitResult.Perfect);
            Assert.That(scoreProcessor.TotalScoreWithoutMods.Value, Is.EqualTo(2));
            Assert.That(scoreProcessor.TotalScore.Value, Is.EqualTo(2));

            applyResult(scoreProcessor, HitResult.Great);
            Assert.That(scoreProcessor.TotalScoreWithoutMods.Value, Is.EqualTo(3));
            Assert.That(scoreProcessor.TotalScore.Value, Is.EqualTo(3));

            applyResult(scoreProcessor, HitResult.Miss);
            Assert.That(scoreProcessor.TotalScoreWithoutMods.Value, Is.EqualTo(3));
            Assert.That(scoreProcessor.TotalScore.Value, Is.EqualTo(3));
        }

        [Test]
        public void TestTheoreticalPerfectScoreUsesRawBaseScores()
        {
            var scoreProcessor = new BMSScoreProcessor();

            applyResult(scoreProcessor, HitResult.Perfect);
            applyResult(scoreProcessor, HitResult.Great);
            applyResult(scoreProcessor, HitResult.Miss);

            Assert.That(scoreProcessor.GetTheoreticalPerfectJudgedDisplayScore(), Is.EqualTo(6));
        }

        private static void applyResult(BMSScoreProcessor scoreProcessor, HitResult result)
        {
            scoreProcessor.ApplyResult(new JudgementResult(new HitObject(), new Judgement())
            {
                Type = result
            });
        }
    }
}
