// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.EzMania.Helper;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BMS.Objects.Drawables
{
    public partial class DrawableBMSNote : DrawableBMSHitObject<BMSNote>, IKeyBindingHandler<BMSAction>
    {
        private const float note_height = 20f;

        [Resolved]
        private BMSStageLayout stageLayout { get; set; } = null!;

        [Resolved]
        private UI.DrawableBMSRuleset drawableRuleset { get; set; } = null!;

        private Drawable noteBody = null!;

        public DrawableBMSNote()
            : this(null!)
        {
        }

        public DrawableBMSNote(BMSNote? hitObject)
            : base(hitObject)
        {
            Height = note_height;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            noteBody = new SkinnableDrawable(new ManiaSkinComponentLookup(ManiaSkinComponents.Note), _ => new Box
            {
                RelativeSizeAxes = Axes.Both,
            });
            AddInternal(noteBody);
        }

        protected override void CheckForResult(bool userTriggered, double timeOffset)
        {
            if (HitObject is BMSHoldNoteTail)
            {
                var hold = this.FindClosestParent<DrawableBMSHoldNote>();
                bool isRelease = tailDrawable.TryConsumeRelease(out bool wasHolding);

                if (hold != null && HitObject.HitWindows is BmsHitWindows tailWindows)
                {
                    if (!hold.HeadWasHit)
                    {
                        if (!HitObject.HitWindows.CanBeHit(timeOffset) || timeOffset >= 0)
                            applyFinalResult(BmsLr2LongNoteRules.EvaluateHeadMiss());
                        return;
                    }

                    if (isRelease || timeOffset >= 0)
                    {
                        HitResult finalResult = BmsLr2LongNoteRules.EvaluateRelease(tailWindows, hold.HeadJudgeResult, timeOffset);
                        applyFinalResult(finalResult);
                    }

                    return;
                }

                var resolution = hold == null
                    ? drawableRuleset.EvaluateNote(this, timeOffset, isRelease)
                    : drawableRuleset.EvaluateHoldTail(this, timeOffset, isRelease, hold.HeadWasHit, wasHolding || hold.IsHolding, hold.HoldBroken);

                applyResolution(resolution, userTriggered: isRelease, timeOffset);
                return;
            }

            applyResolution(drawableRuleset.EvaluateNote(this, timeOffset, userTriggered), userTriggered, timeOffset);
        }

        private DrawableBMSHoldNoteTail tailDrawable => (DrawableBMSHoldNoteTail)this;

        private void applyResolution(ManiaJudgementResolution resolution, bool userTriggered, double timeOffset)
        {
            switch (resolution.Kind)
            {
                case ManiaJudgementResolutionKind.NotHandled:
                    if (!userTriggered)
                    {
                        if (!HitObject.HitWindows.CanBeHit(timeOffset))
                            ApplyMinResult();

                        return;
                    }

                    HitResult result = HitObject.HitWindows.ResultFor(timeOffset);
                    if (result != HitResult.None)
                        applyFinalResult(result);
                    break;

                case ManiaJudgementResolutionKind.Ignore:
                    break;

                case ManiaJudgementResolutionKind.ApplyMinResult:
                    ApplyMinResult();
                    break;

                case ManiaJudgementResolutionKind.ApplyFinal:
                    applyFinalResult(resolution.Result);
                    break;

                case ManiaJudgementResolutionKind.DispatchExtra:
                    this.FindClosestParent<UI.BMSColumn>()?.MarkTransientPoor();
                    drawableRuleset.ApplyPoorHitResult(Time.Current, timeOffset);
                    break;
            }
        }

        protected void EmitEmptyPoor(double timeOffset) => drawableRuleset.ApplyPoorHitResult(Time.Current, timeOffset);

        private void applyFinalResult(HitResult result)
        {
            var judgeMode = drawableRuleset.JudgementRound.Environment.JudgeMode;

            ApplyResult(static (judgement, data) =>
            {
                judgement.Type = data.result;

                if (data.result == HitResult.Miss || (data.result == HitResult.Meh && JudgeModeHelper.MehBreaksCombo(data.judgeMode)))
                    judgement.IsComboHit = false;
            }, (result, judgeMode));
        }

        public bool OnPressed(KeyBindingPressEvent<BMSAction> e)
        {
            if (e.Action == stageLayout.ActionFor(HitObject))
            {
                var column = this.FindClosestParent<UI.BMSColumn>();

                if (column?.TryRouteRepeatedNoteKPoor(e) == true)
                    return true;

                if (CheckHittable?.Invoke(this, Time.Current) == false)
                    return false;

                bool consumed = UpdateResult(true);
                return consumed || column?.ConsumeTransientPoor() == true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<BMSAction> e)
        {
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
}

