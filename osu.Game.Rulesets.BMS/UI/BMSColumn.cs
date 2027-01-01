// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Pooling;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Platform;
using osu.Game.Extensions;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects.Drawables;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Rulesets.Mania.UI.Components;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.UI.Scrolling;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BMS.UI
{
    /// <summary>
    /// A single column in the BMS playfield. Reuses mania skin components via a hidden <see cref="Mania.UI.Column"/>
    /// (<see cref="skinDependencyColumn"/>): <see cref="Mania.UI.Column.Index"/> matches this lane,
    /// <see cref="Mania.UI.Column.IsSpecial"/> mirrors BMS scratch, and <see cref="Mania.UI.Column.Action"/> follows <see cref="BMSStageLayout.ManiaSkinActionForColumn"/>.
    /// </summary>
    public partial class BMSColumn : ScrollingPlayfield, IKeyBindingHandler<BMSAction>
    {
        public readonly int ColumnIndex;

        /// <summary>
        /// Provides <c>Resolved</c> <see cref="Column"/> for <see cref="DefaultColumnBackground"/>, <see cref="DefaultHitTarget"/>, <see cref="DefaultKeyArea"/> and skin colour lookup.
        /// </summary>
        [Cached]
        private readonly Column skinDependencyColumn;

        private readonly SkinnableDrawable skinColumnBackground;
        private readonly SkinnableDrawable skinHitTarget;
        private readonly SkinnableDrawable skinKeyArea;
        private readonly Container explosionContainer;
        private readonly DrawablePool<PoolableHitExplosion> hitExplosionPool;
        private readonly BMSOrderedHitPolicy hitPolicy;
        private bool transientPoorHandled;
        private KeyBindingPressEvent<BMSAction>? repeatedNoteRouteEvent;
        private bool repeatedNoteRouteResult;
        private KeyBindingPressEvent<BMSAction>? rapidInputCheckedEvent;
        private bool rapidInputSuppressed;
        private double lastAcceptedPressTime = double.NaN;

        [Resolved]
        private BMSStageLayout stageLayout { get; set; } = null!;

        [Resolved]
        private DrawableBMSRuleset drawableRuleset { get; set; } = null!;

        public BMSColumn(int columnIndex, bool isScratch)
        {
            ColumnIndex = columnIndex;

            hitPolicy = new BMSOrderedHitPolicy(HitObjectContainer);

            RelativeSizeAxes = Axes.Y;
            Anchor = Anchor.TopLeft;
            Origin = Anchor.TopLeft;

            skinDependencyColumn = new Column(columnIndex, isScratch)
            {
                Alpha = 0,
                RelativeSizeAxes = Axes.Both,
                Action = { Value = BMSStageLayout.ManiaSkinActionForColumn(columnIndex) }
            };

            InternalChildren = new Drawable[]
            {
                skinDependencyColumn,
                skinColumnBackground = new SkinnableDrawable(new ManiaSkinComponentLookup(ManiaSkinComponents.ColumnBackground), _ => new DefaultColumnBackground())
                {
                    RelativeSizeAxes = Axes.Both,
                },
                new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 20,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Child = skinHitTarget = new SkinnableDrawable(new ManiaSkinComponentLookup(ManiaSkinComponents.HitTarget), _ => new DefaultHitTarget())
                    {
                        RelativeSizeAxes = Axes.Both,
                    }
                },
                skinKeyArea = new SkinnableDrawable(new ManiaSkinComponentLookup(ManiaSkinComponents.KeyArea), _ => new DefaultKeyArea())
                {
                    RelativeSizeAxes = Axes.Both,
                },
                HitObjectContainer,
                explosionContainer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                },
                hitExplosionPool = new DrawablePool<PoolableHitExplosion>(10),
            };
        }

        [BackgroundDependencyLoader]
        private void load(GameHost host)
        {
            skinDependencyColumn.ApplyGameWideClock(host);
            skinColumnBackground.ApplyGameWideClock(host);
            skinHitTarget.ApplyGameWideClock(host);
            skinKeyArea.ApplyGameWideClock(host);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            NewResult += onOrderedHitNewResult;
        }

        protected override void Dispose(bool isDisposing)
        {
            NewResult -= onOrderedHitNewResult;
            base.Dispose(isDisposing);
        }

        protected override void Update()
        {
            base.Update();
            transientPoorHandled = false;
            repeatedNoteRouteEvent = null;
            rapidInputCheckedEvent = null;
        }

        private void onOrderedHitNewResult(DrawableHitObject judgedObject, JudgementResult result)
        {
            if (judgedObject is DrawableBMSHitObject bms)
                drawableRuleset.MarkChartNoteJudged(bms.HitObject);

            if (result.IsHit)
                hitPolicy.HandleHit(judgedObject);

            if (!result.IsHit || !judgedObject.DisplayResult || !DisplayJudgements.Value)
                return;

            explosionContainer.Add(hitExplosionPool.Get(e => e.Apply(result)));
        }

        internal void MarkTransientPoor() => transientPoorHandled = true;

        internal bool ConsumeTransientPoor()
        {
            if (!transientPoorHandled)
                return false;

            transientPoorHandled = false;
            return true;
        }

        internal bool TrySuppressRapidInput(KeyBindingPressEvent<BMSAction> e)
        {
            if (ReferenceEquals(e, rapidInputCheckedEvent))
                return rapidInputSuppressed;

            rapidInputCheckedEvent = e;

            if (drawableRuleset.ActiveBmsMode != BmsPlayMode.IIDX)
            {
                rapidInputSuppressed = false;
                return false;
            }

            double now = Time.Current;

            if (BmsArcadeJudgeWindowProvider.ShouldSuppressRapidInput(now, lastAcceptedPressTime, BmsTimingProfileState.Current))
            {
                rapidInputSuppressed = true;
                return true;
            }

            lastAcceptedPressTime = now;
            rapidInputSuppressed = false;
            return false;
        }

        internal bool TryRouteRepeatedNoteKPoor(KeyBindingPressEvent<BMSAction> e)
        {
            if (TrySuppressRapidInput(e))
                return true;

            if (ReferenceEquals(e, repeatedNoteRouteEvent))
                return repeatedNoteRouteResult;

            repeatedNoteRouteEvent = e;
            double inputTime = Time.Current;
            var laneTargets = new List<DrawableBMSNote>();

            foreach (var drawable in HitObjectContainer.AliveObjects)
            {
                if (drawable is DrawableBMSHoldNote { IsHolding: false, Head: { } head })
                    laneTargets.Add(head);
                else if (drawable is DrawableBMSNote note && note is not DrawableBMSHoldNoteTail)
                    laneTargets.Add(note);
            }

            repeatedNoteRouteResult = drawableRuleset.TryRouteRepeatedNoteKPoor(laneTargets, inputTime);
            return repeatedNoteRouteResult;
        }

        protected override void OnNewDrawableHitObject(DrawableHitObject drawableHitObject)
        {
            base.OnNewDrawableHitObject(drawableHitObject);

            if (drawableHitObject is DrawableBMSHitObject bms)
            {
                bms.AccentColour.BindTo(skinDependencyColumn.AccentColour);
                bms.CheckHittable = hitPolicy.IsHittable;
            }
        }

        public static Color4 GetColumnColour(int columnIndex)
        {
            return columnIndex switch
            {
                0 => new Color4(255, 0, 0, 255),
                1 => new Color4(255, 255, 255, 255),
                2 => new Color4(0, 150, 255, 255),
                3 => new Color4(255, 255, 255, 255),
                4 => new Color4(0, 150, 255, 255),
                5 => new Color4(255, 255, 255, 255),
                6 => new Color4(0, 150, 255, 255),
                7 => new Color4(255, 255, 255, 255),
                _ => new Color4(200, 200, 200, 255),
            };
        }

        public bool OnPressed(KeyBindingPressEvent<BMSAction> e)
        {
            if (e.Action != stageLayout.ActionForColumn(ColumnIndex))
                return false;

            if (TrySuppressRapidInput(e))
                return true;

            if (ConsumeTransientPoor())
                return true;

            return drawableRuleset.TryApplyEmptyPoor(Time.Current, ColumnIndex);
        }

        public void OnReleased(KeyBindingReleaseEvent<BMSAction> e)
        {
        }
    }
}
