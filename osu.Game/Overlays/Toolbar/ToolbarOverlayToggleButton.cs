// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Graphics;

namespace osu.Game.Overlays.Toolbar
{
    public partial class ToolbarOverlayToggleButton : ToolbarButton
    {
        public virtual string DockId => string.Empty;

        private Box stateBackground;

        private OverlayContainer stateContainer;

        private readonly Bindable<Visibility> overlayState = new Bindable<Visibility>();

        [Resolved(canBeNull: true)]
        private Ez2ConfigManager ezConfig { get; set; }

        [Resolved(canBeNull: true)]
        private OsuGame osuGame { get; set; }

        public OverlayContainer StateContainer
        {
            get => stateContainer;
            set
            {
                stateContainer = value;

                overlayState.UnbindBindings();

                if (stateContainer != null)
                {
                    Action = stateContainer.ToggleVisibility;
                    overlayState.BindTo(stateContainer.State);
                }

                if (stateContainer is INamedOverlayComponent named)
                {
                    TooltipMain = named.Title;
                    TooltipSub = named.Description;
                    SetIcon(named.Icon);
                }
            }
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours)
        {
            BackgroundContent.Add(stateBackground = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = colours.Carmine.Opacity(180),
                Blending = BlendingParameters.Additive,
                Depth = float.MaxValue,
                Alpha = 0,
            });

            overlayState.ValueChanged += stateChanged;
        }

        private void stateChanged(ValueChangedEvent<Visibility> state)
        {
            switch (state.NewValue)
            {
                case Visibility.Hidden:
                    stateBackground.FadeOut(200, Easing.OutQuint);
                    break;

                case Visibility.Visible:
                    stateBackground.FadeIn(200, Easing.OutQuint);
                    break;
            }
        }

        protected override bool OnClick(ClickEvent e)
        {
            if (DockId.Length > 0 && osuGame?.Toolbar?.IsEditing == true)
            {
                if (ezConfig != null)
                    ToolbarButtonDocking.Toggle(ezConfig.GetBindable<string>(Ez2Setting.ToolbarDockedButtons), DockId);

                return true;
            }

            return base.OnClick(e);
        }
    }
}
