// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Framework.Utils;
using osu.Framework.Graphics.Containers;
using osuTK;

namespace osu.Game.EzOsuGame.UI
{
    /// <summary>
    /// Aligns this drawable's origin to a screen-pixel row each frame.
    /// Reduces subpixel shimmer on small sprite text while ancestors scroll with fractional Y.
    /// </summary>
    public partial class EzVerticalPixelSnapContainer : Container
    {
        public EzVerticalPixelSnapContainer()
        {
            AutoSizeAxes = Axes.Both;
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            Vector2 screen = ToScreenSpace(Vector2.Zero);
            float roundedY = MathF.Round(screen.Y);

            if (Precision.AlmostEquals(screen.Y, roundedY))
            {
                if (!Precision.AlmostEquals(Y, 0))
                    Y = 0;

                return;
            }

            Y = ToLocalSpace(new Vector2(screen.X, roundedY)).Y;
        }
    }
}
