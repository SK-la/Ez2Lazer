// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Transforms;
using osu.Game.Scoring;

namespace osu.Game.Online.Leaderboards
{
    public partial class UpdateableRank : ModelBackedDrawable<(ScoreRank? Rank, string? Text)>
    {
        private readonly bool animate;

        protected override double TransformDuration => animate ? 600 : 0;
        protected override bool TransformImmediately => true;

        public ScoreRank? Rank
        {
            get => Model.Rank;
            set => Model = (value, null);
        }

        /// <summary>
        /// Shows <paramref name="rank"/> as the badge colour, with <paramref name="text"/> instead of the normal
        /// rank letter when it is not <see langword="null"/>. Used for rulesets with custom grade keys such as BMS "AA".
        /// </summary>
        public void SetRank(ScoreRank? rank, string? text) => Model = (rank, text);

        public UpdateableRank(ScoreRank? rank = null, bool animate = true)
        {
            this.animate = animate;

            SetRank(rank, null);
        }

        protected override DelayedLoadWrapper CreateDelayedLoadWrapper(Func<Drawable> createContentFunc, double timeBeforeLoad)
        {
            return base.CreateDelayedLoadWrapper(createContentFunc, timeBeforeLoad)
                       .With(w =>
                       {
                           w.Anchor = Anchor.Centre;
                           w.Origin = Anchor.Centre;
                       });
        }

        protected override Drawable? CreateDrawable((ScoreRank? Rank, string? Text) model)
        {
            if (model.Rank is ScoreRank rank)
            {
                return new DrawableRank(rank, model.Text)
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                };
            }

            return null;
        }

        protected override TransformSequence<Drawable> ApplyShowTransforms(Drawable drawable)
        {
            drawable.ScaleTo(1);
            return base.ApplyShowTransforms(drawable);
        }

        protected override TransformSequence<Drawable> ApplyHideTransforms(Drawable drawable)
        {
            drawable.ScaleTo(1.8f, TransformDuration, Easing.Out);
            return base.ApplyHideTransforms(drawable);
        }
    }
}
