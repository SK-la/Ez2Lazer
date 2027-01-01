// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.EzOsuGame.UserInterface
{
    /// <summary>
    /// Flat dropdown with a persistent chevron. Searchable mode turns the trigger body into an inline filter field.
    /// </summary>
    public partial class EzDropdown<T> : CompositeDrawable, IHasPopover
        where T : notnull
    {
        public const float DEFAULT_HEIGHT = 40;
        public const float DEFAULT_WIDTH = 160;
        public const float CHEVRON_AREA_WIDTH = 28;

        private const float transition_duration = 150;
        private const float item_height = 32;
        private const float item_spacing = 2;
        private const float menu_padding = 8;
        private const float default_menu_max_height = 320;

        public Bindable<T> Current { get; } = new Bindable<T>();

        public IReadOnlyList<T> Items
        {
            get => items;
            set
            {
                items = value;
                rebuildFilteredItems();
                if (HighlightedIndex >= filteredItems.Count)
                    HighlightedIndex = filteredItems.Count - 1;
                if (MenuOpen)
                    openPopover?.Rebuild();
                updateLabel();
            }
        }

        /// <summary>Raised after the user commits a menu item.</summary>
        public Action<T>? ItemSelected { get; set; }

        /// <summary>Invoked immediately before the menu opens so callers can refresh dynamic item sources.</summary>
        public Action? BeforeOpen { get; set; }

        public Func<T, LocalisableString> GetLabel { get; set; } = item => item.ToString() ?? string.Empty;

        public Func<T, T, bool> ItemEquals { get; set; } = (a, b) => EqualityComparer<T>.Default.Equals(a, b);

        public bool Searchable { get; init; }

        public LocalisableString Prefix
        {
            get => prefix.Text;
            set
            {
                prefix.Text = value;
                prefix.Alpha = string.IsNullOrEmpty(value.ToString()) ? 0 : 1;
            }
        }

        public LocalisableString PlaceholderText
        {
            get => searchBox.PlaceholderText;
            set => searchBox.PlaceholderText = value;
        }

        public LocalisableString EmptyText { get; set; } = EzEditorStrings.DROPDOWN_NO_MATCH;

        public float MenuWidth { get; set; } = 220;

        public float MenuMaxHeight { get; set; } = default_menu_max_height;

        public bool AlignMenuRight { get; set; } = true;

        public LocalisableString CurrentLabel => Current.Value is null ? string.Empty : GetLabel(Current.Value);

        public void RefreshLabel() => updateLabel();

        public bool MenuOpen { get; private set; }

        public override bool HandlePositionalInput => true;

        internal IReadOnlyList<T> FilteredItems => filteredItems;

        internal int HighlightedIndex { get; private set; } = -1;

        private IReadOnlyList<T> items = Array.Empty<T>();
        private readonly List<T> filteredItems = new List<T>();

        private readonly Container chrome;
        private readonly Box fill;
        private readonly TruncatingSpriteText prefix;
        private readonly TruncatingSpriteText label;
        private readonly DropdownSearchBox searchBox;
        private readonly SpriteIcon searchIcon;
        private readonly Box divider;
        private readonly SpriteIcon chevron;

        private EzDropdownPopover? openPopover;
        private IBindable<Visibility>? popoverState;

        private bool hovered;
        private bool keepSearchOnReopen;
        private string searchQuery = string.Empty;

        public EzDropdown()
        {
            Width = DEFAULT_WIDTH;
            Height = DEFAULT_HEIGHT;

            InternalChildren = new Drawable[]
            {
                chrome = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = EzUIStyleV1.CORNER_RADIUS_FOOTER,
                    BorderThickness = 1,
                    Child = fill = new Box { RelativeSizeAxes = Axes.Both },
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    ColumnDimensions = new[]
                    {
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(),
                        new Dimension(GridSizeMode.Absolute, 1),
                        new Dimension(GridSizeMode.Absolute, CHEVRON_AREA_WIDTH),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            prefix = new TruncatingSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Font = OsuFont.GetFont(size: 12),
                                Margin = new MarginPadding { Left = 12, Right = 6 },
                                Alpha = 0,
                            },
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Left = 12, Right = 8 },
                                Children = new Drawable[]
                                {
                                    label = new TruncatingSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        RelativeSizeAxes = Axes.X,
                                        Font = OsuFont.GetFont(size: 14),
                                    },
                                    searchIcon = new SpriteIcon
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Icon = FontAwesome.Solid.Search,
                                        Size = new Vector2(12),
                                        Alpha = 0,
                                    },
                                    searchBox = new DropdownSearchBox
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                    },
                                },
                            },
                            divider = new Box
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Width = 1,
                                Height = 20,
                            },
                            new ChevronButton
                            {
                                RelativeSizeAxes = Axes.Both,
                                Action = onChevronClicked,
                                CloseRequested = () => keepSearchOnReopen = false,
                                Child = chevron = new SpriteIcon
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Icon = FontAwesome.Solid.ChevronDown,
                                    Size = new Vector2(8, 5),
                                },
                            },
                        },
                    },
                },
            };

            searchBox.QueryChanged = onSearchQueryChanged;
            searchBox.NavigationKey = handleNavigationKey;
            searchBox.ArmReopen = () => keepSearchOnReopen = Searchable;
            searchBox.Hide();
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Current.BindValueChanged(_ => updateLabel(), true);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            updateDisplay();
            FinishTransforms(true);
        }

        public Popover GetPopover()
        {
            rebuildFilteredItems();
            return openPopover = new EzDropdownPopover(this);
        }

        public void OpenMenu()
        {
            BeforeOpen?.Invoke();
            keepSearchOnReopen = Searchable;
            this.ShowPopover();
        }

        public void CloseMenu()
        {
            keepSearchOnReopen = false;
            this.HidePopover();
        }

        internal void SelectItem(T item)
        {
            Current.Value = item;
            ItemSelected?.Invoke(item);
            CloseMenu();
        }

        internal void NotifyPopoverState(EzDropdownPopover popover, IBindable<Visibility> state)
        {
            popoverState = state.GetBoundCopy();
            popoverState.BindValueChanged(v =>
            {
                if (v.NewValue == Visibility.Visible)
                    onMenuOpened(popover);
                else
                    onMenuClosed();
            }, true);
        }

        internal bool HandleNavigationKey(Key key) => handleNavigationKey(key);

        protected override bool OnHover(HoverEvent e)
        {
            hovered = true;
            updateDisplay();
            return true;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            hovered = false;
            updateDisplay();
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (MenuOpen && Searchable)
                keepSearchOnReopen = true;

            return base.OnMouseDown(e);
        }

        protected override bool OnClick(ClickEvent e)
        {
            if (MenuOpen)
            {
                if (Searchable)
                {
                    OpenMenu();
                    focusSearch();
                    return true;
                }

                CloseMenu();
                return true;
            }

            OpenMenu();
            return true;
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (!MenuOpen)
                return base.OnKeyDown(e);

            return handleNavigationKey(e.Key) || base.OnKeyDown(e);
        }

        private void onChevronClicked()
        {
            if (MenuOpen)
                CloseMenu();
            else
                OpenMenu();
        }

        private void onMenuOpened(EzDropdownPopover popover)
        {
            openPopover = popover;
            MenuOpen = true;
            keepSearchOnReopen = false;
            HighlightedIndex = indexOfCurrent();
            updateSearchChrome(true);
            updateDisplay();
            chevron.RotateTo(180, transition_duration, Easing.OutQuint);

            if (Searchable)
                focusSearch();
        }

        private void onMenuClosed()
        {
            if (keepSearchOnReopen)
            {
                // Trigger / search clicks dismiss the framework popover on mouse-down, then reopen.
                Schedule(() =>
                {
                    if (!MenuOpen && keepSearchOnReopen)
                        OpenMenu();
                });
                return;
            }

            MenuOpen = false;
            openPopover = null;
            HighlightedIndex = -1;
            searchQuery = string.Empty;
            searchBox.Text = string.Empty;
            updateSearchChrome(false);
            updateDisplay();
            chevron.RotateTo(0, transition_duration, Easing.OutQuint);
            updateLabel();
        }

        private void onSearchQueryChanged(string query)
        {
            searchQuery = query;
            rebuildFilteredItems();
            HighlightedIndex = filteredItems.Count == 0 ? -1 : 0;
            openPopover?.Rebuild();
        }

        private bool handleNavigationKey(Key key)
        {
            if (!MenuOpen)
                return false;

            switch (key)
            {
                case Key.Escape:
                    CloseMenu();
                    return true;

                case Key.Down:
                    moveHighlight(1);
                    return true;

                case Key.Up:
                    moveHighlight(-1);
                    return true;

                case Key.Enter:
                case Key.KeypadEnter:
                    if (HighlightedIndex >= 0 && HighlightedIndex < filteredItems.Count)
                        SelectItem(filteredItems[HighlightedIndex]);
                    else if (filteredItems.Count > 0)
                        SelectItem(filteredItems[0]);
                    return true;
            }

            return false;
        }

        private void moveHighlight(int delta)
        {
            if (filteredItems.Count == 0)
                return;

            if (HighlightedIndex < 0)
                HighlightedIndex = 0;
            else
                HighlightedIndex = (HighlightedIndex + delta + filteredItems.Count) % filteredItems.Count;

            openPopover?.Rebuild();
        }

        private void rebuildFilteredItems()
        {
            filteredItems.Clear();

            foreach (var item in items)
            {
                if (!Searchable || string.IsNullOrWhiteSpace(searchQuery)
                                || GetLabel(item).ToString().Contains(searchQuery, StringComparison.OrdinalIgnoreCase))
                {
                    filteredItems.Add(item);
                }
            }
        }

        private int indexOfCurrent()
        {
            for (int i = 0; i < filteredItems.Count; i++)
            {
                if (ItemEquals(filteredItems[i], Current.Value))
                    return i;
            }

            return filteredItems.Count > 0 ? 0 : -1;
        }

        private void updateLabel() => label.Text = CurrentLabel;

        private void updateSearchChrome(bool searching)
        {
            bool showSearch = Searchable && searching;
            label.FadeTo(showSearch ? 0 : 1, transition_duration, Easing.OutQuint);
            searchIcon.FadeTo(showSearch ? 1 : 0, transition_duration, Easing.OutQuint);
            searchBox.Padding = new MarginPadding { Left = showSearch ? 18 : 0 };

            if (showSearch)
                searchBox.Show();
            else
            {
                searchBox.Hide();
                GetContainingFocusManager()?.ChangeFocus(null);
            }
        }

        private void focusSearch()
        {
            if (!Searchable)
                return;

            Schedule(() => GetContainingFocusManager()?.ChangeFocus(searchBox));
        }

        private void updateDisplay()
        {
            Color4 fillColour;
            Color4 borderColour;
            Color4 textColour;
            Color4 chevronColour;
            Color4 dividerColour = EzUIStyleV1.COMPONENT_LIGHT.Opacity(0.30f);

            if (MenuOpen)
            {
                fillColour = EzUIStyleV1.COMPONENT_ACCENT.Opacity(0.20f);
                borderColour = EzUIStyleV1.COMPONENT_ACCENT;
                textColour = Color4.White;
                chevronColour = EzUIStyleV1.COMPONENT_ACCENT;
            }
            else if (hovered)
            {
                fillColour = EzUIStyleV1.COMPONENT_LIGHT.Opacity(0.28f);
                borderColour = EzUIStyleV1.COMPONENT_ACCENT_LIGHT.Opacity(0.80f);
                textColour = Color4.White;
                chevronColour = EzUIStyleV1.COMPONENT_ACCENT_LIGHT;
            }
            else
            {
                fillColour = EzUIStyleV1.COMPONENT_LIGHT.Opacity(0.20f);
                borderColour = EzUIStyleV1.COMPONENT_BORDER.Opacity(0.70f);
                textColour = EzUIStyleV1.COMPONENT_TEXT;
                chevronColour = EzUIStyleV1.COMPONENT_LIGHT;
            }

            fill.FadeColour(fillColour, transition_duration, Easing.OutQuint);
            chrome.TransformTo(nameof(BorderColour), (ColourInfo)borderColour, transition_duration, Easing.OutQuint);
            label.FadeColour(textColour, transition_duration, Easing.OutQuint);
            prefix.FadeColour(EzUIStyleV1.COMPONENT_LIGHT, transition_duration, Easing.OutQuint);
            chevron.FadeColour(chevronColour, transition_duration, Easing.OutQuint);
            divider.FadeColour(dividerColour, transition_duration, Easing.OutQuint);
            searchIcon.FadeColour(EzUIStyleV1.COMPONENT_ACCENT_LIGHT, transition_duration, Easing.OutQuint);
        }

        private partial class ChevronButton : OsuClickableContainer
        {
            public Action? CloseRequested { get; set; }

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                CloseRequested?.Invoke();
                return base.OnMouseDown(e);
            }
        }

        private partial class DropdownSearchBox : BasicTextBox
        {
            public Action<string>? QueryChanged { get; set; }

            public Func<Key, bool>? NavigationKey { get; set; }

            public Action? ArmReopen { get; set; }

            public DropdownSearchBox()
            {
                ReleaseFocusOnCommit = false;
                FontSize = 14;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                BackgroundUnfocused = Color4.Transparent;
                BackgroundFocused = Color4.Transparent;
                BackgroundCommit = Color4.Transparent;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                Current.BindValueChanged(v => QueryChanged?.Invoke(v.NewValue));
            }

            protected override SpriteText CreatePlaceholder() => new OsuSpriteText
            {
                Font = OsuFont.GetFont(size: 14),
                Colour = EzUIStyleV1.COMPONENT_LIGHT.Opacity(0.65f),
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
            };

            protected override Caret CreateCaret() => new DropdownCaret();

            protected override Drawable GetDrawableCharacter(char c) => new OsuSpriteText
            {
                Text = c.ToString(),
                Font = OsuFont.GetFont(size: 14),
                Colour = Color4.White,
            };

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                ArmReopen?.Invoke();
                return base.OnMouseDown(e);
            }

            protected override bool OnKeyDown(KeyDownEvent e)
            {
                if (NavigationKey?.Invoke(e.Key) == true)
                    return true;

                return base.OnKeyDown(e);
            }

            private partial class DropdownCaret : BasicCaret
            {
                public DropdownCaret()
                {
                    CaretWidth = 1.5f;
                    Colour = EzUIStyleV1.COMPONENT_ACCENT;
                    SelectionColour = EzUIStyleV1.COMPONENT_ACCENT.Opacity(0.35f);
                }
            }
        }

        internal partial class EzDropdownPopover : Popover
        {
            private readonly EzDropdown<T> dropdown;
            private readonly FillFlowContainer listFlow;
            private readonly Container bodyContent;

            private Container materialLayer = null!;
            private EzMaterialPanelBackground materialBackground = null!;
            private Box classicBackground = null!;
            private Bindable<EzMaterialUiMode> materialUiMode = null!;

            public EzDropdownPopover(EzDropdown<T> dropdown)
            {
                this.dropdown = dropdown;
                Child = createBody(out listFlow, out bodyContent);
            }

            public override bool AcceptsFocus => false;

            public override bool RequestsFocus => false;

            [BackgroundDependencyLoader]
            private void load(Ez2ConfigManager ezConfig, OverlayColourProvider? colourProvider)
            {
                materialUiMode = ezConfig.GetBindable<EzMaterialUiMode>(Ez2Setting.MaterialUiMode);

                Background.Alpha = 0;
                Body.Masking = true;
                Body.CornerRadius = EzUIStyleV1.CORNER_RADIUS_FOOTER;
                Body.BorderThickness = 1;
                Body.BorderColour = EzUIStyleV1.COMPONENT_ACCENT_LIGHT.Opacity(0.55f);
                Body.Margin = new MarginPadding(4);

                Content.AutoSizeAxes = Axes.None;
                Content.RelativeSizeAxes = Axes.Both;

                // Capture stays off until the popover is shown; the material container defaults to hidden.
                // The frosted veil sits above the material layer so SharedBackbufferAcrylic's per-frame snapshot
                // cannot erase the tint, and so renderers without backbuffer capture still show a legible panel.
                Body.Add(materialLayer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Depth = 2,
                    Children = new Drawable[]
                    {
                        materialBackground = new EzMaterialPanelBackground(Color4.Transparent)
                        {
                            Depth = 2,
                            MaterialCornerRadius = EzUIStyleV1.CORNER_RADIUS_FOOTER,
                        },
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Depth = 1,
                            Colour = new Color4(12 / 255f, 15 / 255f, 20 / 255f, 0.58f),
                        },
                    },
                });
                Body.Add(classicBackground = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Depth = 3,
                    Colour = colourProvider?.Background6 ?? new Color4(23, 26, 28, 255),
                });

                AllowableAnchors = dropdown.AlignMenuRight
                    ? new[] { Anchor.BottomRight, Anchor.TopRight, Anchor.BottomLeft, Anchor.TopLeft }
                    : new[] { Anchor.BottomLeft, Anchor.TopLeft, Anchor.BottomRight, Anchor.TopRight };

                Width = Math.Max(dropdown.MenuWidth, dropdown.DrawWidth);
                Rebuild();
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                EzMaterialOverlayAlpha.BindExclusive(classicBackground, materialLayer, materialUiMode);
                State.BindValueChanged(v => setMaterialCaptureVisible(v.NewValue == Visibility.Visible), true);
                dropdown.NotifyPopoverState(this, State);
            }

            protected override Drawable CreateArrow() => Empty();

            protected override void PopIn()
            {
                setMaterialCaptureVisible(true);
                this.FadeIn(transition_duration, Easing.OutQuint);
                bodyContent.MoveToY(PopoverAnchor.HasFlag(Anchor.y0) ? 4 : -4);
                bodyContent.MoveToY(0, transition_duration, Easing.OutQuint);
            }

            protected override void PopOut()
            {
                setMaterialCaptureVisible(false);
                this.FadeOut(transition_duration, Easing.OutQuint);
            }

            private void setMaterialCaptureVisible(bool visible)
            {
                materialBackground.MaterialCaptureVisible = visible;
                materialBackground.SyncMaterialCaptureState();
            }

            protected override bool OnKeyDown(KeyDownEvent e) => dropdown.HandleNavigationKey(e.Key) || base.OnKeyDown(e);

            public void Rebuild()
            {
                listFlow.Clear();

                var filtered = dropdown.FilteredItems;

                if (filtered.Count == 0)
                {
                    listFlow.Add(new EmptyRow(dropdown.EmptyText));
                }
                else
                {
                    for (int i = 0; i < filtered.Count; i++)
                    {
                        var item = filtered[i];
                        listFlow.Add(new MenuItem(dropdown.GetLabel(item), () => dropdown.SelectItem(item))
                        {
                            Selected = dropdown.ItemEquals(item, dropdown.Current.Value),
                            Highlighted = i == dropdown.HighlightedIndex,
                        });
                    }
                }

                float contentHeight = menu_padding * 2
                                      + Math.Max(1, filtered.Count) * item_height
                                      + Math.Max(0, Math.Max(1, filtered.Count) - 1) * item_spacing;
                Height = Math.Min(dropdown.MenuMaxHeight, contentHeight);
            }

            private static Drawable createBody(out FillFlowContainer flow, out Container content)
            {
                flow = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, item_spacing),
                    Padding = new MarginPadding(menu_padding),
                };

                return content = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = new OsuScrollContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = flow,
                    },
                };
            }

            public partial class MenuItem : OsuClickableContainer
            {
                public LocalisableString Text
                {
                    get => label.Text;
                    set => label.Text = value;
                }

                public bool Selected { get; init; }

                public bool Highlighted { get; init; }

                private readonly Box fill;
                private readonly Box accentBar;
                private readonly TruncatingSpriteText label;
                private readonly SpriteIcon check;
                private bool hovered;

                public MenuItem(LocalisableString text, Action action)
                {
                    Action = action;
                    RelativeSizeAxes = Axes.X;
                    Height = item_height;

                    Masking = true;
                    CornerRadius = EzUIStyleV1.CORNER_RADIUS_FOOTER;

                    Children = new Drawable[]
                    {
                        fill = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = EzUIStyleV1.COMPONENT_ACCENT.Opacity(0.20f),
                            Alpha = 0,
                        },
                        accentBar = new Box
                        {
                            RelativeSizeAxes = Axes.Y,
                            Width = 2,
                            Alpha = 0,
                        },
                        new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Left = 12, Right = 28 },
                            Child = label = new TruncatingSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                RelativeSizeAxes = Axes.X,
                                Font = OsuFont.GetFont(size: 14),
                                Text = text,
                            },
                        },
                        check = new SpriteIcon
                        {
                            Anchor = Anchor.CentreRight,
                            Origin = Anchor.CentreRight,
                            Icon = FontAwesome.Solid.Check,
                            Size = new Vector2(12),
                            Margin = new MarginPadding { Right = 10 },
                            Colour = EzUIStyleV1.COMPONENT_ACCENT_LIGHT,
                            Alpha = 0,
                        },
                    };
                }

                protected override void LoadComplete()
                {
                    base.LoadComplete();
                    updateDisplay();
                }

                protected override bool OnHover(HoverEvent e)
                {
                    hovered = true;
                    updateDisplay();
                    return true;
                }

                protected override void OnHoverLost(HoverLostEvent e)
                {
                    hovered = false;
                    updateDisplay();
                }

                private void updateDisplay()
                {
                    bool active = hovered || Highlighted || Selected;
                    fill.FadeTo(active ? 1 : 0, transition_duration, Easing.OutQuint);
                    accentBar.FadeTo(Selected || hovered || Highlighted ? 1 : 0, transition_duration, Easing.OutQuint);
                    accentBar.FadeColour(Selected ? EzUIStyleV1.COMPONENT_ACCENT_LIGHT : EzUIStyleV1.COMPONENT_ACCENT, transition_duration, Easing.OutQuint);
                    label.FadeColour(active ? Color4.White : EzUIStyleV1.COMPONENT_TEXT, transition_duration, Easing.OutQuint);
                    check.FadeTo(Selected ? 1 : 0, transition_duration, Easing.OutQuint);
                    BorderThickness = Highlighted ? 1 : 0;
                    BorderColour = EzUIStyleV1.COMPONENT_ACCENT_LIGHT;
                }
            }

            private partial class EmptyRow : CompositeDrawable
            {
                public EmptyRow(LocalisableString text)
                {
                    RelativeSizeAxes = Axes.X;
                    Height = item_height;
                    InternalChild = new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Font = OsuFont.GetFont(size: 14),
                        Colour = EzUIStyleV1.COMPONENT_LIGHT.Opacity(0.60f),
                        Margin = new MarginPadding { Left = 12 },
                        Text = text,
                    };
                }
            }
        }
    }
}
