// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Objects
{
    /// <summary>
    /// Hit windows for BMS objects. LR2 uses the chart rank curve, unless the LR2 judgement override
    /// selects a fixed LR2 rank. IIDX uses millisecond thresholds derived from the IIDX 34 standard 60 fps
    /// reference values; this is a continuous-time approximation and does not scale with #RANK. Neither path uses OD.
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
        public IidxInputType IidxInputType { get; }

        private BmsJudgeRuleOverride? judgeRuleOverride;

        /// <param name="judgePercent">Resolved LR2 judge percentage of the chart (EASY = 100).</param>
        /// <param name="longNoteEnd">Whether these windows are for a long note end.</param>
        /// <param name="iidxInputType">IIDX keyboard or scratch profile used when IIDX mode is selected.</param>
        public BmsLr2HitWindows(int judgePercent, bool longNoteEnd, IidxInputType iidxInputType = IidxInputType.Key)
            : base(EzEnumJudgeMode.LR2_HD)
        {
            JudgePercent = judgePercent;
            IsLongNoteEnd = longNoteEnd;
            IidxInputType = iidxInputType;
        }

        /// <summary>The LR2 judge percentage actually used, including an optional caller-supplied profile override.</summary>
        public int EffectiveJudgePercent => judgeRuleOverride?.Profile == BmsJudgeProfile.Lr2 && judgeRuleOverride.Lr2JudgePercent.HasValue
            ? judgeRuleOverride.Lr2JudgePercent.Value
            : BmsJudgementOverrideState.Current.ResolveJudgePercent(JudgePercent);

        public BmsLr2JudgeWindows Windows => IsLongNoteEnd ? BmsLr2JudgeWindows.ForLongNoteEnd(EffectiveJudgePercent) : BmsLr2JudgeWindows.ForNote(EffectiveJudgePercent);

        internal void SetJudgeRuleOverride(BmsJudgeRuleOverride? judgeRuleOverride)
        {
            this.judgeRuleOverride = judgeRuleOverride;

            // A cleared caller override returns the object to the BMS default LR2 profile;
            // it must not leave the previous IIDX mode active.
            SetJudgeMode(judgeRuleOverride?.Profile == BmsJudgeProfile.Iidx
                ? EzEnumJudgeMode.IIDX_HD
                : EzEnumJudgeMode.LR2_HD);
        }

        private bool usesIidx => judgeRuleOverride?.Profile == BmsJudgeProfile.Iidx
                                 || (judgeRuleOverride == null && ActiveJudgeMode == EzEnumJudgeMode.IIDX_HD);

        private IidxInputType activeIidxInputType => judgeRuleOverride?.IidxInputType ?? IidxInputType;

        /// <summary>
        /// LR2 windows are real-time milliseconds; mania rate mods keep windows independent of playback rate through
        /// <see cref="ManiaHitWindows.TotalMultiplier"/>, so the same compensation is applied here.
        /// </summary>
        private BmsJudgeWindows IidxWindows => BmsJudgeWindows.ForIidx(activeIidxInputType).WithMultiplier(rateCompensation);

        private double rateCompensation => TotalMultiplier;

        /// <summary>
        /// Returns the early-side window for the legacy single-argument POOR API. BMS empty POOR
        /// uses the early side (LR2: 1000 ms); callers that need another direction must use
        /// <see cref="WindowForDirection(HitResult, bool)"/> through the directional overload.
        /// </summary>
        public override double WindowFor(HitResult result)
            => WindowForDirection(result, result == HitResult.Poor);

        protected override double WindowForDirection(HitResult result, bool isEarly)
        {
            if (usesIidx)
            {
                switch (result)
                {
                    case HitResult.Perfect:
                    case HitResult.Great:
                    case HitResult.Good:
                    case HitResult.Ok:
                    case HitResult.Meh:
                    case HitResult.Miss:
                    case HitResult.Poor:
                        return IidxWindows.WindowFor(result, isEarly);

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
        public override HitResult ResultFor(double timeOffset, bool? useHelper = null)
        {
            if (usesIidx)
            {
                BmsJudge judge = IidxWindows.JudgePress(timeOffset);
                return judge switch
                {
                    BmsJudge.Perfect => HitResult.Perfect,
                    BmsJudge.Great => HitResult.Great,
                    BmsJudge.Good => HitResult.Good,
                    BmsJudge.Bad => HitResult.Meh,
                    _ => HitResult.None,
                };
            }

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

        public override HitResult ResultFor(double timeOffset)
            => ResultFor(timeOffset, null);
    }
}
