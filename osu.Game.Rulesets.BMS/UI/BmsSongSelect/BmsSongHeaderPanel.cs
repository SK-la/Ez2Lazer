// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Rulesets.BMS.Localization;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Dedicated BMS song select top-right control bar: quick sort/group buttons, dropdown, table/filter actions, and sort direction.
    /// </summary>
    internal partial class BmsSongHeaderPanel : CompositeDrawable
    {
        private static readonly Colour4 panel_colour = new Colour4(0.02f, 0.03f, 0.04f, 0.94f);
        private static readonly Colour4 border_colour = new Colour4(0.28f, 0.42f, 0.48f, 0.85f);
        private static readonly Colour4 active_top = new Colour4(0.98f, 0.72f, 0.14f, 1f);
        private static readonly Colour4 active_bottom = new Colour4(0.86f, 0.40f, 0.04f, 1f);
        private static readonly Colour4 inactive_icon_colour = new Colour4(0.32f, 0.88f, 0.96f, 1f);
        private static readonly Colour4 row_colour = new Colour4(0.08f, 0.10f, 0.12f, 0.96f);

        private readonly QuickSlotButton[] slotButtons = new QuickSlotButton[BmsSongSelectListCatalog.QUICK_SLOT_COUNT];
        private readonly SortDropdown sortDropdown;
        private readonly SpriteIcon directionIcon;
        private readonly BmsSortMode[] quickSlots = (BmsSortMode[])BmsSongSelectListCatalog.DEFAULT_QUICK_SLOTS.Clone();

        public BmsSortMode ActiveMode { get; private set; } = BmsSortMode.Title;

        public SortDirection ActiveDirection { get; private set; } = SortDirection.Ascending;

        public event Action<BmsSortMode>? OptionSelected;

        public event Action? TableRequested;

        public event Action? FilterRequested;

        public event Action? DirectionToggleRequested;

        public BmsSongHeaderPanel()
        {
            // Keep the outer panel unmasked so the sort menu can draw below the bar.
            // Border and corner clipping live on the background child; masking must stay off here.
            Masking = false;

            var slotDrawables = new Drawable[slotButtons.Length];

            for (int i = 0; i < slotButtons.Length; i++)
            {
                int slot = i;
                slotButtons[i] = new QuickSlotButton(() => OptionSelected?.Invoke(quickSlots[slot]));
                slotDrawables[i] = slotButtons[i];
            }

            InternalChildren = new Drawable[]
            {
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 4,
                    BorderThickness = 1.5f,
                    BorderColour = border_colour,
                    Child = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = panel_colour,
                    },
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(4),
                    RowDimensions = new[]
                    {
                        new Dimension(),
                        new Dimension(GridSizeMode.Absolute, 4),
                        new Dimension(GridSizeMode.Absolute, 32),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Content = new[] { slotDrawables },
                            },
                        },
                        [Empty()],
                        new Drawable[]
                        {
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                ColumnDimensions = new[]
                                {
                                    new Dimension(),
                                    new Dimension(GridSizeMode.Absolute, 4),
                                    new Dimension(GridSizeMode.Absolute, 88),
                                    new Dimension(GridSizeMode.Absolute, 4),
                                    new Dimension(GridSizeMode.Absolute, 72),
                                    new Dimension(GridSizeMode.Absolute, 4),
                                    new Dimension(GridSizeMode.Absolute, 36),
                                },
                                Content = new[]
                                {
                                    new[]
                                    {
                                        sortDropdown = new SortDropdown(mode => OptionSelected?.Invoke(mode)),
                                        Empty(),
                                        new HeaderActionButton(FontAwesome.Solid.Table, BmsStrings.SONG_SELECT_TABLE_BUTTON, BmsStrings.SONG_SELECT_TABLE_POPUP_TOOLTIP, () => TableRequested?.Invoke()),
                                        Empty(),
                                        new HeaderActionButton(FontAwesome.Solid.Filter, BmsStrings.SONG_SELECT_FILTER_BUTTON, BmsStrings.SONG_SELECT_FILTER_POPUP_TOOLTIP, () => FilterRequested?.Invoke()),
                                        Empty(),
                                        new HeaderIconButton(() => DirectionToggleRequested?.Invoke(), BmsStrings.SONG_SELECT_SORT_DIRECTION_TOOLTIP)
                                        {
                                            ChildIcon = directionIcon = new SpriteIcon
                                            {
                                                Anchor = Anchor.Centre,
                                                Origin = Anchor.Centre,
                                                Size = new Vector2(14),
                                                Icon = FontAwesome.Solid.SortAmountUp,
                                                Colour = inactive_icon_colour,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            };

            refreshSlots();
            SetActiveMode(ActiveMode);
            SetDirection(ActiveDirection);
        }

        public void SetQuickSlots(IReadOnlyList<BmsSortMode> slots)
        {
            for (int i = 0; i < quickSlots.Length; i++)
                quickSlots[i] = i < slots.Count ? slots[i] : BmsSongSelectListCatalog.DEFAULT_QUICK_SLOTS[i];

            refreshSlots();
            SetActiveMode(ActiveMode);
        }

        public IReadOnlyList<BmsSortMode> GetQuickSlots() => quickSlots;

        public void SelectOption(BmsSortMode mode)
        {
            SetActiveMode(mode);
            OptionSelected?.Invoke(mode);
        }

        public void SetActiveMode(BmsSortMode mode)
        {
            ActiveMode = mode;
            sortDropdown.SetMode(mode);

            for (int i = 0; i < slotButtons.Length; i++)
                slotButtons[i].SetActive(quickSlots[i] == mode);
        }

        public void SetDirection(SortDirection direction)
        {
            ActiveDirection = direction;
            directionIcon.Icon = direction == SortDirection.Ascending ? FontAwesome.Solid.SortAmountUp : FontAwesome.Solid.SortAmountDown;
        }

        private void refreshSlots()
        {
            for (int i = 0; i < slotButtons.Length; i++)
                slotButtons[i].SetOption(quickSlots[i]);
        }

        private sealed partial class QuickSlotButton : CompositeDrawable, IHasTooltip
        {
            private readonly Box background;
            private readonly SpriteIcon iconSprite;
            private readonly OsuSpriteText labelText;
            private readonly Action onClick;
            private bool active;

            public LocalisableString TooltipText { get; private set; }

            public QuickSlotButton(Action onClick)
            {
                this.onClick = onClick;
                RelativeSizeAxes = Axes.Both;
                Padding = new MarginPadding { Horizontal = 2 };

                InternalChild = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 3,
                    Children = new Drawable[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Colour4.Transparent,
                        },
                        new FillFlowContainer
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0, 2),
                            Children = new Drawable[]
                            {
                                iconSprite = new SpriteIcon
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                    Size = new Vector2(16),
                                    Icon = FontAwesome.Solid.Font,
                                    Colour = inactive_icon_colour,
                                },
                                labelText = new OsuSpriteText
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                    Font = OsuFont.GetFont(size: 8, weight: FontWeight.Bold),
                                    Colour = Colour4.White.Opacity(0.92f),
                                },
                            },
                        },
                    },
                };
            }

            public void SetOption(BmsSortMode option)
            {
                iconSprite.Icon = BmsSongSelectListCatalog.GetIcon(option);
                labelText.Text = BmsSongSelectListCatalog.GetLabel(option);
                TooltipText = BmsSongSelectListCatalog.GetLabel(option);
            }

            public void SetActive(bool isActive)
            {
                active = isActive;
                updateVisual(hovered: false);
            }

            private void updateVisual(bool hovered)
            {
                if (active)
                {
                    background.Colour = ColourInfo.GradientVertical(active_top, active_bottom);
                    iconSprite.Colour = Colour4.White;
                    labelText.Colour = Colour4.White;
                }
                else
                {
                    background.Colour = hovered ? new Colour4(0.14f, 0.24f, 0.28f, 0.85f) : Colour4.Transparent;
                    iconSprite.Colour = inactive_icon_colour;
                    labelText.Colour = Colour4.White.Opacity(0.85f);
                }
            }

            protected override bool OnHover(HoverEvent e)
            {
                updateVisual(hovered: true);
                return true;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                base.OnHoverLost(e);
                updateVisual(hovered: false);
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClick();
                return true;
            }
        }

        private sealed partial class SortDropdown : CompositeDrawable, IHasTooltip
        {
            private readonly SpriteIcon iconSprite;
            private readonly OsuSpriteText labelText;
            private readonly FillFlowContainer menu;
            private readonly Action<BmsSortMode> onSelect;
            private bool menuOpen;

            public override bool AcceptsFocus => true;

            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_SORT_DROPDOWN_TOOLTIP;

            public SortDropdown(Action<BmsSortMode> onSelect)
            {
                this.onSelect = onSelect;
                RelativeSizeAxes = Axes.Both;

                InternalChildren = new Drawable[]
                {
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Masking = true,
                        CornerRadius = 3,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = row_colour,
                            },
                            iconSprite = new SpriteIcon
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Position = new Vector2(8, 0),
                                Size = new Vector2(12),
                                Icon = FontAwesome.Solid.Font,
                                Colour = inactive_icon_colour,
                            },
                            labelText = new TruncatingSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Position = new Vector2(26, 0),
                                RelativeSizeAxes = Axes.X,
                                Width = 0.72f,
                                Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                                Colour = Colour4.White,
                            },
                            new SpriteIcon
                            {
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                Position = new Vector2(-8, 0),
                                Size = new Vector2(10),
                                Icon = FontAwesome.Solid.ChevronDown,
                                Colour = inactive_icon_colour,
                            },
                        },
                    },
                    menu = new FillFlowContainer
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.TopLeft,
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Depth = -1,
                        Alpha = 0,
                    },
                };

                foreach (BmsSortMode mode in BmsSongSelectListCatalog.DROPDOWN_ORDER)
                    menu.Add(new DropdownItem(mode, () => select(mode)));
            }

            public void SetMode(BmsSortMode mode)
            {
                iconSprite.Icon = BmsSongSelectListCatalog.GetIcon(mode);
                labelText.Text = BmsSongSelectListCatalog.GetLabel(mode);
            }

            private void select(BmsSortMode mode)
            {
                closeMenu();
                onSelect(mode);
            }

            protected override bool OnClick(ClickEvent e)
            {
                GetContainingFocusManager()?.ChangeFocus(this);
                toggleMenu();
                return true;
            }

            protected override void OnFocusLost(FocusLostEvent e)
            {
                closeMenu();
                base.OnFocusLost(e);
            }

            private void toggleMenu()
            {
                if (menuOpen)
                    closeMenu();
                else
                    openMenu();
            }

            private void openMenu()
            {
                menuOpen = true;
                menu.FadeIn(80);
            }

            private void closeMenu()
            {
                menuOpen = false;
                menu.FadeOut(80);
            }

            private sealed partial class DropdownItem : CompositeDrawable, IHasTooltip
            {
                private readonly Box background;
                private readonly Action onClick;

                public LocalisableString TooltipText { get; }

                public DropdownItem(BmsSortMode mode, Action onClick)
                {
                    this.onClick = onClick;
                    TooltipText = BmsSongSelectListCatalog.GetLabel(mode);
                    RelativeSizeAxes = Axes.X;
                    Height = 24;

                    InternalChildren = new Drawable[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Colour4(0.06f, 0.08f, 0.10f, 0.98f),
                        },
                        new SpriteIcon
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Position = new Vector2(8, 0),
                            Size = new Vector2(11),
                            Icon = BmsSongSelectListCatalog.GetIcon(mode),
                            Colour = inactive_icon_colour,
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Position = new Vector2(26, 0),
                            Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                            Colour = Colour4.White,
                            Text = BmsSongSelectListCatalog.GetLabel(mode),
                        },
                    };
                }

                protected override bool OnHover(HoverEvent e)
                {
                    background.FadeColour(new Colour4(0.14f, 0.24f, 0.28f, 1f), 80);
                    return true;
                }

                protected override void OnHoverLost(HoverLostEvent e)
                {
                    background.FadeColour(new Colour4(0.06f, 0.08f, 0.10f, 0.98f), 80);
                    base.OnHoverLost(e);
                }

                protected override bool OnClick(ClickEvent e)
                {
                    onClick();
                    return true;
                }
            }
        }

        private sealed partial class HeaderActionButton : CompositeDrawable, IHasTooltip
        {
            private readonly Box background;
            private readonly Action onClick;

            public LocalisableString TooltipText { get; }

            public HeaderActionButton(IconUsage icon, LocalisableString label, LocalisableString tooltip, Action onClick)
            {
                this.onClick = onClick;
                TooltipText = tooltip;
                RelativeSizeAxes = Axes.Both;

                InternalChild = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 3,
                    Children = new Drawable[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = row_colour,
                        },
                        new FillFlowContainer
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(4, 0),
                            Children = new Drawable[]
                            {
                                new SpriteIcon
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Size = new Vector2(11),
                                    Icon = icon,
                                    Colour = inactive_icon_colour,
                                },
                                new TruncatingSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    MaxWidth = 64,
                                    Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                                    Colour = Colour4.White,
                                    Text = label,
                                },
                            },
                        },
                    },
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                background.FadeColour(new Colour4(0.14f, 0.24f, 0.28f, 1f), 80);
                return true;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                background.FadeColour(row_colour, 80);
                base.OnHoverLost(e);
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClick();
                return true;
            }
        }

        private sealed partial class HeaderIconButton : CompositeDrawable, IHasTooltip
        {
            private readonly Box background;
            private readonly Container content;
            private readonly Action onClick;

            public LocalisableString TooltipText { get; }

            public SpriteIcon ChildIcon
            {
                set => content.Add(value);
            }

            public HeaderIconButton(Action onClick, LocalisableString tooltip)
            {
                this.onClick = onClick;
                TooltipText = tooltip;
                RelativeSizeAxes = Axes.Both;

                InternalChild = content = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 3,
                    Child = background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = row_colour,
                    },
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                background.FadeColour(new Colour4(0.14f, 0.24f, 0.28f, 1f), 80);
                return true;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                background.FadeColour(row_colour, 80);
                base.OnHoverLost(e);
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClick();
                return true;
            }
        }
    }
}
