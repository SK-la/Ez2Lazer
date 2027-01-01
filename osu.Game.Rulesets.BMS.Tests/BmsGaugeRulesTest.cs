// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Configuration;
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
        private static readonly HitResult[] mapping_results =
        {
            HitResult.Perfect,
            HitResult.Great,
            HitResult.Good,
            HitResult.Meh,
            HitResult.Poor,
            HitResult.Miss,
        };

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
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Great, 0.2, 200, 100), Is.EqualTo(0.02).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Good, 0.2, 200, 100), Is.EqualTo(0.01).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Meh, 0.2, 200, 100), Is.EqualTo(-0.04).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Poor, 0.2, 200, 100), Is.EqualTo(-0.06).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Miss, 0.2, 200, 100), Is.EqualTo(-0.02).Within(1e-10));
        }

        [Test]
        public void TestEasyGaugeJudgementChanges()
        {
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Easy, HitResult.Perfect, 0.2, 100, 100), Is.EqualTo(0.012).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Easy, HitResult.Meh, 0.2, 100, 100), Is.EqualTo(-0.032).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Easy, HitResult.Poor, 0.2, 100, 100), Is.EqualTo(-0.048).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Easy, HitResult.Miss, 0.2, 100, 100), Is.EqualTo(-0.016).Within(1e-10));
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

        [Test]
        public void TestConvertedBeatmapPreservesChartMode()
        {
            var source = new BMSBeatmap
            {
                Mode = BmsMode.PMS,
                TotalColumns = 9,
                Total = 100,
                HasExplicitTotal = true,
            };
            source.HitObjects.Add(new BMSNote { Column = 0 });

            var converted = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(source);
            Assert.That(converted, Is.TypeOf<BmsManiaBeatmap>());
            Assert.That(((BmsManiaBeatmap)converted).Mode, Is.EqualTo(BmsMode.PMS));
        }

        [Test]
        public void TestLR2GaugeBoundsAndThresholds()
        {
            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.Easy), Is.EqualTo(0.2));
            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.Normal), Is.EqualTo(0.2));
            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.Hard), Is.EqualTo(1.0));
            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.ExHard), Is.EqualTo(1.0));
            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.Class), Is.EqualTo(1.0));
            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.ExClass), Is.EqualTo(1.0));
            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.ExHardClass), Is.EqualTo(1.0));

            Assert.That(BmsGaugeRules.GetMinimumHealth(Lr2GaugeType.Easy), Is.EqualTo(0.02));
            Assert.That(BmsGaugeRules.GetMinimumHealth(Lr2GaugeType.Normal), Is.EqualTo(0.02));
            Assert.That(BmsGaugeRules.GetMinimumHealth(Lr2GaugeType.Hard), Is.Zero);
            Assert.That(BmsGaugeRules.GetMinimumHealth(Lr2GaugeType.ExHardClass), Is.Zero);

            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.Easy), Is.Zero);
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.Normal), Is.Zero);
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.AssistEasy), Is.Zero);
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.Hard), Is.EqualTo(0.02));
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.ExHard), Is.EqualTo(0.02));
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.Hazard), Is.EqualTo(0.02));
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.Class), Is.EqualTo(0.02));
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.ExClass), Is.EqualTo(0.02));
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.ExHardClass), Is.EqualTo(0.02));

            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.Easy), Is.EqualTo(0.8));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.Normal), Is.EqualTo(0.8));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.Hard), Is.Zero);
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.Hazard), Is.Zero);
            Assert.That(BmsGaugeRules.IsSurvivalGauge(BmsGaugeType.FullCombo), Is.True);
            Assert.That(BmsGaugeRules.IsCleared(BmsGaugeType.FullCombo, 0.02), Is.True);

            Assert.That(BmsGaugeRules.IsCleared(Lr2GaugeType.Easy, 0.8, false), Is.True);
            Assert.That(BmsGaugeRules.IsCleared(Lr2GaugeType.Normal, 0.7999, false), Is.False);
            Assert.That(BmsGaugeRules.IsCleared(Lr2GaugeType.Hard, 0.9, false), Is.True);
            Assert.That(BmsGaugeRules.IsCleared(Lr2GaugeType.Hard, 0.9, true), Is.False);
            Assert.That(BmsGaugeRules.IsCleared(Lr2GaugeType.Class, 0, true), Is.False);
        }

        [Test]
        public void TestLR2DamageMultiplier()
        {
            // fix1 = 10 / clamp(floor(165 / 16) - 5, 1, 10) = 2
            // fix2 = 4 + (125 - 100) / 65 = 4.384615...
            Assert.That(BmsGaugeRules.GetDamageMultiplier(165, 100), Is.EqualTo(4 + 25 / 65.0).Within(1e-12));

            // fix1 = clamp(floor(400 / 16) - 5, 1, 10) = 10 -> 1; fix2 for N >= 1000 is 1.
            Assert.That(BmsGaugeRules.GetDamageMultiplier(400, 1000), Is.EqualTo(1));

            // Very low TOTAL: fix1 hits its cap of 10.
            Assert.That(BmsGaugeRules.GetDamageMultiplier(0, 1000), Is.EqualTo(10));

            // Piecewise fix2 boundaries.
            Assert.That(BmsGaugeRules.GetDamageMultiplier(400, 20), Is.EqualTo(10));
            Assert.That(BmsGaugeRules.GetDamageMultiplier(400, 29), Is.EqualTo(8 + 0.2 * 1).Within(1e-12));
            Assert.That(BmsGaugeRules.GetDamageMultiplier(400, 30), Is.EqualTo(5 + 0.2 * 30 / 3).Within(1e-12));
            Assert.That(BmsGaugeRules.GetDamageMultiplier(400, 60), Is.EqualTo(5).Within(1e-12));
            Assert.That(BmsGaugeRules.GetDamageMultiplier(400, 125), Is.EqualTo(4).Within(1e-12));
            Assert.That(BmsGaugeRules.GetDamageMultiplier(400, 250), Is.EqualTo(3).Within(1e-12));
            Assert.That(BmsGaugeRules.GetDamageMultiplier(400, 500), Is.EqualTo(2).Within(1e-12));
            Assert.That(BmsGaugeRules.GetDamageMultiplier(400, 999), Is.EqualTo(1 + 0.002).Within(1e-12));
            Assert.That(BmsGaugeRules.GetDamageMultiplier(400, 1000), Is.EqualTo(1));
        }

        [Test]
        public void TestLr2GaugeSlotsMatchTheReferenceTable()
        {
            double[][] values =
            {
                new[] { 1.2, 1.2, 0.6, -3.2, -4.8, -1.6 },
                new[] { 1.2, 1.2, 0.6, -3.2, -4.8, -1.6 },
                new[] { 1.0, 1.0, 0.5, -4.0, -6.0, -2.0 },
                new[] { 0.1, 0.1, 0.05, -6.0, -10.0, -2.0 },
                new[] { 0.1, 0.1, 0.05, -12.0, -20.0, -2.0 },
                new[] { 0.15, 0.06, 0.0, -100.0, -100.0, -10.0 },
                new[] { 0.10, 0.10, 0.05, -2.0, -3.0, -2.0 },
                new[] { 0.10, 0.10, 0.05, -6.0, -10.0, -2.0 },
                new[] { 0.10, 0.10, 0.05, -12.0, -20.0, -2.0 },
            };

            for (int gaugeIndex = 0; gaugeIndex < values.Length; gaugeIndex++)
            {
                Lr2GaugeType gauge = (Lr2GaugeType)gaugeIndex;

                for (int resultIndex = 0; resultIndex < mapping_results.Length; resultIndex++)
                {
                    double expected = values[gaugeIndex][resultIndex] / 100;
                    double actual = BmsGaugeRules.GetRawHealthChange(gauge, mapping_results[resultIndex], 0.5, 1000, 1000);
                    Assert.That(actual, Is.EqualTo(expected).Within(1e-10), $"{gauge}, {mapping_results[resultIndex]}");
                }
            }

            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.AssistEasy), Is.EqualTo(0.2));
            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.Normal), Is.EqualTo(0.2));
            Assert.That(BmsGaugeRules.GetMinimumHealth(Lr2GaugeType.Normal), Is.EqualTo(0.02));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.AssistEasy), Is.EqualTo(0.6));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.Easy), Is.EqualTo(0.8));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.Hard), Is.Zero);
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.Hard), Is.EqualTo(0.02));
        }

        [TestCase(BmsMode.Beat5K, 6)]
        [TestCase(BmsMode.SP, 8)]
        [TestCase(BmsMode.Beat10K, 12)]
        [TestCase(BmsMode.DP, 16)]
        [TestCase(BmsMode.PMS, 9)]
        [TestCase(BmsMode.SP, 24)]
        public void TestProcessorUsesLr2GaugeRulesForEveryChartMode(BmsMode mode, int totalColumns)
        {
            var beatmap = new BMSBeatmap
            {
                Mode = mode,
                TotalColumns = totalColumns,
                Total = 100,
                HasExplicitTotal = true,
            };

            for (int i = 0; i < 100; i++)
                beatmap.HitObjects.Add(new BMSNote { StartTime = i * 100 });

            var processor = new BMSNoFailHealthProcessor(0, BmsGaugeType.Normal);
            processor.ApplyBeatmap(beatmap);
            Assert.That(processor.Health.Value, Is.EqualTo(0.2).Within(1e-10));

            processor.ApplyResult(new JudgementResult(beatmap.HitObjects[0], new Judgement())
            {
                Type = HitResult.Perfect,
            });

            Assert.That(processor.Health.Value, Is.EqualTo(0.21).Within(1e-10));
        }

        [Test]
        public void TestLr2JudgementSlotsForLongNoteOutcomes()
        {
            Assert.That(BmsLr2LongNoteRules.EvaluateHeadMiss(), Is.EqualTo(HitResult.Miss));
            Assert.That(BmsLr2LongNoteRules.EvaluateHeadPress(new BmsHitWindows(75, false), -300).HeadResult, Is.EqualTo(HitResult.Poor));
            Assert.That(BmsLr2LongNoteRules.EvaluateRelease(new BmsHitWindows(75, true), HitResult.Perfect, -300), Is.EqualTo(HitResult.Meh));

            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Normal, HitResult.Meh, 1, 400, 1000), Is.EqualTo(-0.04).Within(1e-10));
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Normal, HitResult.Poor, 1, 400, 1000), Is.EqualTo(-0.06).Within(1e-10));
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Normal, HitResult.Miss, 1, 400, 1000), Is.EqualTo(-0.02).Within(1e-10));
        }

        [Test]
        public void TestLR2HardExHardDamageAndGuts()
        {
            // LR2 Hard uses MODIFY_DAMAGE and the table's base BAD amount.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Meh, 1.0, 400, 1000), Is.EqualTo(-0.06).Within(1e-10));

            // Guts only reduces damage below the LR2 low-health threshold.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Meh, 0.5, 400, 1000), Is.EqualTo(-0.06).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Meh, 0.4, 400, 1000), Is.EqualTo(-0.06).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Meh, 0.31, 400, 1000), Is.EqualTo(-0.06 * 0.6).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Good, 0.31, 400, 1000), Is.EqualTo(0.0005).Within(1e-10));

            // Ex-Hard uses its own damage value and no guts.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHard, HitResult.Meh, 1.0, 400, 1000), Is.EqualTo(-0.12).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHard, HitResult.Meh, 0.31, 400, 1000), Is.EqualTo(-0.12).Within(1e-10));

            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHard, HitResult.Meh, 1.0, 165, 100), Is.EqualTo(-0.12 * (4 + 25 / 65.0)).Within(1e-10));
        }

        [TestCase(BmsGaugeType.Hard, -0.06)]
        [TestCase(BmsGaugeType.Class, -0.02)]
        [TestCase(BmsGaugeType.ExClass, -0.06)]
        public void TestLR2GutsThresholdsByGauge(BmsGaugeType gauge, double baseDamage)
        {
            double belowThreshold = BmsGaugeRules.GetHealthIncrease(gauge, HitResult.Meh, 0.31999, 400, 1000);
            double atThreshold = BmsGaugeRules.GetHealthIncrease(gauge, HitResult.Meh, 0.32, 400, 1000);

            Assert.That(belowThreshold, Is.EqualTo(baseDamage * 0.6).Within(1e-10));
            Assert.That(atThreshold, Is.EqualTo(baseDamage).Within(1e-10));
        }

        [Test]
        public void TestLR2SurvivalZeroFailureAndRecoveryLock()
        {
            // Survival gauges fail when the clamped value falls below 2%.
            var death = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.ExHard, HitResult.Meh, 0.09, 400, 1000);
            Assert.That(death.Health, Is.Zero);
            Assert.That(death.Failed, Is.True);

            // The exact 2% threshold survives, while any value below it fails.
            var survive = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.ExHard, HitResult.Meh, 0.14, 400, 1000);
            Assert.That(survive.Health, Is.EqualTo(0.02).Within(1e-10));
            Assert.That(survive.Failed, Is.False);

            var belowThreshold = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.ExHard, HitResult.Meh, 0.139999, 400, 1000);
            Assert.That(belowThreshold.Health, Is.Zero);
            Assert.That(belowThreshold.Failed, Is.True);

            // Raw delta and final health change stay equal while health remains positive.
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.ExHard, HitResult.Meh, 0.14, 400, 1000), Is.EqualTo(-0.12).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHard, HitResult.Meh, 0.14, 400, 1000), Is.EqualTo(-0.12).Within(1e-10));

            // Once at zero, recovery is blocked.
            var locked = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.Hard, HitResult.Perfect, 0, 400, 1000);
            Assert.That(locked.Health, Is.Zero);
            Assert.That(locked.Failed, Is.True);

            // Easy / Normal clamp at their 2% minimum and never fail.
            var normal = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.Normal, HitResult.Miss, 0.03, 400, 1000);
            Assert.That(normal.Health, Is.EqualTo(0.02).Within(1e-10));
            Assert.That(normal.Failed, Is.False);
        }

        [Test]
        public void TestLR2CourseGaugeParameters()
        {
            // Course gauges use fixed values: no TOTAL scaling on recovery.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Class, HitResult.Perfect, 0.5, 400, 1000), Is.EqualTo(0.001).Within(1e-10));

            // Course gauges have no MODIFY_DAMAGE scaling, even when the D multiplier would be > 1.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExClass, HitResult.Meh, 1.0, 165, 100), Is.EqualTo(-0.06).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHardClass, HitResult.Meh, 1.0, 165, 100), Is.EqualTo(-0.12).Within(1e-10));

            // Class / ExClass apply the LR2 low-health Guts reduction; ExHardClass has no Guts.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Class, HitResult.Meh, 0.24, 400, 1000), Is.EqualTo(-0.02 * 0.6).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExClass, HitResult.Meh, 0.14, 400, 1000), Is.EqualTo(-0.06 * 0.6).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHardClass, HitResult.Meh, 0.31, 400, 1000), Is.EqualTo(-0.12).Within(1e-10));

            // Course gauges fail when damage clamps the gauge to zero.
            var death = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.Class, HitResult.Meh, 0.005, 400, 1000);
            Assert.That(death.Health, Is.Zero);
            Assert.That(death.Failed, Is.True);
        }

        [Test]
        public void TestManiaHealthModeDoesNotSelectTheBmsGauge()
        {
            var processor = new BMSNoFailHealthProcessor(0);
            processor.ApplyBeatmap(new BMSBeatmap());
            processor.ApplyHealthMode(EzEnumHealthMode.LR2_HD);

            Assert.That(processor.GaugeType, Is.EqualTo(BmsGaugeType.Normal));
            Assert.That(processor.BmsMode, Is.EqualTo(BmsPlayMode.LR2));
            Assert.That(processor.Health.Value, Is.EqualTo(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.Normal)));

            var easyProcessor = new BMSNoFailHealthProcessor(0, BmsGaugeType.Easy);
            easyProcessor.ApplyBeatmap(new BMSBeatmap());
            easyProcessor.ApplyHealthMode(EzEnumHealthMode.LR2_HD);

            Assert.That(easyProcessor.GaugeType, Is.EqualTo(BmsGaugeType.Easy));
            Assert.That(easyProcessor.Health.Value, Is.EqualTo(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.Easy)));
        }

        [Test]
        public void TestBmsModeSelectsGaugeRules()
        {
            var processor = new BMSNoFailHealthProcessor(0);
            processor.ApplyBeatmap(new BMSBeatmap());
            processor.ApplyBmsMode(BmsPlayMode.IIDX);

            Assert.That(processor.BmsMode, Is.EqualTo(BmsPlayMode.IIDX));
            Assert.That(processor.GaugeType, Is.EqualTo(BmsGaugeType.Normal));
            Assert.That(processor.Health.Value, Is.EqualTo(BmsIidxGaugeRules.GetInitialHealth(IidxGaugeType.Normal)).Within(1e-10));

            processor.ApplyBmsMode(BmsPlayMode.LR2);
            Assert.That(processor.Health.Value, Is.EqualTo(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.Normal)).Within(1e-10));
        }

        [TestCase(BmsPlayMode.LR2)]
        [TestCase(BmsPlayMode.IIDX)]
        public void TestSurvivalDeathThresholdFollowsSelectedMode(BmsPlayMode mode)
        {
            var processor = new BMSNoFailHealthProcessor(0, BmsGaugeType.Hard);
            processor.ApplyBeatmap(new BMSBeatmap());
            processor.ApplyBmsMode(mode);

            Assert.That(processor.DeathThreshold, Is.EqualTo(0.02));
        }

        [TestCase(BmsGaugeType.Hard)]
        [TestCase(BmsGaugeType.ExHard)]
        public void TestBmsGaugeTypeUsesTheMatchingLr2Gauge(BmsGaugeType gauge)
        {
            Lr2GaugeType expected = gauge switch
            {
                BmsGaugeType.Hard => Lr2GaugeType.Hard,
                BmsGaugeType.ExHard => Lr2GaugeType.ExHard,
                _ => throw new ArgumentOutOfRangeException(nameof(gauge), gauge, null),
            };

            Assert.That(BmsGaugeRules.GetInitialHealth(gauge), Is.EqualTo(BmsGaugeRules.GetInitialHealth(expected)));
            Assert.That(BmsGaugeRules.GetMinimumHealth(gauge), Is.EqualTo(BmsGaugeRules.GetMinimumHealth(expected)));
            Assert.That(BmsGaugeRules.IsCleared(gauge, 0.5), Is.EqualTo(BmsGaugeRules.IsCleared(expected, 0.5, false)));

            foreach (HitResult result in mapping_results)
            {
                Assert.That(
                    BmsGaugeRules.GetHealthIncrease(gauge, result, 0.5, 400, 1000),
                    Is.EqualTo(BmsGaugeRules.GetHealthIncrease(expected, result, 0.5, 400, 1000)).Within(1e-10),
                    $"{gauge} mapping for {result}");
            }
        }

        [TestCase(BmsGaugeType.PNormal)]
        [TestCase(BmsGaugeType.PHard)]
        [TestCase(BmsGaugeType.PExHard)]
        public void TestBeatorajaPGaugesAreNotHandledAsLr2Gauges(BmsGaugeType gauge)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => BmsGaugeRules.IsSurvivalGauge(gauge));
        }

        [TestCase(BmsGaugeSelection.Easy, BmsGaugeType.Easy)]
        [TestCase(BmsGaugeSelection.Normal, BmsGaugeType.Normal)]
        [TestCase(BmsGaugeSelection.Hard, BmsGaugeType.Hard)]
        [TestCase(BmsGaugeSelection.ExHard, BmsGaugeType.ExHard)]
        [TestCase(BmsGaugeSelection.LightAssistEasy, BmsGaugeType.LightAssistEasy)]
        [TestCase(BmsGaugeSelection.Hazard, BmsGaugeType.FullCombo)]
        [TestCase(BmsGaugeSelection.Class, BmsGaugeType.Class)]
        [TestCase(BmsGaugeSelection.ExClass, BmsGaugeType.ExClass)]
        [TestCase(BmsGaugeSelection.ExHardClass, BmsGaugeType.ExHardClass)]
        public void TestConfiguredGaugeSelectionAppliesToHealthProcessor(BmsGaugeSelection selection, BmsGaugeType expected)
        {
            var config = new BMSRulesetConfigManager(null, new BMSRuleset().RulesetInfo);

            try
            {
                config.SetValue(BMSRulesetSetting.BmsGaugeSelection, selection);

                var processor = new BMSNoFailHealthProcessor(0);
                processor.ApplyBeatmap(new BMSBeatmap());
                processor.ApplyEzGameplayEnvironment();

                Assert.That(processor.GaugeType, Is.EqualTo(expected));
                Assert.That(processor.Health.Value, Is.EqualTo(BmsGaugeRules.GetInitialHealth(expected)).Within(1e-10));
            }
            finally
            {
                config.SetValue(BMSRulesetSetting.BmsGaugeSelection, BmsGaugeSelection.Normal);
            }
        }

        [TestCase(BmsGaugeType.Hard)]
        [TestCase(BmsGaugeType.ExHard)]
        [TestCase(BmsGaugeType.FullCombo)]
        public void TestSurvivalGaugeTriggersFailureWhenDroppedBelowDeathThreshold(BmsGaugeType gauge)
        {
            var beatmap = new BMSBeatmap { Total = 300, HasExplicitTotal = true };
            for (int i = 0; i < 100; i++)
                beatmap.HitObjects.Add(new BMSNote { StartTime = i * 100 });

            var processor = new BMSNoFailHealthProcessor(0, gauge);
            processor.ApplyBeatmap(beatmap);

            bool failedEventFired = false;
            processor.Failed += () =>
            {
                failedEventFired = true;
                return true;
            };

            for (int i = 0; i < 30 && !processor.HasFailed; i++)
            {
                var hit = new JudgementResult(beatmap.HitObjects[i], new Judgement()) { Type = HitResult.Poor };
                processor.ApplyResult(hit);
            }

            Assert.That(processor.HasGaugeFailed, Is.True);
            Assert.That(processor.HasFailed, Is.True);
            Assert.That(failedEventFired, Is.True);
            Assert.That(processor.Health.Value, Is.EqualTo(0));
            Assert.That(processor.IsCleared, Is.False);
        }

        [Test]
        public void TestHazardGaugeClearsAfterSurvivalAndFailsAtZero()
        {
            var beatmap = new BMSBeatmap { Total = 400, HasExplicitTotal = true };
            beatmap.HitObjects.Add(new BMSNote { StartTime = 0 });
            beatmap.HitObjects.Add(new BMSNote { StartTime = 100 });

            var processor = new BMSNoFailHealthProcessor(0, BmsGaugeType.FullCombo);
            processor.ApplyBeatmap(beatmap);
            processor.ApplyResult(new JudgementResult(beatmap.HitObjects[0], new Judgement())
            {
                Type = HitResult.Miss,
            });

            Assert.That(processor.Health.Value, Is.EqualTo(0.9).Within(1e-10));
            Assert.That(processor.IsCleared, Is.True);

            processor.ApplyResult(new JudgementResult(beatmap.HitObjects[1], new Judgement())
            {
                Type = HitResult.Poor,
            });

            Assert.That(processor.Health.Value, Is.Zero);
            Assert.That(processor.HasGaugeFailed, Is.True);
            Assert.That(processor.IsCleared, Is.False);
        }

        [TestCase(BmsGaugeType.Easy)]
        [TestCase(BmsGaugeType.Normal)]
        public void TestGrooveGaugeFloorsAtTwoPercentAndDoesNotFailMidSong(BmsGaugeType gauge)
        {
            var beatmap = new BMSBeatmap { Total = 300, HasExplicitTotal = true };
            for (int i = 0; i < 50; i++)
                beatmap.HitObjects.Add(new BMSNote { StartTime = i * 100 });

            var processor = new BMSNoFailHealthProcessor(0, gauge);
            processor.ApplyBeatmap(beatmap);

            bool failedEventFired = false;
            processor.Failed += () =>
            {
                failedEventFired = true;
                return true;
            };

            for (int i = 0; i < 20; i++)
            {
                var hit = new JudgementResult(beatmap.HitObjects[i], new Judgement()) { Type = HitResult.Miss };
                processor.ApplyResult(hit);
            }

            Assert.That(processor.HasGaugeFailed, Is.False);
            Assert.That(processor.HasFailed, Is.False);
            Assert.That(failedEventFired, Is.False);
            Assert.That(processor.Health.Value, Is.EqualTo(0.02).Within(1e-10));
            Assert.That(processor.IsCleared, Is.False);
        }

        [TestCase(BmsGaugeType.Hard, 99)]
        [TestCase(BmsGaugeType.Hard, 100)]
        [TestCase(BmsGaugeType.Hard, 120)]
        [TestCase(BmsGaugeType.ExHard, 100)]
        [TestCase(BmsGaugeType.FullCombo, 100)]
        public void TestSurvivalGaugeMineDamageFailsWhenReachingDeathThresholdOrZero(BmsGaugeType gauge, double damage)
        {
            var beatmap = new BMSBeatmap { Total = 300, HasExplicitTotal = true };
            beatmap.HitObjects.Add(new BMSNote { StartTime = 0 });

            var processor = new BMSNoFailHealthProcessor(0, gauge);
            processor.ApplyBeatmap(beatmap);

            bool failedEventFired = false;
            processor.Failed += () =>
            {
                failedEventFired = true;
                return true;
            };

            processor.ApplyMineDamage(damage);

            Assert.That(processor.Health.Value, Is.Zero);
            Assert.That(processor.HasGaugeFailed, Is.True);
            Assert.That(processor.HasFailed, Is.True);
            Assert.That(failedEventFired, Is.True);
            Assert.That(processor.IsCleared, Is.False);
        }

        [Test]
        public void TestSurvivalGaugeMineDamageSurvivesAtExactDeathThreshold()
        {
            var beatmap = new BMSBeatmap { Total = 300, HasExplicitTotal = true };
            beatmap.HitObjects.Add(new BMSNote { StartTime = 0 });

            var processor = new BMSNoFailHealthProcessor(0, BmsGaugeType.Hard);
            processor.ApplyBeatmap(beatmap);

            bool failedEventFired = false;
            processor.Failed += () =>
            {
                failedEventFired = true;
                return true;
            };

            processor.ApplyMineDamage(98);

            Assert.That(processor.Health.Value, Is.EqualTo(0.02).Within(1e-10));
            Assert.That(processor.HasGaugeFailed, Is.False);
            Assert.That(processor.HasFailed, Is.False);
            Assert.That(failedEventFired, Is.False);
            Assert.That(processor.IsCleared, Is.True);
        }

        [TestCase(BmsGaugeType.Easy)]
        [TestCase(BmsGaugeType.Normal)]
        public void TestGrooveGaugeMineDamageFloorsAtTwoPercentAndDoesNotFail(BmsGaugeType gauge)
        {
            var beatmap = new BMSBeatmap { Total = 300, HasExplicitTotal = true };
            beatmap.HitObjects.Add(new BMSNote { StartTime = 0 });

            var processor = new BMSNoFailHealthProcessor(0, gauge);
            processor.ApplyBeatmap(beatmap);

            bool failedEventFired = false;
            processor.Failed += () =>
            {
                failedEventFired = true;
                return true;
            };

            processor.ApplyMineDamage(100);

            Assert.That(processor.Health.Value, Is.EqualTo(0.02).Within(1e-10));
            Assert.That(processor.HasGaugeFailed, Is.False);
            Assert.That(processor.HasFailed, Is.False);
            Assert.That(failedEventFired, Is.False);
        }

        private static BMSNoFailHealthProcessor createArcadeProcessor(BmsGaugeType gauge, int notes = 1000)
        {
            var beatmap = new BMSBeatmap { Total = 300, HasExplicitTotal = true };

            for (int i = 0; i < notes; i++)
                beatmap.HitObjects.Add(new BMSNote { StartTime = i * 10 });

            var processor = new BMSNoFailHealthProcessor(0, gauge);
            processor.ApplyBmsMode(BmsPlayMode.IIDX);
            processor.ApplyBeatmap(beatmap);
            return processor;
        }

        private static void applyJudgement(BMSNoFailHealthProcessor processor, BMSBeatmap beatmap, HitResult result)
            => processor.ApplyResult(new JudgementResult(beatmap.HitObjects[0], new Judgement()) { Type = result });

        [TestCase(BmsGaugeType.LightAssistEasy)]
        [TestCase(BmsGaugeType.Assist)]
        public void TestArcadeAssistEasyProcessorClearsAtSixtyPercent(BmsGaugeType gauge)
        {
            var processor = createArcadeProcessor(gauge);

            Assert.That(processor.IsSurvivalGauge, Is.False);
            Assert.That(processor.Health.Value, Is.EqualTo(0.22).Within(1e-10));

            processor.Health.Value = 0.599;
            Assert.That(processor.IsCleared, Is.False);

            processor.Health.Value = 0.6;
            Assert.That(processor.IsCleared, Is.True);

            // Easy still clears at 80%.
            var easy = createArcadeProcessor(BmsGaugeType.Easy);
            easy.Health.Value = 0.6;
            Assert.That(easy.IsCleared, Is.False);
            easy.Health.Value = 0.8;
            Assert.That(easy.IsCleared, Is.True);
        }

        [Test]
        public void TestArcadeAssistEasyProcessorUsesEasyDamage()
        {
            var assist = createArcadeProcessor(BmsGaugeType.LightAssistEasy);
            var easy = createArcadeProcessor(BmsGaugeType.Easy);
            var beatmap = new BMSBeatmap();
            beatmap.HitObjects.Add(new BMSNote { StartTime = 0 });

            applyJudgement(assist, beatmap, HitResult.Miss);
            applyJudgement(easy, beatmap, HitResult.Miss);

            // Missed POOR on Easy / Assist Easy: -240 units (-4.8%).
            Assert.That(assist.Health.Value, Is.EqualTo(0.22 - 0.048).Within(1e-10));
            Assert.That(assist.Health.Value, Is.EqualTo(easy.Health.Value).Within(1e-10));
        }

        [TestCase(HitResult.Meh)]
        [TestCase(HitResult.Miss)]
        public void TestArcadeHazardProcessorFailsImmediatelyOnBadOrMissedPoor(HitResult result)
        {
            var processor = createArcadeProcessor(BmsGaugeType.FullCombo);
            var beatmap = new BMSBeatmap();
            beatmap.HitObjects.Add(new BMSNote { StartTime = 0 });

            bool failedEventFired = false;
            processor.Failed += () =>
            {
                failedEventFired = true;
                return true;
            };

            Assert.That(processor.IsSurvivalGauge, Is.True);
            Assert.That(processor.Health.Value, Is.EqualTo(1.0).Within(1e-10));

            applyJudgement(processor, beatmap, result);

            Assert.That(processor.Health.Value, Is.Zero);
            Assert.That(processor.HasGaugeFailed, Is.True);
            Assert.That(processor.HasFailed, Is.True);
            Assert.That(failedEventFired, Is.True);
            Assert.That(processor.IsCleared, Is.False);
        }

        [Test]
        public void TestArcadeHazardProcessorSurvivesEmptyPoor()
        {
            var processor = createArcadeProcessor(BmsGaugeType.FullCombo);
            var beatmap = new BMSBeatmap();
            beatmap.HitObjects.Add(new BMSNote { StartTime = 0 });

            bool failedEventFired = false;
            processor.Failed += () =>
            {
                failedEventFired = true;
                return true;
            };

            applyJudgement(processor, beatmap, HitResult.Poor);

            // Empty POOR uses the Hard empty POOR damage (-250 units) without failing outright.
            Assert.That(processor.Health.Value, Is.EqualTo(0.95).Within(1e-10));
            Assert.That(processor.HasGaugeFailed, Is.False);
            Assert.That(processor.HasFailed, Is.False);
            Assert.That(failedEventFired, Is.False);
            Assert.That(processor.IsCleared, Is.True);
        }

        // Damage tick: missed POOR is -300 units on Normal and -450 units on Hard.
        // Recovery tick: PGREAT is +23 units on Normal (1000 notes) and +8 units on Hard.
        [TestCase(BmsGaugeType.Normal, 0.22 - 0.06, 0.0046)]
        [TestCase(BmsGaugeType.Hard, 1.0 - 0.09, 0.0016)]
        public void TestArcadeHcnDamageTickUsesMissedPoorDamage(BmsGaugeType gauge, double expected, double recovery)
        {
            var processor = createArcadeProcessor(gauge);

            processor.ApplyHcnBodyTick(isRecovery: false);
            Assert.That(processor.Health.Value, Is.EqualTo(expected).Within(1e-10));

            processor.ApplyHcnBodyTick(isRecovery: true);
            Assert.That(processor.Health.Value, Is.EqualTo(expected + recovery).Within(1e-10));
        }

        [Test]
        public void TestArcadeDanHcnDamageTickUsesMissedPoorDamage()
        {
            // Dan is not selectable from the gauge dropdown yet; verify the table value used by a damage tick.
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Dan, HitResult.Miss, 4000, 1000), Is.EqualTo(-125));
        }

        [Test]
        public void TestArcadeHcnDamageTickFailsHazardLikeMissedPoor()
        {
            var processor = createArcadeProcessor(BmsGaugeType.FullCombo);

            processor.ApplyHcnBodyTick(isRecovery: false);

            Assert.That(processor.Health.Value, Is.Zero);
            Assert.That(processor.HasGaugeFailed, Is.True);
            Assert.That(processor.HasFailed, Is.True);
        }
    }
}
