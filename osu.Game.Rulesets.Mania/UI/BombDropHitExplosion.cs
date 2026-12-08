// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Animations;
using osu.Framework.Graphics.Containers;
using osu.Game.EzOsuGame;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mania.EzMania.Mods.LAsMods;
using osu.Game.Rulesets.Mania.Skinning.Default;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI.Scrolling;

namespace osu.Game.Rulesets.Mania.UI
{
    /// <summary>
    /// Renders the selected Bomb Drop note-set explosion art, falling back to the normal Mania explosion if absent.
    /// </summary>
    public partial class BombDropHitExplosion : CompositeDrawable, IHitExplosion
    {
        private const double duration = 200;

        private readonly Drawable? primaryAnimation;
        private readonly Drawable? goodAnimation;
        private readonly IHitExplosion? fallback;
        private readonly IBindable<ScrollingDirection> direction = new Bindable<ScrollingDirection>();
        private JudgementResult? pendingFallbackResult;
        private bool loadCompleted;

        public BombDropHitExplosion(EzResourceStore resources, ManiaModBombDrop.BombDropStyle style)
        {
            Anchor = Anchor.BottomCentre;
            Origin = Anchor.BottomCentre;
            RelativeSizeAxes = Axes.Both;

            string resourceFolder = ManiaModBombDrop.GetResourceFolder(style);
            string? fallbackFolder = ManiaModBombDrop.GetFallbackResourceFolder(style);
            primaryAnimation = loadAnimation(resources, $"note/{resourceFolder}/noteflare")
                               ?? (fallbackFolder == null ? null : loadAnimation(resources, $"note/{fallbackFolder}/noteflare"));
            goodAnimation = loadAnimation(resources, $"note/{resourceFolder}/noteflaregood")
                            ?? (fallbackFolder == null ? null : loadAnimation(resources, $"note/{fallbackFolder}/noteflaregood"));

            if (primaryAnimation == null && goodAnimation == null)
            {
                fallback = new DefaultHitExplosion();
                AddInternal((Drawable)fallback);
            }
            else
            {
                if (primaryAnimation != null)
                    AddInternal(primaryAnimation);

                if (goodAnimation != null)
                {
                    goodAnimation.Alpha = 0;
                    AddInternal(goodAnimation);
                }
            }
        }

        [BackgroundDependencyLoader]
        private void load(IScrollingInfo scrollingInfo)
        {
            direction.BindTo(scrollingInfo.Direction);
            direction.BindValueChanged(updatePosition, true);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            loadCompleted = true;

            if (pendingFallbackResult != null)
            {
                fallback!.Animate(pendingFallbackResult);
                pendingFallbackResult = null;
            }
        }

        public void Animate(JudgementResult result)
        {
            if (fallback != null)
            {
                if (loadCompleted)
                    fallback.Animate(result);
                else
                    pendingFallbackResult = result;

                this.Delay(duration * 2).Then().Expire();
                return;
            }

            if (primaryAnimation is TextureAnimation primary)
                primary.GotoFrame(0);

            if (goodAnimation != null && result.Type >= HitResult.Great)
            {
                goodAnimation.Alpha = 1;

                if (goodAnimation is TextureAnimation good)
                    good.GotoFrame(0);
            }

            this.FadeOutFromOne(duration, Easing.Out);
            this.Delay(duration * 2).Then().Expire();
        }

        private void updatePosition(ValueChangedEvent<ScrollingDirection> change)
        {
            if (change.NewValue == ScrollingDirection.Up)
            {
                Anchor = Anchor.TopCentre;
                Y = DefaultNotePiece.NOTE_HEIGHT / 2;
            }
            else
            {
                Anchor = Anchor.BottomCentre;
                Y = -DefaultNotePiece.NOTE_HEIGHT / 2;
            }
        }

        private static Drawable? loadAnimation(EzResourceStore resources, string path)
        {
            Drawable? animation = resources.GetAnimation(path, looping: false);

            if (animation == null)
                return null;

            animation.Anchor = Anchor.BottomCentre;
            animation.Origin = Anchor.BottomCentre;
            animation.RelativeSizeAxes = Axes.Both;
            animation.FillMode = FillMode.Fit;

            return animation;
        }
    }
}
