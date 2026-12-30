// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Scoring
{
    public enum BmsHcnTickKind
    {
        None = 0,
        Recovery = 1,
        Damage = 2,
    }

    /// <summary>
    /// LR2oraja HCN body gauge tick accumulator (<c>JudgeManager.java</c> <c>mpassingcount</c>).
    /// Maintains a single signed microsecond accumulator with threshold 200,000 us (strict &gt; / &lt;),
    /// retaining remainder across hold/release transitions and emitting at most one tick per update.
    /// </summary>
    public sealed class BmsLr2HcnBodyState
    {
        public const long TICK_THRESHOLD_MICROS = 200_000;

        public long AccumulatorMicros { get; private set; }

        public bool IsActive { get; private set; }

        public void Activate()
        {
            IsActive = true;
            AccumulatorMicros = 0;
        }

        public void Deactivate()
        {
            IsActive = false;
            AccumulatorMicros = 0;
        }

        public BmsHcnTickKind Update(long deltaMicros, bool isHoldingOrCompleted)
        {
            if (!IsActive || deltaMicros <= 0)
                return BmsHcnTickKind.None;

            if (isHoldingOrCompleted)
            {
                AccumulatorMicros += deltaMicros;

                if (AccumulatorMicros > TICK_THRESHOLD_MICROS)
                {
                    AccumulatorMicros -= TICK_THRESHOLD_MICROS;
                    return BmsHcnTickKind.Recovery;
                }
            }
            else
            {
                AccumulatorMicros -= deltaMicros;

                if (AccumulatorMicros < -TICK_THRESHOLD_MICROS)
                {
                    AccumulatorMicros += TICK_THRESHOLD_MICROS;
                    return BmsHcnTickKind.Damage;
                }
            }

            return BmsHcnTickKind.None;
        }
    }
}