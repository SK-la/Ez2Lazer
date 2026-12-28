// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsHoldStateTest
    {
        [Test]
        public void TestLr2LongNoteMergesHeadAndReleaseAndCanCancelPendingRelease()
        {
            var hold = new BmsHoldState(BmsJudgeWindows.ForLr2Rank(2), BmsLongNoteType.LongNote, 1000, 2000);
            Assert.That(hold.Press(1000).Head, Is.EqualTo(BmsJudge.None));

            Assert.That(hold.Release(1850).Tail, Is.EqualTo(BmsJudge.None));
            Assert.That(hold.Press(1950).Tail, Is.EqualTo(BmsJudge.None));
            Assert.That(hold.Holding, Is.True);

            var result = hold.Release(2000);
            Assert.That(result.Head, Is.EqualTo(BmsJudge.Perfect));
            Assert.That(result.Tail, Is.EqualTo(BmsJudge.None));
            Assert.That(hold.TailJudged, Is.True);
        }

        [Test]
        public void TestLr2ChargeNoteHasIndependentHeadAndTailAndNoDuplicateTimeout()
        {
            var hold = new BmsHoldState(BmsJudgeWindows.ForLr2Rank(2), BmsLongNoteType.ChargeNote, 1000, 2000);
            Assert.That(hold.Press(1000).Head, Is.EqualTo(BmsJudge.Perfect));
            Assert.That(hold.Release(2150).Tail, Is.EqualTo(BmsJudge.Bad));
            Assert.That(hold.Advance(2500).Tail, Is.EqualTo(BmsJudge.None));
        }

        [Test]
        public void TestMissedLr2ChargeNoteSettlesHeadAndTailOnce()
        {
            var hold = new BmsHoldState(BmsJudgeWindows.ForLr2Rank(2), BmsLongNoteType.ChargeNote, 1000, 2000);

            var result = hold.Advance(1200.001);

            Assert.That(result.Head, Is.EqualTo(BmsJudge.Poor));
            Assert.That(result.Tail, Is.EqualTo(BmsJudge.Poor));
            Assert.That(hold.Advance(2300).Tail, Is.EqualTo(BmsJudge.None));
        }

        [Test]
        public void TestIidxBadHeadConsumesWithoutOpeningHold()
        {
            var hold = new BmsHoldState(BmsJudgeWindows.ForIidx(), BmsLongNoteType.ChargeNote, 1000, 2000);

            var result = hold.Press(1240);

            Assert.That(result.Head, Is.EqualTo(BmsJudge.Bad));
            Assert.That(hold.HeadJudged, Is.True);
            Assert.That(hold.Holding, Is.False);
            Assert.That(hold.Press(1300).Head, Is.EqualTo(BmsJudge.None));
        }

        [TestCase(1900, BmsJudge.Great)]
        [TestCase(1899.999, BmsJudge.Bad)]
        public void TestLr2MergedReleaseUsesWorseGradeAndLargerOffset(double releaseTime, BmsJudge expected)
        {
            var hold = new BmsHoldState(BmsJudgeWindows.ForLr2Rank(2), BmsLongNoteType.LongNote, 1000, 2000);
            hold.Press(1030);
            BmsHoldJudgement immediate = hold.Release(releaseTime);
            BmsHoldJudgement pending = hold.Advance(releaseTime);
            BmsHoldJudgement result = immediate.Head == BmsJudge.None ? pending : immediate;

            Assert.That(result.Head, Is.EqualTo(expected));
            Assert.That(result.Offset, Is.EqualTo(releaseTime - 2000));
            Assert.That(result.Tail, Is.EqualTo(BmsJudge.None));
            Assert.That(hold.Advance(2500).Head, Is.EqualTo(BmsJudge.None));
        }

        [Test]
        public void TestLr2HeldPastTailUsesHeadGradeAndCannotFinishTwice()
        {
            var hold = new BmsHoldState(BmsJudgeWindows.ForLr2Rank(2), BmsLongNoteType.LongNote, 1000, 2000);
            hold.Press(1030);

            Assert.That(hold.Advance(2000).Head, Is.EqualTo(BmsJudge.None));
            Assert.That(hold.Advance(2000.001).Head, Is.EqualTo(BmsJudge.Great));
            Assert.That(hold.Release(2100).Head, Is.EqualTo(BmsJudge.None));
        }

        [Test]
        public void TestLr2LateBadHeadWaitsForMissAndCommittedReleaseCannotBeRestored()
        {
            var missed = new BmsHoldState(BmsJudgeWindows.ForLr2Rank(2), BmsLongNoteType.LongNote, 1000, 2000);
            Assert.That(missed.Press(1100.001).Head, Is.EqualTo(BmsJudge.None));
            Assert.That(missed.HeadJudged, Is.False);
            Assert.That(missed.Advance(1200.001).Head, Is.EqualTo(BmsJudge.Poor));

            var hold = new BmsHoldState(BmsJudgeWindows.ForLr2Rank(2), BmsLongNoteType.LongNote, 1000, 2000);
            hold.Press(1000);
            hold.Release(1500);
            Assert.That(hold.Advance(1500).Head, Is.EqualTo(BmsJudge.Bad));
            hold.Press(1600);
            Assert.That(hold.Holding, Is.False);
            Assert.That(hold.Advance(2001).Head, Is.EqualTo(BmsJudge.None));
        }

        [Test]
        public void TestIidxIndependentTailAndEarlyPoor()
        {
            var hold = new BmsHoldState(BmsJudgeWindows.ForIidx(), BmsLongNoteType.ChargeNote, 1000, 2000);
            Assert.That(hold.Press(1080).Head, Is.EqualTo(BmsJudge.Good));
            Assert.That(hold.Release(1950).Tail, Is.EqualTo(BmsJudge.Perfect));

            var broken = new BmsHoldState(BmsJudgeWindows.ForIidx(), BmsLongNoteType.ChargeNote, 1000, 2000);
            broken.Press(1000);
            Assert.That(broken.Release(1700).Tail, Is.EqualTo(BmsJudge.Poor));
            Assert.That(broken.Advance(2500).Tail, Is.EqualTo(BmsJudge.None));
        }

        [Test]
        public void TestHcnBodyRecoveryDoesNotRejudgeTailAndStopsAtEnd()
        {
            var hold = new BmsHoldState(BmsJudgeWindows.ForIidx(), BmsLongNoteType.HellChargeNote, 1000, 2000);
            hold.Press(1000);
            Assert.That(hold.Release(1500).Tail, Is.EqualTo(BmsJudge.Poor));
            Assert.That(hold.IsHcnRecovering(1600, false), Is.False);
            Assert.That(hold.IsHcnRecovering(1600, true), Is.True);
            Assert.That(hold.Press(1600).Tail, Is.EqualTo(BmsJudge.None));
            Assert.That(hold.IsHcnActive(2000), Is.False);
            Assert.That(hold.IsHcnRecovering(2000, true), Is.False);

            var successful = new BmsHoldState(BmsJudgeWindows.ForIidx(), BmsLongNoteType.HellChargeNote, 1000, 2000);
            successful.Press(1000);
            successful.Release(1950);
            Assert.That(successful.IsHcnRecovering(1975, false), Is.True);

            var missedHead = new BmsHoldState(BmsJudgeWindows.ForIidx(), BmsLongNoteType.HellChargeNote, 1000, 2000);
            Assert.That(missedHead.IsHcnActive(1500), Is.True);
            Assert.That(missedHead.IsHcnRecovering(1500, false), Is.False);
            Assert.That(missedHead.IsHcnRecovering(1500, true), Is.True);
        }

        [Test]
        public void TestHcnTicksRetainSignedLr2RemainderAndUseGlobalIidxFrame()
        {
            var ticks = new BmsHcnTickState();
            Assert.That(ticks.AdvanceLr2(200, true), Is.EqualTo(default(BmsHcnTick)));
            Assert.That(ticks.AdvanceLr2(1, true).GaugeJudge, Is.EqualTo(BmsJudge.Great));
            Assert.That(ticks.AdvanceLr2(200, false), Is.EqualTo(default(BmsHcnTick)));
            Assert.That(ticks.AdvanceLr2(2, false).GaugeJudge, Is.EqualTo(BmsJudge.Bad));

            ticks.Reset();
            Assert.That(ticks.AdvanceIidx(9, true), Is.EqualTo(default(BmsHcnTick)));
            Assert.That(ticks.AdvanceIidx(16, true).GaugeJudge, Is.EqualTo(BmsJudge.Perfect));
            var poor = ticks.AdvanceIidx(24, false);
            Assert.That(poor.GaugeJudge, Is.EqualTo(BmsJudge.Bad));
            Assert.That(poor.CountKPoor, Is.True);
            Assert.That(ticks.AdvanceIidx(24, false), Is.EqualTo(default(BmsHcnTick)));
        }
    }
}
