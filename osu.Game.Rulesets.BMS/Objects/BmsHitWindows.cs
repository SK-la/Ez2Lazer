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
    public class BmsHitWindows : ManiaHitWindows
    {
        // LR2 windows are resolved on each query so a changed judgement override applies without rebuilding objects.

        public int JudgePercent { get; }

        public bool IsLongNoteEnd { get; }

        public bool IsScratch { get; }

        public bool IsDoublePlay { get; }

        public BmsJudgeLaneKind LaneKind => BmsArcadeJudgeWindowProvider.ResolveLaneKind(IsScratch, IsDoublePlay);

        /// <param name="judgePercent">Resolved chart judge percentage (EASY = 100).</param>
        /// <param name="longNoteEnd">Whether these windows are for a long note end.</param>
        public BmsHitWindows(int judgePercent, bool longNoteEnd)
            : this(judgePercent, longNoteEnd, isScratch: false, isDoublePlay: false)
        {
        }

        /// <param name="judgePercent">Resolved chart judge percentage (EASY = 100).</param>
        /// <param name="longNoteEnd">Whether these windows are for a long note end.</param>
        /// <param name="isScratch">Whether this object belongs to a scratch lane.</param>
        /// <param name="isDoublePlay">Whether this object belongs to a double-play chart.</param>
        public BmsHitWindows(int judgePercent, bool longNoteEnd, bool isScratch, bool isDoublePlay = false)
            : base(EzEnumJudgeMode.LR2_HD)
        {
            JudgePercent = judgePercent;
            IsLongNoteEnd = longNoteEnd;
            IsScratch = isScratch;
            IsDoublePlay = isDoublePlay;
        }

        /// <summary>The chart judge percentage actually used in rank-based mode.</summary>
        public int EffectiveJudgePercent => usesArcadeTiming
            ? JudgePercent
            : BmsJudgementOverrideState.Current.ResolveJudgePercent(JudgePercent);

        public BmsJudgeWindows Windows => usesArcadeTiming
            ? BmsArcadeJudgeWindowProvider.ForLane(LaneKind, BmsTimingProfileState.Current)
            : IsLongNoteEnd
                ? BmsLr2JudgeWindowProvider.ForLongNoteEnd(EffectiveJudgePercent, BmsJudgeWindowRateState.Current)
                : BmsLr2JudgeWindowProvider.ForNote(EffectiveJudgePercent, BmsJudgeWindowRateState.Current);

        /// <summary>
        /// Windows are real-time milliseconds; rate mods keep windows independent of playback rate through
        /// <see cref="ManiaHitWindows.TotalMultiplier"/>, so the same compensation is applied here.
        /// </summary>
        private double rateCompensation => TotalMultiplier;

        private bool usesArcadeTiming => ActiveJudgeMode == EzEnumJudgeMode.IIDX_HD;

        public override double WindowFor(HitResult result) => WindowForDirection(result, true);

        protected override double WindowForDirection(HitResult result, bool isEarly)
        {
            switch (result)
            {
                case HitResult.Perfect:
                    return Windows.Perfect.ForDirection(isEarly) * rateCompensation;

                case HitResult.Great:
                    return Windows.Great.ForDirection(isEarly) * rateCompensation;

                case HitResult.Good:
                case HitResult.Ok:
                    return Windows.Good.ForDirection(isEarly) * rateCompensation;

                case HitResult.Meh:
                    return Windows.Bad.ForDirection(isEarly) * rateCompensation;

                case HitResult.Miss:
                    return Windows.Miss.ForDirection(isEarly) * rateCompensation;

                case HitResult.Poor:
                    return Windows.EmptyPoor.ForDirection(isEarly) * rateCompensation;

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
            if (usesArcadeTiming)
                return BmsArcadeJudgeWindowProvider.EvaluateHitResult(LaneKind, timeOffset, rateCompensation);

            bool isEarly = timeOffset < 0;
            double offset = Math.Abs(timeOffset);

            if (offset <= WindowForDirection(HitResult.Perfect, isEarly))
                return HitResult.Perfect;

            if (offset <= WindowForDirection(HitResult.Great, isEarly))
                return HitResult.Great;

            if (offset <= WindowForDirection(HitResult.Good, isEarly))
                return HitResult.Good;

            if (offset <= WindowForDirection(HitResult.Meh, isEarly))
                return HitResult.Meh;

            return HitResult.None;
        }
    }
}
