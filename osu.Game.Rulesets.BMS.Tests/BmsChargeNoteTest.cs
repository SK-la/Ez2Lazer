// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsChargeNoteTest
    {
        [Test]
        public void TestResolveEffectiveLongNoteModeRespectsExplicitAndPlayMode()
        {
            // Unspecified (0) under LR2 follows player lntype setting.
            Assert.That(BmsLongNoteModeState.ResolveEffectiveMode(0, BmsPlayMode.LR2, BmsLongNoteMode.LongNote), Is.EqualTo(BmsLongNoteMode.LongNote));
            Assert.That(BmsLongNoteModeState.ResolveEffectiveMode(0, BmsPlayMode.LR2, BmsLongNoteMode.ChargeNote), Is.EqualTo(BmsLongNoteMode.ChargeNote));
            Assert.That(BmsLongNoteModeState.ResolveEffectiveMode(0, BmsPlayMode.LR2, BmsLongNoteMode.HellChargeNote), Is.EqualTo(BmsLongNoteMode.HellChargeNote));

            // Explicit BMSON note types (1=LN, 2=CN, 3=HCN) override player setting.
            Assert.That(BmsLongNoteModeState.ResolveEffectiveMode(1, BmsPlayMode.LR2, BmsLongNoteMode.HellChargeNote), Is.EqualTo(BmsLongNoteMode.LongNote));
            Assert.That(BmsLongNoteModeState.ResolveEffectiveMode(2, BmsPlayMode.LR2, BmsLongNoteMode.LongNote), Is.EqualTo(BmsLongNoteMode.ChargeNote));
            Assert.That(BmsLongNoteModeState.ResolveEffectiveMode(3, BmsPlayMode.LR2, BmsLongNoteMode.LongNote), Is.EqualTo(BmsLongNoteMode.HellChargeNote));

            // IIDX native long notes are CN / HCN; unspecified LN falls back to CN.
            Assert.That(BmsLongNoteModeState.ResolveEffectiveMode(0, BmsPlayMode.IIDX, BmsLongNoteMode.LongNote), Is.EqualTo(BmsLongNoteMode.ChargeNote));
            Assert.That(BmsLongNoteModeState.ResolveEffectiveMode(0, BmsPlayMode.IIDX, BmsLongNoteMode.HellChargeNote), Is.EqualTo(BmsLongNoteMode.HellChargeNote));
        }

        [Test]
        public void TestIidxChargeHeadBadConsumesHeadWithoutStartingHold()
        {
            // IX-05: CN/HCN head BAD consumes head & breaks combo, does not enable normal tail judgement.
            var headWindows = new BmsHitWindows(75, longNoteEnd: false);
            headWindows.SetJudgeMode(EzEnumJudgeMode.IIDX_HD);

            var outcome = BmsLr2LongNoteRules.EvaluateChargeHeadPress(headWindows, -180, BmsPlayMode.IIDX);

            Assert.That(outcome.ConsumesHead, Is.True);
            Assert.That(outcome.StartsHold, Is.False);
            Assert.That(outcome.HeadResult, Is.EqualTo(HitResult.Meh));
            Assert.That(BmsLr2LongNoteRules.BreaksCombo(outcome.HeadResult), Is.True);
        }

        [Test]
        public void TestChargeHeadGoodAndValidTailReleaseScoreIndependently()
        {
            // IX-06: CN head GOOD + valid tail release = independent GOOD + PG (EX score = 0 + 2 = 2).
            var headWindows = new BmsHitWindows(75, longNoteEnd: false);
            var tailWindows = new BmsHitWindows(75, longNoteEnd: true);

            var head = BmsLr2LongNoteRules.EvaluateChargeHeadPress(headWindows, 80, BmsPlayMode.LR2);
            var tail = BmsLr2LongNoteRules.EvaluateChargeTailRelease(tailWindows, -50);

            Assert.That(head.ConsumesHead, Is.True);
            Assert.That(head.StartsHold, Is.True);
            Assert.That(head.HeadResult, Is.EqualTo(HitResult.Good));
            Assert.That(tail, Is.EqualTo(HitResult.Perfect));
        }

        [Test]
        public void TestChargeEarlyReleaseOutsideBadSettlesAsPoor()
        {
            // IX-07: Early release 300ms before tail settles as Miss (POOR) and breaks combo.
            var tailWindows = new BmsHitWindows(75, longNoteEnd: true);
            tailWindows.SetJudgeMode(EzEnumJudgeMode.IIDX_HD);

            HitResult tailResult = BmsLr2LongNoteRules.EvaluateChargeTailRelease(tailWindows, -300);

            Assert.That(tailResult, Is.EqualTo(HitResult.Miss));
            Assert.That(BmsLr2LongNoteRules.BreaksCombo(tailResult), Is.True);
        }

        [Test]
        public void TestLr2ChargeHeadRejectsLateBadAndAcceptsEarlyBad()
        {
            var headWindows = new BmsHitWindows(75, longNoteEnd: false);

            var lateBad = BmsLr2LongNoteRules.EvaluateChargeHeadPress(headWindows, 150, BmsPlayMode.LR2);
            Assert.That(lateBad.ConsumesHead, Is.False);
            Assert.That(lateBad.StartsHold, Is.False);

            var earlyBad = BmsLr2LongNoteRules.EvaluateChargeHeadPress(headWindows, -150, BmsPlayMode.LR2);
            Assert.That(earlyBad.ConsumesHead, Is.True);
            Assert.That(earlyBad.StartsHold, Is.True);
            Assert.That(earlyBad.HeadResult, Is.EqualTo(HitResult.Meh));
        }
    }
}