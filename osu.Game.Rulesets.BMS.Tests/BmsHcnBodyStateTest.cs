// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsHcnBodyStateTest
    {
        [Test]
        public void TestLr2HcnStrictThresholdAt200Ms()
        {
            // LR-11: A = 0, hold 200,000 us -> no tick; +1 us -> recovery tick.
            var state = new BmsLr2HcnBodyState();
            state.Activate();

            Assert.That(state.Update(200_000, isHoldingOrCompleted: true), Is.EqualTo(BmsHcnTickKind.None));
            Assert.That(state.AccumulatorMicros, Is.EqualTo(200_000));

            Assert.That(state.Update(1, isHoldingOrCompleted: true), Is.EqualTo(BmsHcnTickKind.Recovery));
            Assert.That(state.AccumulatorMicros, Is.EqualTo(1));
        }

        [Test]
        public void TestLr2HcnRetainsSignedRemainderAcrossTransitions()
        {
            // LR-12: A = +100,000, release 200,001 us -> A = -100,001 (no damage yet); another 100,000 us -> damage tick.
            var state = new BmsLr2HcnBodyState();
            state.Activate();

            Assert.That(state.Update(100_000, isHoldingOrCompleted: true), Is.EqualTo(BmsHcnTickKind.None));
            Assert.That(state.AccumulatorMicros, Is.EqualTo(100_000));

            Assert.That(state.Update(200_001, isHoldingOrCompleted: false), Is.EqualTo(BmsHcnTickKind.None));
            Assert.That(state.AccumulatorMicros, Is.EqualTo(-100_001));

            Assert.That(state.Update(100_000, isHoldingOrCompleted: false), Is.EqualTo(BmsHcnTickKind.Damage));
            Assert.That(state.AccumulatorMicros, Is.EqualTo(-1));
        }

        [Test]
        public void TestIidxHcnReholdOnNonPeriodAndPeriodFrames()
        {
            // IX-08: Abnormal state 1 re-hold on non-period frame switches to Holding (2) and recovers on next period.
            var state = new BmsIidxHcnBodyState();
            state.Begin(startedHolding: false);
            Assert.That(state.State, Is.EqualTo(BmsIidxHcnState.ReleasedAbnormal));

            Assert.That(state.StepFrame(5, keyHeld: true), Is.EqualTo(BmsHcnTickKind.None));
            Assert.That(state.State, Is.EqualTo(BmsIidxHcnState.Holding));

            Assert.That(state.StepFrame(8, keyHeld: true), Is.EqualTo(BmsHcnTickKind.Recovery));

            // Re-hold exactly on an 8-frame boundary while abnormal: abnormal damage tick fires first, then transitions to Holding.
            var periodRehold = new BmsIidxHcnBodyState();
            periodRehold.Begin(startedHolding: false);
            Assert.That(periodRehold.StepFrame(16, keyHeld: true), Is.EqualTo(BmsHcnTickKind.Damage));
            Assert.That(periodRehold.State, Is.EqualTo(BmsIidxHcnState.Holding));
            Assert.That(periodRehold.StepFrame(24, keyHeld: true), Is.EqualTo(BmsHcnTickKind.Recovery));
        }

        [Test]
        public void TestIidxHcnPhaseFollowsGlobalFrameModuloEight()
        {
            // IX-09: Starting at frame 5 triggers at global frame 8 (3 frames later), not 8 frames after start.
            var state = new BmsIidxHcnBodyState();
            state.Begin(startedHolding: true);

            Assert.That(state.StepFrame(5, keyHeld: true), Is.EqualTo(BmsHcnTickKind.None));
            Assert.That(state.StepFrame(6, keyHeld: true), Is.EqualTo(BmsHcnTickKind.None));
            Assert.That(state.StepFrame(7, keyHeld: true), Is.EqualTo(BmsHcnTickKind.None));
            Assert.That(state.StepFrame(8, keyHeld: true), Is.EqualTo(BmsHcnTickKind.Recovery));
        }

        [Test]
        public void TestHealthProcessorAppliesLr2AndIidxHcnBodyTicks()
        {
            var beatmap = new BMSBeatmap { Total = 300, HasExplicitTotal = true };
            for (int i = 0; i < 1000; i++)
                beatmap.HitObjects.Add(new BMSNote { StartTime = i * 10 });

            // LR2 Hard: GREAT=+0.1% -> 0.5x=+0.05%; BAD=-6% -> 0.5x=-3%.
            var lr2Hard = new BMSNoFailHealthProcessor(0, BmsGaugeType.Hard);
            lr2Hard.ApplyBmsMode(BmsPlayMode.LR2);
            lr2Hard.ApplyBeatmap(beatmap);

            lr2Hard.ApplyHcnBodyTick(isRecovery: false);
            Assert.That(lr2Hard.Health.Value, Is.EqualTo(0.97).Within(1e-6));

            lr2Hard.ApplyHcnBodyTick(isRecovery: true);
            Assert.That(lr2Hard.Health.Value, Is.EqualTo(0.9705).Within(1e-6));

            // Arcade Hard: PGREAT=+8u (+0.16%), damage tick uses missed POOR=-450u (-9.0%).
            var iidxHard = new BMSNoFailHealthProcessor(0, BmsGaugeType.Hard);
            iidxHard.ApplyBmsMode(BmsPlayMode.IIDX);
            iidxHard.ApplyBeatmap(beatmap);

            iidxHard.ApplyHcnBodyTick(isRecovery: false);
            Assert.That(iidxHard.Health.Value, Is.EqualTo(0.91).Within(1e-6));

            iidxHard.ApplyHcnBodyTick(isRecovery: true);
            Assert.That(iidxHard.Health.Value, Is.EqualTo(0.9116).Within(1e-6));
        }
    }
}