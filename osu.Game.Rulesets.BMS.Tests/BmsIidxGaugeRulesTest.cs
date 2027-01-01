// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsIidxGaugeRulesTest
    {
        [Test]
        public void TestIidxInitialAndBounds()
        {
            Assert.That(BmsIidxGaugeRules.GetInitialUnits(IidxGaugeType.Easy), Is.EqualTo(1100));
            Assert.That(BmsIidxGaugeRules.GetInitialUnits(IidxGaugeType.Normal), Is.EqualTo(1100));
            Assert.That(BmsIidxGaugeRules.GetInitialUnits(IidxGaugeType.Hard), Is.EqualTo(5000));
            Assert.That(BmsIidxGaugeRules.GetInitialUnits(IidxGaugeType.ExHard), Is.EqualTo(5000));
            Assert.That(BmsIidxGaugeRules.GetInitialUnits(IidxGaugeType.Dan), Is.EqualTo(5000));
            Assert.That(BmsIidxGaugeRules.GetInitialUnits(IidxGaugeType.ExDan), Is.EqualTo(5000));

            Assert.That(BmsIidxGaugeRules.GetInitialHealth(IidxGaugeType.Easy), Is.EqualTo(0.22));
            Assert.That(BmsIidxGaugeRules.GetInitialHealth(IidxGaugeType.Normal), Is.EqualTo(0.22));
            Assert.That(BmsIidxGaugeRules.GetInitialHealth(IidxGaugeType.Hard), Is.EqualTo(1.0));

            Assert.That(BmsIidxGaugeRules.GetMinimumUnits(IidxGaugeType.Easy), Is.EqualTo(100));
            Assert.That(BmsIidxGaugeRules.GetMinimumUnits(IidxGaugeType.Normal), Is.EqualTo(100));
            Assert.That(BmsIidxGaugeRules.GetMinimumUnits(IidxGaugeType.Hard), Is.Zero);
            Assert.That(BmsIidxGaugeRules.GetMinimumUnits(IidxGaugeType.ExDan), Is.Zero);

            Assert.That(BmsIidxGaugeRules.GetDeathThresholdUnits(IidxGaugeType.Easy), Is.Zero);
            Assert.That(BmsIidxGaugeRules.GetDeathThresholdUnits(IidxGaugeType.Normal), Is.Zero);
            Assert.That(BmsIidxGaugeRules.GetDeathThresholdUnits(IidxGaugeType.Hard), Is.EqualTo(100));
            Assert.That(BmsIidxGaugeRules.GetDeathThresholdUnits(IidxGaugeType.Dan), Is.EqualTo(100));

            Assert.That(BmsIidxGaugeRules.GetClearBorder(IidxGaugeType.Easy), Is.EqualTo(0.8));
            Assert.That(BmsIidxGaugeRules.GetClearBorder(IidxGaugeType.Normal), Is.EqualTo(0.8));
            Assert.That(BmsIidxGaugeRules.GetClearBorder(IidxGaugeType.Hard), Is.Zero);

            Assert.That(BmsIidxGaugeRules.IsCleared(IidxGaugeType.Easy, 0.8, false), Is.True);
            Assert.That(BmsIidxGaugeRules.IsCleared(IidxGaugeType.Easy, 0.7999, false), Is.False);
            Assert.That(BmsIidxGaugeRules.IsCleared(IidxGaugeType.Hard, 0.9, false), Is.True);
            Assert.That(BmsIidxGaugeRules.IsCleared(IidxGaugeType.Hard, 0.9, true), Is.False);
            Assert.That(BmsIidxGaugeRules.IsCleared(IidxGaugeType.Dan, 0, true), Is.False);
        }

        [Test]
        public void TestIidxRecoveryUnitsUseIntegerFormula()
        {
            // N=340: n=341, a=39 units (0.78%) vs the iidx.org closed form 0.76%.
            (int pg, int good) recovery = BmsIidxGaugeRules.GetRecoveryUnits(340);
            Assert.That(recovery.pg, Is.EqualTo(39));
            Assert.That(recovery.good, Is.EqualTo(19));

            // N=360: n=350+(361-350)/3=353, a=37 units (0.74%) vs 0.76%.
            recovery = BmsIidxGaugeRules.GetRecoveryUnits(360);
            Assert.That(recovery.pg, Is.EqualTo(37));
            Assert.That(recovery.good, Is.EqualTo(18));

            // N=1000: n=350+(1001-350)/3=567, a=23 units (0.46%), b=11 units (0.22%).
            recovery = BmsIidxGaugeRules.GetRecoveryUnits(1000);
            Assert.That(recovery.pg, Is.EqualTo(23));
            Assert.That(recovery.good, Is.EqualTo(11));

            // N=1300: n=350+(1301-350)/3=667, a=19 units (0.38%) vs 0.40%.
            recovery = BmsIidxGaugeRules.GetRecoveryUnits(1300);
            Assert.That(recovery.pg, Is.EqualTo(19));
            Assert.That(recovery.good, Is.EqualTo(9));

            // N=4420: n=350+(4421-350)/3=1707, a=7 units (0.14%) vs 0.16%.
            recovery = BmsIidxGaugeRules.GetRecoveryUnits(4420);
            Assert.That(recovery.pg, Is.EqualTo(7));
            Assert.That(recovery.good, Is.EqualTo(3));
        }

        [Test]
        public void TestIidxEasyNormalJudgementValues()
        {
            const int notes = 1000; // a=23 units, b=11 units.

            // Normal
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Normal, HitResult.Perfect, 1100, notes), Is.EqualTo(23));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Normal, HitResult.Great, 1100, notes), Is.EqualTo(23));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Normal, HitResult.Good, 1100, notes), Is.EqualTo(11));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Normal, HitResult.Meh, 1100, notes), Is.EqualTo(-100));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Normal, HitResult.Miss, 1100, notes), Is.EqualTo(-300));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Normal, HitResult.Poor, 1100, notes), Is.EqualTo(-100));

            // Easy: same recovery, 0.8x fixed damage.
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Easy, HitResult.Perfect, 1100, notes), Is.EqualTo(23));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Easy, HitResult.Good, 1100, notes), Is.EqualTo(11));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Easy, HitResult.Meh, 1100, notes), Is.EqualTo(-80));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Easy, HitResult.Miss, 1100, notes), Is.EqualTo(-240));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Easy, HitResult.Poor, 1100, notes), Is.EqualTo(-80));

            // Normalised wrapper is a final state delta after bounds; the integer-unit API returns raw delta.
            var update = BmsIidxGaugeRules.ApplyJudgement(IidxGaugeType.Normal, HitResult.Perfect, 0.22, notes);
            Assert.That(update.Health, Is.EqualTo(0.2246).Within(1e-10));
            Assert.That(update.Failed, Is.False);
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Normal, HitResult.Perfect, 1100, notes), Is.EqualTo(23));
            Assert.That(BmsIidxGaugeRules.GetHealthIncrease(IidxGaugeType.Normal, HitResult.Perfect, 0.22, notes), Is.EqualTo(0.0046).Within(1e-10));

            // When final clamping changes the state, the final delta differs from the raw judgement delta.
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Normal, HitResult.Meh, 120, notes), Is.EqualTo(-100));
            Assert.That(BmsIidxGaugeRules.GetHealthIncrease(IidxGaugeType.Normal, HitResult.Meh, 0.024, notes), Is.EqualTo(-0.004).Within(1e-10));
        }

        [Test]
        public void TestIidxEasyNormalNeverFailBelowTwoPercent()
        {
            // Normal at 120 units (2.4%) with BAD: 120 - 100 = 20 -> clamped to 100 (2%).
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.Normal, HitResult.Meh, 120, 1000, out bool failed), Is.EqualTo(100));
            Assert.That(failed, Is.False);

            // Normal at the 2% floor stays at 2% and never fails.
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.Normal, HitResult.Miss, 100, 1000, out failed), Is.EqualTo(100));
            Assert.That(failed, Is.False);

            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.Easy, HitResult.Miss, 100, 1000, out failed), Is.EqualTo(100));
            Assert.That(failed, Is.False);
        }

        [Test]
        public void TestIidxHardValuesAndLowHealthHalving()
        {
            const int notes = 1000;

            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hard, HitResult.Perfect, 4000, notes), Is.EqualTo(8));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hard, HitResult.Great, 4000, notes), Is.EqualTo(8));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hard, HitResult.Good, 4000, notes), Is.Zero);
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hard, HitResult.Meh, 4000, notes), Is.EqualTo(-250));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hard, HitResult.Miss, 4000, notes), Is.EqualTo(-450));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hard, HitResult.Poor, 4000, notes), Is.EqualTo(-250));

            // Low-health halving is strictly below 1666 units (33.32%).
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hard, HitResult.Meh, 1666, notes), Is.EqualTo(-250));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hard, HitResult.Meh, 1665, notes), Is.EqualTo(-125));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hard, HitResult.Miss, 1665, notes), Is.EqualTo(-225));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hard, HitResult.Poor, 1665, notes), Is.EqualTo(-125));

            // Recovery is capped at 5000 units.
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.Hard, HitResult.Perfect, 4995, notes, out bool failed), Is.EqualTo(5000));
            Assert.That(failed, Is.False);
        }

        [Test]
        public void TestIidxExHardValuesAndNoLowHealthHalving()
        {
            const int notes = 1000;

            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExHard, HitResult.Perfect, 4000, notes), Is.EqualTo(8));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExHard, HitResult.Good, 4000, notes), Is.Zero);
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExHard, HitResult.Meh, 4000, notes), Is.EqualTo(-500));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExHard, HitResult.Miss, 4000, notes), Is.EqualTo(-900));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExHard, HitResult.Poor, 4000, notes), Is.EqualTo(-500));

            // Ex-Hard skips the low-health halving branch entirely.
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExHard, HitResult.Meh, 1600, notes), Is.EqualTo(-500));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExHard, HitResult.Miss, 1600, notes), Is.EqualTo(-900));
        }

        [Test]
        public void TestIidxDanAndExDanValues()
        {
            const int notes = 1000;

            // DAN fixed table {8, 2, 85, 125}.
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Dan, HitResult.Perfect, 4000, notes), Is.EqualTo(8));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Dan, HitResult.Good, 4000, notes), Is.EqualTo(2));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Dan, HitResult.Meh, 4000, notes), Is.EqualTo(-85));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Dan, HitResult.Miss, 4000, notes), Is.EqualTo(-125));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Dan, HitResult.Poor, 4000, notes), Is.EqualTo(-85));

            // DAN low-health halving: integer truncation towards zero (-85/2 = -42).
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Dan, HitResult.Meh, 1666, notes), Is.EqualTo(-85));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Dan, HitResult.Meh, 1665, notes), Is.EqualTo(-42));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Dan, HitResult.Miss, 1665, notes), Is.EqualTo(-62));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Dan, HitResult.Poor, 1665, notes), Is.EqualTo(-42));

            // EX-DAN wiki values (pending DLL verification): -3.0 / -5.0 / -3.0, no low-health correction.
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExDan, HitResult.Perfect, 4000, notes), Is.EqualTo(8));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExDan, HitResult.Good, 4000, notes), Is.EqualTo(2));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExDan, HitResult.Meh, 4000, notes), Is.EqualTo(-150));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExDan, HitResult.Miss, 4000, notes), Is.EqualTo(-250));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExDan, HitResult.Poor, 4000, notes), Is.EqualTo(-150));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.ExDan, HitResult.Meh, 1600, notes), Is.EqualTo(-150));
        }

        [Test]
        public void TestIidxSurvivalDeathThresholdAndZeroLock()
        {
            const int notes = 1000;

            // Hard: at 225 units (<1666), BAD is halved to -125 -> exactly 100 units (2%), survives.
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.Hard, HitResult.Meh, 225, notes, out bool failed), Is.EqualTo(100));
            Assert.That(failed, Is.False);

            // One unit lower drops below 2% -> zeroed and failed.
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.Hard, HitResult.Meh, 224, notes, out failed), Is.Zero);
            Assert.That(failed, Is.True);

            // Ex-Hard: 600 - 500 = 100 survives, 599 - 500 = 99 fails.
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.ExHard, HitResult.Meh, 600, notes, out failed), Is.EqualTo(100));
            Assert.That(failed, Is.False);
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.ExHard, HitResult.Meh, 599, notes, out failed), Is.Zero);
            Assert.That(failed, Is.True);

            // A failed / zero gauge does not recover.
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.Hard, HitResult.Perfect, 0, notes, out failed), Is.Zero);
            Assert.That(failed, Is.True);
        }

        [Test]
        public void TestAssistEasyUsesEasyDamageAndSixtyPercentClearBorder()
        {
            const int notes = 1000; // a=23 units, b=11 units.

            Assert.That(BmsIidxGaugeRules.IsSurvivalGauge(IidxGaugeType.AssistEasy), Is.False);
            Assert.That(BmsIidxGaugeRules.GetInitialUnits(IidxGaugeType.AssistEasy), Is.EqualTo(1100));
            Assert.That(BmsIidxGaugeRules.GetMinimumUnits(IidxGaugeType.AssistEasy), Is.EqualTo(100));

            // Same recovery and 0.8x damage as Easy.
            foreach (HitResult result in new[] { HitResult.Perfect, HitResult.Great, HitResult.Good, HitResult.Meh, HitResult.Miss, HitResult.Poor })
            {
                Assert.That(
                    BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.AssistEasy, result, 1100, notes),
                    Is.EqualTo(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Easy, result, 1100, notes)),
                    $"Assist Easy delta for {result}");
            }

            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.AssistEasy, HitResult.Meh, 1100, notes), Is.EqualTo(-80));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.AssistEasy, HitResult.Miss, 1100, notes), Is.EqualTo(-240));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.AssistEasy, HitResult.Poor, 1100, notes), Is.EqualTo(-80));

            // Assist Easy never fails and floors at 2%.
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.AssistEasy, HitResult.Miss, 100, notes, out bool failed), Is.EqualTo(100));
            Assert.That(failed, Is.False);

            // Clear border is 60% (3000 / 5000 units).
            Assert.That(BmsIidxGaugeRules.GetClearBorder(IidxGaugeType.AssistEasy), Is.EqualTo(0.6));
            Assert.That(BmsIidxGaugeRules.GetClearBorder(IidxGaugeType.Easy), Is.EqualTo(0.8));
            Assert.That(BmsIidxGaugeRules.IsCleared(IidxGaugeType.AssistEasy, 0.6, false), Is.True);
            Assert.That(BmsIidxGaugeRules.IsCleared(IidxGaugeType.AssistEasy, 0.599, false), Is.False);
            Assert.That(BmsIidxGaugeRules.IsCleared(IidxGaugeType.AssistEasy, 3000 / 5000.0, false), Is.True);
            Assert.That(BmsIidxGaugeRules.IsCleared(IidxGaugeType.AssistEasy, 2999 / 5000.0, false), Is.False);

            // Easy still needs 80%.
            Assert.That(BmsIidxGaugeRules.IsCleared(IidxGaugeType.Easy, 0.6, false), Is.False);
        }

        [Test]
        public void TestHazardIsFullStartSurvivalGaugeFailingOnBadAndMissedPoor()
        {
            const int notes = 1000;

            Assert.That(BmsIidxGaugeRules.IsSurvivalGauge(IidxGaugeType.Hazard), Is.True);
            Assert.That(BmsIidxGaugeRules.GetInitialUnits(IidxGaugeType.Hazard), Is.EqualTo(5000));
            Assert.That(BmsIidxGaugeRules.GetInitialHealth(IidxGaugeType.Hazard), Is.EqualTo(1.0));
            Assert.That(BmsIidxGaugeRules.GetDeathThresholdUnits(IidxGaugeType.Hazard), Is.EqualTo(100));

            // Recovery matches Hard.
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hazard, HitResult.Perfect, 4000, notes), Is.EqualTo(8));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hazard, HitResult.Good, 4000, notes), Is.Zero);

            // Empty POOR only damages the gauge and does not fail it from full health.
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.Hazard, HitResult.Poor, 5000, notes, out bool failed), Is.EqualTo(4750));
            Assert.That(failed, Is.False);

            // BAD and missed POOR drop the gauge straight to zero.
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.Hazard, HitResult.Meh, 5000, notes, out failed), Is.Zero);
            Assert.That(failed, Is.True);
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.Hazard, HitResult.Miss, 5000, notes, out failed), Is.Zero);
            Assert.That(failed, Is.True);

            // Below 33.32% (1666 units) empty POOR damage is halved like Hard: -250 -> -125.
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hazard, HitResult.Poor, 1666, notes), Is.EqualTo(-250));
            Assert.That(BmsIidxGaugeRules.GetHealthDeltaUnits(IidxGaugeType.Hazard, HitResult.Poor, 1665, notes), Is.EqualTo(-125));

            // Empty POOR damage that drops the gauge below 2% still fails the survival gauge (halved to -125 at low health).
            Assert.That(BmsIidxGaugeRules.ApplyJudgementUnits(IidxGaugeType.Hazard, HitResult.Poor, 220, notes, out failed), Is.Zero);
            Assert.That(failed, Is.True);

            Assert.That(BmsIidxGaugeRules.IsCleared(IidxGaugeType.Hazard, 0.5, false), Is.True);
            Assert.That(BmsIidxGaugeRules.IsCleared(IidxGaugeType.Hazard, 0, true), Is.False);
        }
    }
}
