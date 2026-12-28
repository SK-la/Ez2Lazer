// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Overlays;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Scoring;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Three-pane BMS chart browser, optimized for keyboard-driven library navigation.
    /// </summary>
    public partial class BmsSongSelectShell : CompositeDrawable
    {
        private BmsSongListArtworkTextures? artworkTextures;

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));

            // Own the artwork textures for this screen and renderer. LargeTextureStore drops a texture
            // once no song-list sprite still holds it, and disposing the shell releases anything left.
            if (parent.Get<IRenderer>() is IRenderer renderer)
            {
                artworkTextures = new BmsSongListArtworkTextures(renderer);
                dependencies.Cache(artworkTextures);
            }

            return dependencies;
        }

        private const float source_width = 0.23f;
        private const float list_width = 0.42f;
        private const float pane_gap = 0.012f;
        private const float row_height = 34;

        // #417 step 5: dedicated song-list bars.
        private const float song_list_bar_height = 38;

        // #417 step 1: bottom-left SCORE DATA panel.
        private const float score_data_height = 124;
        private const float score_data_bottom_reserve = score_data_height + 24;

        // #417 step 2: left grade/lamp panel above SCORE DATA.
        private const float grade_lamp_height = 156;
        private const float grade_lamp_gap = 8;
        private const float left_panels_bottom_reserve = score_data_bottom_reserve + grade_lamp_gap + grade_lamp_height;

        // #417 step 4: top-right header strip inside the 72px top band, so it covers neither the panes nor the song list.

        // #417 step 6: center notes radar, placed in the center detail pane above the difficulty list so difficulty selection stays usable.
        private const float notes_radar_height = 136;
        private const float difficulty_list_min_height = 72;
        private const float song_header_width = 0.40f;
        private const float song_header_height = 64;

        // #417 step 7: bottom control bar. Panes and the left panels stop above it.
        private const float bottom_bar_reserve = BmsBottomControlBar.BAR_HEIGHT + 8;

        private static readonly Colour4 accent_colour = new Colour4(0.86f, 0.93f, 0.32f, 1);
        private static readonly Colour4 focus_colour = new Colour4(0.25f, 0.78f, 0.70f, 1);
        private static readonly Colour4 panel_colour = new Colour4(0.035f, 0.065f, 0.075f, 0.92f);
        private static readonly Colour4 muted_colour = new Colour4(0.61f, 0.68f, 0.68f, 1);

        private BmsSongSelectNavigator navigator;
        private BmsBarContext context;

        private readonly OsuSpriteText breadcrumbText;
        private readonly OsuSpriteText statusText;
        private OsuSpriteText chartCountText = null!;
        private TruncatingSpriteText detailTitle = null!;
        private OsuSpriteText detailMeta = null!;
        private OsuSpriteText detailResult = null!;
        private TruncatingSpriteText detailAnalytics = null!;
        private OsuSpriteText levelValue = null!;
        private OsuSpriteText keyCountValue = null!;
        private OsuSpriteText bpmValue = null!;
        private OsuSpriteText noteCountValue = null!;
        private readonly FillFlowContainer sourceFlow;
        private readonly FillFlowContainer listFlow;
        private readonly FillFlowContainer difficultyFlow;
        private readonly Container sourcePanel;
        private readonly Container listPanel;
        private readonly Container detailPanel;
        private readonly BmsScoreDataPanel scoreDataPanel;
        private readonly BmsGradeLampPanel gradeLampPanel;
        private readonly BmsSongHeaderPanel songHeaderPanel;
        private BmsNotesRadarPanel notesRadarPanel = null!;
        private readonly BmsBottomControlBar bottomControlBar;
        private readonly BmsScoreLeaderboardPanel leaderboardPanel;

        // #417 step 3: score leaderboard beside the bottom-left panels.
        [Resolved(canBeNull: true)]
        private IAPIProvider? api { get; set; }

        [Resolved(canBeNull: true)]
        private RulesetStore? rulesets { get; set; }

        [Resolved(canBeNull: true)]
        private IBindable<IReadOnlyList<Mod>>? mods { get; set; }

        private GetScoresRequest? leaderboardOnlineRequest;
        private int leaderboardGeneration;
        private Guid? leaderboardChartId;
        private bool leaderboardLoaded;

        [Resolved(canBeNull: true)]
        private SettingsOverlay? settingsOverlay { get; set; }

        private CancellationTokenSource? notesRadarLoadCts;
        private int notesRadarLoadGeneration;
        private string? notesRadarChartPath;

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
                        Colour = new Colour4(0.015f, 0.035f, 0.04f, 0.48f),
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 72,
                        Padding = new MarginPadding { Horizontal = 22, Vertical = 8 },
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                Width = 3,
                                Height = 34,
                                Colour = accent_colour,
                                Margin = new MarginPadding { Top = 3 },
                            },
                            new OsuSpriteText
                            {
                                Position = new Vector2(14, 0),
                                Font = OsuFont.GetFont(size: 21, weight: FontWeight.Bold),
                                Colour = accent_colour,
                                Text = BmsStrings.BMS_SELECT_TITLE,
                            },
                            breadcrumbText = new TruncatingSpriteText
                            {
                                Position = new Vector2(14, 30),
                                RelativeSizeAxes = Axes.X,
                                Width = 0.34f,
                                Font = OsuFont.Default.With(size: 12),
                                Colour = Colour4.White.Opacity(0.76f),
                            },
                            statusText = new OsuSpriteText
                            {
                                Anchor = Anchor.TopLeft,
                                Origin = Anchor.TopLeft,
                                Position = new Vector2(150, 6),
                                Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                                Colour = focus_colour,
                            },
                            new OsuSpriteText
                            {
                                Position = new Vector2(14, 51),
                                Font = OsuFont.GetFont(size: 9, weight: FontWeight.Bold),
                                Colour = muted_colour,
                                Text = BmsStrings.BMS_SELECT_KEY_HINTS,
                            },
                        },
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Top = 82, Horizontal = 20, Bottom = 12 + bottom_bar_reserve },
                        Children = new Drawable[]
                        {
                            sourcePanel = createPane(source_width, 0, BmsStrings.BMS_SELECT_LIBRARY, out sourceFlow),
                            listPanel = createPane(list_width, 0, BmsStrings.BMS_SELECT_CHARTS, out listFlow, showColumns: true, songListPane: true),
                            detailPanel = createDetailPane(out difficultyFlow),
                        },
                    },
                    scoreDataPanel = new BmsScoreDataPanel
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        RelativeSizeAxes = Axes.X,
                        Width = 0.30f,
                        Height = score_data_height,
                        Margin = new MarginPadding { Left = 20, Bottom = 12 + bottom_bar_reserve },
                    },
                    songHeaderPanel = new BmsSongHeaderPanel
                    {
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                        RelativeSizeAxes = Axes.X,
                        Width = song_header_width,
                        Height = song_header_height,
                        Margin = new MarginPadding { Top = 4, Right = 16 },
                    },
                    gradeLampPanel = new BmsGradeLampPanel
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        RelativeSizeAxes = Axes.X,
                        Width = 0.32f,
                        Height = grade_lamp_height,
                        Margin = new MarginPadding { Left = 20, Bottom = 12 + score_data_height + grade_lamp_gap + bottom_bar_reserve },
                    },
                    leaderboardPanel = new BmsScoreLeaderboardPanel
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Height = score_data_height + grade_lamp_gap + grade_lamp_height,
                        Margin = new MarginPadding { Bottom = 12 + bottom_bar_reserve },
                    },
                    bottomControlBar = new BmsBottomControlBar
                    {
                        SelectPrevious = () => moveFocusedSelection(-1),
                        SelectNext = () => moveFocusedSelection(1),
                        Sort = cycleSort,
                        Confirm = confirmSelection,
                        OpenGameOptions = () => settingsOverlay?.Show(),
                        CycleKeyMode = cycleKeyMode,
                        ChangeDifficulty = changeDifficulty,
                    },
                },
            };

            navigator.Changed += refresh;
            refresh();
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            bottomControlBar.SetGameOptionsAvailable(settingsOverlay != null);

            leaderboardLoaded = true;
            leaderboardPanel.Tab.BindValueChanged(_ => updateLeaderboard(force: true));
            leaderboardPanel.Sorting.BindValueChanged(_ => updateLeaderboard(force: true));
            leaderboardPanel.FilterBySelectedMods.BindValueChanged(_ => updateLeaderboard(force: true));
            mods?.BindValueChanged(_ =>
            {
                if (leaderboardPanel.FilterBySelectedMods.Value)
                    updateLeaderboard(force: true);
            });
            updateLeaderboard(force: true);
        }

        protected override void Update()
        {
            base.Update();

            // Sit to the right of the left grade/lamp panel (the wider of the two left panels) and stop before the right song list.
            float left = DrawWidth * 0.32f + 28;
            float songListLeft = DrawWidth - 20 - list_width * (DrawWidth - 40);
            leaderboardPanel.X = left;
            leaderboardPanel.Width = Math.Max(0, songListLeft - 8 - left);
        }

        public void Rebind(BmsSongSelectNavigator newNavigator, BmsBarContext newContext)
        {
            navigator.Changed -= refresh;
            navigator = newNavigator;
            context = newContext;
            navigator.Changed += refresh;
            refresh();
        }

        private Container createPane(float width, float x, LocalisableString heading, out FillFlowContainer flow, bool showColumns = false, bool songListPane = false)
        {
            flow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = songListPane ? new Vector2(0, 3) : Vector2.Zero,
            };

            float headerHeight = showColumns ? (songListPane ? 24 : 64) : 48;
            var headerChildren = new List<Drawable>
            {
                new OsuSpriteText
                {
                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                    Colour = accent_colour,
                    Text = heading,
                },
            };

            if (showColumns)
            {
                headerChildren.Add(chartCountText = new OsuSpriteText
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                    Colour = Colour4.White.Opacity(0.7f),
                });
                if (!songListPane)
                    headerChildren.Add(createRowHeaders());
            }

            var pane = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Width = width,
                X = x,
                RelativePositionAxes = Axes.X,
                Anchor = songListPane ? Anchor.TopRight : Anchor.TopLeft,
                Origin = songListPane ? Anchor.TopRight : Anchor.TopLeft,
                // The right song list runs down past the bottom-left panels. The library pane stops above them.
                Margin = songListPane ? new MarginPadding() : new MarginPadding { Bottom = left_panels_bottom_reserve - 12 },
                Masking = true,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = panel_colour,
                    },
                    new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 2,
                        Colour = accent_colour,
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding(12),
                        RowDimensions = new[]
                        {
                            new Dimension(GridSizeMode.Absolute, headerHeight),
                            new Dimension(),
                        },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Children = headerChildren.ToArray(),
                                },
                            },
                            new Drawable[]
                            {
                                new OsuScrollContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Padding = new MarginPadding { Horizontal = 4, Vertical = 4 },
                                    ScrollbarOverlapsContent = !songListPane,
                                    Child = flow,
                                },
                            },
                        },
                    },
                },
            };

            return pane;
        }

        private Container createDetailPane(out FillFlowContainer flow)
        {
            flow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
            };

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Width = 1f - source_width - list_width - pane_gap * 2,
                X = source_width + pane_gap,
                RelativePositionAxes = Axes.X,
                Margin = new MarginPadding { Bottom = left_panels_bottom_reserve - 12 },
                Masking = true,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = panel_colour,
                    },
                    new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 2,
                        Colour = focus_colour,
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding(14),
                        RowDimensions = new[]
                        {
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(GridSizeMode.Absolute, 64),
                            new Dimension(GridSizeMode.Absolute, notes_radar_height),
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(GridSizeMode.Distributed, minSize: difficulty_list_min_height),
                            new Dimension(GridSizeMode.AutoSize),
                        },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new OsuSpriteText
                                {
                                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                                    Colour = focus_colour,
                                    Text = BmsStrings.BMS_SELECT_SELECTION_DETAIL,
                                    Margin = new MarginPadding { Bottom = 10 },
                                },
                            },
                            new Drawable[]
                            {
                                detailTitle = new TruncatingSpriteText
                                {
                                    Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold),
                                    RelativeSizeAxes = Axes.X,
                                },
                            },
                            new Drawable[]
                            {
                                detailMeta = new TruncatingSpriteText
                                {
                                    Font = OsuFont.Default.With(size: 12),
                                    Colour = muted_colour,
                                    RelativeSizeAxes = Axes.X,
                                    Margin = new MarginPadding { Top = 2, Bottom = 5 },
                                },
                            },
                            new Drawable[]
                            {
                                detailResult = new OsuSpriteText
                                {
                                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                                    RelativeSizeAxes = Axes.X,
                                    Margin = new MarginPadding { Bottom = 8 },
                                },
                            },
                            new Drawable[]
                            {
                                new GridContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(GridSizeMode.Distributed),
                                        new Dimension(GridSizeMode.Distributed),
                                    },
                                    RowDimensions = new[]
                                    {
                                        new Dimension(GridSizeMode.Distributed),
                                        new Dimension(GridSizeMode.Distributed),
                                    },
                                    Content = new[]
                                    {
                                        new Drawable[]
                                        {
                                            createMetricCell("LEVEL", out levelValue),
                                            createMetricCell("KEYS", out keyCountValue),
                                        },
                                        new Drawable[]
                                        {
                                            createMetricCell("BPM", out bpmValue),
                                            createMetricCell("NOTES", out noteCountValue),
                                        },
                                    },
                                },
                            },
                            new Drawable[]
                            {
                                notesRadarPanel = new BmsNotesRadarPanel(),
                            },
                            new Drawable[]
                            {
                                new OsuSpriteText
                                {
                                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                                    Colour = accent_colour,
                                    Text = BmsStrings.BMS_SELECT_DIFFICULTY_LIST_HEADER,
                                    Margin = new MarginPadding { Top = 10, Bottom = 5 },
                                },
                            },
                            new Drawable[]
                            {
                                new OsuScrollContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Padding = new MarginPadding { Vertical = 4 },
                                    Child = flow,
                                },
                            },
                            new Drawable[]
                            {
                                detailAnalytics = new TruncatingSpriteText
                                {
                                    Font = OsuFont.Default.With(size: 11),
                                    Colour = muted_colour,
                                    RelativeSizeAxes = Axes.X,
                                    Margin = new MarginPadding { Top = 10 },
                                },
                            },
                        },
                    },
                },
            };
        }

        private static Container createMetricCell(string label, out OsuSpriteText value)
        {
            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Left = 8, Right = 8, Top = 6 },
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 9, weight: FontWeight.Bold),
                        Colour = muted_colour,
                        Text = label,
                    },
                    value = new OsuSpriteText
                    {
                        Position = new Vector2(0, 18),
                        Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                        Colour = Colour4.White,
                    },
                    new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 1,
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Colour = new Colour4(0.25f, 0.34f, 0.35f, 1),
                    },
                },
            };
        }

        private static GridContainer createRowHeaders()
        {
            return new GridContainer
            {
                RelativeSizeAxes = Axes.X,
                Height = 18,
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                ColumnDimensions = createRowColumnDimensions(compact: false),
                Content = new[]
                {
                    new Drawable[]
                    {
                        createColumnLabel("LAMP"),
                        createColumnLabel("LV"),
                        createColumnLabel("TITLE"),
                        createColumnLabel("ARTIST"),
                    },
                },
            };
        }

        private static OsuSpriteText createColumnLabel(string text) => new OsuSpriteText
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            Font = OsuFont.GetFont(size: 8, weight: FontWeight.Bold),
            Colour = muted_colour,
            Text = text,
        };

        private static Dimension[] createRowColumnDimensions(bool compact) => compact
            ? new[]
            {
                new Dimension(GridSizeMode.Absolute, 24),
                new Dimension(GridSizeMode.Distributed),
            }
            : new[]
            {
                new Dimension(GridSizeMode.Absolute, 24),
                new Dimension(GridSizeMode.Absolute, 52),
                new Dimension(GridSizeMode.Distributed),
                new Dimension(GridSizeMode.Relative, 0.3f),
            };

        private void refresh()
        {
            breadcrumbText.Text = navigator.Breadcrumb;
            string pageStatus = navigator.HasPreviousListPage || navigator.HasNextListPage
                ? $"  ·  PAGE {navigator.ListPageIndex + 1}"
                : string.Empty;
            statusText.Text = $"{navigator.SourceKind.ToString().ToUpperInvariant()}  ·  KEY {context.KeyModeFilter.Current}  ·  {context.SortPolicy.Mode.ToString().ToUpperInvariant()}{pageStatus}";
            chartCountText.Text = $"{navigator.ListBars.Count(bar => bar is BmsSongBar or BmsMissingChartBar or BmsSongPackBar)} CHARTS";

            bool sourceFocused = navigator.FocusPane == BmsSongSelectFocusPane.Source;
            bool listFocused = navigator.FocusPane == BmsSongSelectFocusPane.List;
            bool difficultyFocused = navigator.FocusPane == BmsSongSelectFocusPane.Difficulty;
            sourcePanel.BorderThickness = sourceFocused ? 2 : 0;
            sourcePanel.BorderColour = focus_colour;
            listPanel.BorderThickness = listFocused ? 2 : 0;
            listPanel.BorderColour = focus_colour;
            detailPanel.BorderThickness = difficultyFocused ? 2 : 0;
            detailPanel.BorderColour = focus_colour;

            sourceFlow.Clear();

            for (int i = 0; i < navigator.SourceBars.Count; i++)
            {
                int index = i;
                BmsBar bar = navigator.SourceBars[i];
                bool selected = index == navigator.SourceIndex;
                sourceFlow.Add(createRow(bar, selected, () =>
                {
                    navigator.SelectSourceIndex(index);
                    navigator.FocusSource();
                    navigator.ActivateSource();
                }, compact: true));
            }

            listFlow.Clear();

            for (int i = 0; i < navigator.ListBars.Count; i++)
            {
                int index = i;
                BmsBar bar = navigator.ListBars[i];
                bool selected = index == navigator.ListIndex;
                listFlow.Add(createRow(bar, selected, () =>
                {
                    navigator.SelectListIndex(index);
                    navigator.FocusList();
                }, doubleActivate: () =>
                {
                    navigator.SelectListIndex(index);
                    navigator.FocusList();
                    navigator.ActivateList();

                    if (navigator.GetSelectedSong() != null)
                        RequestPlay?.Invoke();
                    else if (navigator.GetSelectedMissingChart()?.Entry.HasDownloadUrl == true)
                        RequestOpenDownload?.Invoke();
                }, compact: false, songListStyle: true));
            }

            difficultyFlow.Clear();

            if (navigator.DifficultyBars.Count == 0)
            {
                difficultyFlow.Add(new OsuSpriteText
                {
                    Font = OsuFont.Default.With(size: 12),
                    Colour = muted_colour,
                    Text = BmsStrings.BMS_SELECT_EMPTY_LIST,
                    Padding = new MarginPadding { Vertical = 8 },
                });
            }
            else
            {
                for (int i = 0; i < navigator.DifficultyBars.Count; i++)
                {
                    int index = i;
                    BmsSongBar diff = navigator.DifficultyBars[i];
                    bool selected = index == navigator.DifficultyIndex;
                    difficultyFlow.Add(createDifficultyRow(diff, selected, () =>
                    {
                        navigator.SelectDifficultyIndex(index);
                        navigator.FocusDifficulty();
                    }, doubleActivate: () =>
                    {
                        navigator.SelectDifficultyIndex(index);
                        navigator.FocusDifficulty();
                        RequestPlay?.Invoke();
                    }));
                }
            }

            updateDetail(navigator.GetDetailBar());
            updateScoreData();
            updateGradeLamp();
            updateSongHeader();
            updateNotesRadar();
            updateLeaderboard();
            bottomControlBar.UpdateState(
                context.SortPolicy.Mode.ToString().ToUpperInvariant(),
                context.KeyModeFilter.Current.ToString().ToUpperInvariant(),
                navigator.DifficultyBars.Count > 1);
        }

        public event Action? RequestPlay;

        public event Action? RequestOpenDownload;

        /// <summary>
        /// #417 step 1: refresh the bottom-left SCORE DATA panel from BMS local scores and the lamp store.
        /// </summary>
        private void updateScoreData()
        {
            BmsSongBar? song = navigator.GetSelectedSong();

            if (song == null)
            {
                scoreDataPanel.ShowNoChart();
                return;
            }

            ScoreInfo? bestScore = null;
            int playCount = 0;

            try
            {
                if (context.Realm != null)
                {
                    if (song.BackbeatBundleId != null)
                    {
                        bestScore = BmsLocalScoreQueries.GetBestLocalScoreForBeatmapId(context.Realm, song.BeatmapId);
                        playCount = BmsLocalScoreQueries.CountLocalScoresForBeatmapId(context.Realm, song.BeatmapId);
                    }
                    else
                    {
                        bestScore = BmsLocalScoreQueries.GetBestLocalScore(context.Realm, song.PathKey);
                        playCount = BmsLocalScoreQueries.CountLocalScores(context.Realm, song.PathKey);
                    }
                }
            }
            catch (Exception ex)
            {
                bestScore = null;
                playCount = 0;
                Logger.Error(ex, "[BMS] score data lookup failed");
            }

            BmsLampRecord? lampRecord = context.LampStore.TryGetRecord(song.BeatmapId, out var record) ? record : null;

            scoreDataPanel.SetSummary(BmsScoreDataSummary.FromLocalData(bestScore, playCount, lampRecord, song.Summary.TotalNotes));
        }

        /// <summary>
        /// #417 step 2: refresh the left grade/lamp panel above SCORE DATA.
        /// The grade is the DJ LEVEL of the same local figures as SCORE DATA; the lamp is the best lamp in the lamp store.
        /// The small slots show the stored lamps of the other difficulties of the selected song.
        /// </summary>
        private void updateGradeLamp()
        {
            int songsCount = navigator.ListBars.Count(bar => bar is BmsSongBar or BmsMissingChartBar or BmsSongPackBar);
            BmsSongBar? song = navigator.GetSelectedSong();

            if (song == null)
            {
                gradeLampPanel.SetSummary(BmsGradeLampSummary.NoChart(songsCount));
                return;
            }

            ScoreInfo? bestScore = null;
            int playCount = 0;

            try
            {
                if (context.Realm != null)
                {
                    if (song.BackbeatBundleId != null)
                    {
                        bestScore = BmsLocalScoreQueries.GetBestLocalScoreForBeatmapId(context.Realm, song.BeatmapId);
                        playCount = BmsLocalScoreQueries.CountLocalScoresForBeatmapId(context.Realm, song.BeatmapId);
                    }
                    else
                    {
                        bestScore = BmsLocalScoreQueries.GetBestLocalScore(context.Realm, song.PathKey);
                        playCount = BmsLocalScoreQueries.CountLocalScores(context.Realm, song.PathKey);
                    }
                }
            }
            catch (Exception ex)
            {
                bestScore = null;
                playCount = 0;
                Logger.Error(ex, "[BMS] grade lamp lookup failed");
            }

            BmsLampRecord? lampRecord = context.LampStore.TryGetRecord(song.BeatmapId, out var record) ? record : null;
            var scoreSummary = BmsScoreDataSummary.FromLocalData(bestScore, playCount, lampRecord, song.Summary.TotalNotes);

            var difficulties = navigator.DifficultyBars;
            int selectedIndex = difficulties.ToList().FindIndex(d => d.BeatmapId == song.BeatmapId);
            var slots = new List<BmsGradeLampSlot>();

            if (selectedIndex >= 0)
            {
                foreach (int index in BmsGradeLampSummary.PickOtherDifficultyIndices(difficulties.Count, selectedIndex))
                {
                    BmsSongBar other = difficulties[index];
                    slots.Add(new BmsGradeLampSlot(other.Summary.PlayLevel, context.LampStore.GetLamp(other.BeatmapId)));
                }
            }

            gradeLampPanel.SetSummary(new BmsGradeLampSummary(
                HasChart: true,
                SongsCount: songsCount,
                Grade: scoreSummary.DjLevel,
                Lamp: context.LampStore.GetLamp(song.BeatmapId),
                OtherDifficulties: slots));
        }

        /// <summary>
        /// #417 step 4: refresh the top-right header.
        /// SONG TITLE is the selected chart title, or the selected folder / list bar title when no chart is selected.
        /// LEVEL is the selected chart play level; a table chart that is not installed shows its table level.
        /// VERSION is the chart subtitle stored in the library index, or a dash when the chart has none.
        /// NOTES RADAR is the current sort of the dedicated screen.
        /// </summary>
        private void updateSongHeader()
        {
            BmsSortMode sort = context.SortPolicy.Mode;
            BmsSongBar? song = navigator.GetSelectedSong();
            BmsBar? listBar = navigator.GetSelectedListBar();

            if (song != null)
            {
                string title = string.IsNullOrWhiteSpace(song.Summary.Title) ? song.Summary.FileName : song.Summary.Title;
                songHeaderPanel.SetSummary(new BmsSongHeaderSummary(
                    BmsSongHeaderSummary.SortLabel(sort),
                    BmsSongHeaderSummary.TextOrDash(readChartSubtitle(song)),
                    BmsSongHeaderSummary.LevelText(song.Summary.PlayLevel),
                    BmsSongHeaderSummary.TextOrDash(title)));
                return;
            }

            if (listBar is BmsMissingChartBar missing)
            {
                songHeaderPanel.SetSummary(new BmsSongHeaderSummary(
                    BmsSongHeaderSummary.SortLabel(sort),
                    BmsSongHeaderSummary.DASH,
                    BmsSongHeaderSummary.TableLevelText(missing.TableLevel),
                    BmsSongHeaderSummary.TextOrDash(missing.Title)));
                return;
            }

            BmsBar? bar = listBar ?? navigator.GetDetailBar();

            if (bar == null)
            {
                songHeaderPanel.SetSummary(BmsSongHeaderSummary.Empty(sort));
                return;
            }

            songHeaderPanel.SetSummary(new BmsSongHeaderSummary(
                BmsSongHeaderSummary.SortLabel(sort),
                BmsSongHeaderSummary.DASH,
                BmsSongHeaderSummary.DASH,
                BmsSongHeaderSummary.TextOrDash(bar.Title)));
        }

        private string? readChartSubtitle(BmsSongBar song)
        {
            try
            {
                if (context.BeatmapManager.TryGetChart(song.BeatmapId, out BMSChartCache byId))
                    return byId.SubTitle;

                if (!string.IsNullOrEmpty(song.PathKey) && context.BeatmapManager.TryGetChartByPathKey(song.PathKey, out BMSChartCache byPath))
                    return byPath.SubTitle;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] song header subtitle lookup failed");
            }

            return null;
        }

        /// <summary>
        /// #417 step 6: refresh the center notes radar for the selected chart by parsing its local chart file off the UI thread.
        /// </summary>
        private void updateNotesRadar()
        {
            BmsSongBar? song = navigator.GetSelectedDifficulty() ?? navigator.GetSelectedSong();

            if (song == null)
            {
                cancelNotesRadarLoad();
                notesRadarChartPath = null;
                notesRadarPanel.SetSummary(BmsNotesRadarSummary.NoChart());
                return;
            }

            string chartPath = song.Summary.ChartPath;

            if (string.IsNullOrWhiteSpace(chartPath) || !File.Exists(chartPath))
            {
                cancelNotesRadarLoad();
                notesRadarChartPath = null;
                notesRadarPanel.SetSummary(BmsNotesRadarSummary.Unavailable());
                return;
            }

            if (string.Equals(chartPath, notesRadarChartPath, StringComparison.Ordinal))
                return;

            cancelNotesRadarLoad();
            notesRadarChartPath = chartPath;
            int generation = ++notesRadarLoadGeneration;
            var cts = new CancellationTokenSource();
            notesRadarLoadCts = cts;
            CancellationToken token = cts.Token;

            notesRadarPanel.SetSummary(BmsNotesRadarSummary.Unavailable());

            Task.Run(() =>
            {
                BmsNotesRadarSummary summary;

                try
                {
                    summary = BmsNotesRadarSummary.FromChartPath(chartPath, token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "[BMS] notes radar chart parse failed");
                    summary = BmsNotesRadarSummary.Unavailable();
                }

                if (token.IsCancellationRequested)
                    return;

                Schedule(() =>
                {
                    if (IsDisposed || generation != notesRadarLoadGeneration)
                        return;

                    notesRadarPanel.SetSummary(summary);
                });
            }, token);
        }

        private void cancelNotesRadarLoad()
        {
            notesRadarLoadGeneration++;

            if (notesRadarLoadCts == null)
                return;

            try
            {
                notesRadarLoadCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            notesRadarLoadCts.Dispose();
            notesRadarLoadCts = null;
        }

        private void updateDetail(BmsBar? bar)
        {
            resetDetailMetrics();

            if (bar == null)
            {
                detailTitle.Text = BmsStrings.BMS_SELECT_PLACEHOLDER_DASH;
                detailMeta.Text = string.Empty;
                detailResult.Text = BmsStrings.BMS_SELECT_CHART_FOR_ANALYTICS;
                return;
            }

            BmsSongBar? selectedDiff = navigator.GetSelectedDifficulty();
            detailTitle.Text = bar.Title;
            detailMeta.Text = bar.Subtitle;

            if (selectedDiff != null)
            {
                BmsChartSummary c = selectedDiff.Summary;
                string analyticsLine = BmsStrings.BMS_SELECT_ANALYTICS_NONE.ToString();

                if (context.Analytics.TryGet(selectedDiff.PathKey, out BmsAnalyticsRecord record))
                {
                    analyticsLine = BmsStrings.BmsSelect_DetailAnalytics(
                        record.Pp ?? 0,
                        record.SunnySR ?? 0,
                        record.AvgKps ?? 0,
                        record.MaxKps ?? 0,
                        record.StarRating ?? 0);
                }

                ScoreInfo? bestScore = selectedDiff.BackbeatBundleId != null
                    ? BmsLocalScoreQueries.GetBestLocalScoreForBeatmapId(context.Realm, selectedDiff.BeatmapId)
                    : BmsLocalScoreQueries.GetBestLocalScore(context.Realm, selectedDiff.PathKey);
                BmsClearLamp lamp = context.LampStore.GetLamp(selectedDiff.BeatmapId);

                detailTitle.Text = string.IsNullOrWhiteSpace(c.Title) ? c.FileName : c.Title;
                detailMeta.Text = c.Artist;
                detailResult.Text = $"LAMP  {lamp.ToString().ToUpperInvariant()}  ·  {(bestScore == null ? "NO RECORD" : $"BEST {bestScore.Accuracy:P2}")}";
                detailResult.Colour = BmsLampPalette.GetDefaultColour(lamp);
                detailAnalytics.Text = analyticsLine;
                levelValue.Text = c.PlayLevel > 0 ? $"Lv.{c.PlayLevel}" : BmsStrings.BMS_SELECT_PLACEHOLDER_DASH.ToString();
                keyCountValue.Text = c.KeyCount > 0 ? $"{c.KeyCount}K" : BmsStrings.BMS_SELECT_PLACEHOLDER_DASH.ToString();
                bpmValue.Text = c.Bpm > 0 ? $"{c.Bpm:0.#}" : BmsStrings.BMS_SELECT_PLACEHOLDER_DASH.ToString();
                noteCountValue.Text = c.TotalNotes > 0 ? c.TotalNotes.ToString("N0") : BmsStrings.BMS_SELECT_PLACEHOLDER_DASH.ToString();
                return;
            }

            if (bar is BmsMissingChartBar missing)
            {
                detailMeta.Text = missing.Entry.Artist;
                detailResult.Text = missing.Entry.HasDownloadUrl ? $"{missing.TableLevel}  ·  NOT INSTALLED" : "NOT INSTALLED";
                detailResult.Colour = new Colour4(0.96f, 0.54f, 0.40f, 1);
                detailAnalytics.Text = missing.Entry.HasDownloadUrl ? "PRESS D TO OPEN CHART PAGE" : BmsStrings.BMS_SELECT_ANALYTICS_NONE;
                return;
            }

            if (bar is BmsTableBar table)
            {
                detailResult.Text = $"{table.Table.Levels.Count} LEVELS";
                return;
            }

            if (bar is BmsDirectoryBar)
            {
                detailResult.Text = BmsStrings.BMS_SELECT_DIRECTORY_ENTER_HINT;
                return;
            }

            if (bar is BmsSongPackBar pack)
            {
                detailMeta.Text = pack.Subtitle;
                detailResult.Text = $"{pack.Difficulties.Count} CHARTS";
                return;
            }

            detailMeta.Text = bar.Subtitle;
        }

        private void resetDetailMetrics()
        {
            string placeholder = BmsStrings.BMS_SELECT_PLACEHOLDER_DASH.ToString();
            levelValue.Text = placeholder;
            keyCountValue.Text = placeholder;
            bpmValue.Text = placeholder;
            noteCountValue.Text = placeholder;
            detailResult.Text = string.Empty;
            detailResult.Colour = focus_colour;
            detailAnalytics.Text = BmsStrings.BMS_SELECT_CHART_FOR_ANALYTICS;
        }

        private Drawable createRow(BmsBar bar, bool selected, Action onActivate, bool compact = false, Action? doubleActivate = null, bool songListStyle = false)
        {
            if (bar is BmsSectionLabelBar section)
            {
                return new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 18,
                    Padding = new MarginPadding { Top = 6, Bottom = 2 },
                    Child = new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                        Colour = muted_colour,
                        Text = section.Title,
                    },
                };
            }

            Colour4 textColour = Colour4.White;
            Colour4 lampColour = BmsLampPalette.GetDefaultColour(BmsClearLamp.NoPlay);
            BmsClearLamp lampState = BmsClearLamp.NoPlay;
            string lamp = "·";
            string level = string.Empty;
            string title = bar.Title;
            string artist = string.Empty;

            if (bar is BmsSongBar song)
            {
                level = song.Summary.PlayLevel > 0 ? song.Summary.PlayLevel.ToString() : string.Empty;
                artist = song.Summary.Artist;
                title = string.IsNullOrWhiteSpace(song.Summary.Title) ? song.Summary.FileName : song.Summary.Title;
                lampState = context.LampStore.GetLamp(song.BeatmapId);
                lamp = lampGlyph(lampState);
                lampColour = BmsLampPalette.GetDefaultColour(lampState);
            }
            else if (bar is BmsMissingChartBar missing)
            {
                textColour = Colour4.Gray;
                level = missing.TableLevel;
                artist = "未导入";
                title = missing.Title;
                lamp = "×";
                lampColour = new Colour4(0.96f, 0.54f, 0.40f, 1);
            }
            else if (bar is BmsSongPackBar pack)
            {
                level = pack.Difficulties.Count.ToString();
                artist = pack.Difficulties[0].Artist;
                title = pack.Title;
                lamp = "♪";
                lampColour = accent_colour;
            }
            else if (bar.IsDirectory)
            {
                title = "▶ " + title;
            }

            if (songListStyle)
            {
                if (bar.IsDirectory && title.StartsWith("▶ ", StringComparison.Ordinal))
                    title = title.Substring(2);

                return createSongListBar(bar, selected, level, title, textColour, lampState, onActivate, doubleActivate);
            }

            return new BmsDenseListRow(selected, lamp, level, title, artist, textColour, lampColour, onActivate, doubleActivate, compact)
            {
                Height = row_height,
            };
        }

        /// <summary>
        /// #417 step 5: a dedicated song-list bar. Folders and other directory bars are purple folder bars;
        /// songs, song packs and missing table charts are dark song bars with a level marker and a thumbnail.
        /// </summary>
        private Drawable createSongListBar(BmsBar bar, bool selected, string level, string title, Colour4 textColour, BmsClearLamp lampState, Action onActivate, Action? doubleActivate)
        {
            BmsSongListBarKind kind = BmsSongListBarKind.Song;
            string marker = level;
            Colour4 markerColour = lampState == BmsClearLamp.NoPlay ? new Colour4(0.62f, 0.68f, 0.68f, 1) : BmsLampPalette.GetDefaultColour(lampState);
            string? chartPath = null;
            string? folderPath = null;

            if (bar is BmsSongBar song)
            {
                chartPath = song.Summary.ChartPath;
                folderPath = song.Summary.FolderPath;
            }
            else if (bar is BmsSongPackBar pack)
            {
                folderPath = pack.FolderPath;
                chartPath = pack.Difficulties.Count > 0 ? pack.Difficulties[0].ChartPath : null;

                if (pack.Difficulties.Count > 0)
                {
                    marker = pack.Difficulties[0].PlayLevel > 0 ? pack.Difficulties[0].PlayLevel.ToString() : string.Empty;
                    lampState = context.LampStore.GetLamp(pack.Difficulties[0].BeatmapId);
                    markerColour = lampState == BmsClearLamp.NoPlay ? new Colour4(0.62f, 0.68f, 0.68f, 1) : BmsLampPalette.GetDefaultColour(lampState);
                }
            }
            else if (bar is BmsMissingChartBar)
            {
                kind = BmsSongListBarKind.Missing;
                markerColour = new Colour4(0.96f, 0.54f, 0.40f, 1);
            }
            else if (bar.IsDirectory || bar is BmsRandomExecutableBar)
            {
                kind = BmsSongListBarKind.Folder;
                marker = bar is BmsRandomExecutableBar ? "?" : "▶";
                markerColour = Colour4.White;
            }

            return new BmsSongListBarRow(kind, selected, marker, markerColour, title, textColour, chartPath, folderPath, onActivate, doubleActivate)
            {
                Height = song_list_bar_height,
            };
        }

        private Drawable createDifficultyRow(BmsSongBar song, bool selected, Action onActivate, Action? doubleActivate)
        {
            BmsChartSummary c = song.Summary;
            string title = string.IsNullOrWhiteSpace(c.FileName) ? c.Title : c.FileName;
            string extra = string.IsNullOrWhiteSpace(c.Title) || string.Equals(c.Title, c.FileName, StringComparison.OrdinalIgnoreCase)
                ? $"{c.KeyCount}K"
                : $"{c.KeyCount}K · {c.Title}";
            BmsClearLamp lamp = context.LampStore.GetLamp(song.BeatmapId);

            return new BmsDenseListRow(
                selected,
                lampGlyph(lamp),
                c.PlayLevel.ToString(),
                title,
                extra,
                Colour4.White,
                BmsLampPalette.GetDefaultColour(lamp),
                onActivate,
                doubleActivate,
                compact: false)
            {
                Height = row_height,
            };
        }

        private static string lampGlyph(BmsClearLamp clearLamp) => clearLamp switch
        {
            BmsClearLamp.Max or BmsClearLamp.Perfect or BmsClearLamp.FullCombo => "◆",
            BmsClearLamp.ExHard or BmsClearLamp.Hard => "●",
            BmsClearLamp.Normal or BmsClearLamp.Easy => "○",
            BmsClearLamp.AssistEasy or BmsClearLamp.LightAssistEasy => "△",
            BmsClearLamp.Failed => "×",
            _ => "·",
        };

        /// <summary>Same movement as the Up and Down keys, shared with the bottom bar Select buttons.</summary>
        private void moveFocusedSelection(int delta)
        {
            switch (navigator.FocusPane)
            {
                case BmsSongSelectFocusPane.Source:
                    navigator.MoveSource(delta);
                    break;

                case BmsSongSelectFocusPane.Difficulty:
                    navigator.MoveDifficulty(delta);
                    break;

                default:
                    navigator.MoveList(delta);
                    break;
            }
        }

        /// <summary>Same as key 2 on the dedicated screen.</summary>
        private void cycleSort()
        {
            context.SortPolicy.CycleNext();
            navigator.Reset();
        }

        /// <summary>Same as key 1 on the dedicated screen.</summary>
        private void cycleKeyMode()
        {
            context.KeyModeFilter.CycleNext();
            navigator.Reset();
        }

        /// <summary>Focus the difficulty list and move to the next difficulty of the selected song.</summary>
        private void changeDifficulty()
        {
            if (navigator.DifficultyBars.Count <= 1)
                return;

            navigator.FocusDifficulty();
            navigator.MoveDifficulty(1);
        }

        /// <summary>Same as the Enter key, shared with the bottom bar Confirm button.</summary>
        private void confirmSelection()
        {
            if (navigator.FocusPane == BmsSongSelectFocusPane.Source)
            {
                navigator.ActivateSource();
            }
            else if (navigator.FocusPane == BmsSongSelectFocusPane.Difficulty)
            {
                if (navigator.GetSelectedSong() != null)
                    RequestPlay?.Invoke();
            }
            else
            {
                if (navigator.GetSelectedListBar() is BmsDirectoryBar)
                {
                    navigator.ActivateList();
                    return;
                }

                if (navigator.DifficultyBars.Count > 1)
                {
                    navigator.FocusDifficulty();
                    return;
                }

                if (navigator.GetSelectedSong() != null)
                    RequestPlay?.Invoke();
                else if (navigator.GetSelectedMissingChart()?.Entry.HasDownloadUrl == true)
                    RequestOpenDownload?.Invoke();
            }
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            switch (e.Key)
            {
                case Key.Up:
                    moveFocusedSelection(-1);
                    return true;

                case Key.Down:
                    moveFocusedSelection(1);
                    return true;

                case Key.Left:
                    // Screen order is library, difficulty detail, then the song list on the right.
                    switch (navigator.FocusPane)
                    {
                        case BmsSongSelectFocusPane.List:
                            if (navigator.DifficultyBars.Count > 0)
                                navigator.FocusDifficulty();
                            else
                                navigator.FocusSource();
                            break;

                        case BmsSongSelectFocusPane.Difficulty:
                            navigator.FocusSource();
                            break;

                        default:
                            navigator.GoBack();
                            break;
                    }

                    return true;

                case Key.Right:
                    switch (navigator.FocusPane)
                    {
                        case BmsSongSelectFocusPane.Source:
                            if (navigator.GetSelectedSourceBar() is BmsDirectoryBar)
                                navigator.ActivateSource();
                            else if (navigator.DifficultyBars.Count > 0)
                                navigator.FocusDifficulty();
                            else
                                navigator.FocusList();
                            break;

                        case BmsSongSelectFocusPane.Difficulty:
                            navigator.FocusList();
                            break;
                    }

                    return true;

                case Key.Enter:
                    confirmSelection();
                    return true;

                case Key.PageDown:
                    if (navigator.FocusPane != BmsSongSelectFocusPane.Source && navigator.HasNextListPage)
                    {
                        navigator.MoveToNextListPage();
                        return true;
                    }

                    break;

                case Key.PageUp:
                    if (navigator.FocusPane != BmsSongSelectFocusPane.Source && navigator.HasPreviousListPage)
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

        /// <summary>
        /// #417 step 3: refresh the score leaderboard beside SCORE DATA for the selected chart.
        /// Local tab reads locally saved BMS scores. Online tab requests the global online leaderboard, always sorted by score,
        /// as the song select wedge does for scopes other than local.
        /// </summary>
        private void updateLeaderboard(bool force = false)
        {
            if (!leaderboardLoaded)
                return;

            BmsSongBar? song = navigator.GetSelectedSong();

            if (song == null)
            {
                leaderboardChartId = null;
                cancelLeaderboardFetch();
                leaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_SELECT_CHART);
                return;
            }

            // Local scores are re-read on every refresh. The online request is only repeated when the chart or a control changes.
            if (!force && leaderboardChartId == song.BeatmapId && leaderboardPanel.Tab.Value == BmsScoreLeaderboardTab.Online)
                return;

            leaderboardChartId = song.BeatmapId;
            cancelLeaderboardFetch();
            int generation = leaderboardGeneration;

            BeatmapInfo? beatmap;

            try
            {
                beatmap = BmsScoreLeaderboardQuery.FindBeatmap(context.Realm, song.BeatmapId, song.PathKey, song.BackbeatBundleId != null);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] leaderboard beatmap lookup failed");
                beatmap = null;
            }

            if (beatmap == null)
            {
                leaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_NO_SCORES);
                return;
            }

            IReadOnlyList<Mod>? selectedMods = leaderboardPanel.FilterBySelectedMods.Value ? mods?.Value ?? Array.Empty<Mod>() : null;

            if (leaderboardPanel.Tab.Value == BmsScoreLeaderboardTab.Local)
            {
                List<ScoreInfo> scores;

                try
                {
                    scores = BmsScoreLeaderboardQuery.GetLocalScores(context.Realm, beatmap, leaderboardPanel.Sorting.Value, selectedMods);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "[BMS] leaderboard local score lookup failed");
                    scores = new List<ScoreInfo>();
                }

                leaderboardPanel.SetRows(BmsScoreLeaderboardQuery.BuildRows(scores), BmsStrings.BMS_SELECT_LEADERBOARD_NO_SCORES);
                return;
            }

            fetchOnlineLeaderboard(beatmap, selectedMods, generation);
        }

        private void fetchOnlineLeaderboard(BeatmapInfo beatmap, IReadOnlyList<Mod>? selectedMods, int generation)
        {
            if (api == null || rulesets == null)
            {
                leaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_ONLINE_UNAVAILABLE);
                return;
            }

            if (!api.IsLoggedIn)
            {
                leaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_NOT_LOGGED_IN);
                return;
            }

            if (!beatmap.Ruleset.IsLegacyRuleset())
            {
                leaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_RULESET_UNAVAILABLE);
                return;
            }

            if (beatmap.OnlineID <= 0 || beatmap.Status <= BeatmapOnlineStatus.Pending)
            {
                leaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_ONLINE_UNAVAILABLE);
                return;
            }

            leaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_LOADING);

            IEnumerable<IMod>? requestMods = null;

            if (selectedMods != null)
                requestMods = selectedMods.Count == 0 ? new IMod[] { new ModNoMod() } : selectedMods;

            var request = new GetScoresRequest(beatmap, beatmap.Ruleset, BeatmapLeaderboardScope.Global, requestMods);
            leaderboardOnlineRequest = request;

            request.Success += response => Schedule(() =>
            {
                if (IsDisposed || generation != leaderboardGeneration || !ReferenceEquals(request, leaderboardOnlineRequest))
                    return;

                leaderboardOnlineRequest = null;
                var scores = response.Scores.Select(sc => sc.ToScoreInfo(rulesets, beatmap)).OrderByTotalScore().ToList();
                leaderboardPanel.SetRows(BmsScoreLeaderboardQuery.BuildRows(scores), BmsStrings.BMS_SELECT_LEADERBOARD_NO_SCORES);
            });

            request.Failure += ex => Schedule(() =>
            {
                if (IsDisposed || generation != leaderboardGeneration || !ReferenceEquals(request, leaderboardOnlineRequest))
                    return;

                leaderboardOnlineRequest = null;

                if (ex is not OperationCanceledException)
                    leaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_FETCH_FAILED);
            });

            api.Queue(request);
        }

        private void cancelLeaderboardFetch()
        {
            leaderboardGeneration++;
            cancelLeaderboardOnlineRequest();
        }

        private void cancelLeaderboardOnlineRequest()
        {
            leaderboardOnlineRequest?.Cancel();
            leaderboardOnlineRequest = null;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                navigator.Changed -= refresh;
                cancelNotesRadarLoad();
                cancelLeaderboardOnlineRequest();
            }

            base.Dispose(isDisposing);

            if (isDisposing)
                artworkTextures?.Dispose();
        }
    }

    public partial class BmsDenseListRow : CompositeDrawable
    {
        private static readonly Colour4 accent_colour = new Colour4(0.86f, 0.93f, 0.32f, 1);
        private static readonly Colour4 selected_colour = new Colour4(0.065f, 0.18f, 0.19f, 0.96f);

        private readonly Action onActivate;
        private readonly Action? doubleActivate;
        private readonly bool selected;
        private readonly Box background;
        private double lastClickTime;

        public BmsDenseListRow(
            bool selected,
            string lamp,
            string level,
            string title,
            string artist,
            Colour4 textColour,
            Colour4 lampColour,
            Action onActivate,
            Action? doubleActivate = null,
            bool compact = false)
        {
            this.onActivate = onActivate;
            this.doubleActivate = doubleActivate;
            this.selected = selected;
            RelativeSizeAxes = Axes.X;

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = selected ? selected_colour : Colour4.Transparent,
                    },
                    new Box
                    {
                        RelativeSizeAxes = Axes.Y,
                        Width = 3,
                        Colour = accent_colour,
                        Alpha = selected ? 1 : 0,
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Left = 8, Right = 8 },
                        ColumnDimensions = compact
                            ? new[]
                            {
                                new Dimension(GridSizeMode.Absolute, 24),
                                new Dimension(GridSizeMode.Distributed),
                            }
                            : new[]
                            {
                                new Dimension(GridSizeMode.Absolute, 24),
                                new Dimension(GridSizeMode.Absolute, 52),
                                new Dimension(GridSizeMode.Distributed),
                                new Dimension(GridSizeMode.Relative, 0.3f),
                            },
                        Content = new[]
                        {
                            createCells(),
                        },
                    },
                },
            };

            Drawable[] createCells()
            {
                var cells = new List<Drawable>
                {
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                        Colour = lampColour,
                        Text = lamp,
                    },
                };

                if (!compact)
                {
                    cells.Add(new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                        Colour = accent_colour,
                        Text = level,
                    });
                }

                cells.Add(new TruncatingSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Font = OsuFont.Default.With(size: 13),
                    Colour = textColour,
                    Text = title,
                    RelativeSizeAxes = Axes.X,
                });

                if (!compact)
                {
                    cells.Add(new TruncatingSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Font = OsuFont.Default.With(size: 12),
                        Colour = textColour.Opacity(0.72f),
                        Text = artist,
                        RelativeSizeAxes = Axes.X,
                    });
                }

                return cells.ToArray();
            }
        }

        protected override bool OnHover(HoverEvent e)
        {
            background.FadeColour(selected ? selected_colour : new Colour4(0.12f, 0.21f, 0.22f, 0.82f), 120, Easing.OutQuint);
            return true;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            base.OnHoverLost(e);
            background.FadeColour(selected ? selected_colour : Colour4.Transparent, 120, Easing.OutQuint);
        }

        protected override bool OnClick(ClickEvent e)
        {
            double now = Clock.CurrentTime;

            if (doubleActivate != null && now - lastClickTime < 350)
            {
                doubleActivate.Invoke();
                lastClickTime = 0;
                return true;
            }

            lastClickTime = now;
            onActivate();
            return true;
        }
    }
}
