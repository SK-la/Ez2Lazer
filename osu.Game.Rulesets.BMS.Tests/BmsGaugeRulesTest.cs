// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsGaugeRulesTest
    {
        [Test]
        public void TestLR2InitialHealthAndClearBorder()
        {
            Assert.That(BmsGaugeRules.INITIAL_HEALTH, Is.EqualTo(0.2));
            Assert.That(BmsGaugeRules.MINIMUM_HEALTH, Is.EqualTo(0.02));
            Assert.That(BmsGaugeRules.IsCleared(0.8), Is.True);
            Assert.That(BmsGaugeRules.IsCleared(0.7999), Is.False);
            Assert.That(BmsGaugeRules.IsCleared(0), Is.False);
        }

        [Test]
        public void TestNormalGaugeJudgementChanges()
        {
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Perfect, 0.2, 200, 100), Is.EqualTo(0.02).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Good, 0.2, 200, 100), Is.EqualTo(0.01).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Meh, 0.2, 200, 100), Is.EqualTo(-0.04).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Miss, 0.2, 200, 100), Is.EqualTo(-0.06).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Poor, 0.2, 200, 100), Is.EqualTo(-0.02).Within(1e-10));
        }

        [Test]
        public void TestEasyGaugeJudgementChanges()
        {
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Easy, HitResult.Perfect, 0.2, 100, 100), Is.EqualTo(0.012).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Easy, HitResult.Meh, 0.2, 100, 100), Is.EqualTo(-0.032).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Easy, HitResult.Miss, 0.2, 100, 100), Is.EqualTo(-0.048).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Easy, HitResult.Poor, 0.2, 100, 100), Is.EqualTo(-0.016).Within(1e-10));
        }

        [Test]
        public void TestGaugeMinimumAllowsRecoveryWithoutFailing()
        {
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Miss, 0.02, 100, 100), Is.Zero);
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Perfect, 0.02, 100, 100), Is.EqualTo(0.01).Within(1e-10));
        }

        [Test]
        public void TestProcessorUsesInitialGaugeAndCannotFailAtMinimum()
        {
            var processor = new BMSNoFailHealthProcessor(0);
            processor.ApplyBeatmap(new BMSBeatmap());

            Assert.That(processor.Health.Value, Is.EqualTo(BmsGaugeRules.INITIAL_HEALTH));

            var miss = new JudgementResult(new BMSNote(), new Judgement())
            {
                Type = HitResult.Miss,
            };

            for (int i = 0; i < 10; i++)
                processor.ApplyResult(miss);

            Assert.That(processor.Health.Value, Is.EqualTo(BmsGaugeRules.MINIMUM_HEALTH));
            Assert.That(processor.HasFailed, Is.False);
        }

        [Test]
        public void TestDefaultTotalUsesLR2FormulaAndExplicitTotalIsPreserved()
        {
            Assert.That(BmsGaugeRules.ResolveTotal(100, false, 100), Is.EqualTo(176));
            Assert.That(BmsGaugeRules.ResolveTotal(250, true, 100), Is.EqualTo(250));
        }

        [Test]
        public void TestConvertedBeatmapPreservesExplicitTotalForGaugeScaling()
        {
            var source = new BMSBeatmap
            {
                Total = 100,
                HasExplicitTotal = true,
            };
            source.HitObjects.Add(new BMSNote { Column = 0 });
            source.HitObjects.Add(new BMSNote { Column = 1 });

            var converted = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(source);
            var processor = new BMSNoFailHealthProcessor(0);
            processor.ApplyBeatmap(converted);
            processor.ApplyResult(new JudgementResult(converted.HitObjects[0], new Judgement())
            {
                Type = HitResult.Perfect,
            });

            Assert.That(processor.Health.Value, Is.EqualTo(0.7).Within(1e-10));
        }
    }
}
