// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Objects.Drawables;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.UI
{
    /// <summary>
    /// Mania playfield whose columns apply LR2 LNTYPE_LONGNOTE on the default ManiaCompatibility route.
    /// </summary>
    internal partial class BmsLr2ManiaPlayfield : ManiaPlayfield
    {
        private readonly IReadOnlyList<BmsMineNote>? mineNotes;

        public BmsLr2ManiaPlayfield(List<StageDefinition> stages, IReadOnlyList<BmsMineNote>? mineNotes = null)
            : base(stages)
        {
            this.mineNotes = mineNotes;
        }

        protected override Stage CreateStage(int firstColumnIndex, StageDefinition stageDefinition, ref ManiaAction columnAction)
            => new BmsLr2ManiaStage(firstColumnIndex, stageDefinition, ref columnAction);

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (mineNotes is not { Count: > 0 })
                return;

            foreach (var stage in Stages)
            {
                foreach (var column in stage.Columns)
                {
                    if (column is BmsLr2ManiaColumn bmsColumn)
                    {
                        var columnMines = mineNotes.Where(m => m.Column == column.Index).ToArray();
                        if (columnMines.Length > 0)
                            bmsColumn.AttachMineOverlay(columnMines);
                    }
                }
            }
        }
    }

    internal partial class BmsLr2ManiaStage : Stage
    {
        public BmsLr2ManiaStage(int firstColumnIndex, StageDefinition definition, ref ManiaAction columnStartAction)
            : base(firstColumnIndex, definition, ref columnStartAction)
        {
        }

        protected override Column CreateColumn(int index, bool isSpecial) => new BmsLr2ManiaColumn(index, isSpecial);
    }

    /// <summary>
    /// Reimplements column key handling so a BMS long note is judged once with LR2 LNTYPE_LONGNOTE rules.
    /// Mania's own column press calls a non-virtual hold starter, so the base handler is skipped for those holds.
    /// </summary>
    internal partial class BmsLr2ManiaColumn : Column, IKeyBindingHandler<ManiaAction>
    {
        private BmsLr2DrawableManiaHoldNote? activeHold;
        private double lastAcceptedPressTime = double.NaN;

        public BmsLr2ManiaColumn(int index, bool isSpecial)
            : base(index, isSpecial)
        {
        }

        public void AttachMineOverlay(IReadOnlyList<BmsMineNote> columnMines)
        {
            if (columnMines.Count > 0)
                HitObjectArea.Add(new BmsMineLaneOverlay(columnMines));
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // Column dependency loading replaces InternalChildren, which drops pools registered in the constructor.
            // Register afterwards so BMS long notes get the LR2 drawables instead of a disposed pool.
            RegisterPool<BmsManiaNote, BmsLr2DrawableManiaNote>(10, 50);
            RegisterPool<BmsManiaHoldNote, BmsLr2DrawableManiaHoldNote>(10, 50);
            RegisterPool<BmsManiaHeadNote, BmsLr2DrawableManiaHoldHead>(10, 50);
            RegisterPool<BmsManiaTailNote, BmsLr2DrawableManiaHoldTail>(10, 50);
        }

        bool IKeyBindingHandler<ManiaAction>.OnPressed(KeyBindingPressEvent<ManiaAction> e)
        {
            if (e.Action != Action.Value)
                return false;

            if (activeHold != null && activeHold.Lr2Holding)
                return true;

            double now = Time.Current;
            BmsPlayMode playMode = BmsPlayModeState.Current;

            if (playMode == BmsPlayMode.IIDX && BmsArcadeJudgeWindowProvider.ShouldSuppressRapidInput(now, lastAcceptedPressTime, BmsTimingProfileState.Current))
                return true;

            lastAcceptedPressTime = now;

            LaneCandidateSnapshot snapshot = collectLaneCandidates(now, playMode);
            BmsLr2DrawableManiaHoldNote? hold = findLongNoteCandidate(snapshot, now, playMode);

            bool handled;

            if (hold == null)
                handled = base.OnPressed(e);
            else
                handled = hold.TryBeginLr2Hold(now);

            if (playMode == BmsPlayMode.LR2)
                applyIncidentalMultiBads(snapshot, now, playMode);

            return handled;
        }

        void IKeyBindingHandler<ManiaAction>.OnReleased(KeyBindingReleaseEvent<ManiaAction> e)
        {
            if (e.Action != Action.Value)
                return;

            if (activeHold != null && activeHold.Lr2Holding)
            {
                activeHold.ReleaseLr2Hold(Time.Current);
                activeHold = null;
                return;
            }

            base.OnReleased(e);
        }

        internal void SetActiveHold(BmsLr2DrawableManiaHoldNote hold)
        {
            activeHold = hold;
            hold.ActiveColumn = this;
        }

        internal void ClearActiveHold(BmsLr2DrawableManiaHoldNote hold)
        {
            if (activeHold == hold)
                activeHold = null;
        }

        private LaneCandidateSnapshot collectLaneCandidates(double now, BmsPlayMode playMode)
        {
            var snapshot = new LaneCandidateSnapshot();

            foreach (DrawableHitObject drawable in HitObjectContainer.Objects)
            {
                if (drawable.Judged || drawable.HitObject == null)
                    continue;

                if (drawable.HitObject is not Note && drawable.HitObject is not HoldNote)
                    continue;

                // A charge note whose head was already consumed (for example by a head BAD) is no longer a press target.
                if (drawable is BmsLr2DrawableManiaHoldNote { HeadWasHit: true })
                    continue;

                HitWindows? hw = drawable is BmsLr2DrawableManiaHoldNote holdDrawable
                    ? holdDrawable.Head.HitObject.HitWindows
                    : drawable.HitObject.HitWindows;

                double goodEarly = hw is BmsHitWindows bmsGoodEarly ? bmsGoodEarly.WindowFor(HitResult.Good, isEarly: true) : (hw?.WindowFor(HitResult.Good) ?? 100);
                double goodLate = hw is BmsHitWindows bmsGoodLate ? bmsGoodLate.WindowFor(HitResult.Good, isEarly: false) : goodEarly;
                double badEarly = hw is BmsHitWindows bmsBadEarly ? bmsBadEarly.WindowFor(HitResult.Meh, isEarly: true) : (hw?.WindowFor(HitResult.Meh) ?? 200);
                double badLate = hw is BmsHitWindows bmsBadLate ? bmsBadLate.WindowFor(HitResult.Miss, isEarly: false) : (hw?.WindowFor(HitResult.Miss) ?? 200);

                double offset = now - drawable.HitObject.StartTime;

                if (playMode == BmsPlayMode.IIDX)
                {
                    BmsJudgeLaneKind laneKind = hw is BmsHitWindows bmsLane ? bmsLane.LaneKind : BmsJudgeLaneKind.Key;
                    double rateCompensation = hw is BmsHitWindows bmsRate ? bmsRate.TotalMultiplier : 1.0;

                    if (!BmsArcadeJudgeWindowProvider.IsInLaneCandidateWindow(laneKind, offset, rateCompensation))
                        continue;
                }
                else
                {
                    double searchEarly = hw is BmsHitWindows bmsHw ? bmsHw.WindowFor(HitResult.Poor, isEarly: true) : (hw?.WindowFor(HitResult.Poor) ?? 1000);
                    if (offset < -searchEarly || offset > badLate)
                        continue;
                }

                int id = snapshot.Candidates.Count;
                snapshot.ById[id] = drawable;
                snapshot.Candidates.Add(new BmsLaneCandidate(
                    id,
                    drawable.HitObject.StartTime,
                    drawable is BmsLr2DrawableManiaHoldNote,
                    goodEarly,
                    goodLate,
                    badEarly,
                    badLate));
            }

            return snapshot;
        }

        private static BmsLr2DrawableManiaHoldNote? findLongNoteCandidate(LaneCandidateSnapshot snapshot, double now, BmsPlayMode playMode)
        {
            BmsLaneCandidate? selected = selectPrimary(snapshot, now, playMode);

            if (selected == null || !snapshot.ById.TryGetValue(selected.Value.Id, out DrawableHitObject? target))
                return null;

            return target as BmsLr2DrawableManiaHoldNote;
        }

        private static BmsLaneCandidate? selectPrimary(LaneCandidateSnapshot snapshot, double now, BmsPlayMode playMode)
        {
            EzEnumJudgePrecedence configured = GlobalConfigStore.EzConfig.Get<EzEnumJudgePrecedence>(Ez2Setting.JudgePrecedence);
            EzEnumJudgePrecedence precedence = BmsLaneCandidateSelector.ResolvePrecedence(playMode, configured);
            return BmsLaneCandidateSelector.SelectPrimary(snapshot.Candidates, now, precedence);
        }

        /// <summary>
        /// Applies incidental multi-BAD collection in rank-based mode: when a press judged a primary note, other same-lane
        /// notes that sit in the BAD zone are judged BAD on the same press.
        /// </summary>
        private void applyIncidentalMultiBads(LaneCandidateSnapshot snapshot, double now, BmsPlayMode playMode)
        {
            if (snapshot.Candidates.Count < 2)
                return;

            BmsLaneCandidate? selected = selectPrimary(snapshot, now, playMode);

            // The note route may pick a different primary than the selector, so when the selected candidate was not
            // judged by this press, the primary is the candidate the press actually judged.
            if (selected == null || !snapshot.ById.TryGetValue(selected.Value.Id, out DrawableHitObject? primary) || !wasJudgedByPress(primary))
            {
                selected = null;

                foreach (BmsLaneCandidate candidate in snapshot.Candidates.OrderBy(c => c.NoteTime))
                {
                    if (snapshot.ById.TryGetValue(candidate.Id, out DrawableHitObject? drawable) && wasJudgedByPress(drawable))
                    {
                        selected = candidate;
                        break;
                    }
                }
            }

            if (selected == null)
                return;

            foreach (BmsLaneCandidate bad in BmsLaneCandidateSelector.CollectMultiBads(snapshot.Candidates, selected.Value, now))
            {
                if (!snapshot.ById.TryGetValue(bad.Id, out DrawableHitObject? drawable))
                    continue;

                switch (drawable)
                {
                    case BmsLr2DrawableManiaNote note:
                        note.ApplyIncidentalBad();
                        break;

                    case BmsLr2DrawableManiaHoldNote hold:
                        hold.ApplyIncidentalBad();
                        break;
                }
            }
        }

        private static bool wasJudgedByPress(DrawableHitObject primary)
        {
            if (primary is BmsLr2DrawableManiaHoldNote hold)
                return hold.HeadWasHit || hold.Head.Judged || hold.Tail.Judged;

            return primary.Judged;
        }

        private sealed class LaneCandidateSnapshot
        {
            public List<BmsLaneCandidate> Candidates { get; } = new List<BmsLaneCandidate>();

            public Dictionary<int, DrawableHitObject> ById { get; } = new Dictionary<int, DrawableHitObject>();
        }
    }

    internal partial class BmsLr2DrawableManiaHoldNote : DrawableHoldNote
    {
        public bool Lr2Holding { get; private set; }

        public HitResult HeadJudgeResult { get; private set; } = HitResult.None;

        public bool HeadWasHit { get; private set; }

        /// <summary>
        /// Set when lr2oraja multi-BAD handling judged this CN / HCN head as an incidental BAD. The head is consumed,
        /// but the key is not holding this note, so its tail still settles as a missed end.
        /// </summary>
        private bool incidentalChargeHeadBad;

        public BmsLongNoteMode LongNoteMode => (HitObject as BmsManiaHoldNote)?.LongNoteMode ?? BmsLongNoteMode.LongNote;

        private bool isChargeNote => LongNoteMode is BmsLongNoteMode.ChargeNote or BmsLongNoteMode.HellChargeNote;

        /// <summary>
        /// Column that recorded this drawable as its active hold. Kept so the column can be cleared when the drawable
        /// returns to the pool, at which point it is no longer in the hierarchy.
        /// </summary>
        internal BmsLr2ManiaColumn? ActiveColumn { get; set; }

        public BmsLr2DrawableManiaHoldNote()
        {
        }

        public BmsLr2DrawableManiaHoldNote(HoldNote hitObject)
            : base(hitObject)
        {
        }

        protected override void OnApply()
        {
            base.OnApply();
            resetLr2HoldState();
        }

        protected override void OnFree()
        {
            // Pooled drawables are reused for later long notes, so LR2 hold state must not survive into the next note.
            resetLr2HoldState();
            base.OnFree();
        }

        private void resetLr2HoldState()
        {
            ActiveColumn?.ClearActiveHold(this);
            ActiveColumn = null;
            Lr2Holding = false;
            HeadWasHit = false;
            HeadJudgeResult = HitResult.None;
            incidentalChargeHeadBad = false;
        }

        /// <summary>
        /// Judges this long note as an incidental BAD collected by lr2oraja multi-BAD handling on another note's press.
        /// Classic LN scores once, so the BAD lands on the tail. CN / HCN judge the head BAD and consume it without
        /// starting a hold; the tail is left to its own missed-end settlement.
        /// </summary>
        internal void ApplyIncidentalBad()
        {
            if (HeadWasHit || Tail.AllJudged)
                return;

            if (isChargeNote)
            {
                // The head is consumed by the incidental BAD, so the note is neither re-selected by a later press
                // nor treated as a missed head (which would judge the head POOR) once its window closes.
                HeadWasHit = true;
                HeadJudgeResult = HitResult.Meh;
                incidentalChargeHeadBad = true;

                if (Head is BmsLr2DrawableManiaHoldHead chargeHead)
                    chargeHead.ApplyLr2Result(HitResult.Meh);

                return;
            }

            HeadWasHit = true;

            if (Head is BmsLr2DrawableManiaHoldHead head)
                head.MarkHeadConsumed();

            applyTail(HitResult.Meh);
        }

        public bool TryBeginLr2Hold(double currentTime)
        {
            if (HeadWasHit || Tail.AllJudged)
                return false;

            if (Head.HitObject.HitWindows is not BmsHitWindows headWindows)
                return false;

            double headOffset = currentTime - Head.HitObject.StartTime;

            if (isChargeNote)
            {
                var playMode = BmsPlayModeState.Current;
                BmsChargeHeadOutcome chargeOutcome = BmsLr2LongNoteRules.EvaluateChargeHeadPress(headWindows, headOffset, playMode);

                if (chargeOutcome.ConsumesHead)
                {
                    HeadJudgeResult = chargeOutcome.HeadResult;
                    HeadWasHit = true;

                    if (Head is BmsLr2DrawableManiaHoldHead chargeHead)
                        chargeHead.ApplyLr2Result(chargeOutcome.HeadResult);

                    if (chargeOutcome.StartsHold)
                    {
                        Lr2Holding = true;
                        Result.ReportHoldState(currentTime, true);
                        this.FindClosestParent<BmsLr2ManiaColumn>()?.SetActiveHold(this);
                    }
                    else if (LongNoteMode == BmsLongNoteMode.ChargeNote)
                    {
                        // IIDX CN head BAD consumes head and disables normal tail judgement without a second timeout POOR.
                        applyTail(HitResult.IgnoreHit);
                    }

                    return true;
                }

                if (chargeOutcome.IsEmptyPoor && Head is BmsLr2DrawableManiaHoldHead chargePoorHead)
                {
                    chargePoorHead.EmitEmptyPoor();
                    return true;
                }

                return true;
            }

            BmsLr2LongNoteHeadOutcome outcome = BmsLr2LongNoteRules.EvaluateHeadPress(headWindows, headOffset);

            if (outcome.StartsHold)
            {
                HeadJudgeResult = outcome.HeadResult;
                HeadWasHit = true;
                Lr2Holding = true;
                Result.ReportHoldState(currentTime, true);

                if (Head is BmsLr2DrawableManiaHoldHead head)
                    head.MarkHeadConsumed();

                this.FindClosestParent<BmsLr2ManiaColumn>()?.SetActiveHold(this);
                return true;
            }

            if (outcome.IsEmptyPoor && Head is BmsLr2DrawableManiaHoldHead poorHead)
            {
                poorHead.EmitEmptyPoor();
                return true;
            }

            // Late BAD and presses outside the LN head window are ignored, and must not fall through to mania.
            return true;
        }

        public void ReleaseLr2Hold(double currentTime)
        {
            if (!Lr2Holding || Tail.AllJudged)
                return;

            Lr2Holding = false;
            Result.ReportHoldState(currentTime, false);
            settle(currentTime - Tail.HitObject.StartTime);
        }

        protected override void Update()
        {
            base.Update();

            if (Tail.AllJudged)
                return;

            double tailOffset = Time.Current - Tail.HitObject.StartTime;

            if (!HeadWasHit || incidentalChargeHeadBad)
            {
                double headOffset = Time.Current - Head.HitObject.StartTime;
                HitWindows? headWindows = Head.HitObject.HitWindows;

                bool headMissed = headWindows != null
                    ? headOffset > 0 && !headWindows.CanBeHit(headOffset)
                    : headOffset > 0;

                if (headMissed || tailOffset >= 0)
                {
                    if (isChargeNote)
                    {
                        // An incidental BAD already judged the head, so only the tail is left to settle.
                        if (!incidentalChargeHeadBad && Head is BmsLr2DrawableManiaHoldHead missedChargeHead)
                            missedChargeHead.ApplyLr2Result(HitResult.Miss);

                        if (BmsPlayModeState.Current == BmsPlayMode.IIDX && LongNoteMode == BmsLongNoteMode.ChargeNote)
                            applyTail(HitResult.IgnoreHit);
                        else
                            applyTail(HitResult.Miss);
                    }
                    else
                    {
                        if (Head is BmsLr2DrawableManiaHoldHead missedHead)
                            missedHead.MarkHeadConsumed();

                        applyTail(BmsLr2LongNoteRules.EvaluateHeadMiss());
                    }
                }

                return;
            }

            if (Lr2Holding)
            {
                if (isChargeNote)
                {
                    HitWindows? tailWindows = Tail.HitObject.HitWindows;
                    bool tailTimedOut = tailWindows != null
                        ? tailOffset > 0 && !tailWindows.CanBeHit(tailOffset)
                        : tailOffset > 0;

                    if (tailTimedOut)
                    {
                        Lr2Holding = false;
                        Result.ReportHoldState(Time.Current, false);
                        applyTail(HitResult.Miss);
                        this.FindClosestParent<BmsLr2ManiaColumn>()?.ClearActiveHold(this);
                    }
                }
                else if (tailOffset >= 0)
                {
                    Lr2Holding = false;
                    Result.ReportHoldState(Time.Current, false);
                    settle(tailOffset);
                    this.FindClosestParent<BmsLr2ManiaColumn>()?.ClearActiveHold(this);
                }
            }
        }

        private void settle(double releaseTimeOffset)
        {
            if (Tail.HitObject.HitWindows is not BmsHitWindows tailWindows)
                return;

            HitResult tailResult = isChargeNote
                ? BmsLr2LongNoteRules.EvaluateChargeTailRelease(tailWindows, releaseTimeOffset)
                : BmsLr2LongNoteRules.EvaluateRelease(tailWindows, HeadJudgeResult, releaseTimeOffset);

            applyTail(tailResult);
        }

        private void applyTail(HitResult result)
        {
            if (Tail is BmsLr2DrawableManiaHoldTail tail)
                tail.ApplyLr2Result(result);
        }
    }

    internal partial class BmsLr2DrawableManiaHoldHead : DrawableHoldNoteHead
    {
        public BmsLr2DrawableManiaHoldHead()
        {
        }

        public BmsLr2DrawableManiaHoldHead(HeadNote headNote)
            : base(headNote)
        {
        }

        public void MarkHeadConsumed()
        {
            if (!Judged)
                ApplyResult(HitResult.IgnoreHit);
        }

        public void ApplyLr2Result(HitResult result)
        {
            if (!Judged)
                ApplyResult(BmsLr2LongNoteRules.ApplyJudgementResult, result);
        }

        public void EmitEmptyPoor() => DispatchNewResult(HitResult.Poor);

        protected override void CheckForResult(bool userTriggered, double timeOffset)
        {
            if (Judged)
                return;

            if (!userTriggered && HitObject.HitWindows != null && !HitObject.HitWindows.CanBeHit(timeOffset) && timeOffset > 0)
            {
                if (HitObject is BmsManiaHeadNote { LongNoteMode: not BmsLongNoteMode.LongNote })
                    ApplyLr2Result(HitResult.Miss);
                else
                    ApplyResult(HitResult.IgnoreHit);
            }
        }
    }

    internal partial class BmsLr2DrawableManiaHoldTail : DrawableHoldNoteTail
    {
        public BmsLr2DrawableManiaHoldTail()
        {
        }

        public BmsLr2DrawableManiaHoldTail(TailNote tailNote)
            : base(tailNote)
        {
        }

        public void ApplyLr2Result(HitResult result)
        {
            if (!Judged)
                ApplyResult(BmsLr2LongNoteRules.ApplyJudgementResult, result);
        }

        protected override void CheckForResult(bool userTriggered, double timeOffset)
        {
        }
    }
}
