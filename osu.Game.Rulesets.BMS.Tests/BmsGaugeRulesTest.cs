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

        private static readonly (BmsMode Mode, int TotalColumns, double GrooveMaximum, double[][] Values)[] lr2_gauge_tables =
        {
            (BmsMode.Beat5K, 6, 100, new[]
            {
                new[] { 1.0, 1.0, 0.5, -1.5, -3.0, -0.5 },
                new[] { 1.0, 1.0, 0.5, -1.5, -4.5, -1.0 },
                new[] { 1.0, 1.0, 0.5, -3.0, -6.0, -2.0 },
                new[] { 0.0, 0.0, 0.0, -5.0, -10.0, -5.0 },
                new[] { 0.0, 0.0, 0.0, -10.0, -20.0, -10.0 },
                new[] { 0.0, 0.0, 0.0, -100.0, -100.0, -100.0 },
                new[] { 0.01, 0.01, 0.0, -0.5, -1.0, -0.5 },
                new[] { 0.01, 0.01, 0.0, -1.0, -2.0, -1.0 },
                new[] { 0.01, 0.01, 0.0, -2.5, -5.0, -2.5 },
            }),
            (BmsMode.SP, 8, 100, new[]
            {
                new[] { 1.0, 1.0, 0.5, -1.5, -3.0, -0.5 },
                new[] { 1.0, 1.0, 0.5, -1.5, -4.5, -1.0 },
                new[] { 1.0, 1.0, 0.5, -3.0, -6.0, -2.0 },
                new[] { 0.15, 0.12, 0.03, -5.0, -10.0, -5.0 },
                new[] { 0.15, 0.06, 0.0, -8.0, -16.0, -8.0 },
                new[] { 0.15, 0.06, 0.0, -100.0, -100.0, -10.0 },
                new[] { 0.15, 0.12, 0.06, -1.5, -3.0, -1.5 },
                new[] { 0.15, 0.12, 0.03, -3.0, -6.0, -3.0 },
                new[] { 0.15, 0.06, 0.0, -5.0, -10.0, -5.0 },
            }),
            (BmsMode.PMS, 9, 120, new[]
            {
                new[] { 1.0, 1.0, 0.5, -1.0, -2.0, -2.0 },
                new[] { 1.0, 1.0, 0.5, -1.0, -3.0, -3.0 },
                new[] { 1.0, 1.0, 0.5, -2.0, -6.0, -6.0 },
                new[] { 0.15, 0.12, 0.03, -5.0, -10.0, -10.0 },
                new[] { 0.15, 0.06, 0.0, -10.0, -15.0, -15.0 },
                new[] { 0.15, 0.06, 0.0, -100.0, -100.0, -100.0 },
                new[] { 0.15, 0.12, 0.06, -1.5, -3.0, -3.0 },
                new[] { 0.15, 0.12, 0.03, -3.0, -6.0, -6.0 },
                new[] { 0.15, 0.06, 0.0, -5.0, -10.0, -10.0 },
            }),
            (BmsMode.SP, 24, 100, new[]
            {
                new[] { 1.0, 1.0, 0.5, -1.0, -2.0, -1.0 },
                new[] { 1.0, 1.0, 0.5, -1.0, -3.0, -1.0 },
                new[] { 1.0, 1.0, 0.5, -2.0, -4.0, -2.0 },
                new[] { 0.2, 0.2, 0.1, -4.0, -8.0, -4.0 },
                new[] { 0.2, 0.1, 0.0, -6.0, -12.0, -6.0 },
                new[] { 0.2, 0.1, 0.0, -100.0, -100.0, -100.0 },
                new[] { 0.2, 0.2, 0.1, -1.5, -3.0, -1.5 },
                new[] { 0.2, 0.2, 0.1, -3.0, -6.0, -3.0 },
                new[] { 0.2, 0.1, 0.0, -5.0, -10.0, -5.0 },
            }),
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
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Meh, 0.2, 200, 100), Is.EqualTo(-0.03).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Poor, 0.2, 200, 100), Is.EqualTo(-0.06).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Normal, HitResult.Miss, 0.2, 200, 100), Is.EqualTo(-0.02).Within(1e-10));
        }

        [Test]
        public void TestEasyGaugeJudgementChanges()
        {
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Easy, HitResult.Perfect, 0.2, 100, 100), Is.EqualTo(0.01).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Easy, HitResult.Meh, 0.2, 100, 100), Is.EqualTo(-0.015).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Easy, HitResult.Poor, 0.2, 100, 100), Is.EqualTo(-0.045).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(BmsGaugeType.Easy, HitResult.Miss, 0.2, 100, 100), Is.EqualTo(-0.01).Within(1e-10));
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
        public void TestConvertedBeatmapPreservesChartGaugeProfile()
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

            var processor = new BMSNoFailHealthProcessor(0, BmsGaugeType.ExHard);
            processor.ApplyBeatmap(converted);
            processor.ApplyResult(new JudgementResult(converted.HitObjects[0], new Judgement())
            {
                Type = HitResult.Meh,
            });

            Assert.That(processor.Health.Value, Is.EqualTo(0.9).Within(1e-10));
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
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.Hard), Is.Zero);
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.Class), Is.Zero);
            Assert.That(BmsGaugeRules.GetDeathThreshold(Lr2GaugeType.Hard, BmsMode.PMS, 9), Is.Zero);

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
        public void TestLr2GaugeProfilesUseTheMatchingTablesAndModifiers()
        {
            // 5K/10K Easy uses TOTAL, and PR and MS retain their LR2 slots.
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Easy, HitResult.Perfect, 0.5, 100, 100, BmsMode.Beat5K), Is.EqualTo(0.01).Within(1e-10));
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Easy, HitResult.Poor, 0.5, 100, 100, BmsMode.Beat10K), Is.EqualTo(-0.045).Within(1e-10));
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Easy, HitResult.Miss, 0.5, 100, 100, BmsMode.Beat5K), Is.EqualTo(-0.01).Within(1e-10));

            // 5K Ex-Hard uses MODIFY_DAMAGE on damage, while 7K Ex-Hard uses LIMIT_INCREMENT on recovery.
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.ExHard, HitResult.Meh, 1, 400, 20, BmsMode.Beat5K), Is.EqualTo(-1).Within(1e-10));
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.ExHard, HitResult.Perfect, 0.5, 165, 100, BmsMode.SP), Is.EqualTo(0.001).Within(1e-10));

            // PMS and 24K use their own values, with 24K selected by its lane count.
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Normal, HitResult.Meh, 0.5, 100, 100, BmsMode.PMS), Is.EqualTo(-2.0 / 120).Within(1e-10));
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Hard, HitResult.Good, 0.5, 400, 1000, BmsMode.SP, 24), Is.EqualTo(0.001).Within(1e-10));

            // LIMIT_INCREMENT is bounded at 0.15 and scales only positive change.
            Assert.That(BmsGaugeRules.GetLimitIncrementMultiplier(400, 1000), Is.EqualTo(1).Within(1e-10));
            Assert.That(BmsGaugeRules.GetLimitIncrementMultiplier(400, 10000), Is.EqualTo(0.32).Within(1e-10));
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Hard, HitResult.Meh, 1, 165, 100, BmsMode.SP), Is.EqualTo(-0.05).Within(1e-10));
        }

        [Test]
        public void TestEveryLr2GaugeProfileSlotMatchesTheReferenceTable()
        {
            foreach (var profile in lr2_gauge_tables)
            {
                for (int gaugeIndex = 0; gaugeIndex < profile.Values.Length; gaugeIndex++)
                {
                    Lr2GaugeType gauge = (Lr2GaugeType)gaugeIndex;

                    for (int resultIndex = 0; resultIndex < mapping_results.Length; resultIndex++)
                    {
                        double maximum = gauge is Lr2GaugeType.AssistEasy or Lr2GaugeType.Easy or Lr2GaugeType.Normal ? profile.GrooveMaximum : 100;
                        double expected = profile.Values[gaugeIndex][resultIndex] / maximum;
                        double actual = BmsGaugeRules.GetRawHealthChange(gauge, mapping_results[resultIndex], 0.5, 1000, 1000, profile.Mode, profile.TotalColumns);

                        Assert.That(actual, Is.EqualTo(expected).Within(1e-10), $"{profile.Mode}/{profile.TotalColumns}, {gauge}, {mapping_results[resultIndex]}");
                    }
                }
            }
        }

        [Test]
        public void TestEveryLr2GaugeProfileInitialMinimumBorderAndDeathValues()
        {
            var profiles = new[]
            {
                (Mode: BmsMode.Beat5K, TotalColumns: 6,
                    Maxima:
                    new[] { 100.0, 100, 100, 100, 100, 100, 100, 100, 100 },
                    Initials:
                    new[] { 20.0, 20, 20, 100, 100, 100, 100, 100, 100 },
                    Minimums:
                    new[] { 2.0, 2, 2, 0, 0, 0, 0, 0, 0 },
                    Borders:
                    new[] { 50.0, 75, 75, 0, 0, 0, 0, 0, 0 }),
                (Mode: BmsMode.SP, TotalColumns: 8,
                    Maxima:
                    new[] { 100.0, 100, 100, 100, 100, 100, 100, 100, 100 },
                    Initials:
                    new[] { 20.0, 20, 20, 100, 100, 100, 100, 100, 100 },
                    Minimums:
                    new[] { 2.0, 2, 2, 0, 0, 0, 0, 0, 0 },
                    Borders:
                    new[] { 60.0, 80, 80, 0, 0, 0, 0, 0, 0 }),
                (Mode: BmsMode.PMS, TotalColumns: 9,
                    Maxima:
                    new[] { 120.0, 120, 120, 100, 100, 100, 100, 100, 100 },
                    Initials:
                    new[] { 30.0, 30, 30, 100, 100, 100, 100, 100, 100 },
                    Minimums:
                    new[] { 2.0, 2, 2, 0, 0, 0, 0, 0, 0 },
                    Borders:
                    new[] { 65.0, 85, 85, 0, 0, 0, 0, 0, 0 }),
                (Mode: BmsMode.SP, TotalColumns: 24,
                    Maxima:
                    new[] { 100.0, 100, 100, 100, 100, 100, 100, 100, 100 },
                    Initials:
                    new[] { 30.0, 20, 20, 100, 100, 100, 100, 100, 100 },
                    Minimums:
                    new[] { 2.0, 2, 2, 0, 0, 0, 0, 0, 0 },
                    Borders:
                    new[] { 50.0, 70, 70, 0, 0, 0, 0, 0, 0 }),
            };

            foreach (var profile in profiles)
            {
                for (int gaugeIndex = 0; gaugeIndex < profile.Maxima.Length; gaugeIndex++)
                {
                    Lr2GaugeType gauge = (Lr2GaugeType)gaugeIndex;
                    double maximum = profile.Maxima[gaugeIndex];

                    Assert.That(BmsGaugeRules.GetInitialHealth(gauge, profile.Mode, profile.TotalColumns), Is.EqualTo(profile.Initials[gaugeIndex] / maximum).Within(1e-10),
                        $"{profile.Mode}/{profile.TotalColumns}, {gauge} initial");
                    Assert.That(BmsGaugeRules.GetMinimumHealth(gauge, profile.Mode, profile.TotalColumns), Is.EqualTo(profile.Minimums[gaugeIndex] / maximum).Within(1e-10),
                        $"{profile.Mode}/{profile.TotalColumns}, {gauge} minimum");
                    Assert.That(BmsGaugeRules.GetClearBorder(gauge, profile.Mode, profile.TotalColumns), Is.EqualTo(profile.Borders[gaugeIndex] / maximum).Within(1e-10),
                        $"{profile.Mode}/{profile.TotalColumns}, {gauge} border");
                    Assert.That(BmsGaugeRules.GetDeathThreshold(gauge, profile.Mode, profile.TotalColumns), Is.Zero, $"{profile.Mode}/{profile.TotalColumns}, {gauge} death");
                }
            }
        }

        [Test]
        public void TestLr2GrooveInitialValuesAndClearBordersAreModeSpecific()
        {
            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.AssistEasy, BmsMode.Beat5K, 6), Is.EqualTo(0.2));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.AssistEasy, BmsMode.Beat5K, 6), Is.EqualTo(0.5));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.AssistEasy, BmsMode.SP, 8), Is.EqualTo(0.6));

            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.Normal, BmsMode.PMS, 9), Is.EqualTo(0.25));
            Assert.That(BmsGaugeRules.GetMinimumHealth(Lr2GaugeType.Normal, BmsMode.PMS, 9), Is.EqualTo(2.0 / 120).Within(1e-10));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.AssistEasy, BmsMode.PMS, 9), Is.EqualTo(65.0 / 120).Within(1e-10));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.Normal, BmsMode.PMS, 9), Is.EqualTo(85.0 / 120).Within(1e-10));
            Assert.That(BmsGaugeRules.IsCleared(Lr2GaugeType.Normal, 0.7, false, BmsMode.PMS, 9), Is.False);
            Assert.That(BmsGaugeRules.IsCleared(Lr2GaugeType.Normal, 0.71, false, BmsMode.PMS, 9), Is.True);

            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.AssistEasy, BmsMode.SP, 24), Is.EqualTo(0.3));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.AssistEasy, BmsMode.SP, 24), Is.EqualTo(0.5));
            Assert.That(BmsGaugeRules.GetInitialHealth(Lr2GaugeType.Easy, BmsMode.SP, 24), Is.EqualTo(0.2));
            Assert.That(BmsGaugeRules.GetClearBorder(Lr2GaugeType.Easy, BmsMode.SP, 24), Is.EqualTo(0.7));
        }

        [Test]
        public void TestProcessorUsesPmsGaugeMaximumForInitialAndJudgementHealth()
        {
            var beatmap = new BMSBeatmap
            {
                Mode = BmsMode.PMS,
                TotalColumns = 9,
                Total = 100,
                HasExplicitTotal = true,
            };

            for (int i = 0; i < 100; i++)
                beatmap.HitObjects.Add(new BMSNote { StartTime = i * 100 });

            var processor = new BMSNoFailHealthProcessor(0, BmsGaugeType.Normal);
            processor.ApplyBeatmap(beatmap);
            Assert.That(processor.Health.Value, Is.EqualTo(0.25).Within(1e-10));

            processor.ApplyResult(new JudgementResult(beatmap.HitObjects[0], new Judgement())
            {
                Type = HitResult.Perfect,
            });

            Assert.That(processor.Health.Value, Is.EqualTo(31.0 / 120).Within(1e-10));
        }

        [Test]
        public void TestLr2JudgementSlotsForLongNoteOutcomes()
        {
            Assert.That(BmsLr2LongNoteRules.EvaluateHeadMiss(), Is.EqualTo(HitResult.Miss));
            Assert.That(BmsLr2LongNoteRules.EvaluateHeadPress(new BmsLr2HitWindows(75, false), -300).HeadResult, Is.EqualTo(HitResult.Poor));
            Assert.That(BmsLr2LongNoteRules.EvaluateRelease(new BmsLr2HitWindows(75, true), HitResult.Perfect, -300), Is.EqualTo(HitResult.Meh));

            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Normal, HitResult.Meh, 1, 400, 1000), Is.EqualTo(-0.03).Within(1e-10));
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Normal, HitResult.Poor, 1, 400, 1000), Is.EqualTo(-0.06).Within(1e-10));
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Normal, HitResult.Miss, 1, 400, 1000), Is.EqualTo(-0.02).Within(1e-10));
        }

        [Test]
        public void TestLR2HardExHardDamageAndGuts()
        {
            // LR2 Hard uses the seven-key table and LIMIT_INCREMENT does not affect damage.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Meh, 1.0, 400, 1000), Is.EqualTo(-0.05).Within(1e-10));

            // Guts only reduces damage, using the profile's stepped thresholds.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Meh, 0.5, 400, 1000), Is.EqualTo(-0.05).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Meh, 0.4, 400, 1000), Is.EqualTo(-0.05 * 0.8).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Meh, 0.31, 400, 1000), Is.EqualTo(-0.05 * 0.7).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Hard, HitResult.Good, 0.31, 400, 1000), Is.EqualTo(0.0003).Within(1e-10));

            // Seven-key Ex-Hard uses its own damage value, LIMIT_INCREMENT recovery, and no guts.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHard, HitResult.Meh, 1.0, 400, 1000), Is.EqualTo(-0.08).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHard, HitResult.Meh, 0.31, 400, 1000), Is.EqualTo(-0.08).Within(1e-10));

            // Five-key Ex-Hard uses MODIFY_DAMAGE.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHard, HitResult.Meh, 1.0, 165, 100, BmsMode.Beat5K), Is.EqualTo(-0.1 * (4 + 25 / 65.0)).Within(1e-10));
        }

        [Test]
        public void TestLR2GutsThresholdsByGaugeAndProfile()
        {
            var profiles = new[]
            {
                (BmsMode.SP, 8),
                (BmsMode.PMS, 9),
                (BmsMode.SP, 24),
            };

            var gaugeThresholds = new[]
            {
                (Lr2GaugeType.Hard, new[] { 10, 20, 30, 40, 50 }),
                (Lr2GaugeType.Class, new[] { 5, 10, 15, 20, 25 }),
                (Lr2GaugeType.ExClass, new[] { 5, 10, 15, 20, 25 }),
            };

            foreach ((BmsMode mode, int columns) in profiles)
            {
                foreach ((Lr2GaugeType gauge, int[] thresholds) in gaugeThresholds)
                {
                    double baseDamage = BmsGaugeRules.GetRawHealthChange(gauge, HitResult.Meh, 1, 400, 1000, mode, columns);
                    double[] healthValues = { 0, 4.999, 5, 9.999, 10, 14.999, 15, 19.999, 20, 24.999, 25, 29.999, 30, 39.999, 40, 49.999, 50 };

                    foreach (double healthValue in healthValues)
                    {
                        double expectedMultiplier = 1;

                        for (int thresholdIndex = 0; thresholdIndex < thresholds.Length; thresholdIndex++)
                        {
                            if (healthValue < thresholds[thresholdIndex])
                            {
                                expectedMultiplier = 0.4 + 0.1 * thresholdIndex;
                                break;
                            }
                        }

                        double actual = BmsGaugeRules.GetRawHealthChange(gauge, HitResult.Meh, healthValue / 100, 400, 1000, mode, columns);
                        Assert.That(actual, Is.EqualTo(baseDamage * expectedMultiplier).Within(1e-10), $"{mode}/{columns}, {gauge} at {healthValue}%");
                    }
                }
            }

            // The 5K tables do not define Guts for these gauges.
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Hard, HitResult.Meh, 0.01, 400, 1000, BmsMode.Beat5K, 6), Is.EqualTo(-0.05).Within(1e-10));
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.Class, HitResult.Meh, 0.01, 400, 1000, BmsMode.Beat5K, 6), Is.EqualTo(-0.005).Within(1e-10));
        }

        [Test]
        public void TestLR2SurvivalZeroFailureAndRecoveryLock()
        {
            // Survival gauges fail only when the clamped value reaches zero.
            var death = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.ExHard, HitResult.Meh, 0.09, 400, 1000);
            Assert.That(death.Health, Is.EqualTo(0.01).Within(1e-10));
            Assert.That(death.Failed, Is.False);

            // Positive values remain alive, while a negative result clamps to zero.
            var survive = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.ExHard, HitResult.Meh, 0.10, 400, 1000);
            Assert.That(survive.Health, Is.EqualTo(0.02).Within(1e-10));
            Assert.That(survive.Failed, Is.False);

            var belowThreshold = BmsGaugeRules.ApplyJudgement(Lr2GaugeType.ExHard, HitResult.Meh, 0.079999, 400, 1000);
            Assert.That(belowThreshold.Health, Is.Zero);
            Assert.That(belowThreshold.Failed, Is.True);

            // Raw delta and final health change stay equal while health remains positive.
            Assert.That(BmsGaugeRules.GetRawHealthChange(Lr2GaugeType.ExHard, HitResult.Meh, 0.09, 400, 1000), Is.EqualTo(-0.08).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHard, HitResult.Meh, 0.09, 400, 1000), Is.EqualTo(-0.08).Within(1e-10));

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
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Class, HitResult.Perfect, 0.5, 400, 1000), Is.EqualTo(0.0015).Within(1e-10));

            // Course gauges have no MODIFY_DAMAGE scaling, even when the D multiplier would be > 1.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExClass, HitResult.Meh, 1.0, 165, 100), Is.EqualTo(-0.03).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHardClass, HitResult.Meh, 1.0, 165, 100), Is.EqualTo(-0.05).Within(1e-10));

            // Class / ExClass use the course Guts thresholds; ExHardClass has no Guts.
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.Class, HitResult.Meh, 0.24, 400, 1000), Is.EqualTo(-0.015 * 0.8).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExClass, HitResult.Meh, 0.14, 400, 1000), Is.EqualTo(-0.03 * 0.6).Within(1e-10));
            Assert.That(BmsGaugeRules.GetHealthIncrease(Lr2GaugeType.ExHardClass, HitResult.Meh, 0.31, 400, 1000), Is.EqualTo(-0.05).Within(1e-10));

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
    }
}
