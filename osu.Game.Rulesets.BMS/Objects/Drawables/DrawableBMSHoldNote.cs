// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BMS.Objects.Drawables
{
    public partial class DrawableBMSHoldNote : DrawableBMSHitObject<BMSHoldNote>, IKeyBindingHandler<BMSAction>
    {
        private const float note_height = 20f;

        [Resolved]
        private BMSStageLayout stageLayout { get; set; } = null!;

        private Container bodyContainer = null!;
        private Drawable noteBody = null!;
        private Drawable noteHead = null!;
        private Drawable noteTail = null!;

        private DrawableBMSHoldNoteBody? body;
        private DrawableBMSHoldNoteTail? tail;

        internal bool IsHolding { get; private set; }

        internal HitResult HeadJudgeResult { get; private set; } = HitResult.None;

        internal bool HeadWasHit => HeadJudgeResult != HitResult.None;

        internal DrawableBMSHoldNoteHead? Head { get; private set; }

        internal bool HoldBroken => false;

        internal bool IsChartNoteJudged => HeadWasHit || tail?.Judged == true || AllJudged;

        public DrawableBMSHoldNote()
            : this(null!)
        {
        }

        public DrawableBMSHoldNote(BMSHoldNote? hitObject)
            : base(hitObject)
        {
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            AddInternal(bodyContainer = new Container
            {
                RelativeSizeAxes = Axes.X,
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
                Children = new[]
                {
                    // Body (the hold bar)
                    noteBody = new SkinnableDrawable(new ManiaSkinComponentLookup(ManiaSkinComponents.HoldNoteBody), _ => new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                    })
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                    // Head
                    noteHead = new SkinnableDrawable(new ManiaSkinComponentLookup(ManiaSkinComponents.HoldNoteHead), _ => new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                    })
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = note_height,
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                    },
                    // Tail
                    noteTail = new SkinnableDrawable(new ManiaSkinComponentLookup(ManiaSkinComponents.HoldNoteTail), _ => new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                    })
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = note_height,
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                    },
                }
            });
        }

        protected override void Update()
        {
            base.Update();

            // Calculate visual height based on duration and scroll speed
            // This is a simplified calculation
            float height = (float)(HitObject.Duration * 0.5f); // Adjust multiplier based on scroll speed
            Height = height;
            bodyContainer.Height = height;
        }

        protected override void CheckForResult(bool userTriggered, double timeOffset)
        {
            if (tail == null)
                return;

            if (!tail.AllJudged && Time.Current >= HitObject.EndTime)
                tail.TriggerUpdate(false);

            if (!tail.AllJudged)
                return;

            ApplyResult(tail.IsHit ? HitResult.Great : HitResult.Miss);
        }

        protected override DrawableHitObject CreateNestedHitObject(HitObject hitObject)
        {
            switch (hitObject)
            {
                case BMSHoldNoteHead holdHead:
                    return new DrawableBMSHoldNoteHead(holdHead);

                case BMSHoldNoteTail holdTail:
                    return new DrawableBMSHoldNoteTail(holdTail);

                case BMSHoldNoteBody holdBody:
                    return new DrawableBMSHoldNoteBody(holdBody);
            }

            return base.CreateNestedHitObject(hitObject);
        }

        protected override void AddNestedHitObject(DrawableHitObject hitObject)
        {
            base.AddNestedHitObject(hitObject);

            switch (hitObject)
            {
                case DrawableBMSHoldNoteHead nestedHead:
                    Head = nestedHead;
                    break;

                case DrawableBMSHoldNoteBody nestedBody:
                    body = nestedBody;
                    break;

                case DrawableBMSHoldNoteTail nestedTail:
                    tail = nestedTail;
                    break;
            }
        }

        protected override void ClearNestedHitObjects()
        {
            base.ClearNestedHitObjects();
            Head = null;
            body = null;
            tail = null;
        }

        public bool OnPressed(KeyBindingPressEvent<BMSAction> e)
        {
            if (AllJudged)
                return false;

            if (e.Action == stageLayout.ActionFor(HitObject))
            {
                var column = this.FindClosestParent<UI.BMSColumn>();

                if (column?.TryRouteRepeatedNoteKPoor(e) == true)
                    return true;

                if (CheckHittable?.Invoke(this, Time.Current) == false)
                    return false;

                if (Head == null || tail == null)
                    return false;

                // Do not begin holds deep into the tail miss-lenience window.
                if (Time.Current > tail.HitObject.StartTime && !tail.HitObject.HitWindows.CanBeHit(Time.Current - tail.HitObject.StartTime))
                    return false;

                if (Head.HitObject.HitWindows is BmsHitWindows headWindows)
                {
                    double headOffset = Time.Current - Head.HitObject.StartTime;
                    var outcome = BmsLr2LongNoteRules.EvaluateHeadPress(headWindows, headOffset);

                    if (outcome.StartsHold)
                    {
                        HeadJudgeResult = outcome.HeadResult;
                        IsHolding = true;
                        Head.MarkHeadConsumed();
                        return true;
                    }

                    if (outcome.IsEmptyPoor)
                    {
                        column?.MarkTransientPoor();
                        Head.TriggerEmptyPoor(headOffset);
                        return true;
                    }

                    return false;
                }

                bool consumed = Head.TriggerUpdate(true);
                IsHolding = Head.IsHit;
                if (IsHolding)
                    HeadJudgeResult = HitResult.Perfect;
                return consumed || column?.ConsumeTransientPoor() == true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<BMSAction> e)
        {
            if (AllJudged)
                return;

            if (e.Action == stageLayout.ActionFor(HitObject))
            {
                if (!IsHolding || tail == null)
                    return;

                tail.TriggerRelease(IsHolding);
                IsHolding = false;
            }
        }

        public override void MissForcefully()
        {
            IsHolding = false;
            Head?.MissForcefully();
            body?.MissForcefully();
            tail?.MissForcefully();
            base.MissForcefully();
        }

        protected override void UpdateHitStateTransforms(ArmedState state)
        {
            switch (state)
            {
                case ArmedState.Hit:
                    this.FadeOut(100);
                    break;

                case ArmedState.Miss:
                    this.FadeColour(Color4.Red, 100);
                    this.FadeOut(100);
                    break;
            }
        }
    }

    public partial class DrawableBMSHoldNoteHead : DrawableBMSNote
    {
        public DrawableBMSHoldNoteHead(BMSHoldNoteHead hitObject)
            : base(hitObject)
        {
            Alpha = 0;
        }

        public bool TriggerUpdate(bool userTriggered) => UpdateResult(userTriggered);

        public void MarkHeadConsumed() => ApplyResult(HitResult.IgnoreHit);

        public void TriggerEmptyPoor(double timeOffset) => EmitEmptyPoor(timeOffset);
    }

    public partial class DrawableBMSHoldNoteTail : DrawableBMSNote
    {
        private bool pendingRelease;
        private bool wasHoldingOnRelease;

        public DrawableBMSHoldNoteTail(BMSHoldNoteTail hitObject)
            : base(hitObject)
        {
            Alpha = 0;
        }

        public bool TriggerUpdate(bool userTriggered) => UpdateResult(userTriggered);

        public void ApplyLr2Result(HitResult result) => ApplyResult(BmsLr2LongNoteRules.ApplyJudgementResult, result);

        public bool TriggerRelease(bool wasHolding)
        {
            pendingRelease = true;
            wasHoldingOnRelease = wasHolding;
            return UpdateResult(false);
        }

        internal bool TryConsumeRelease(out bool wasHolding)
        {
            bool release = pendingRelease;
            wasHolding = wasHoldingOnRelease;
            pendingRelease = false;
            wasHoldingOnRelease = false;
            return release;
        }
    }

    public partial class DrawableBMSHoldNoteBody : DrawableBMSHitObject<BMSHoldNoteBody>
    {
        public DrawableBMSHoldNoteBody(BMSHoldNoteBody hitObject)
            : base(hitObject)
        {
            Alpha = 0;
            RelativeSizeAxes = Axes.X;
        }

        protected override void CheckForResult(bool userTriggered, double timeOffset)
        {
        }
    }
}
