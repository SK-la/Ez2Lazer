// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Configuration;

namespace osu.Game.Rulesets.BMS.Scoring
{
    public enum BmsIidxHcnState
    {
        Inactive = 0,
        ReleasedAbnormal = 1,
        Holding = 2,
    }

    /// <summary>
    /// IIDX 34 HCN body tick state machine.
    /// Phase is anchored to the global 60fps game frame counter modulo 8 (not relative to note start).
    /// When re-holding on a global 8-frame boundary while in <see cref="BmsIidxHcnState.ReleasedAbnormal"/>,
    /// the abnormal tick is checked first before transitioning to <see cref="BmsIidxHcnState.Holding"/>.
    /// </summary>
    public sealed class BmsIidxHcnBodyState
    {
        public const int GLOBAL_FRAME_PERIOD = 8;

        public int FramePeriod { get; }

        public BmsIidxHcnBodyState()
            : this(BmsTimingProfile.Arcade60Hz)
        {
        }

        public BmsIidxHcnBodyState(BmsTimingProfile timingProfile)
        {
            FramePeriod = timingProfile.GetHcnTickPeriodFrames();
        }

        public BmsIidxHcnState State { get; private set; } = BmsIidxHcnState.Inactive;

        public void Begin(bool startedHolding)
            => State = startedHolding ? BmsIidxHcnState.Holding : BmsIidxHcnState.ReleasedAbnormal;

        public void End()
            => State = BmsIidxHcnState.Inactive;

        public BmsHcnTickKind StepFrame(long globalFrameIndex, bool keyHeld)
        {
            if (State == BmsIidxHcnState.Inactive)
                return BmsHcnTickKind.None;

            bool isPeriodFrame = globalFrameIndex >= 0 && globalFrameIndex % FramePeriod == 0;
            BmsHcnTickKind tick = BmsHcnTickKind.None;

            if (State == BmsIidxHcnState.Holding)
            {
                if (!keyHeld)
                {
                    State = BmsIidxHcnState.ReleasedAbnormal;
                    if (isPeriodFrame)
                        tick = BmsHcnTickKind.Damage;
                }
                else if (isPeriodFrame)
                {
                    tick = BmsHcnTickKind.Recovery;
                }

                return tick;
            }

            // State == ReleasedAbnormal: on a period frame, evaluate the pending abnormal tick before switching back to Holding.
            if (isPeriodFrame)
                tick = BmsHcnTickKind.Damage;

            if (keyHeld)
                State = BmsIidxHcnState.Holding;

            return tick;
        }
    }
}