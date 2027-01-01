// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// Outcome of evaluating a key press against an LR2 long note head.
    /// </summary>
    public readonly record struct BmsLr2LongNoteHeadOutcome(bool StartsHold, HitResult HeadResult, bool IsEmptyPoor);

    /// <summary>
    /// Outcome of evaluating a key press against a CN / HCN head.
    /// </summary>
    public readonly record struct BmsChargeHeadOutcome(bool ConsumesHead, bool StartsHold, HitResult HeadResult, bool IsEmptyPoor);

    /// <summary>
    /// LR2 classic long-note (<c>LNTYPE_LONGNOTE</c>) judgement and scoring semantics,
    /// ported from lr2oraja-endlessdream <c>JudgeManager.java</c>.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><description>Each LN counts as 1 judged note (not 2).</description></item>
    /// <item><description>Head press within PGREAT/GREAT/GOOD/BAD starts the hold without emitting a score judgement yet. Late BAD on LN head is not accepted.</description></item>
    /// <item><description>Early release before the GOOD end window settles as BAD (<see cref="HitResult.Meh"/>), breaking combo and adding 1 to BP.</description></item>
    /// <item><description>Release within the end window settles as the worse of head and release judgements.</description></item>
    /// <item><description>Holding past <c>EndTime</c> is not penalised: it settles with the head judgement.</description></item>
    /// <item><description>Missing the head emits a single <see cref="HitResult.Miss"/> (missed POOR), breaking combo and adding 1 to BP.</description></item>
    /// </list>
    /// </remarks>
    public static class BmsLr2LongNoteRules
    {
        public static BmsLr2LongNoteHeadOutcome EvaluateHeadPress(BmsHitWindows headWindows, double headTimeOffset)
        {
            HitResult result = headWindows.ResultFor(headTimeOffset);

            if (result is HitResult.Perfect or HitResult.Great or HitResult.Good)
                return new BmsLr2LongNoteHeadOutcome(StartsHold: true, HeadResult: result, IsEmptyPoor: false);

            // LR2oraja removes late BAD for LN head press (dmtime < mjudge[2][0] -> ignore).
            if (result == HitResult.Meh && headTimeOffset < 0)
                return new BmsLr2LongNoteHeadOutcome(StartsHold: true, HeadResult: HitResult.Meh, IsEmptyPoor: false);

            // Early press outside BAD but inside empty-POOR recognition window emits empty POOR without consuming the LN.
            if (isEarlyEmptyPoor(headWindows, headTimeOffset))
                return new BmsLr2LongNoteHeadOutcome(StartsHold: false, HeadResult: HitResult.Poor, IsEmptyPoor: true);

            return new BmsLr2LongNoteHeadOutcome(StartsHold: false, HeadResult: HitResult.None, IsEmptyPoor: false);
        }

        /// <summary>
        /// Evaluates the final single judgement for an active LR2 LN when released or held past <c>EndTime</c>.
        /// </summary>
        /// <param name="tailWindows">LR2 long-note-end hit windows.</param>
        /// <param name="headResult">Judgement captured when the head was pressed.</param>
        /// <param name="releaseTimeOffset"><c>currentTime - EndTime</c> (negative = early release, non-negative = held to/past end).</param>
        public static HitResult EvaluateRelease(BmsHitWindows tailWindows, HitResult headResult, double releaseTimeOffset)
        {
            // Holding to or past EndTime is never penalised in LR2 LNTYPE_LONGNOTE.
            if (releaseTimeOffset >= 0)
                return normaliseHeadResult(headResult);

            HitResult releaseResult = tailWindows.ResultFor(releaseTimeOffset);

            // Early release outside GOOD (i.e. BAD or earlier) settles as BAD.
            if (releaseResult is HitResult.None or HitResult.Meh or HitResult.Miss or HitResult.Poor)
                return HitResult.Meh;

            return WorseOf(normaliseHeadResult(headResult), releaseResult);
        }

        /// <summary>
        /// Evaluates a key press on a CN / HCN head under LR2 or IIDX semantics.
        /// Under IIDX, a head BAD consumes the head and breaks combo without enabling normal tail judgement.
        /// Under LR2, early BAD starts the hold while late BAD is ignored.
        /// </summary>
        public static BmsChargeHeadOutcome EvaluateChargeHeadPress(BmsHitWindows headWindows, double headTimeOffset, BmsPlayMode playMode)
        {
            HitResult result = headWindows.ResultFor(headTimeOffset);

            if (result is HitResult.Perfect or HitResult.Great or HitResult.Good)
                return new BmsChargeHeadOutcome(ConsumesHead: true, StartsHold: true, HeadResult: result, IsEmptyPoor: false);

            if (result == HitResult.Meh)
            {
                if (playMode == BmsPlayMode.IIDX)
                    return new BmsChargeHeadOutcome(ConsumesHead: true, StartsHold: false, HeadResult: HitResult.Meh, IsEmptyPoor: false);

                if (headTimeOffset < 0)
                    return new BmsChargeHeadOutcome(ConsumesHead: true, StartsHold: true, HeadResult: HitResult.Meh, IsEmptyPoor: false);

                return new BmsChargeHeadOutcome(ConsumesHead: false, StartsHold: false, HeadResult: HitResult.None, IsEmptyPoor: false);
            }

            if (isEarlyEmptyPoor(headWindows, headTimeOffset))
                return new BmsChargeHeadOutcome(ConsumesHead: false, StartsHold: false, HeadResult: HitResult.Poor, IsEmptyPoor: true);

            return new BmsChargeHeadOutcome(ConsumesHead: false, StartsHold: false, HeadResult: HitResult.None, IsEmptyPoor: false);
        }

        /// <summary>
        /// Evaluates an independent CN / HCN tail release judgement (not merged with head).
        /// Inside the good release window upgrades to Perfect; inside BAD settles as Meh; earlier settles as Miss (POOR).
        /// </summary>
        public static HitResult EvaluateChargeTailRelease(BmsHitWindows tailWindows, double releaseTimeOffset)
        {
            HitResult releaseResult = tailWindows.ResultFor(releaseTimeOffset);

            if (releaseResult is HitResult.Perfect or HitResult.Great or HitResult.Good)
                return HitResult.Perfect;

            if (releaseResult == HitResult.Meh)
                return HitResult.Meh;

            return HitResult.Miss;
        }

        public static HitResult EvaluateHeadMiss() => HitResult.Miss;

        public static HitResult WorseOf(HitResult a, HitResult b) => severity(a) >= severity(b) ? a : b;

        public static bool BreaksCombo(HitResult result) => result is HitResult.Meh or HitResult.Miss;

        /// <summary>
        /// Applies an LR2 long-note judgement and its combo effect to a scoring result.
        /// </summary>
        public static void ApplyJudgementResult(JudgementResult result, HitResult hitResult)
        {
            result.Type = hitResult;

            if (BreaksCombo(hitResult))
                result.IsComboHit = false;
        }

        public static bool CountsAsBp(HitResult result) => result is HitResult.Meh or HitResult.Miss or HitResult.Poor;

        private static bool isEarlyEmptyPoor(BmsHitWindows headWindows, double headTimeOffset)
        {
            if (headTimeOffset >= 0)
                return false;

            if (headWindows.ActiveJudgeMode == EzEnumJudgeMode.IIDX_HD)
                return BmsArcadeJudgeWindowProvider.IsEarlyEmptyPoor(headWindows.LaneKind, headTimeOffset, headWindows.TotalMultiplier);

            double emptyPoorEarly = headWindows.WindowFor(HitResult.Poor, isEarly: true);
            return Math.Abs(headTimeOffset) < emptyPoorEarly;
        }

        private static HitResult normaliseHeadResult(HitResult headResult)
            => headResult is HitResult.Perfect or HitResult.Great or HitResult.Good or HitResult.Meh
                ? headResult
                : HitResult.Miss;

        private static int severity(HitResult result) => result switch
        {
            HitResult.Perfect => 0,
            HitResult.Great => 1,
            HitResult.Good or HitResult.Ok => 2,
            HitResult.Meh => 3,
            _ => 4,
        };
    }
}
