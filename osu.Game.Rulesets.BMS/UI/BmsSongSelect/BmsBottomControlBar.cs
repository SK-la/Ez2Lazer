// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BMS.Localization;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// #417 step 7: bottom control bar of the dedicated BMS song select.
    /// Every button runs an action the dedicated screen already has on the keyboard, through the same code path.
    /// Reference controls with no local action (effect on/off, VEFX, AT, change visualization graph, credits) are not drawn.
    /// The reference SP/DP toggle is shown as the key-count filter, which is what key 1 cycles here.
    /// </summary>
    internal partial class BmsBottomControlBar : CompositeDrawable
    {
        public const float BAR_HEIGHT = 50;

        private static readonly Colour4 bar_colour = new Colour4(0.02f, 0.03f, 0.035f, 0.94f);
        private static readonly Colour4 accent_colour = new Colour4(0.86f, 0.93f, 0.32f, 1);
        private static readonly Colour4 badge_colour = new Colour4(0.25f, 0.78f, 0.70f, 1);
        private static readonly Colour4 muted_colour = new Colour4(0.61f, 0.68f, 0.68f, 1);

        private readonly OsuSpriteText sortValue;
        private readonly OsuSpriteText keyModeValue;
        private readonly BarButton gameOptionsButton;
        private readonly BarButton difficultyButton;

        public Action? SelectPrevious { get; init; }
        public Action? SelectNext { get; init; }
        public Action? Sort { get; init; }
        public Action? Confirm { get; init; }
        public Action? OpenGameOptions { get; init; }
        public Action? ChangeDifficulty { get; init; }
        public Action? CycleKeyMode { get; init; }

        public BmsBottomControlBar()
        {
            RelativeSizeAxes = Axes.X;
            Height = BAR_HEIGHT;
            Anchor = Anchor.BottomLeft;
            Origin = Anchor.BottomLeft;

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = bar_colour,
                },
                new Box
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 2,
                    Colour = accent_colour,
                },
                new FillFlowContainer
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(8, 0),
                    Margin = new MarginPadding { Left = 20 },
                    Children = new[]
                    {
                        new Container
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            AutoSizeAxes = Axes.Both,
                            Children = new Drawable[]
                            {
                                new FillFlowContainer
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    AutoSizeAxes = Axes.Both,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(3, 0),
                                    Children = new Drawable[]
                                    {
                                        new BarButton("▲", null, () => SelectPrevious?.Invoke(), compact: true)
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                        },
                                        new BarButton("▼", null, () => SelectNext?.Invoke(), compact: true)
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                        },
                                    },
                                },
                            },
                        },
                        createLabel(BmsStrings.BMS_SELECT_BAR_SELECT),
                        new BarButton("2", BmsStrings.BMS_SELECT_BAR_SORT, () => Sort?.Invoke(), out sortValue),
                        new BarButton("Enter", BmsStrings.BMS_SELECT_BAR_CONFIRM, () => Confirm?.Invoke()),
                        gameOptionsButton = new BarButton(null, BmsStrings.BMS_SELECT_BAR_GAME_OPTIONS, () => OpenGameOptions?.Invoke()),
                        new BarButton("1", BmsStrings.BMS_SELECT_BAR_KEY_MODE, () => CycleKeyMode?.Invoke(), out keyModeValue),
                        difficultyButton = new BarButton(null, BmsStrings.BMS_SELECT_BAR_CHANGE_DIFFICULTY, () => ChangeDifficulty?.Invoke()),
                    },
                },
            };

            sortValue.Alpha = 1;
            keyModeValue.Alpha = 1;
        }

        /// <summary>Hide the game options button when no settings overlay is available, so it never does nothing.</summary>
        public void SetGameOptionsAvailable(bool available) => gameOptionsButton.Alpha = available ? 1 : 0;

        public void UpdateState(LocalisableString sortMode, LocalisableString keyMode, bool canChangeDifficulty)
        {
            sortValue.Text = sortMode;
            keyModeValue.Text = keyMode;
            difficultyButton.SetAvailable(canChangeDifficulty);
        }

        private static Drawable createLabel(LocalisableString text) => new OsuSpriteText
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
            Colour = muted_colour,
            Text = text,
            Margin = new MarginPadding { Right = 6 },
        };

        private partial class BarButton : ClickableContainer
        {
            private static readonly Colour4 idle_colour = new Colour4(0.07f, 0.11f, 0.12f, 1);
            private static readonly Colour4 hover_colour = new Colour4(0.12f, 0.22f, 0.23f, 1);

            private readonly Box background;
            private bool available = true;

            public BarButton(string? badge, LocalisableString? label, Action action, bool compact = false)
                : this(badge, label, action, out _, compact)
            {
            }

            public BarButton(string? badge, LocalisableString? label, Action action, out OsuSpriteText value, bool compact = false)
            {
                Anchor = Anchor.CentreLeft;
                Origin = Anchor.CentreLeft;
                AutoSizeAxes = Axes.X;
                Height = compact ? 20 : 36;
                Masking = true;
                CornerRadius = 4;

                var flow = new FillFlowContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(6, 0),
                    Margin = new MarginPadding { Horizontal = compact ? 7 : 10 },
                };

                if (badge != null)
                {
                    flow.Add(new Container
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Height = 18,
                        Width = badge.Length > 1 ? 36 : 18,
                        Masking = true,
                        CornerRadius = 3,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = badge_colour.Opacity(0.25f),
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                                Colour = badge_colour,
                                Text = badge,
                            },
                        },
                    });
                }

                if (label != null)
                {
                    flow.Add(new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                        Colour = Colour4.White,
                        Text = label.Value,
                    });
                }

                flow.Add(value = new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                    Colour = accent_colour,
                    Alpha = 0,
                });

                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = idle_colour,
                    },
                    flow,
                };

                Action = action;
            }

            public void SetAvailable(bool value)
            {
                available = value;
                Alpha = value ? 1 : 0.35f;
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (!available)
                    return true;

                return base.OnClick(e);
            }

            protected override bool OnHover(HoverEvent e)
            {
                if (available)
                    background.FadeColour(hover_colour, 80);

                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                background.FadeColour(idle_colour, 150);
                base.OnHoverLost(e);
            }
        }
    }
}
