// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Screens.Select;
using osuTK;
using SoloScreen = osu.Game.Screens.Select.SongSelect;

namespace osu.Game.Rulesets.BMS.UI.CarouselSongSelect
{
    internal sealed partial class BmsSoloFilterControl : OverlayContainer
    {
        private const float mode_row_height = 30;
        private ShearedFilterTextBox search = null!;
        private ShearedToggleButton sp = null!;
        private ShearedToggleButton dp = null!;
        private bool updatingModes;

        public Bindable<int> LaneCount { get; } = new Bindable<int>();

        public Bindable<string> Query => search.Current;

        public LocalisableString Status { set => search.StatusText = value; }

        [BackgroundDependencyLoader]
        private void load()
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            Shear = OsuGame.SHEAR;
            Margin = new MarginPadding { Top = -FilterControl.CORNER_RADIUS, Right = -40 };

            InternalChildren = new Drawable[]
            {
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    CornerRadius = FilterControl.CORNER_RADIUS,
                    Masking = true,
                    Child = new EzSongSelectWedgeBackground
                    {
                        Anchor = Anchor.TopRight,
                        Scale = new Vector2(-1, 1),
                    },
                },
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 0.5f),
                    Padding = new MarginPadding { Top = FilterControl.CORNER_RADIUS - 0.5f, Bottom = 2, Right = 40, Left = 2 },
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Shear = -OsuGame.SHEAR,
                            Child = search = new ShearedFilterTextBox
                            {
                                RelativeSizeAxes = Axes.X,
                            },
                        },
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = mode_row_height,
                            Shear = -OsuGame.SHEAR,
                            Child = new FillFlowContainer
                            {
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                AutoSizeAxes = Axes.X,
                                Height = mode_row_height,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(4, 0),
                                Children = new Drawable[]
                                {
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = "BMS Mod",
                                        Font = OsuFont.Default.With(size: 14),
                                        Margin = new MarginPadding { Right = 6 },
                                    },
                                    sp = createToggle("SP", "7K+1S · 8 轨"),
                                    dp = createToggle("DP", "14K+2S · 16 轨"),
                                },
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            sp.Active.BindValueChanged(e => changeMode(8, e.NewValue));
            dp.Active.BindValueChanged(e => changeMode(16, e.NewValue));
        }

        private void changeMode(int lanes, bool active)
        {
            if (updatingModes)
                return;

            updatingModes = true;
            LaneCount.Value = active ? lanes : 0;
            sp.Active.Value = LaneCount.Value == 8;
            dp.Active.Value = LaneCount.Value == 16;
            updatingModes = false;
        }

        private static ShearedToggleButton createToggle(string text, string tooltip) => new ShearedToggleButton
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            AutoSizeAxes = Axes.X,
            Height = mode_row_height,
            Text = text,
            TooltipText = tooltip,
        };

        public void ReleaseSearchFocus() => search.KillFocus();

        protected override void PopIn() => this.MoveToX(0, SoloScreen.ENTER_DURATION, Easing.OutQuint).FadeIn(SoloScreen.ENTER_DURATION / 3, Easing.In);

        protected override void PopOut()
        {
            search.KillFocus();
            this.MoveToX(150, SoloScreen.ENTER_DURATION, Easing.OutQuint).FadeOut(SoloScreen.ENTER_DURATION / 3, Easing.In);
        }
    }
}
