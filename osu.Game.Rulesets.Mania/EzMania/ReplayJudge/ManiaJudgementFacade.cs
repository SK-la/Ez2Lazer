// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Mania.EzMania.Helper;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.Objects.EzCurrentHitObject;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Mania.EzMania.ReplayJudge
{
    /// <summary>
    /// Describes how an adapter should apply a judgement evaluation to its drawable and processors.
    /// </summary>
    public enum ManiaJudgementResolutionKind
    {
        /// <summary>The selected strategy does not own this object or action.</summary>
        NotHandled,

        /// <summary>The action was handled without producing a judgement.</summary>
        Ignore,

        /// <summary>A final judgement should be applied to the current object.</summary>
        ApplyFinal,

        /// <summary>An additional judgement should be dispatched without completing the current object.</summary>
        DispatchExtra,

        /// <summary>The adapter should apply the object's minimum result.</summary>
        ApplyMinResult,
    }

    /// <summary>
    /// Result of evaluating an object through the selected Mania judgement strategy.
    /// </summary>
    public readonly struct ManiaJudgementResolution
    {
        /// <summary>The action the adapter should perform.</summary>
        public ManiaJudgementResolutionKind Kind { get; }

        /// <summary>The hit result to apply for <see cref="ManiaJudgementResolutionKind.ApplyFinal"/> or <see cref="ManiaJudgementResolutionKind.DispatchExtra"/>.</summary>
        public HitResult Result { get; }

        private ManiaJudgementResolution(ManiaJudgementResolutionKind kind, HitResult result)
        {
            Kind = kind;
            Result = result;
        }

        /// <summary>Creates a result indicating that the strategy does not handle the action.</summary>
        public static ManiaJudgementResolution NotHandled => new ManiaJudgementResolution(ManiaJudgementResolutionKind.NotHandled, HitResult.None);

        /// <summary>Creates a result indicating that the action was handled without a judgement.</summary>
        public static ManiaJudgementResolution Ignore => new ManiaJudgementResolution(ManiaJudgementResolutionKind.Ignore, HitResult.None);

        /// <summary>Creates a result that applies a final judgement to the current object.</summary>
        public static ManiaJudgementResolution ApplyFinal(HitResult result) => new ManiaJudgementResolution(ManiaJudgementResolutionKind.ApplyFinal, result);

        /// <summary>Creates a result that dispatches an additional non-final judgement.</summary>
        public static ManiaJudgementResolution DispatchExtra(HitResult result) => new ManiaJudgementResolution(ManiaJudgementResolutionKind.DispatchExtra, result);

        /// <summary>Creates a result that applies the current object's minimum result.</summary>
        public static ManiaJudgementResolution ApplyMinResult => new ManiaJudgementResolution(ManiaJudgementResolutionKind.ApplyMinResult, HitResult.None);
    }

    /// <summary>
    /// Input data needed to evaluate a note or hold head using a Mania judgement strategy.
    /// </summary>
    public readonly record struct ManiaJudgementNoteRequest
    {
        /// <summary>The hit windows bound to the object for this gameplay session.</summary>
        public HitWindows HitWindows { get; init; }

        /// <summary>The adjusted time offset from the object's start time.</summary>
        public double TimeOffset { get; init; }

        /// <summary>Whether the evaluation was triggered by player input.</summary>
        public bool UserTriggered { get; init; }

        /// <summary>Whether the object represents a hold head.</summary>
        public bool IsLnHead { get; init; }

        /// <summary>The current gameplay time, used by strategies with time-dependent state.</summary>
        public double EventTime { get; init; }

        /// <summary>A stable identifier for the current update frame.</summary>
        public long FrameStableId { get; init; }

        /// <summary>The BPM captured at input time when the caller has it available.</summary>
        public double? PressBpm { get; init; }

        /// <summary>Per-object BMS route state. Required when evaluating the BMS judge mode.</summary>
        public BmsJudgeModeJudgement.BmsRouteState? BmsState { get; init; }

        /// <summary>Whether a broken hold-tail press should be forced to Poor.</summary>
        public bool ForcePoorOnTailHoldBreak { get; init; }

        /// <summary>Whether the press can consume a previously routed post-Bad KPoor.</summary>
        public bool CheckBmsCanRouteOnPress { get; init; }
    }

    /// <summary>
    /// Input data needed to evaluate a hold tail using a Mania judgement strategy.
    /// </summary>
    public readonly record struct ManiaJudgementTailRequest
    {
        /// <summary>The hit windows bound to the tail for this gameplay session.</summary>
        public HitWindows HitWindows { get; init; }

        /// <summary>The adjusted time offset used for judgement.</summary>
        public double TimeOffset { get; init; }

        /// <summary>The raw time offset before gameplay-specific adjustments.</summary>
        public double RawOffset { get; init; }

        /// <summary>Whether the evaluation was triggered by player input.</summary>
        public bool UserTriggered { get; init; }

        /// <summary>Whether the hold head was hit.</summary>
        public bool HeadHit { get; init; }

        /// <summary>Whether the hold has broken.</summary>
        public bool HoldBroken { get; init; }

        /// <summary>Whether the player was holding before this release event.</summary>
        public bool WasHolding { get; init; }

        /// <summary>Whether the hold has recorded a break event.</summary>
        public bool HasHoldBreak { get; init; }

        /// <summary>The current gameplay time, used by strategies with time-dependent state.</summary>
        public double EventTime { get; init; }

        /// <summary>A stable identifier for the current update frame.</summary>
        public long FrameStableId { get; init; }

        /// <summary>The BPM captured at input time when the caller has it available.</summary>
        public double? PressBpm { get; init; }

        /// <summary>Per-object BMS route state. Required when evaluating the BMS judge mode.</summary>
        public BmsJudgeModeJudgement.BmsRouteState? BmsState { get; init; }

        /// <summary>Stable Classic state for the hold, when that mode is active.</summary>
        public StableClassicHoldState? StableClassicState { get; init; }
    }

    /// <summary>
    /// A note and its routing state for column-level BMS post-Bad KPoor selection.
    /// </summary>
    public readonly struct ManiaJudgementLaneTarget
    {
        /// <summary>The chart object represented by this lane target.</summary>
        public HitObject HitObject { get; }

        /// <summary>Whether this chart object has already received its final judgement.</summary>
        public bool IsJudged { get; }

        /// <summary>The BMS routing state associated with this chart object.</summary>
        public BmsJudgeModeJudgement.BmsRouteState BmsState { get; }

        /// <summary>Creates a lane target for shared BMS post-Bad KPoor routing.</summary>
        public ManiaJudgementLaneTarget(HitObject hitObject, bool isJudged, BmsJudgeModeJudgement.BmsRouteState bmsState)
        {
            HitObject = hitObject;
            IsJudged = isJudged;
            BmsState = bmsState;
        }
    }

    /// <summary>
    /// Entry point for rulesets adapting their drawable input to the Mania judgement strategies.
    /// </summary>
    public static class ManiaJudgementFacade
    {
        /// <summary>
        /// Routes an input to a previously Bad BMS object when Mania's shared BMS lane rules select it.
        /// </summary>
        /// <param name="round">The gameplay round created for the frozen environment.</param>
        /// <param name="laneTargets">All press targets currently participating in this lane.</param>
        /// <param name="inputTime">The gameplay time of the press.</param>
        /// <param name="overallDifficulty">The beatmap's overall difficulty.</param>
        /// <param name="bpm">The BPM used for BMS lane windows.</param>
        /// <param name="applyExtraPoor">Called with the selected chart object and adjusted KPoor offset.</param>
        /// <returns>Whether a previous Bad object consumed this input as KPoor.</returns>
        public static bool TryRoutePostBadKPoor(
            ManiaJudgementRound round,
            IReadOnlyList<ManiaJudgementLaneTarget> laneTargets,
            double inputTime,
            double overallDifficulty,
            double bpm,
            Action<HitObject, double> applyExtraPoor)
        {
            if (!round.PoorEnabled || round.Strategy is not BmsJudgeModeJudgement bms)
                return false;

            var helper = new JudgeModeHelper(round.Environment.JudgeMode)
            {
                OverallDifficulty = overallDifficulty,
                BPM = bpm,
            };

            double missEarly = helper.WindowFor(HitResult.Miss, true);
            double missLate = helper.WindowFor(HitResult.Miss, false);
            BmsJudgeModeJudgement.ExpandMissCollectionWindows(helper, 1, ref missEarly, ref missLate);
            var unjudgedCandidates = laneTargets.Where(target =>
                !target.IsJudged
                && inputTime >= target.HitObject.StartTime - missEarly
                && inputTime <= target.HitObject.StartTime + missLate);

            return bms.TryRoutePostBadKPoor(
                laneTargets,
                unjudgedCandidates,
                inputTime,
                round.Environment.OffsetPlusMania,
                helper,
                (target, _, timeOffset) => applyExtraPoor(target, timeOffset));
        }

        /// <summary>
        /// Evaluates a note using the mode strategy and round state selected by Mania.
        /// </summary>
        /// <param name="round">The gameplay round created for the frozen environment.</param>
        /// <param name="request">The object-specific input and timing data.</param>
        /// <returns>A neutral result for the caller to apply to its object and processors.</returns>
        public static ManiaJudgementResolution EvaluateNote(ManiaJudgementRound round, in ManiaJudgementNoteRequest request)
        {
            var evaluation = ManiaJudgementKernel.EvaluateNote(new ManiaJudgementKernel.NoteEvaluationRequest
            {
                Round = round,
                TimeOffset = request.TimeOffset,
                HitWindows = request.HitWindows,
                UserTriggered = request.UserTriggered,
                IsLnHead = request.IsLnHead,
                EventTime = request.EventTime,
                FrameStableId = request.FrameStableId,
                PressBpm = request.PressBpm,
                BmsState = request.BmsState,
                ForcePoorOnTailHoldBreak = request.ForcePoorOnTailHoldBreak,
                CheckBmsCanRouteOnPress = request.CheckBmsCanRouteOnPress,
            });

            publishO2RuntimeState(round);

            return evaluation.Kind switch
            {
                ManiaJudgementKernel.NoteEvaluationKind.NotHandled => ManiaJudgementResolution.NotHandled,
                ManiaJudgementKernel.NoteEvaluationKind.Ignore => ManiaJudgementResolution.Ignore,
                ManiaJudgementKernel.NoteEvaluationKind.ApplyNoteOutcome => resolve(evaluation.NoteOutcome),
                ManiaJudgementKernel.NoteEvaluationKind.ApplyBmsAction => resolve(evaluation.BmsAction, request.BmsState),
                _ => ManiaJudgementResolution.Ignore,
            };
        }

        /// <summary>
        /// Evaluates a hold tail using the mode strategy and round state selected by Mania.
        /// </summary>
        /// <param name="round">The gameplay round created for the frozen environment.</param>
        /// <param name="request">The hold state, input, and timing data.</param>
        /// <returns>A neutral result for the caller to apply to its object and processors.</returns>
        public static ManiaJudgementResolution EvaluateHoldTail(ManiaJudgementRound round, in ManiaJudgementTailRequest request)
        {
            var evaluation = ManiaJudgementKernel.EvaluateHoldTail(new ManiaJudgementKernel.HoldTailEvaluationRequest
            {
                Round = round,
                TimeOffset = request.TimeOffset,
                RawOffset = request.RawOffset,
                HitWindows = request.HitWindows,
                UserTriggered = request.UserTriggered,
                HeadHit = request.HeadHit,
                HoldBroken = request.HoldBroken,
                WasHolding = request.WasHolding,
                HasHoldBreak = request.HasHoldBreak,
                EventTime = request.EventTime,
                FrameStableId = request.FrameStableId,
                PressBpm = request.PressBpm,
                BmsState = request.BmsState,
                StableClassicState = request.StableClassicState,
            });

            publishO2RuntimeState(round);

            if (!evaluation.Handled)
                return ManiaJudgementResolution.NotHandled;

            if (evaluation.ApplyMinResult)
                return ManiaJudgementResolution.ApplyMinResult;

            if (evaluation.BmsAction.Handled)
                return resolve(evaluation.BmsAction, request.BmsState);

            if (evaluation.FinalResult is { } result)
                return ManiaJudgementResolution.ApplyFinal(result);

            return ManiaJudgementResolution.Ignore;
        }

        private static ManiaJudgementResolution resolve(ManiaNoteJudgementOutcome outcome)
            => outcome.Kind switch
            {
                ManiaNoteJudgementOutcomeKind.Apply => ManiaJudgementResolution.ApplyFinal(outcome.Result),
                ManiaNoteJudgementOutcomeKind.DispatchExtra => ManiaJudgementResolution.DispatchExtra(outcome.Result),
                _ => ManiaJudgementResolution.Ignore,
            };

        private static ManiaJudgementResolution resolve(BmsJudgeModeJudgement.DrawableAction action, BmsJudgeModeJudgement.BmsRouteState? state)
        {
            if (state != null)
                BmsJudgeModeJudgement.ApplyRouteState(state, action);

            if (!action.Handled)
                return ManiaJudgementResolution.NotHandled;

            if (action.ApplyFinal)
                return ManiaJudgementResolution.ApplyFinal(BmsJudgeModeJudgement.MapTo(action.Judge));

            if (action.DispatchExtra)
                return ManiaJudgementResolution.DispatchExtra(BmsJudgeModeJudgement.MapTo(action.Judge));

            return ManiaJudgementResolution.Ignore;
        }

        private static void publishO2RuntimeState(ManiaJudgementRound round)
        {
            if (!round.IsO2Jam)
                return;

            O2JudgeModeExtension.PILL_COUNT.Value = round.MutableState.O2PillCount;
            O2JudgeModeExtension.CoolCombo = round.MutableState.O2CoolCombo;
        }
    }
}
