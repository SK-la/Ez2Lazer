// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Objects
{
    /// <summary>
    /// Hit windows for BMS objects. LR2 uses the chart rank curve, unless the LR2 judgement override
    /// selects a fixed LR2 rank. IIDX uses the existing
    /// mania IIDX table, which does not scale with #RANK. Neither path uses OD.
    /// </summary>
    /// <remarks>
    /// Mapping to osu results: Perfect = PGREAT, Great = GREAT, Good = GOOD, Meh = BAD, Miss = POOR (missed note),
    /// Poor = empty POOR (KPOOR). Results outside BAD return <see cref="HitResult.None"/> so the BMS judgement
    /// routing decides late POOR and early empty POOR, matching the BMS judge modes.
    /// </remarks>
    public class BmsLr2HitWindows : ManiaHitWindows
    {
        // LR2 windows are resolved on each query so a changed judgement override applies without rebuilding objects.

        public int JudgePercent { get; }

        public bool IsLongNoteEnd { get; }

        /// <param name="judgePercent">Resolved LR2 judge percentage of the chart (EASY = 100).</param>
        /// <param name="longNoteEnd">Whether these windows are for a long note end.</param>
        public BmsLr2HitWindows(int judgePercent, bool longNoteEnd)
            : base(EzEnumJudgeMode.LR2_HD)
        {
            JudgePercent = judgePercent;
            IsLongNoteEnd = longNoteEnd;
        }

        /// <summary>The LR2 judge percentage actually used: the chart percentage, or the fixed LR2 override while BMS Mode is LR2.</summary>
        public int EffectiveJudgePercent => usesIidx
            ? JudgePercent
            : BmsJudgementOverrideState.ResolveLr2JudgePercent(JudgePercent, BmsPlayMode.LR2, BmsJudgementOverrideState.Current);

        public BmsLr2JudgeWindows Windows => IsLongNoteEnd ? BmsLr2JudgeWindows.ForLongNoteEnd(EffectiveJudgePercent) : BmsLr2JudgeWindows.ForNote(EffectiveJudgePercent);

        /// <summary>
        /// LR2 windows are real-time milliseconds; mania rate mods keep windows independent of playback rate through
        /// <see cref="ManiaHitWindows.TotalMultiplier"/>, so the same compensation is applied here.
        /// </summary>
        private double rateCompensation => TotalMultiplier;

        private bool usesIidx => ActiveJudgeMode == EzEnumJudgeMode.IIDX_HD;

        // Existing mania IIDX table (JudgeModeHelper hit_range_bms row 0). Not scaled by #RANK.
        private const double iidx_perfect = 16.67;
        private const double iidx_great = 33.33;
        private const double iidx_good = 116.67;
        private const double iidx_bad = 250;
        private const double iidx_empty_poor_early = 500;
        private const double iidx_empty_poor_late = 150;

        public override double WindowFor(HitResult result) => WindowForDirection(result, true);

        protected override double WindowForDirection(HitResult result, bool isEarly)
        {
            if (usesIidx)
            {
                switch (result)
                {
                    case HitResult.Perfect:
                        return iidx_perfect * rateCompensation;

                    case HitResult.Great:
                        return iidx_great * rateCompensation;

                    case HitResult.Good:
                    case HitResult.Ok:
                        return iidx_good * rateCompensation;

                    case HitResult.Meh:
                    case HitResult.Miss:
                        return iidx_bad * rateCompensation;

                    case HitResult.Poor:
                        return (isEarly ? iidx_empty_poor_early : iidx_empty_poor_late) * rateCompensation;

                    default:
                        return 0;
                }
            }

            switch (result)
            {
                case HitResult.Perfect:
                    return Windows.Perfect * rateCompensation;

                case HitResult.Great:
                    return Windows.Great * rateCompensation;

                case HitResult.Good:
                case HitResult.Ok:
                    return Windows.Good * rateCompensation;

                case HitResult.Meh:
                case HitResult.Miss:
                    return Windows.Bad * rateCompensation;

                case HitResult.Poor:
                    return (isEarly ? Windows.EmptyPoorEarly : Windows.EmptyPoorLate) * rateCompensation;

                default:
                    return 0;
            }
        }

        /// <summary>
        /// BMS judgement calls this mania overload, not <see cref="HitWindows.ResultFor(double)"/>.
        /// For non-Lazer modes the mania overload uses the fixed judge-mode table, which ignores the chart rank.
        /// BMS objects judge with the active BMS mode windows, not the mania OD table.
        /// </summary>
        public override HitResult ResultFor(double timeOffset, bool? useHelper = null) => ((HitWindows)this).ResultFor(timeOffset);

        public override HitResult ResultFor(double timeOffset)
        {
            double offset = Math.Abs(timeOffset);

            if (offset <= WindowFor(HitResult.Perfect))
                return HitResult.Perfect;

            if (offset <= WindowFor(HitResult.Great))
                return HitResult.Great;

            if (offset <= WindowFor(HitResult.Good))
                return HitResult.Good;

            if (offset <= WindowFor(HitResult.Meh))
                return HitResult.Meh;

            return HitResult.None;
        }
    }
}
