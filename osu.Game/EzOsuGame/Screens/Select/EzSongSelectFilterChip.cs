// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;

namespace osu.Game.EzOsuGame.Screens.Select
{
    /// <summary>
    /// Reusable compact clickable chip used by song-select filter bars and drawers.
    /// </summary>
    public partial class EzSongSelectFilterChip : CompositeDrawable
    {
        private static readonly Colour4 default_colour = new Colour4(0.09f, 0.17f, 0.21f, 0.96f);
        private static readonly Colour4 default_hover_colour = new Colour4(0.16f, 0.30f, 0.36f, 0.98f);

        private readonly Action action;
        private readonly Box background;
        private readonly OsuSpriteText label;

        /// <summary>Creates a clickable filter chip with the given initial label and callback.</summary>
        public EzSongSelectFilterChip(string text, Action action)
        {
            this.action = action;
            AutoSizeAxes = Axes.Both;
            Masking = true;
            CornerRadius = 3;

            InternalChildren = new Drawable[]
            {
                background = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = default_colour,
                },
                label = new OsuSpriteText
                {
                    Padding = new MarginPadding { Horizontal = 7, Vertical = 4 },
                    Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                    Colour = Colour4.White,
                    Text = text,
                },
            };
        }

        /// <summary>Updates the displayed chip text.</summary>
        public void SetLabel(string text) => label.Text = text;

        protected override bool OnHover(HoverEvent e)
        {
            background.Colour = default_hover_colour;
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            background.Colour = default_colour;
            base.OnHoverLost(e);
        }

        protected override bool OnClick(ClickEvent e)
        {
            action();
            return true;
        }
    }
}
