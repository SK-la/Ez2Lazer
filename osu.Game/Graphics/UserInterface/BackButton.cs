// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Localisation;
using osu.Game.Screens.Footer;
using osuTK;

namespace osu.Game.Graphics.UserInterface
{
    // todo: remove this once all screens migrate to display the new game footer and back button.
    public partial class BackButton : VisibilityContainer
    {
        private static readonly Vector2 back_reveal_size = TwoLayerButton.SIZE_EXTENDED + new Vector2(48, 48);

        public Action? Action { get; init; }

        private readonly TwoLayerButton button;

        private bool allowDisplay;

        /// <summary>
        /// Whether the current screen permits this button to be revealed near the lower-left corner.
        /// </summary>
        public bool AllowDisplay
        {
            get => allowDisplay;
            set
            {
                allowDisplay = value;
                updateVisibility();
            }
        }

        public BackButton(ScreenFooter.InputReceptor? receptor = null)
        {
            Size = TwoLayerButton.SIZE_EXTENDED;
            AlwaysPresent = true;

            Child = button = new TwoLayerButton
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Text = CommonStrings.Back.ToLower(),
                Icon = OsuIcon.LeftCircle,
                Action = () => Action?.Invoke()
            };

            if (receptor == null)
            {
                // if a receptor wasn't provided, create our own locally.
                Add(receptor = new ScreenFooter.InputReceptor());
            }

            receptor.OnBackPressed = () => button.TriggerClickWithSound();

            State.Value = Visibility.Hidden;
        }

        protected override void Update()
        {
            base.Update();

            updateVisibility();
        }

        private void updateVisibility()
        {
            var inputManager = GetContainingInputManager();
            bool nearBackCorner = false;

            if (allowDisplay && inputManager != null)
            {
                var mouse = inputManager.CurrentState.Mouse.Position;
                var quad = ScreenSpaceDrawQuad;

                nearBackCorner = mouse.X <= quad.TopLeft.X + back_reveal_size.X
                                 && mouse.Y >= quad.BottomLeft.Y - back_reveal_size.Y;
            }

            Visibility visibility = nearBackCorner ? Visibility.Visible : Visibility.Hidden;

            if (State.Value != visibility)
                State.Value = visibility;
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours)
        {
            button.BackgroundColour = colours.Pink;
            button.HoverColour = colours.PinkDark;
        }

        protected override void PopIn()
        {
            button.MoveToX(0, 400, Easing.OutQuint);
            button.FadeIn(150, Easing.OutQuint);
        }

        protected override void PopOut()
        {
            button.MoveToX(-TwoLayerButton.SIZE_EXTENDED.X / 2, 400, Easing.OutQuint);
            button.FadeOut(400, Easing.OutQuint);
        }
    }
}
