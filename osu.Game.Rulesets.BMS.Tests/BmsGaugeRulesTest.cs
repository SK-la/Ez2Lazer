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
            HitResult.Good,
            HitResult.Meh,
            HitResult.Miss,
            HitResult.Poor,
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
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.Hard), Is.EqualTo(0.02));
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.Class), Is.EqualTo(0.02));

            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.Easy), Is.EqualTo(0.8));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.Normal), Is.EqualTo(0.8));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.Hard), Is.Zero);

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
        public void TestLR2HardExHardDamageAndGuts()
        {
            // total=400, notes=1000 -> MODIFY_DAMAGE D = 1.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Meh, 1.0, 400, 1000), Is.EqualTo(-0.06).Within(1e-10));

            // Guts triggers strictly below 32% and only reduces damage.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Meh, 0.32, 400, 1000), Is.EqualTo(-0.06).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Meh, 0.31, 400, 1000), Is.EqualTo(-0.06 * 0.6).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Good, 0.31, 400, 1000), Is.EqualTo(0.0005).Within(1e-10));

            // Ex-Hard has doubled damage and no guts.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHard, HitResult.Meh, 1.0, 400, 1000), Is.EqualTo(-0.12).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHard, HitResult.Meh, 0.31, 400, 1000), Is.EqualTo(-0.12).Within(1e-10));

            // Short chart with modifier > 1 amplifies damage.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Meh, 1.0, 165, 100), Is.EqualTo(-0.06 * (4 + 25 / 65.0)).Within(1e-10));
        }

        [Test]
        public void TestLR2SurvivalDeathThresholdAndZeroLock()
        {
            // A result below 2% is zeroed and fails.
            var death = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.ExHard, HitResult.Meh, 0.10, 400, 1000);
            Assert.That(death.Health, Is.Zero);
            Assert.That(death.Failed, Is.True);

            // Strict boundary: exactly 2% survives; any positive amount below 2% is zeroed.
            var survive = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.ExHard, HitResult.Meh, 0.14, 400, 1000);
            Assert.That(survive.Health, Is.EqualTo(0.02).Within(1e-10));
            Assert.That(survive.Failed, Is.False);

            var belowThreshold = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.ExHard, HitResult.Meh, 0.139999, 400, 1000);
            Assert.That(belowThreshold.Health, Is.Zero);
            Assert.That(belowThreshold.Failed, Is.True);

            // Raw delta remains the full table/modifier result; final health change reflects death zeroing.
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.ExHard, HitResult.Meh, 0.10, 400, 1000), Is.EqualTo(-0.12).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHard, HitResult.Meh, 0.10, 400, 1000), Is.EqualTo(-0.10).Within(1e-10));

            // Once at zero, recovery is blocked.
            var locked = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.Hard, HitResult.Perfect, 0, 400, 1000);
            Assert.That(locked.Health, Is.Zero);
            Assert.That(locked.Failed, Is.True);

            // Easy / Normal never drop below 2% and never fail.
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

            // Class / ExClass have guts below 32%; ExHardClass does not.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Class, HitResult.Meh, 0.31, 400, 1000), Is.EqualTo(-0.02 * 0.6).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExClass, HitResult.Meh, 0.31, 400, 1000), Is.EqualTo(-0.06 * 0.6).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHardClass, HitResult.Meh, 0.31, 400, 1000), Is.EqualTo(-0.12).Within(1e-10));

            // Course gauges still use the 2% death threshold.
            var death = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.Class, HitResult.Meh, 0.03, 400, 1000);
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

        [TestCase(BmsGaugeType.Hard)]
        [TestCase(BmsGaugeType.PHard)]
        [TestCase(BmsGaugeType.ExHard)]
        [TestCase(BmsGaugeType.PExHard)]
        public void TestBmsGaugeTypeUsesTheMatchingLr2Gauge(BmsGaugeType gauge)
        {
            Lr2GaugeType expected = gauge switch
            {
                BmsGaugeType.Hard or BmsGaugeType.PHard => Lr2GaugeType.Hard,
                BmsGaugeType.ExHard or BmsGaugeType.PExHard => Lr2GaugeType.ExHard,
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

        [TestCase(BmsGaugeSelection.Normal, BmsGaugeType.Normal)]
        [TestCase(BmsGaugeSelection.Easy, BmsGaugeType.Easy)]
        [TestCase(BmsGaugeSelection.Normal, BmsGaugeType.Normal)]
        [TestCase(BmsGaugeSelection.Hard, BmsGaugeType.Hard)]
        [TestCase(BmsGaugeSelection.ExHard, BmsGaugeType.ExHard)]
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
                var hit = new JudgementResult(beatmap.HitObjects[i], new Judgement()) { Type = HitResult.Miss };
                processor.ApplyResult(hit);
            }

            Assert.That(processor.HasGaugeFailed, Is.True);
            Assert.That(processor.HasFailed, Is.True);
            Assert.That(failedEventFired, Is.True);
            Assert.That(processor.Health.Value, Is.EqualTo(0));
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
    }
}
