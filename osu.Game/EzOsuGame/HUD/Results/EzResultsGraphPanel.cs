// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Shared V2 results graph card background.
    /// </summary>
    public partial class EzResultsGraphPanel : CompositeDrawable
    {
        public const float CORNER_RADIUS = 5;
        public const float BACKGROUND_ALPHA = 0.6f;
        public const float PLOT_PADDING = 10;
        public const float PLOT_VERTICAL_PADDING = 5;
        public const float LABEL_GUTTER = 40;

        private readonly Box background;

        public bool BackgroundVisible
        {
            set => background.Alpha = value ? BACKGROUND_ALPHA : 0;
        }

        public EzResultsGraphPanel()
        {
            RelativeSizeAxes = Axes.Both;
            Masking = true;
            CornerRadius = CORNER_RADIUS;

            InternalChild = background = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = Color4.Black,
                Alpha = BACKGROUND_ALPHA,
            };
        }
    }
}
