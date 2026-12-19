// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Screen-scoped Raja song select shell matching the reference design:
    /// left root rail, center browse list and right selected-chart detail panel.
    /// </summary>
    public partial class BmsSongSelectShell : CompositeDrawable
    {
        private const float topbar_height = 58;
        private const float rail_width = 244;
        private const float detail_width = 372;
        private const float column_gap = 22;

        private static readonly (Color4 Background, Color4 Accent)[] art_palettes =
        {
            (Color4Extensions.FromHex("12313A"), Color4Extensions.FromHex("D6F36B")),
            (Color4Extensions.FromHex("2A1D2E"), Color4Extensions.FromHex("FFB168")),
            (Color4Extensions.FromHex("1B2740"), Color4Extensions.FromHex("7AD7FF")),
            (Color4Extensions.FromHex("0E2D2C"), Color4Extensions.FromHex("7CFFCB")),
            (Color4Extensions.FromHex("34202A"), Color4Extensions.FromHex("FF9DBA")),
            (Color4Extensions.FromHex("282619"), Color4Extensions.FromHex("F2C46D")),
        };

        private BmsSongSelectNavigator navigator;
        private BmsBarContext context;

        // topbar
        private OsuSpriteText breadcrumbText = null!;
        private OsuSpriteText keyFilterValueText = null!;
        private OsuSpriteText sortValueText = null!;

        // rail
        private FillFlowContainer rootNav = null!;
        private readonly List<BmsRajaRootNavButton> rootButtons = new List<BmsRajaRootNavButton>();
        private readonly Dictionary<BmsRajaRootCategory, string> rootCounts = new Dictionary<BmsRajaRootCategory, string>();
        private OsuSpriteText railKeyValueText = null!;
        private OsuSpriteText railSortValueText = null!;
        private OsuSpriteText railPageValueText = null!;
        private FillFlowContainer recentFlow = null!;

        // browse
        private OsuSpriteText listEyebrow = null!;
        private OsuSpriteText listTitle = null!;
        private OsuSpriteText listSubtitle = null!;
        private OsuSpriteText focusLabel = null!;
        private OsuSpriteText pageIndicator = null!;
        private BmsRajaPagerButton previousPageButton = null!;
        private BmsRajaPagerButton nextPageButton = null!;
        private readonly Dictionary<int, BmsRajaPagerButton> pageSizeButtons = new Dictionary<int, BmsRajaPagerButton>();
        private FillFlowContainer browseFlow = null!;
        private readonly List<(BmsBar Bar, BmsRajaCarouselRow Row)> renderedBrowseRows = new List<(BmsBar Bar, BmsRajaCarouselRow Row)>();
        private OsuSpriteText? emptyListText;
        private BmsBar? lastClickedBrowseBar;
        private double lastBrowseClickTime;

        // detail
        private Box detailArtBackground = null!;
        private Sprite detailArtImage = null!;
        private Box detailArtDim = null!;
        private readonly List<Box> detailArtLanes = new List<Box>();
        private Circle detailArtCircle = null!;
        private OsuSpriteText detailArtTitle = null!;
        private OsuSpriteText detailEyebrow = null!;
        private Circle detailPreviewDot = null!;
        private OsuSpriteText detailPreviewText = null!;
        private OsuSpriteText detailTitle = null!;
        private OsuSpriteText detailArtist = null!;
        private FillFlowContainer detailChips = null!;
        private FillFlowContainer detailContentFlow = null!;
        private FillFlowContainer detailSongOnlyFlow = null!;
        private bool detailSongSectionsAttached;
        private BmsRajaMetricCell statBpm = null!;
        private BmsRajaMetricCell statNotes = null!;
        private BmsRajaMetricCell statLevel = null!;
        private BmsRajaMetricCell statKeys = null!;
        private FillFlowContainer difficultyFlow = null!;
        private BmsRajaRecordCell recordLamp = null!;
        private BmsRajaRecordCell recordBest = null!;
        private BmsRajaRecordCell recordSource = null!;
        private BmsRajaActionButton playButton = null!;
        private BmsRajaActionButton previewButton = null!;

        private bool previewOn = true;
        private bool detailIsSong;
        private double lastDifficultyClickTime;
        private int lastDifficultyClickIndex = -1;
        private string? lastDetailStateLog;

        public event Action? RequestPlay;
        public event Action? RequestOpenDownload;
        public event Action? RequestTogglePreview;
        public event Action? RequestClearSearch;

        internal Func<BmsSongBar, Task<BmsBackgroundTextureSource?>>? SongBackgroundResolver { get; set; }

        public BmsSongSelectShell(BmsSongSelectNavigator navigator, BmsBarContext context)
        {
            this.navigator = navigator;
            this.context = context;

            RelativeSizeAxes = Axes.Both;

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.Black.Opacity(0.18f),
                    },
                    buildTopbar(),
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Top = 76, Left = 26, Right = 26, Bottom = 16 },
                        Child = buildMainGrid(),
                    },
                },
            };

            navigator.Changed += refresh;
            refresh();
        }

        public void Rebind(BmsSongSelectNavigator newNavigator, BmsBarContext newContext)
        {
            navigator.Changed -= refresh;
            navigator = newNavigator;
            context = newContext;
            navigator.Changed += refresh;

            renderedBrowseRows.Clear();
            browseFlow.Clear();
            difficultyFlow.Clear();
            detailSongOnlyFlow.Clear();
            detailSongSectionsAttached = false;
            lastClickedBrowseBar = null;
            lastDifficultyClickIndex = -1;
            refresh();
        }

        public void SetPreviewState(bool enabled)
        {
            previewOn = enabled;
            updatePreviewBadge();
        }

        public void SetSelectedArtwork(Texture? texture)
        {
            detailArtImage.Texture = texture;
            detailArtImage.Alpha = texture == null ? 0f : 1f;
            detailArtDim.Alpha = texture == null ? 0f : 1f;
            detailArtCircle.Alpha = texture == null ? 1f : 0f;

            foreach (Box lane in detailArtLanes)
                lane.Alpha = texture == null ? 1f : 0f;
        }

        private Container buildTopbar()
        {
            var topbar = new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = topbar_height,
                Masking = true,
                CornerRadius = 14,
            };

            topbar.Add(new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = BmsRajaPalette.Panel.Opacity(0.58f),
            });

            topbar.Add(new Box
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                RelativeSizeAxes = Axes.X,
                Height = 1,
                Colour = BmsRajaPalette.Border,
            });

            var brandMark = new Container
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                X = 26,
                Size = new Vector2(36),
                Masking = true,
                CornerRadius = 9,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = BmsRajaPalette.Accent,
                    },
                },
            };

            for (int i = 0; i < 4; i++)
            {
                brandMark.Add(new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    X = 8 + i * 5.5f,
                    Y = 7,
                    Size = new Vector2(2, 22),
                    Colour = BmsRajaPalette.AccentInk,
                });
            }

            brandMark.Add(new Box
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                X = 8,
                Y = 13,
                Size = new Vector2(18, 2),
                Colour = BmsRajaPalette.AccentInk,
            });

            brandMark.Add(new Box
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                X = 8,
                Y = 21,
                Size = new Vector2(18, 2),
                Colour = BmsRajaPalette.AccentInk,
            });

            topbar.Add(brandMark);

            topbar.Add(new FillFlowContainer
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                X = 74,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 0),
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 14, weight: FontWeight.Bold),
                        Colour = BmsRajaPalette.Foreground,
                        Spacing = new Vector2(1.4f, 0),
                        Text = BmsStrings.RAJA_BRAND_TITLE,
                    },
                    new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 11),
                        Colour = BmsRajaPalette.Muted,
                        Text = BmsStrings.RAJA_BRAND_SUBTITLE,
                    },
                },
            });

            topbar.Add(new FillFlowContainer
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                X = 214,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(6, 0),
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 11),
                        Colour = BmsRajaPalette.Faint,
                        Text = BmsStrings.RAJA_TOPBAR_LIBRARY,
                    },
                    new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 11),
                        Colour = BmsRajaPalette.Faint,
                        Text = "›",
                    },
                    new Container
                    {
                        Width = 190,
                        Height = 16,
                        Masking = true,
                        Child = breadcrumbText = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                            Colour = BmsRajaPalette.Foreground,
                        },
                    },
                },
            });

            var filterFlow = new FillFlowContainer
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Position = new Vector2(-316, 11),
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(8, 0),
                Children = new Drawable[]
                {
                    createFilterChip(BmsStrings.RAJA_FILTER_KEYS.ToString(), out keyFilterValueText),
                    createFilterChip(BmsStrings.RAJA_FILTER_SORT.ToString(), out sortValueText),
                },
            };

            topbar.Add(filterFlow);
            return topbar;
        }

        private static Container createFilterChip(string label, out OsuSpriteText valueText)
        {
            valueText = new OsuSpriteText
            {
                Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                Colour = BmsRajaPalette.Foreground,
            };

            return new Container
            {
                AutoSizeAxes = Axes.X,
                Height = 36,
                Masking = true,
                CornerRadius = 8,
                BorderThickness = 1,
                BorderColour = BmsRajaPalette.Border,
                Padding = new MarginPadding { Horizontal = 10 },
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = new Color4(0.055f, 0.098f, 0.122f, 0.6f),
                    },
                    new FillFlowContainer
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(5, 0),
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Font = OsuFont.GetFont(size: 11),
                                Colour = BmsRajaPalette.Faint,
                                Text = label,
                            },
                            valueText,
                            new SpriteIcon
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Size = new Vector2(9),
                                Colour = BmsRajaPalette.Faint,
                                Icon = FontAwesome.Solid.ChevronDown,
                            },
                        },
                    },
                },
            };
        }

        private GridContainer buildMainGrid()
        {
            return new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                ColumnDimensions = new[]
                {
                    new Dimension(GridSizeMode.Absolute, rail_width),
                    new Dimension(GridSizeMode.Absolute, column_gap),
                    new Dimension(GridSizeMode.Distributed),
                    new Dimension(GridSizeMode.Absolute, column_gap),
                    new Dimension(GridSizeMode.Absolute, detail_width),
                },
                RowDimensions = new[] { new Dimension(GridSizeMode.Distributed) },
                Content = new[]
                {
                    new Drawable[]
                    {
                        buildRail(),
                        new Container(),
                        buildBrowse(),
                        new Container(),
                        buildDetail(),
                    },
                },
            };
        }

        private Container buildRail()
        {
            var rail = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 16,
                BorderThickness = 1,
                BorderColour = BmsRajaPalette.Border,
            };

            rail.Add(new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = BmsRajaPalette.Panel.Opacity(0.8f),
            });

            var content = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Horizontal = 14, Vertical = 12 },
            };

            var flow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 0),
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                        Colour = BmsRajaPalette.Faint,
                        Spacing = new Vector2(1.2f, 0),
                        Text = BmsStrings.RAJA_SOURCE_SECTION,
                        Margin = new MarginPadding { Bottom = 10 },
                    },
                    rootNav = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 5),
                    },
                },
            };

            addRootButton(BmsRajaRootCategory.Library, FontAwesome.Solid.Book, BmsStrings.RAJA_ROOT_LIBRARY);
            addRootButton(BmsRajaRootCategory.Backbeat, FontAwesome.Solid.CloudDownloadAlt, BmsStrings.RAJA_ROOT_BACKBEAT);
            addRootButton(BmsRajaRootCategory.Tables, FontAwesome.Solid.List, BmsStrings.RAJA_ROOT_TABLES);
            addRootButton(BmsRajaRootCategory.Collections, FontAwesome.Solid.Heart, BmsStrings.RAJA_ROOT_COLLECTIONS);

            flow.Add(createRailDivider());

            var summary = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 7),
                Children = new Drawable[]
                {
                    createSummaryRow(BmsStrings.RAJA_SETTING_KEY_FILTER, out railKeyValueText),
                    createSummaryRow(BmsStrings.RAJA_SETTING_SORT_MODE, out railSortValueText),
                    createSummaryRow(BmsStrings.RAJA_SETTING_PAGE_SIZE, out railPageValueText, navigator.ListPageSize.ToString()),
                },
            };

            flow.Add(summary);
            flow.Add(createRailDivider());

            flow.Add(new OsuSpriteText
            {
                Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                Colour = BmsRajaPalette.Faint,
                Spacing = new Vector2(1.2f, 0),
                Text = BmsStrings.RAJA_RECENT_BROWSE,
                Margin = new MarginPadding { Bottom = 9 },
            });

            flow.Add(recentFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 8),
            });

            content.Add(flow);
            content.Add(buildFocusNote());
            rail.Add(content);
            return rail;
        }

        private void addRootButton(BmsRajaRootCategory category, IconUsage icon, LocalisableString label)
        {
            var button = new BmsRajaRootNavButton(category, icon, label.ToString(), "—", () =>
            {
                navigator.OpenRootCategory(category);
                RequestClearSearch?.Invoke();
            });

            rootButtons.Add(button);
            rootNav.Add(button);
        }

        private static Box createRailDivider() => new Box
        {
            RelativeSizeAxes = Axes.X,
            Height = 1,
            Colour = BmsRajaPalette.Border,
            Margin = new MarginPadding { Top = 20, Bottom = 14 },
        };

        private static Container createSummaryRow(LocalisableString label, out OsuSpriteText valueText, string initialValue = "—")
        {
            valueText = new OsuSpriteText
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                Colour = BmsRajaPalette.Foreground,
                Text = initialValue,
            };

            return new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 18,
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Font = OsuFont.GetFont(size: 11),
                        Colour = BmsRajaPalette.Faint,
                        Text = label,
                    },
                    valueText,
                },
            };
        }

        private FillFlowContainer buildFocusNote()
        {
            var keyFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(6, 5),
            };

            keyFlow.Add(createHintGroup("↑↓", BmsStrings.RAJA_KEYS_BROWSE));
            keyFlow.Add(createHintGroup("Enter", BmsStrings.RAJA_KEYS_OPEN));
            keyFlow.Add(createHintGroup("Esc", BmsStrings.RAJA_KEYS_BACK));

            var hintText = new OsuTextFlowContainer(t =>
            {
                t.Font = OsuFont.GetFont(size: 11);
                t.Colour = BmsRajaPalette.Muted;
            })
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
            };
            hintText.AddText(BmsStrings.RAJA_FOCUS_HINT);

            var note = new FillFlowContainer
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 6),
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 1,
                        Colour = BmsRajaPalette.Border,
                        Margin = new MarginPadding { Bottom = 8 },
                    },
                    new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                        Colour = BmsRajaPalette.Faint,
                        Spacing = new Vector2(1.2f, 0),
                        Text = BmsStrings.RAJA_CURRENT_FOCUS,
                    },
                    new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
                        Colour = BmsRajaPalette.Foreground,
                        Text = BmsStrings.RAJA_FOCUS_LIST,
                    },
                    hintText,
                    keyFlow,
                },
            };

            return note;
        }

        private static FillFlowContainer createHintGroup(string key, LocalisableString label)
        {
            return new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(4, 0),
                Children = new Drawable[]
                {
                    new Container
                    {
                        AutoSizeAxes = Axes.Both,
                        Masking = true,
                        CornerRadius = 4,
                        BorderThickness = 1,
                        BorderColour = BmsRajaPalette.Border,
                        Padding = new MarginPadding { Horizontal = 5, Vertical = 2 },
                        Child = new OsuSpriteText
                        {
                            Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                            Colour = BmsRajaPalette.Muted,
                            Text = key,
                        },
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Font = OsuFont.GetFont(size: 11),
                        Colour = BmsRajaPalette.Faint,
                        Text = label,
                    },
                },
            };
        }

        private Container buildBrowse()
        {
            var root = new Container { RelativeSizeAxes = Axes.Both };

            root.Add(listEyebrow = new OsuSpriteText
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                Colour = BmsRajaPalette.Faint,
                Spacing = new Vector2(1.2f, 0),
            });

            root.Add(new Container
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Y = 18,
                RelativeSizeAxes = Axes.X,
                Height = 38,
                Masking = true,
                Padding = new MarginPadding { Right = 160 },
                Child = listTitle = new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Font = OsuFont.GetFont(size: 30, weight: FontWeight.Bold),
                    Colour = BmsRajaPalette.Foreground,
                },
            });

            root.Add(listSubtitle = new OsuSpriteText
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Y = 58,
                Font = OsuFont.GetFont(size: 12),
                Colour = BmsRajaPalette.Muted,
            });

            root.Add(new FillFlowContainer
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Y = 34,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(7, 0),
                Children = new Drawable[]
                {
                    new Circle
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Size = new Vector2(6),
                        Colour = BmsRajaPalette.Accent,
                    },
                    focusLabel = new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 11),
                        Colour = BmsRajaPalette.Muted,
                    },
                },
            });

            var pageSizeFlow = new FillFlowContainer
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Y = 58,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(4, 0),
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                        Colour = BmsRajaPalette.Faint,
                        Text = BmsStrings.RAJA_SETTING_PAGE_SIZE,
                        Margin = new MarginPadding { Right = 2 },
                    },
                },
            };

            foreach (int pageSize in BmsSongSelectNavigator.ListPageSizes)
            {
                int capturedSize = pageSize;
                var button = new BmsRajaPagerButton(pageSize.ToString(), () => navigator.SetListPageSize(capturedSize), 40);
                pageSizeButtons[pageSize] = button;
                pageSizeFlow.Add(button);
            }

            root.Add(pageSizeFlow);

            var scroll = new OsuScrollContainer
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                Padding = new MarginPadding { Top = 88, Bottom = 38 },
                Child = browseFlow = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 8),
                },
            };

            root.Add(scroll);

            var footerHints = new FillFlowContainer
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(14, 0),
                Children = new Drawable[]
                {
                    createHintGroup("↑↓", BmsStrings.RAJA_KEYS_BROWSE),
                    createHintGroup("Enter", BmsStrings.RAJA_KEYS_PLAY_OR_OPEN),
                    createHintGroup("Esc", BmsStrings.RAJA_KEYS_BACK),
                },
            };

            var pagerFlow = new FillFlowContainer
            {
                Anchor = Anchor.CentreRight,
                Origin = Anchor.CentreRight,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(5, 0),
            };

            previousPageButton = new BmsRajaPagerButton(BmsStrings.RAJA_PAGE_PREV.ToString(), () => navigator.MoveToPreviousListPage(), 64);
            nextPageButton = new BmsRajaPagerButton(BmsStrings.RAJA_PAGE_NEXT.ToString(), () => navigator.MoveToNextListPage(), 64);
            pageIndicator = new OsuSpriteText
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                Colour = BmsRajaPalette.Faint,
                Spacing = new Vector2(1.2f, 0),
                Text = BmsStrings.RAJA_PAGE_LABEL,
                Margin = new MarginPadding { Horizontal = 3 },
            };

            pagerFlow.Add(previousPageButton);
            pagerFlow.Add(pageIndicator);
            pagerFlow.Add(nextPageButton);

            root.Add(new Container
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                RelativeSizeAxes = Axes.X,
                Height = 30,
                Children = new Drawable[]
                {
                    footerHints,
                    pagerFlow,
                },
            });

            return root;
        }

        private Container buildDetail()
        {
            var panel = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 16,
                BorderThickness = 1,
                BorderColour = BmsRajaPalette.Border,
            };

            panel.Add(new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = BmsRajaPalette.Panel.Opacity(0.86f),
            });

            var art = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
            };
            art.Add(detailArtBackground = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = art_palettes[0].Background,
            });

            art.Add(detailArtImage = new Sprite
            {
                RelativeSizeAxes = Axes.Both,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                FillMode = FillMode.Fill,
                Alpha = 0,
            });

            art.Add(detailArtDim = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = Color4.Black.Opacity(0.28f),
                Alpha = 0,
            });

            for (int i = 0; i < 6; i++)
            {
                var lane = new Box
                {
                    RelativePositionAxes = Axes.X,
                    RelativeSizeAxes = Axes.Y,
                    X = 0.08f + i * 0.13f,
                    Width = 1,
                    Colour = new Color4(1f, 1f, 1f, 0.08f),
                };
                detailArtLanes.Add(lane);
                art.Add(lane);
            }

            art.Add(detailArtCircle = new Circle
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                X = -34,
                Y = 10,
                Size = new Vector2(86),
                Colour = art_palettes[0].Accent,
            });

            art.Add(new OsuSpriteText
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                X = 14,
                Y = 12,
                Font = OsuFont.GetFont(size: 9, weight: FontWeight.SemiBold),
                Colour = Colour4.White.Opacity(0.8f),
                Spacing = new Vector2(1.2f, 0),
                Text = BmsStrings.RAJA_BRAND_TITLE,
            });

            art.Add(new Box
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                RelativeSizeAxes = Axes.X,
                Height = 58,
                Colour = Color4.Black.Opacity(0.34f),
            });

            art.Add(detailArtTitle = new OsuSpriteText
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                X = 16,
                Y = -14,
                Font = OsuFont.GetFont(size: 24, weight: FontWeight.Bold),
                Colour = BmsRajaPalette.Foreground,
                Shadow = true,
                Text = "—",
            });

            detailContentFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 0),
                Padding = new MarginPadding { Left = 16, Right = 16, Top = 14, Bottom = 8 },
                Children = new Drawable[]
                {
                    new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 18,
                        Children = new Drawable[]
                        {
                            detailEyebrow = new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                                Colour = BmsRajaPalette.Faint,
                                Spacing = new Vector2(1.3f, 0),
                                Text = BmsStrings.RAJA_CURRENT_SELECTION,
                            },
                            new FillFlowContainer
                            {
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(5, 0),
                                Children = new Drawable[]
                                {
                                    detailPreviewDot = new Circle
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Size = new Vector2(6),
                                        Colour = BmsRajaPalette.Accent,
                                    },
                                    detailPreviewText = new OsuSpriteText
                                    {
                                        Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                                        Colour = BmsRajaPalette.Accent,
                                        Text = BmsStrings.RAJA_PREVIEWING,
                                    },
                                },
                            },
                        },
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 27,
                        Masking = true,
                        Margin = new MarginPadding { Top = 6 },
                        Child = detailTitle = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Font = OsuFont.GetFont(size: 22, weight: FontWeight.Bold),
                            Colour = BmsRajaPalette.Foreground,
                        },
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 17,
                        Masking = true,
                        Margin = new MarginPadding { Top = 4 },
                        Child = detailArtist = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Font = OsuFont.GetFont(size: 12),
                            Colour = BmsRajaPalette.Muted,
                        },
                    },
                    detailChips = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(5, 5),
                        Margin = new MarginPadding { Top = 10 },
                    },
                },
            };

            detailSongOnlyFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 0),
            };

            var statFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(6, 0),
                Margin = new MarginPadding { Top = 13 },
                Children = new Drawable[]
                {
                    statBpm = new BmsRajaMetricCell(BmsStrings.RAJA_DETAIL_BPM_LABEL.ToString(), 80),
                    statNotes = new BmsRajaMetricCell(BmsStrings.RAJA_STATS_NOTES.ToString(), 80),
                    statLevel = new BmsRajaMetricCell(BmsStrings.RAJA_STATS_LEVEL.ToString(), 80),
                    statKeys = new BmsRajaMetricCell(BmsStrings.RAJA_STATS_KEYS.ToString(), 80),
                },
            };
            detailSongOnlyFlow.Add(statFlow);

            var difficultyHeader = new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 16,
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                        Colour = BmsRajaPalette.Faint,
                        Spacing = new Vector2(1.1f, 0),
                        Text = BmsStrings.RAJA_DIFFICULTY_SELECT,
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Font = OsuFont.GetFont(size: 10),
                        Colour = BmsRajaPalette.Faint,
                        Text = BmsStrings.RAJA_DOUBLE_CLICK_PLAY,
                    },
                },
            };

            difficultyFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 4),
                Margin = new MarginPadding { Top = 6 },
            };

            detailSongOnlyFlow.Add(new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 0),
                Margin = new MarginPadding { Top = 14 },
                Children = new Drawable[]
                {
                    difficultyHeader,
                    difficultyFlow,
                },
            });

            var recordFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(6, 0),
                Margin = new MarginPadding { Top = 13 },
                Children = new Drawable[]
                {
                    recordLamp = new BmsRajaRecordCell(BmsStrings.RAJA_RECORD_LAMP.ToString(), 108, showDot: true),
                    recordBest = new BmsRajaRecordCell(BmsStrings.RAJA_RECORD_BEST.ToString(), 108),
                    recordSource = new BmsRajaRecordCell(BmsStrings.RAJA_RECORD_SOURCE.ToString(), 108),
                },
            };
            detailSongOnlyFlow.Add(recordFlow);

            var detailScroll = new OsuScrollContainer
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                Child = detailContentFlow,
            };

            playButton = new BmsRajaActionButton(true, FontAwesome.Solid.Play, BmsStrings.RAJA_PLAY.ToString(), "Enter", onPrimaryAction);
            previewButton = new BmsRajaActionButton(false, FontAwesome.Solid.VolumeUp, BmsStrings.RAJA_PREVIEW.ToString(), null, () => RequestTogglePreview?.Invoke());

            var actions = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Horizontal = 16, Vertical = 11 },
                Child = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(8, 0),
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            Width = 238,
                            Height = 42,
                            Child = playButton,
                        },
                        new Container
                        {
                            Width = 94,
                            Height = 42,
                            Child = previewButton,
                        },
                    },
                },
            };

            panel.Add(new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                RowDimensions = new[]
                {
                    new Dimension(GridSizeMode.Absolute, 162),
                    new Dimension(GridSizeMode.Distributed),
                    new Dimension(GridSizeMode.Absolute, 64),
                },
                Content = new[]
                {
                    new Drawable[] { art },
                    new Drawable[] { detailScroll },
                    new Drawable[] { actions },
                },
            });

            return panel;
        }

        private void refresh()
        {
            refreshTopbar();
            refreshRootNav();
            refreshBrowseHead();
            refreshBrowseRows();
            refreshDetails();
        }

        private void refreshTopbar()
        {
            breadcrumbText.Text = getBreadcrumb();

            string keyMode = formatKeyMode(context.KeyModeFilter.Current);
            string sortMode = formatSortMode(context.SortPolicy.Mode);
            keyFilterValueText.Text = keyMode;
            sortValueText.Text = sortMode;
            railKeyValueText.Text = keyMode;
            railSortValueText.Text = sortMode;
        }

        private string getBreadcrumb()
        {
            BmsRajaRootCategory? category = navigator.ActiveRootCategory;
            if (category == null)
                return navigator.Breadcrumb;

            string root = getRootTitle(category.Value);

            if (category == BmsRajaRootCategory.Backbeat
                || string.IsNullOrWhiteSpace(navigator.Breadcrumb)
                || string.Equals(navigator.Breadcrumb, "Backbeat", StringComparison.OrdinalIgnoreCase)
                || string.Equals(navigator.Breadcrumb, root, StringComparison.OrdinalIgnoreCase))
                return root;

            return $"{root} / {navigator.Breadcrumb}";
        }

        private void refreshRootNav()
        {
            bool hasRootBars = false;

            foreach (BmsBar bar in navigator.SourceBars)
            {
                if (bar is not BmsRajaRootCategoryBar category)
                    continue;

                hasRootBars = true;
                rootCounts[category.Category] = extractLeadingCount(category.Subtitle);
            }

            if (!hasRootBars && rootCounts.Count == 0)
            {
                foreach (BmsBar bar in navigator.SourceBars)
                {
                    if (bar is BmsRajaRootCategoryBar category)
                        rootCounts[category.Category] = extractLeadingCount(category.Subtitle);
                }
            }

            foreach (BmsRajaRootNavButton button in rootButtons)
            {
                button.SetActive(navigator.ActiveRootCategory == button.Category);
                if (rootCounts.TryGetValue(button.Category, out string? count))
                    button.SetCount(count);
            }

            refreshRecent();
        }

        private void refreshRecent()
        {
            recentFlow.Clear();

            addRecentRow(BmsStrings.RAJA_ROOT_BACKBEAT, rootCounts.GetValueOrDefault(BmsRajaRootCategory.Backbeat, "—"));
            addRecentRow(BmsStrings.RAJA_ROOT_LIBRARY, rootCounts.GetValueOrDefault(BmsRajaRootCategory.Library, "—"));
            addRecentRow(BmsStrings.RAJA_ROOT_TABLES, rootCounts.GetValueOrDefault(BmsRajaRootCategory.Tables, "—"));
        }

        private void addRecentRow(LocalisableString label, string count)
        {
            recentFlow.Add(new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 17,
                Children = new Drawable[]
                {
                    new Container
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Width = 138,
                        Height = 17,
                        Masking = true,
                        Child = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Font = OsuFont.GetFont(size: 11),
                            Colour = BmsRajaPalette.Muted,
                            Text = label,
                        },
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                        Colour = BmsRajaPalette.Faint,
                        Text = count,
                    },
                },
            });
        }

        private void refreshBrowseHead()
        {
            BmsRajaRootCategory? category = navigator.ActiveRootCategory;
            string rootTitle = category != null ? getRootTitle(category.Value) : BmsStrings.RAJA_TOPBAR_LIBRARY.ToString();

            listTitle.Text = rootTitle;
            listEyebrow.Text = category == BmsRajaRootCategory.Backbeat
                ? $"{BmsStrings.RAJA_ROOT_BACKBEAT} · {BmsStrings.RAJA_BACKBEAT_READ_ONLY}"
                : $"{rootTitle} · {navigator.Breadcrumb}";

            int count = navigator.BrowseBars.Count;
            listSubtitle.Text = BmsStrings.Raja_SubtitleCount(count, navigator.ListPageIndex + 1);
            focusLabel.Text = count == 0 ? BmsStrings.RAJA_NO_MATCH.ToString() : BmsStrings.Raja_SelectedIndex(navigator.BrowseIndex + 1);
            pageIndicator.Text = $"{BmsStrings.RAJA_PAGE_LABEL} {(navigator.ListPageIndex + 1):00}";
            refreshPager();
        }

        private void refreshPager()
        {
            previousPageButton.SetEnabled(navigator.HasPreviousListPage);
            nextPageButton.SetEnabled(navigator.HasNextListPage);

            foreach ((int size, BmsRajaPagerButton button) in pageSizeButtons)
                button.SetActive(navigator.ListPageSize == size);

            railPageValueText.Text = navigator.ListPageSize.ToString();
        }

        private void refreshBrowseRows()
        {
            IReadOnlyList<BmsBar> bars = navigator.BrowseBars;
            int browseIndex = navigator.BrowseIndex;

            bool rebuild = renderedBrowseRows.Count != bars.Count;

            if (!rebuild)
            {
                for (int i = 0; i < bars.Count; i++)
                {
                    if (!ReferenceEquals(renderedBrowseRows[i].Bar, bars[i]))
                    {
                        rebuild = true;
                        break;
                    }
                }
            }

            if (rebuild)
            {
                browseFlow.Clear();
                renderedBrowseRows.Clear();
                emptyListText = null;

                for (int i = 0; i < bars.Count; i++)
                {
                    int index = i;
                    BmsBar bar = bars[i];
                    BmsRajaRowInfo info = describeBar(bar, context);
                    var row = new BmsRajaCarouselRow(info, index, index == browseIndex, () => onBrowseRowClick(bar, index), bar as BmsSongBar, SongBackgroundResolver);
                    renderedBrowseRows.Add((bar, row));
                    browseFlow.Add(row);
                }
            }
            else
            {
                for (int i = 0; i < renderedBrowseRows.Count; i++)
                    renderedBrowseRows[i].Row.SetSelected(i == browseIndex);
            }

            if (bars.Count == 0 && emptyListText == null)
            {
                emptyListText = new OsuSpriteText
                {
                    Font = OsuFont.Default.With(size: 14),
                    Colour = Colour4.White.Opacity(0.65f),
                    Text = BmsStrings.RAJA_EMPTY_LIST,
                    Padding = new MarginPadding { Vertical = 12 },
                };
                browseFlow.Add(emptyListText);
            }
            else if (bars.Count > 0 && emptyListText != null)
            {
                browseFlow.Remove(emptyListText, true);
                emptyListText = null;
            }
        }

        internal static BmsRajaRowInfo describeBar(BmsBar bar, BmsBarContext? context = null)
        {
            string title = bar is BmsSongBar songBar && string.IsNullOrWhiteSpace(songBar.Summary.Title)
                ? BmsStrings.RAJA_PLACEHOLDER_DASH.ToString()
                : bar.Title;

            switch (bar)
            {
                case BmsRajaRootCategoryBar category:
                    getArtPalette(category.Category.ToString(), out Color4 categoryBg, out Color4 categoryAccent);
                    return new BmsRajaRowInfo(title, category.Subtitle, category.ChildCount.ToString("N0"), iconForCategory(category.Category), false,
                        ArtBackground: categoryBg, ArtAccent: categoryAccent);

                case BmsSongBar song:
                {
                    BmsAnalyticsRecord? analytics = null;
                    if (context != null && context.Analytics.TryGet(song.PathKey, out BmsAnalyticsRecord record))
                        analytics = record;

                    BmsClearLamp lamp = context?.LampStore.GetLamp(song.BeatmapId) ?? BmsClearLamp.NoPlay;
                    string artist = string.IsNullOrWhiteSpace(song.Summary.Artist)
                        ? (song.BackbeatBundleId == null ? BmsStrings.RAJA_SOURCE_LOCAL.ToString() : BmsStrings.RAJA_SOURCE_BACKBEAT.ToString())
                        : song.Summary.Artist;

                    getArtPalette(song.PathKey + song.Summary.Title, out Color4 artBg, out Color4 artAccent);

                    return new BmsRajaRowInfo(
                        title,
                        artist,
                        string.Empty,
                        OsuIcon.RulesetMania,
                        true,
                        song.Summary.KeyCount,
                        song.Summary.PlayLevel,
                        formatLabel(song.Summary.FileName),
                        lamp,
                        analytics,
                        artBg,
                        artAccent);
                }

                case BmsSongPackBar pack:
                    getArtPalette(pack.FolderPath + pack.Title, out Color4 packBg, out Color4 packAccent);
                    return new BmsRajaRowInfo(title, pack.Subtitle, pack.Difficulties.Count.ToString("N0"), FontAwesome.Solid.Music, false,
                        ArtBackground: packBg, ArtAccent: packAccent);

                case BmsMissingChartBar missing:
                    getArtPalette(missing.Entry.PreferredHash + missing.Title, out Color4 missingBg, out Color4 missingAccent);
                    return new BmsRajaRowInfo(title, missing.Subtitle, missing.TableLevel,
                        missing.Entry.HasDownloadUrl ? FontAwesome.Solid.CloudDownloadAlt : FontAwesome.Solid.QuestionCircle, false,
                        ArtBackground: missingBg, ArtAccent: missingAccent);

                case BmsTableBar or BmsHashBar:
                    getArtPalette(title, out Color4 tableBg, out Color4 tableAccent);
                    return new BmsRajaRowInfo(title, bar.Subtitle, string.Empty, FontAwesome.Solid.List, false,
                        ArtBackground: tableBg, ArtAccent: tableAccent);

                case BmsDirectoryBar:
                    getArtPalette(title, out Color4 dirBg, out Color4 dirAccent);
                    return new BmsRajaRowInfo(title, bar.Subtitle, string.Empty, FontAwesome.Solid.Folder, false,
                        ArtBackground: dirBg, ArtAccent: dirAccent);

                default:
                    getArtPalette(title, out Color4 defaultBg, out Color4 defaultAccent);
                    return new BmsRajaRowInfo(title, bar.Subtitle, string.Empty, FontAwesome.Solid.List, false,
                        ArtBackground: defaultBg, ArtAccent: defaultAccent);
            }
        }

        private static IconUsage iconForCategory(BmsRajaRootCategory category) => category switch
        {
            BmsRajaRootCategory.Library => FontAwesome.Solid.Book,
            BmsRajaRootCategory.Backbeat => FontAwesome.Solid.CloudDownloadAlt,
            BmsRajaRootCategory.Tables => FontAwesome.Solid.List,
            BmsRajaRootCategory.Collections => FontAwesome.Solid.Heart,
            _ => FontAwesome.Solid.Folder,
        };

        private static string formatLabel(string fileName)
        {
            string extension = Path.GetExtension(fileName).TrimStart('.');

            return string.IsNullOrWhiteSpace(extension) ? string.Empty : extension.ToUpperInvariant();
        }

        private static string formatKeyMode(BmsKeyMode mode) => mode == BmsKeyMode.Any
            ? BmsStrings.RAJA_FILTER_ANY.ToString()
            : $"{(int)mode}K";

        private static string formatSortMode(BmsSortMode mode) => mode switch
        {
            BmsSortMode.Level => BmsStrings.RAJA_SORT_LEVEL.ToString(),
            BmsSortMode.Artist => BmsStrings.RAJA_SORT_ARTIST.ToString(),
            BmsSortMode.Folder => BmsStrings.RAJA_SORT_FOLDER.ToString(),
            _ => BmsStrings.RAJA_SORT_TITLE.ToString(),
        };

        private static string getRootTitle(BmsRajaRootCategory category) => category switch
        {
            BmsRajaRootCategory.Library => BmsStrings.RAJA_ROOT_LIBRARY.ToString(),
            BmsRajaRootCategory.Backbeat => BmsStrings.RAJA_ROOT_BACKBEAT.ToString(),
            BmsRajaRootCategory.Tables => BmsStrings.RAJA_ROOT_TABLES.ToString(),
            BmsRajaRootCategory.Collections => BmsStrings.RAJA_ROOT_COLLECTIONS.ToString(),
            _ => BmsStrings.RAJA_TOPBAR_LIBRARY.ToString(),
        };

        private static string extractLeadingCount(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return "—";

            int length = 0;
            while (length < text.Length && (char.IsDigit(text[length]) || text[length] is ',' or '.'))
                length++;

            return length > 0 ? text[..length] : "—";
        }

        private static void getArtPalette(string key, out Color4 background, out Color4 accent)
        {
            int hash = 0;
            foreach (char c in key)
                hash = unchecked(hash * 31 + c);

            (background, accent) = art_palettes[Math.Abs(hash % art_palettes.Length)];
        }

        internal static string formatDifficultyRow(BmsSongBar song, BmsClearLamp lamp) => $"{lamp}   Lv.{song.Summary.PlayLevel} · {song.Summary.KeyCount}K";

        private void onBrowseRowClick(BmsBar bar, int index)
        {
            navigator.SelectBrowseIndex(index);

            if (bar is BmsDirectoryBar)
            {
                lastClickedBrowseBar = null;
                navigator.ActivateBrowse();
                return;
            }

            double now = Time.Current;
            bool doubleClick = ReferenceEquals(lastClickedBrowseBar, bar) && now - lastBrowseClickTime < 350;
            lastClickedBrowseBar = bar;
            lastBrowseClickTime = now;

            if (doubleClick)
                activateBrowseRow(bar);
        }

        private void activateBrowseRow(BmsBar bar)
        {
            navigator.ActivateBrowse();

            if (bar is BmsMissingChartBar)
            {
                if (navigator.GetSelectedMissingChart()?.Entry.HasDownloadUrl == true)
                    RequestOpenDownload?.Invoke();
                return;
            }

            if (bar is BmsSongBar or BmsSongPackBar && navigator.GetSelectedSong() is not null)
            {
                if (navigator.DifficultyBars.Count > 1)
                    navigator.FocusDifficulty();
                else
                    RequestPlay?.Invoke();
            }
        }

        private void refreshDetails()
        {
            BmsBar? selected = navigator.GetDetailBar();
            BmsSongBar? song = navigator.GetSelectedSong();

            string stateLog = $"song={song?.Summary.Title ?? "<null>"} selected={selected?.GetType().Name}:{selected?.Title} root={navigator.ActiveRootCategory} kind={navigator.SourceKind} focus={navigator.FocusPane}";
            if (stateLog != lastDetailStateLog)
            {
                lastDetailStateLog = stateLog;
                Logger.Log($"[BMS] Raja detail: {stateLog}", LoggingTarget.Runtime, LogLevel.Debug);
            }

            detailIsSong = song != null;

            if (song != null)
            {
                updateSongDetail(song);
                return;
            }

            updateDirectoryDetail(selected);
        }

        private void updateSongDetail(BmsSongBar song)
        {
            BmsChartSummary summary = song.Summary;
            string title = string.IsNullOrWhiteSpace(summary.Title) ? BmsStrings.RAJA_PLACEHOLDER_DASH.ToString() : summary.Title;
            string artist = string.IsNullOrWhiteSpace(summary.Artist)
                ? (song.BackbeatBundleId == null ? BmsStrings.RAJA_SOURCE_LOCAL.ToString() : BmsStrings.RAJA_SOURCE_BACKBEAT.ToString())
                : summary.Artist;
            string format = formatLabel(summary.FileName);
            bool isBackbeat = song.BackbeatBundleId != null;

            getArtPalette(song.PathKey + summary.Title, out Color4 artBg, out Color4 artAccent);
            detailArtBackground.Colour = artBg;
            detailArtCircle.Colour = artAccent;
            detailArtTitle.Text = string.IsNullOrWhiteSpace(summary.Title) ? "BMS" : summary.Title.ToUpperInvariant();

            detailEyebrow.Text = BmsStrings.RAJA_CURRENT_SELECTION;
            detailTitle.Text = title;
            detailArtist.Text = artist;

            detailChips.Clear();
            detailChips.Add(new BmsRajaChip(isBackbeat ? BmsStrings.RAJA_SOURCE_BACKBEAT.ToString() : BmsStrings.RAJA_SOURCE_LOCAL.ToString(),
                BmsRajaPalette.Amber, BmsRajaPalette.Amber.Opacity(0.28f)));
            if (summary.KeyCount > 0)
                detailChips.Add(new BmsRajaChip($"[{summary.KeyCount}K]", BmsRajaPalette.Cyan, BmsRajaPalette.Cyan.Opacity(0.25f)));
            detailChips.Add(new BmsRajaChip($"Lv.{summary.PlayLevel}", BmsRajaPalette.Foreground, BmsRajaPalette.Border));
            if (!string.IsNullOrWhiteSpace(format))
                detailChips.Add(new BmsRajaChip(format, BmsRajaPalette.Muted, BmsRajaPalette.Border));

            statBpm.SetValue(summary.Bpm > 0 ? summary.Bpm.ToString("0.#") : "—");
            statNotes.SetValue(summary.TotalNotes > 0 ? summary.TotalNotes.ToString("N0") : "—");
            statLevel.SetValue(summary.PlayLevel > 0 ? summary.PlayLevel.ToString() : "—");
            statKeys.SetValue(summary.KeyCount > 0 ? $"{summary.KeyCount}K" : "—");

            if (!detailSongSectionsAttached)
            {
                detailContentFlow.Add(detailSongOnlyFlow);
                detailSongSectionsAttached = true;
            }

            BmsClearLamp selectedLamp = context.LampStore.GetLamp(song.BeatmapId);
            Color4 selectedLampColour = context.LampStore.Scheme.GetLampColour(selectedLamp);

            difficultyFlow.Clear();
            for (int i = 0; i < navigator.DifficultyBars.Count; i++)
            {
                int index = i;
                BmsSongBar difficulty = navigator.DifficultyBars[index];
                BmsClearLamp lamp = context.LampStore.GetLamp(difficulty.BeatmapId);
                Color4 lampColour = context.LampStore.Scheme.GetLampColour(lamp);
                difficultyFlow.Add(new BmsRajaDifficultyRow(difficulty, index == navigator.DifficultyIndex, lamp, lampColour,
                    formatLabel(difficulty.Summary.FileName), () => onDifficultyClick(index)));
            }

            recordLamp.SetValue(selectedLamp.ToString(), selectedLampColour);
            recordBest.SetValue(BmsStrings.RAJA_PLACEHOLDER_DASH.ToString());
            recordSource.SetValue(isBackbeat ? BmsStrings.RAJA_SOURCE_BACKBEAT.ToString() : BmsStrings.RAJA_SOURCE_LOCAL.ToString());

            playButton.SetText(BmsStrings.RAJA_PLAY.ToString());
            playButton.SetEnabled(true);
            previewButton.SetEnabled(true);
            updatePreviewBadge();
        }

        private void updateDirectoryDetail(BmsBar? selected)
        {
            if (detailSongSectionsAttached)
            {
                detailContentFlow.Remove(detailSongOnlyFlow, false);
                detailSongSectionsAttached = false;
            }

            if (selected == null)
            {
                getArtPalette("empty", out Color4 emptyBg, out Color4 emptyAccent);
                detailArtBackground.Colour = emptyBg;
                detailArtCircle.Colour = emptyAccent;
                detailArtTitle.Text = "NO SELECTION";
                detailEyebrow.Text = BmsStrings.RAJA_CURRENT_ENTRY;
                detailTitle.Text = BmsStrings.RAJA_NO_SELECTION.ToString();
                detailArtist.Text = BmsStrings.RAJA_NO_SELECTION_HINT.ToString();
                detailChips.Clear();
                playButton.SetText(BmsStrings.RAJA_PLAY.ToString());
                playButton.SetEnabled(false);
                previewButton.SetEnabled(false);
                updatePreviewBadge();
                return;
            }

            getArtPalette(selected.Title, out Color4 artBg, out Color4 artAccent);
            detailArtBackground.Colour = artBg;
            detailArtCircle.Colour = artAccent;
            detailArtTitle.Text = string.IsNullOrWhiteSpace(selected.Title) ? "BMS" : selected.Title.ToUpperInvariant();

            detailEyebrow.Text = BmsStrings.RAJA_CURRENT_ENTRY;
            detailTitle.Text = selected.Title;
            detailArtist.Text = string.IsNullOrWhiteSpace(selected.Subtitle) ? BmsStrings.RAJA_NO_SELECTION_HINT.ToString() : selected.Subtitle;

            detailChips.Clear();

            if (selected is BmsMissingChartBar missing)
            {
                detailChips.Add(new BmsRajaChip(missing.Entry.HasDownloadUrl ? BmsStrings.RAJA_MISSING_DOWNLOAD.ToString() : BmsStrings.RAJA_MISSING.ToString(),
                    BmsRajaPalette.Danger, BmsRajaPalette.Danger.Opacity(0.28f)));
                if (!string.IsNullOrWhiteSpace(missing.TableLevel))
                    detailChips.Add(new BmsRajaChip(missing.TableLevel, BmsRajaPalette.Amber, BmsRajaPalette.Amber.Opacity(0.28f)));
            }
            else if (selected is BmsRajaRootCategoryBar category)
            {
                detailChips.Add(new BmsRajaChip(category.Subtitle, BmsRajaPalette.Muted, BmsRajaPalette.Border));
            }
            else if (selected is BmsTableBar table)
            {
                if (!string.IsNullOrWhiteSpace(table.Table.Tag))
                    detailChips.Add(new BmsRajaChip(table.Table.Tag, BmsRajaPalette.Muted, BmsRajaPalette.Border));
            }
            else if (selected is BmsDirectoryBar)
            {
                detailChips.Add(new BmsRajaChip(BmsStrings.RAJA_DIRECTORY_ENTER_HINT.ToString(), BmsRajaPalette.Muted, BmsRajaPalette.Border));
            }

            if (selected is BmsMissingChartBar missingChart && missingChart.Entry.HasDownloadUrl)
            {
                playButton.SetText(BmsStrings.SONG_SELECT_OPEN_CHART_DOWNLOAD.ToString());
                playButton.SetEnabled(true);
            }
            else if (selected is BmsDirectoryBar)
            {
                playButton.SetText(BmsStrings.RAJA_OPEN_DIRECTORY.ToString());
                playButton.SetEnabled(true);
            }
            else
            {
                playButton.SetText(BmsStrings.RAJA_PLAY.ToString());
                playButton.SetEnabled(false);
            }

            previewButton.SetEnabled(false);
            updatePreviewBadge();
        }

        private void updatePreviewBadge()
        {
            if (!detailIsSong)
            {
                detailPreviewDot.Colour = BmsRajaPalette.Faint;
                detailPreviewText.Colour = BmsRajaPalette.Faint;
                detailPreviewText.Text = BmsStrings.RAJA_DIRECTORY_NO_PREVIEW;
                return;
            }

            detailPreviewDot.Colour = previewOn ? BmsRajaPalette.Accent : BmsRajaPalette.Faint;
            detailPreviewText.Colour = previewOn ? BmsRajaPalette.Accent : BmsRajaPalette.Faint;
            detailPreviewText.Text = previewOn ? BmsStrings.RAJA_PREVIEWING : BmsStrings.RAJA_PREVIEW_PAUSED;
        }

        private void onDifficultyClick(int index)
        {
            double now = Time.Current;
            bool doubleClick = lastDifficultyClickIndex == index && now - lastDifficultyClickTime < 350;
            lastDifficultyClickIndex = index;
            lastDifficultyClickTime = now;

            navigator.SelectDifficultyIndex(index);
            navigator.FocusDifficulty();

            if (doubleClick)
                RequestPlay?.Invoke();
        }

        private void onPrimaryAction()
        {
            if (navigator.GetSelectedSong() != null)
            {
                RequestPlay?.Invoke();
                return;
            }

            BmsBar? detail = navigator.GetDetailBar();

            if (detail is BmsMissingChartBar missing)
            {
                if (missing.Entry.HasDownloadUrl)
                    RequestOpenDownload?.Invoke();
                return;
            }

            if (detail is BmsDirectoryBar)
                navigator.ActivateBrowse();
        }

        private void activateSelected()
        {
            BmsBar? selected = navigator.BrowseBars.ElementAtOrDefault(navigator.BrowseIndex);
            navigator.ActivateBrowse();

            if (selected is BmsMissingChartBar)
            {
                if (navigator.GetSelectedMissingChart()?.Entry.HasDownloadUrl == true)
                    RequestOpenDownload?.Invoke();
                return;
            }

            if (selected is BmsSongPackBar && navigator.DifficultyBars.Count > 1)
            {
                navigator.FocusDifficulty();
                return;
            }

            if (selected is BmsSongBar or BmsSongPackBar && navigator.GetSelectedSong() is not null)
            {
                if (navigator.DifficultyBars.Count > 1)
                    navigator.FocusDifficulty();
                else
                    RequestPlay?.Invoke();
            }
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            switch (e.Key)
            {
                case Key.Up:
                    if (navigator.FocusPane == BmsSongSelectFocusPane.Difficulty)
                        navigator.MoveDifficulty(-1);
                    else
                        navigator.MoveBrowse(-1);
                    return true;

                case Key.Down:
                    if (navigator.FocusPane == BmsSongSelectFocusPane.Difficulty)
                        navigator.MoveDifficulty(1);
                    else
                        navigator.MoveBrowse(1);
                    return true;

                case Key.Left:
                    if (navigator.FocusPane == BmsSongSelectFocusPane.Difficulty)
                        navigator.FocusList();
                    else if (!navigator.TryGoBack())
                        return base.OnKeyDown(e);
                    return true;

                case Key.Right:
                    if (navigator.BrowseBars.ElementAtOrDefault(navigator.BrowseIndex) is BmsDirectoryBar)
                        navigator.ActivateBrowse();
                    else
                        navigator.FocusDifficulty();
                    return true;

                case Key.Enter:
                    activateSelected();
                    return true;

                case Key.PageDown:
                    if (navigator.HasNextListPage)
                    {
                        navigator.MoveToNextListPage();
                        return true;
                    }
                    break;

                case Key.PageUp:
                    if (navigator.HasPreviousListPage)
                    {
                        navigator.MoveToPreviousListPage();
                        return true;
                    }
                    break;

                case Key.D:
                    if (navigator.GetSelectedMissingChart()?.Entry.HasDownloadUrl == true)
                    {
                        RequestOpenDownload?.Invoke();
                        return true;
                    }
                    break;

                case Key.Escape:
                    return navigator.TryGoBack();
            }

            return base.OnKeyDown(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
                navigator.Changed -= refresh;

            base.Dispose(isDisposing);
        }
    }
}
