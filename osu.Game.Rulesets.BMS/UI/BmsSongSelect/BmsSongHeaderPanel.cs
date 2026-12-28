// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    public enum BmsSongFilterCategory
    {
        Custom,
        NotesRadar,
        Version,
        Level,
        SongTitle,
    }

    /// <summary>
    /// #417 step 4: interactive top-right category filter bar above the song list.
    /// Replicates the five-button IIDX category bar (CUSTOM, NOTES RADAR, VERSION, LEVEL, SONG TITLE)
    /// using substitute FontAwesome icons, with an active highlight and clickable sort/filter selection.
    /// </summary>
    internal partial class BmsSongHeaderPanel : CompositeDrawable
    {
        private static readonly Colour4 panel_colour = new Colour4(0.02f, 0.03f, 0.04f, 0.94f);
        private static readonly Colour4 hint_bar_colour = new Colour4(0.08f, 0.10f, 0.12f, 0.96f);
        private static readonly Colour4 border_colour = new Colour4(0.28f, 0.42f, 0.48f, 0.85f);
        private static readonly Colour4 active_top = new Colour4(0.98f, 0.72f, 0.14f, 1f);
        private static readonly Colour4 active_bottom = new Colour4(0.86f, 0.40f, 0.04f, 1f);
        private static readonly Colour4 inactive_icon_colour = new Colour4(0.32f, 0.88f, 0.96f, 1f);
        private static readonly Colour4 muted_colour = new Colour4(0.70f, 0.76f, 0.78f, 1f);

        private readonly Dictionary<BmsSongFilterCategory, FilterTile> tiles = new Dictionary<BmsSongFilterCategory, FilterTile>();
        private readonly TruncatingSpriteText hintText;

        public BmsSongFilterCategory ActiveCategory { get; private set; } = BmsSongFilterCategory.SongTitle;

        public event Action<BmsSongFilterCategory>? CategorySelected;

        public BmsSongHeaderPanel()
        {
            Masking = true;
            CornerRadius = 4;
            BorderThickness = 1.5f;
            BorderColour = border_colour;

            var defs = new (BmsSongFilterCategory Category, IconUsage Icon, string Label)[]
            {
                (BmsSongFilterCategory.Custom, FontAwesome.Solid.FolderOpen, "CUSTOM"),
                (BmsSongFilterCategory.NotesRadar, FontAwesome.Solid.Compass, "NOTES RADAR"),
                (BmsSongFilterCategory.Version, FontAwesome.Solid.LayerGroup, "VERSION"),
                (BmsSongFilterCategory.Level, FontAwesome.Solid.TachometerAlt, "LEVEL"),
                (BmsSongFilterCategory.SongTitle, FontAwesome.Solid.Music, "SONG TITLE"),
            };

            var tileDrawables = new Drawable[defs.Length];

            for (int i = 0; i < defs.Length; i++)
            {
                var def = defs[i];
                var tile = new FilterTile(def.Icon, def.Label, () => SelectCategory(def.Category));
                tiles[def.Category] = tile;
                tileDrawables[i] = tile;
            }

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = panel_colour,
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    RowDimensions = new[]
                    {
                        new Dimension(),
                        new Dimension(GridSizeMode.Absolute, 18),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Horizontal = 4, Vertical = 3 },
                                Content = new[] { tileDrawables },
                            },
                        },
                        new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Children = new Drawable[]
                                {
                                    new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Colour = hint_bar_colour,
                                    },
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(6, 0),
                                        Margin = new MarginPadding { Left = 8 },
                                        Children = new Drawable[]
                                        {
                                            new SpriteIcon
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Size = new Vector2(10),
                                                Icon = FontAwesome.Solid.SlidersH,
                                                Colour = inactive_icon_colour,
                                            },
                                            hintText = new TruncatingSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Width = 520,
                                                Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                                                Colour = muted_colour,
                                                Text = "2  切换排序  ·  点击分类切换筛选",
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            };

            SetActiveCategory(ActiveCategory);
        }

        public void SelectCategory(BmsSongFilterCategory category)
        {
            SetActiveCategory(category);
            CategorySelected?.Invoke(category);
        }

        public void SetActiveCategory(BmsSongFilterCategory category)
        {
            ActiveCategory = category;

            foreach (var kvp in tiles)
                kvp.Value.SetActive(kvp.Key == category);
        }

        public void SetSummary(BmsSongHeaderSummary summary)
        {
            string titlePart = summary.SongTitle == BmsSongHeaderSummary.DASH ? string.Empty : $"  ·  {summary.SongTitle}";
            hintText.Text = $"SORT: {summary.NotesRadar}{titlePart}  (2 切换)";
        }

        public static BmsSortMode ToSortMode(BmsSongFilterCategory category) => category switch
        {
            BmsSongFilterCategory.Custom => BmsSortMode.Folder,
            BmsSongFilterCategory.NotesRadar => BmsSortMode.Level,
            BmsSongFilterCategory.Version => BmsSortMode.Artist,
            BmsSongFilterCategory.Level => BmsSortMode.Level,
            _ => BmsSortMode.Title,
        };

        public static BmsSongFilterCategory FromSortMode(BmsSortMode sort, BmsSongFilterCategory current) => sort switch
        {
            BmsSortMode.Folder => BmsSongFilterCategory.Custom,
            BmsSortMode.Artist => BmsSongFilterCategory.Version,
            BmsSortMode.Level => current == BmsSongFilterCategory.NotesRadar ? BmsSongFilterCategory.NotesRadar : BmsSongFilterCategory.Level,
            _ => BmsSongFilterCategory.SongTitle,
        };

        private sealed partial class FilterTile : CompositeDrawable
        {
            private readonly Box background;
            private readonly SpriteIcon iconSprite;
            private readonly OsuSpriteText labelText;
            private readonly Action onClick;
            private bool active;

            public FilterTile(IconUsage icon, string label, Action onClick)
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
                            Spacing = new Vector2(0, 3),
                            Children = new Drawable[]
                            {
                                iconSprite = new SpriteIcon
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                    Size = new Vector2(18),
                                    Icon = icon,
                                    Colour = inactive_icon_colour,
                                },
                                labelText = new OsuSpriteText
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                    Font = OsuFont.GetFont(size: 9, weight: FontWeight.Bold),
                                    Colour = Colour4.White.Opacity(0.92f),
                                    Text = label,
                                },
                            },
                        },
                    },
                };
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
    }
}
