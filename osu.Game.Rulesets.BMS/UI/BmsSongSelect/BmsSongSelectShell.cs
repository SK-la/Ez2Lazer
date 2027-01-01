// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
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
using osu.Framework.Extensions;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring;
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
    /// Dedicated IIDX-style BMS song select shell with the browsable song/folder list in the right third.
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

        // Default composition for the 3440x1440 reference viewport. Outer panels touch the screen edges;
        // neighbouring panels are separated by a common gap.
        internal const float HUD_GAP = 8;
        internal const float REFERENCE_HEIGHT = 768;
        internal const float REFERENCE_WIDTH = REFERENCE_HEIGHT * 3440 / 1440;

        // Browsable song/folder list occupies the right third of the screen.
        internal const float LIST_WIDTH = 0.34f;
        internal const float LIST_HEIGHT = 0.84f;
        internal const float SONG_HEADER_WIDTH = LIST_WIDTH;
        internal const float SONG_HEADER_HEIGHT = 64;
        internal const float LIST_TOP_Y = SONG_HEADER_HEIGHT + HUD_GAP;

        // Breadcrumb/title strip and search box meet at the horizontal centre.
        internal const float TITLE_WIDTH = 0.21f;
        internal const float TITLE_HEIGHT = 72;

        // Top-left beatmap title wedge with the density graph directly below it.
        internal const float TITLE_WEDGE_X = 0;
        internal const float TITLE_WEDGE_TOP_Y = 0;
        internal const float TITLE_WEDGE_WIDTH = 520;
        internal const float TITLE_WEDGE_HEIGHT = 224;

        internal const float NPS_SCALE = 1.3f;
        internal const float NPS_TOP_Y = TITLE_WEDGE_TOP_Y + TITLE_WEDGE_HEIGHT + HUD_GAP;

        // Chart preview and score data sit directly above the bottom control bar.
        internal const float CHART_PREVIEW_X = 0;
        internal const float CHART_PREVIEW_WIDTH = 640;
        internal const float CHART_PREVIEW_HEIGHT = 312;
        internal const float CONTENT_BOTTOM_OFFSET = BmsBottomControlBar.BAR_HEIGHT;

        // Search box sitting left of the top-right song header.
        internal const float SEARCH_WIDTH = 0.16f;
        internal const float SEARCH_HEIGHT = 40;

        // #417 step 5: dedicated song-list bars.
        private const float song_list_bar_height = 38;

        internal const float SCORE_DATA_X = CHART_PREVIEW_X + CHART_PREVIEW_WIDTH + HUD_GAP;
        internal const float SCORE_DATA_WIDTH = 0.30f;
        internal const float SCORE_DATA_HEIGHT = 120;

        // Optional leaderboard remains available in the HUD editor.
        internal const float LEADERBOARD_WIDTH = 0.32f;
        internal const float LEADERBOARD_HEIGHT = 176;
        internal const float LEADERBOARD_CENTRE_OFFSET_X = -36;

        internal const float ANALYSIS_PANEL_WIDTH = 260;
        internal const float ANALYSIS_PANEL_HEIGHT = 196;
        internal const float RADAR_BASE_SIZE = 216;
        internal const float RADAR_SCALE = 0.9f;
        internal const float ANALYSIS_PANEL_TOP_Y = REFERENCE_HEIGHT - CONTENT_BOTTOM_OFFSET - SCORE_DATA_HEIGHT - HUD_GAP - ANALYSIS_PANEL_HEIGHT;
        internal const float ANALYSIS_CENTRE_OFFSET_Y = ANALYSIS_PANEL_TOP_Y + ANALYSIS_PANEL_HEIGHT / 2 - REFERENCE_HEIGHT / 2;
        internal const float SKILL_AXIS_CENTRE_OFFSET_X = -140;
        internal const float RADAR_CENTRE_OFFSET_X = 96;

        internal const float GRADE_LAMP_X = TITLE_WEDGE_X + TITLE_WEDGE_WIDTH + HUD_GAP;
        internal const float GRADE_LAMP_WIDTH = 0.34f;
        internal const float GRADE_LAMP_HEIGHT = 190;
        internal const float GRADE_LAMP_TOP_Y = ANALYSIS_PANEL_TOP_Y - HUD_GAP - GRADE_LAMP_HEIGHT;

        // Bottom control bar. The optional leaderboard keeps its manual placement above it.
        private const float bottom_bar_reserve = BmsBottomControlBar.BAR_HEIGHT + 8;
        internal const float BOTTOM_PANEL_OFFSET = 12 + bottom_bar_reserve;

        private static readonly Colour4 accent_colour = new Colour4(0.86f, 0.93f, 0.32f, 1);
        private static readonly Colour4 focus_colour = new Colour4(0.25f, 0.78f, 0.70f, 1);
        private static readonly Colour4 panel_colour = new Colour4(0.035f, 0.065f, 0.075f, 0.92f);
        private static readonly Colour4 muted_colour = new Colour4(0.61f, 0.68f, 0.68f, 1);

        private BmsSongSelectNavigator navigator;
        private BmsBarContext context;

        private readonly OsuSpriteText breadcrumbText;
        private readonly OsuSpriteText statusText;
        private OsuSpriteText listHeadingText = null!;
        private OsuSpriteText chartCountText = null!;
        private SourceSwitchPill localSourcePill = null!;
        private SourceSwitchPill backbeatSourcePill = null!;
        private readonly FillFlowContainer listFlow;
        private readonly Container listPanel;
        private readonly Container titleRegion;
        private readonly BmsSongHeaderPanel songHeaderPanel;
        private readonly BmsFilterOverlayPanel filterOverlayPanel;
        private readonly BmsBottomControlBar bottomControlBar;
        private BmsSongFilterCategory activeFilterCategory = BmsSongFilterCategory.SongTitle;

        private CancellationTokenSource? analysisLoadCts;
        private int analysisLoadGeneration;
        private string? analysisChartPath;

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
                    titleRegion = new Container
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopRight,
                        RelativeSizeAxes = Axes.X,
                        Width = TITLE_WIDTH,
                        Height = TITLE_HEIGHT,
                        Position = Vector2.Zero,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                Width = 3,
                                Height = 34,
                                Colour = accent_colour,
                                Position = new Vector2(0, 3),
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
                                Width = 0.92f,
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
                    listPanel = createSongListPane(out listFlow),
                    ScoreDataPanel = new BmsScoreDataPanel
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        RelativeSizeAxes = Axes.X,
                        Width = SCORE_DATA_WIDTH,
                        Height = SCORE_DATA_HEIGHT,
                        Position = new Vector2(SCORE_DATA_X, -CONTENT_BOTTOM_OFFSET),
                    },
                    songHeaderPanel = new BmsSongHeaderPanel
                    {
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                        RelativeSizeAxes = Axes.X,
                        Width = SONG_HEADER_WIDTH,
                        Height = SONG_HEADER_HEIGHT,
                        Position = Vector2.Zero,
                    },
                    GradeLampPanel = new BmsGradeLampPanel
                    {
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.TopLeft,
                        RelativeSizeAxes = Axes.X,
                        Width = GRADE_LAMP_WIDTH,
                        Height = GRADE_LAMP_HEIGHT,
                        Position = new Vector2(GRADE_LAMP_X, GRADE_LAMP_TOP_Y),
                    },
                    LeaderboardPanel = new BmsScoreLeaderboardPanel
                    {
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        RelativeSizeAxes = Axes.X,
                        Width = LEADERBOARD_WIDTH,
                        Height = LEADERBOARD_HEIGHT,
                        Position = new Vector2(LEADERBOARD_CENTRE_OFFSET_X, -BOTTOM_PANEL_OFFSET),
                    },
                    ChartAnalysisPanel = new BmsChartAnalysisPanel
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(ANALYSIS_PANEL_WIDTH, ANALYSIS_PANEL_HEIGHT),
                        Position = new Vector2(SKILL_AXIS_CENTRE_OFFSET_X, ANALYSIS_CENTRE_OFFSET_Y),
                    },
                    bottomControlBar = new BmsBottomControlBar
                    {
                        SelectPrevious = () => moveFocusedSelection(-1),
                        SelectNext = () => moveFocusedSelection(1),
                        Sort = cycleSort,
                        Confirm = ConfirmSelection,
                        OpenGameOptions = () => settingsOverlay?.Show(),
                        CycleKeyMode = cycleKeyMode,
                        ChangeDifficulty = changeDifficulty,
                    },
                },
            };

            string presetsPath = string.IsNullOrWhiteSpace(context.FilterPresetsPath)
                ? Path.Combine(Path.GetDirectoryName(context.FilterDatabasePath) ?? Path.GetTempPath(), "bms-filter-presets.json")
                : context.FilterPresetsPath;
            filterOverlayPanel = new BmsFilterOverlayPanel(context, new BmsFilterPresetStore(presetsPath), navigator.RefreshFilters)
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Position = new Vector2(0, LIST_TOP_Y + 4),
            };
            AddInternal(filterOverlayPanel);

            songHeaderPanel.CategorySelected += selectFilterCategory;
            GradeLampPanel.DifficultyActivated += selectDifficulty;
            navigator.Changed += refresh;
            refresh();
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            bottomControlBar.SetGameOptionsAvailable(settingsOverlay != null);

            leaderboardLoaded = true;
            LeaderboardPanel.Tab.BindValueChanged(_ => updateLeaderboard(force: true));
            LeaderboardPanel.Sorting.BindValueChanged(_ => updateLeaderboard(force: true));
            LeaderboardPanel.FilterBySelectedMods.BindValueChanged(_ => updateLeaderboard(force: true));
            mods?.BindValueChanged(_ =>
            {
                if (LeaderboardPanel.FilterBySelectedMods.Value)
                    updateLeaderboard(force: true);
            });
            updateLeaderboard(force: true);
        }

        /// <summary>
        /// The screen regions that become HUD components. Each is removed from the shell and hosted by its HUD component.
        /// </summary>
        internal IReadOnlyList<(Type ComponentType, Drawable Region, string Label)> HudRegions => new (Type, Drawable, string)[]
        {
            (typeof(BmsSongSelectTitleHudComponent), titleRegion, "TITLE"),
            (typeof(BmsSongListHudComponent), listPanel, "SONG LIST"),
            (typeof(BmsSongHeaderHudComponent), songHeaderPanel, "FILTER"),
            (typeof(BmsGradeLampHudComponent), GradeLampPanel, "GRADE / LAMP"),
            (typeof(BmsScoreDataHudComponent), ScoreDataPanel, "SCORE DATA"),
            (typeof(BmsScoreLeaderboardHudComponent), LeaderboardPanel, "LEADERBOARD"),
            (typeof(BmsSkillAxisHudComponent), ChartAnalysisPanel, "SKILL AXIS"),
            (typeof(BmsBottomControlHudComponent), bottomControlBar, "BOTTOM BAR"),
        };

        internal BmsScoreDataPanel ScoreDataPanel { get; }

        internal BmsGradeLampPanel GradeLampPanel { get; }

        internal BmsScoreLeaderboardPanel LeaderboardPanel { get; }

        internal BmsChartAnalysisPanel ChartAnalysisPanel { get; }

        public void Rebind(BmsSongSelectNavigator newNavigator, BmsBarContext newContext)
        {
            navigator.Changed -= refresh;
            navigator = newNavigator;
            context = newContext;
            navigator.Changed += refresh;
            filterOverlayPanel.Rebind(newContext, newNavigator.RefreshFilters);
            refresh();
        }

        private Container createSongListPane(out FillFlowContainer flow)
        {
            flow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 3),
            };

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                Size = new Vector2(LIST_WIDTH, LIST_HEIGHT),
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Position = new Vector2(0, LIST_TOP_Y),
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
                            new Dimension(GridSizeMode.Absolute, 24),
                            new Dimension(),
                        },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Children = new Drawable[]
                                    {
                                        listHeadingText = new OsuSpriteText
                                        {
                                            Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                                            Colour = accent_colour,
                                            Text = BmsStrings.BMS_SELECT_CHARTS,
                                        },
                                        new FillFlowContainer
                                        {
                                            Anchor = Anchor.TopCentre,
                                            Origin = Anchor.TopCentre,
                                            AutoSizeAxes = Axes.Both,
                                            Direction = FillDirection.Horizontal,
                                            Spacing = new Vector2(4, 0),
                                            Children = new Drawable[]
                                            {
                                                localSourcePill = new SourceSwitchPill(BmsLibrarySource.Local, () => RequestSwitchLibrarySource?.Invoke(BmsLibrarySource.Local)),
                                                backbeatSourcePill = new SourceSwitchPill(BmsLibrarySource.Backbeat, () => RequestSwitchLibrarySource?.Invoke(BmsLibrarySource.Backbeat)),
                                            },
                                        },
                                        chartCountText = new OsuSpriteText
                                        {
                                            Anchor = Anchor.TopRight,
                                            Origin = Anchor.TopRight,
                                            Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                                            Colour = Colour4.White.Opacity(0.7f),
                                        },
                                    },
                                },
                            },
                            new Drawable[]
                            {
                                new OsuScrollContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Padding = new MarginPadding { Horizontal = 4, Vertical = 4 },
                                    ScrollbarOverlapsContent = false,
                                    Child = flow,
                                },
                            },
                        },
                    },
                },
            };
        }

        private void refresh()
        {
            breadcrumbText.Text = navigator.Breadcrumb;
            string pageStatus = navigator.HasPreviousListPage || navigator.HasNextListPage
                ? $"  ·  PAGE {navigator.ListPageIndex + 1}"
                : string.Empty;
            string tableProgress = navigator.GetActiveTableProgress() is { } progress ? $"  ·  {progress.FormatCompactBadge()}" : string.Empty;
            localSourcePill.SetSelected(context.LibrarySourceKind == BmsLibrarySource.Local);
            backbeatSourcePill.SetSelected(context.LibrarySourceKind == BmsLibrarySource.Backbeat);
            statusText.Text = $"{context.LibrarySourceKind.GetDescription().ToUpperInvariant()}  ·  {navigator.SourceKind.ToString().ToUpperInvariant()}  ·  KEY {context.KeyModeFilter.Current}  ·  {context.SortPolicy.Mode.ToString().ToUpperInvariant()}{pageStatus}{tableProgress}";

            bool showingSources = navigator.ListBars.Count == 0 || navigator.FocusPane == BmsSongSelectFocusPane.Source;
            listHeadingText.Text = showingSources ? BmsStrings.BMS_SELECT_LIBRARY : BmsStrings.BMS_SELECT_CHARTS;

            if (showingSources)
            {
                int sourceItemCount = navigator.SourceBars.Count(bar => bar is not BmsSectionLabelBar);
                chartCountText.Text = $"{sourceItemCount} ITEMS";
            }
            else
            {
                int chartCount = navigator.ListBars.Count(bar => bar is BmsSongBar or BmsMissingChartBar or BmsSongPackBar);
                chartCountText.Text = $"{chartCount} CHARTS";
            }

            bool listPaneFocused = navigator.FocusPane is BmsSongSelectFocusPane.Source or BmsSongSelectFocusPane.List;
            listPanel.BorderThickness = listPaneFocused ? 2 : 0;
            listPanel.BorderColour = focus_colour;

            listFlow.Clear();

            if (showingSources)
            {
                for (int i = 0; i < navigator.SourceBars.Count; i++)
                {
                    int index = i;
                    BmsBar bar = navigator.SourceBars[i];
                    bool selected = index == navigator.SourceIndex;
                    listFlow.Add(createRow(bar, selected, () =>
                    {
                        navigator.SelectSourceIndex(index);
                        navigator.FocusSource();
                        navigator.ActivateSource();
                    }, compact: false, songListStyle: true));
                }
            }
            else
            {
                // #417 step 5: show the active parent folder bar above child song difficulty rows.
                string parentLabel = navigator.Breadcrumb;

                if (!string.IsNullOrWhiteSpace(parentLabel))
                {
                    listFlow.Add(new BmsSongListBarRow(
                        BmsSongListBarKind.Folder,
                        selected: false,
                        levelText: string.Empty,
                        levelColour: Colour4.White,
                        lampColour: Colour4.Transparent,
                        title: parentLabel,
                        titleColour: Colour4.White,
                        artworkChartPath: null,
                        artworkFolderPath: null,
                        onActivate: () => navigator.GoBack(),
                        doubleActivate: null)
                    {
                        Height = song_list_bar_height,
                    });
                }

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
            }

            activeFilterCategory = BmsSongHeaderPanel.FromSortMode(context.SortPolicy.Mode, activeFilterCategory);
            songHeaderPanel.SetActiveCategory(activeFilterCategory);
            updateScoreData();
            updateGradeLamp();
            updateSongHeader();
            updateChartAnalysis();
            updateLeaderboard();
            bottomControlBar.UpdateState(
                context.SortPolicy.Mode.ToString().ToUpperInvariant(),
                context.KeyModeFilter.Current.ToString().ToUpperInvariant(),
                navigator.DifficultyBars.Count > 1);
        }

        public event Action? RequestPlay;

        public event Action? RequestOpenDownload;

        public event Action<BmsLibrarySource>? RequestSwitchLibrarySource;

        /// <summary>
        /// #417 step 1: refresh the bottom-left SCORE DATA panel from BMS local scores and the lamp store.
        /// </summary>
        private void updateScoreData()
        {
            BmsSongBar? song = navigator.GetSelectedSong();

            if (song == null)
            {
                ScoreDataPanel.ShowNoChart();
                return;
            }

            try
            {
                string? contentHash = getContentHash(song);
                ScoreInfo? bestScore = getBestLocalScore(song, contentHash);
                int playCount = getPlayCount(song, contentHash);
                BmsLampRecord? lampRecord = getLampRecordForSummary(song, contentHash, bestScore);
                ScoreDataPanel.SetSummary(BmsScoreDataSummary.FromLocalData(bestScore, playCount, lampRecord, song.Summary.TotalNotes));
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] score data lookup failed");
                ScoreDataPanel.SetSummary(BmsScoreDataSummary.NoRecord);
            }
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
                GradeLampPanel.SetSummary(BmsGradeLampSummary.NoChart(songsCount));
                return;
            }

            BmsScoreDataSummary scoreSummary;

            try
            {
                string? contentHash = getContentHash(song);
                ScoreInfo? bestScore = getBestLocalScore(song, contentHash);
                int playCount = getPlayCount(song, contentHash);
                BmsLampRecord? lampRecord = getLampRecordForSummary(song, contentHash, bestScore);
                scoreSummary = BmsScoreDataSummary.FromLocalData(bestScore, playCount, lampRecord, song.Summary.TotalNotes);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] grade lamp lookup failed");
                scoreSummary = BmsScoreDataSummary.NoRecord;
            }

            var difficulties = navigator.DifficultyBars;
            var slots = new List<BmsGradeLampSlot>();

            if (difficulties.Count > 0)
            {
                foreach (BmsSongBar diff in difficulties)
                {
                    bool isSelected = diff.BeatmapId == song.BeatmapId;
                    BmsScoreRank? diffGrade = isSelected ? scoreSummary.DjLevel : getDjLevel(diff);
                    slots.Add(new BmsGradeLampSlot(
                        diff.Summary.PlayLevel,
                        getLamp(diff, diff.Summary.ContentHash, BmsPlayMode.LR2),
                        getLamp(diff, diff.Summary.ContentHash, BmsPlayMode.IIDX),
                        readDifficultyName(diff.Summary.ChartPath),
                        diff.BeatmapId,
                        isSelected,
                        diffGrade));
                }
            }
            else
            {
                slots.Add(new BmsGradeLampSlot(
                    song.Summary.PlayLevel,
                    getLamp(song, song.Summary.ContentHash, BmsPlayMode.LR2),
                    getLamp(song, song.Summary.ContentHash, BmsPlayMode.IIDX),
                    readDifficultyName(song.Summary.ChartPath),
                    song.BeatmapId,
                    IsSelected: true,
                    Grade: scoreSummary.DjLevel));
            }

            GradeLampPanel.SetSummary(new BmsGradeLampSummary(
                HasChart: true,
                SongsCount: songsCount,
                Grade: scoreSummary.DjLevel,
                Lr2Lamp: getLamp(song, song.Summary.ContentHash, BmsPlayMode.LR2),
                IidxLamp: getLamp(song, song.Summary.ContentHash, BmsPlayMode.IIDX),
                Difficulties: slots));
        }

        private string? getContentHash(BmsSongBar song)
            => !string.IsNullOrWhiteSpace(song.Summary.ContentHash)
                ? song.Summary.ContentHash
                : BmsLocalScoreQueries.GetContentHashForBeatmapId(context.Realm, song.BeatmapId);

        private ScoreInfo? getBestLocalScore(BmsSongBar song, string? contentHash)
        {
            if (!string.IsNullOrWhiteSpace(contentHash))
            {
                ScoreInfo? bestByHash = BmsLocalScoreQueries.GetBestLocalScoreByContentHash(context.Realm, contentHash);
                if (bestByHash != null)
                    return bestByHash;
            }

            return song.BackbeatBundleId != null
                ? BmsLocalScoreQueries.GetBestLocalScoreForBeatmapId(context.Realm, song.BeatmapId)
                : BmsLocalScoreQueries.GetBestLocalScore(context.Realm, song.PathKey);
        }

        private int getPlayCount(BmsSongBar song, string? contentHash)
        {
            if (!string.IsNullOrWhiteSpace(contentHash))
            {
                int countByHash = BmsLocalScoreQueries.CountLocalScoresByContentHash(context.Realm, contentHash);
                if (countByHash > 0)
                    return countByHash;
            }

            return song.BackbeatBundleId != null
                ? BmsLocalScoreQueries.CountLocalScoresForBeatmapId(context.Realm, song.BeatmapId)
                : BmsLocalScoreQueries.CountLocalScores(context.Realm, song.PathKey);
        }

        private BmsLampRecord? getLampRecord(BmsSongBar song, string? contentHash, BmsPlayMode mode)
        {
            if (!string.IsNullOrWhiteSpace(contentHash) && context.LampStore.TryGetRecordByContentHash(contentHash, mode, out BmsLampRecord byHash))
                return byHash;

            return context.LampStore.TryGetRecord(song.BeatmapId, mode, out BmsLampRecord byId) ? byId : null;
        }

        private BmsLampRecord? getLampRecordForSummary(BmsSongBar song, string? contentHash, ScoreInfo? bestScore)
        {
            if (bestScore != null)
                return getLampRecord(song, contentHash, BmsScoreLeaderboardQuery.PlayModeOf(bestScore));

            BmsLampRecord? lr2 = getLampRecord(song, contentHash, BmsPlayMode.LR2);
            BmsLampRecord? iidx = getLampRecord(song, contentHash, BmsPlayMode.IIDX);
            return lr2 == null ? iidx : iidx == null || lr2.Value.Lamp >= iidx.Value.Lamp ? lr2 : iidx;
        }

        private BmsClearLamp getLamp(BmsSongBar song, string? contentHash, BmsPlayMode mode)
            => getLampRecord(song, contentHash, mode)?.Lamp ?? BmsClearLamp.NoPlay;

        private BmsClearLamp getLamp(BmsSongBar song, string? contentHash)
        {
            BmsClearLamp lr2 = getLamp(song, contentHash, BmsPlayMode.LR2);
            BmsClearLamp iidx = getLamp(song, contentHash, BmsPlayMode.IIDX);
            return (int)lr2 >= (int)iidx ? lr2 : iidx;
        }

        private readonly Dictionary<string, string?> difficultyNameCache = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Reads #DIFFICULTY from a chart header and maps it to BEGINNER/NORMAL/HYPER/ANOTHER/LEGGENDARIA.
        /// Returns null when the file is missing or has no #DIFFICULTY, so the trophy plate falls back to the play level.
        /// </summary>
        private string? readDifficultyName(string? chartPath)
        {
            if (string.IsNullOrEmpty(chartPath))
                return null;

            if (difficultyNameCache.TryGetValue(chartPath, out string? cached))
                return cached;

            string? name = null;

            try
            {
                if (File.Exists(chartPath))
                {
                    using var stream = File.OpenRead(chartPath);
                    byte[] buffer = new byte[Math.Min(stream.Length, 16384)];
                    int read = stream.Read(buffer, 0, buffer.Length);
                    string text = System.Text.Encoding.UTF8.GetString(buffer, 0, read);

                    foreach (string line in text.Split('\n'))
                    {
                        string trimmed = line.Trim();
                        if (!trimmed.StartsWith("#DIFFICULTY", StringComparison.OrdinalIgnoreCase))
                            continue;

                        string value = trimmed.Substring("#DIFFICULTY".Length).Trim();
                        if (int.TryParse(value, out int difficulty))
                            name = BmsGradeLampSummary.DifficultyNameFromHeader(difficulty);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] difficulty header lookup failed");
            }

            difficultyNameCache[chartPath] = name;
            return name;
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
                lampState = getLamp(song, song.Summary.ContentHash);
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
                Height = 34,
            };
        }

        /// <summary>
        /// #417 step 5: a dedicated song-list bar. Folders and other directory bars are purple folder bars;
        /// songs, song packs and missing table charts are dark song bars with a level marker and a thumbnail.
        /// </summary>
        private Drawable createSongListBar(BmsBar bar, bool selected, string level, string title, Colour4 textColour, BmsClearLamp lampState, Action onActivate, Action? doubleActivate)
        {
            BmsSongListBarKind kind = BmsSongListBarKind.Song;
            string levelLabel = level;
            int numericLevel = 0;
            string? chartPath = null;
            string? folderPath = null;
            string? lr2LampScoreText = null;
            string? iidxLampScoreText = null;

            if (bar is BmsSongBar song)
            {
                chartPath = song.Summary.ChartPath;
                folderPath = song.Summary.FolderPath;
                numericLevel = song.Summary.PlayLevel;
                BmsLampRecord? lr2Lamp = getLampRecord(song, song.Summary.ContentHash, BmsPlayMode.LR2);
                BmsLampRecord? iidxLamp = getLampRecord(song, song.Summary.ContentHash, BmsPlayMode.IIDX);
                lr2LampScoreText = formatLampScore(BmsPlayMode.LR2, lr2Lamp);
                iidxLampScoreText = formatLampScore(BmsPlayMode.IIDX, iidxLamp);
            }
            else if (bar is BmsSongPackBar pack)
            {
                folderPath = pack.FolderPath;
                chartPath = pack.Difficulties.Count > 0 ? pack.Difficulties[0].ChartPath : null;

                if (pack.Difficulties.Count > 0)
                {
                    numericLevel = pack.Difficulties[0].PlayLevel;
                    levelLabel = numericLevel > 0 ? numericLevel.ToString() : string.Empty;
                    lampState = context.LampStore.GetLamp(pack.Difficulties[0].BeatmapId);
                }
            }
            else if (bar is BmsMissingChartBar)
            {
                kind = BmsSongListBarKind.Missing;
            }
            else if (bar.IsDirectory || bar is BmsRandomExecutableBar)
            {
                kind = BmsSongListBarKind.Folder;
                levelLabel = string.Empty;
            }

            Colour4 levelColour = kind == BmsSongListBarKind.Missing
                ? new Colour4(0.96f, 0.54f, 0.40f, 1)
                : difficultyLevelColour(numericLevel);

            Colour4 lampStripColour = lampState == BmsClearLamp.NoPlay
                ? new Colour4(0.22f, 0.28f, 0.30f, 0.90f)
                : BmsLampPalette.GetDefaultColour(lampState);

            return new BmsSongListBarRow(kind, selected, levelLabel, levelColour, lampStripColour, title, textColour, chartPath, folderPath, onActivate, doubleActivate, lr2LampScoreText,
                iidxLampScoreText, lampState)
            {
                Height = song_list_bar_height,
            };
        }

        private static Colour4 difficultyLevelColour(int playLevel) => playLevel switch
        {
            <= 0 => new Colour4(0.68f, 0.74f, 0.76f, 1f),
            <= 3 => new Colour4(0.42f, 0.92f, 0.52f, 1f),
            <= 6 => new Colour4(0.32f, 0.84f, 0.98f, 1f),
            <= 9 => new Colour4(0.98f, 0.78f, 0.26f, 1f),
            <= 11 => new Colour4(0.98f, 0.44f, 0.32f, 1f),
            _ => new Colour4(0.92f, 0.42f, 0.98f, 1f),
        };

        private static string formatLampScore(BmsPlayMode mode, BmsLampRecord? record)
        {
            BmsClearLamp lamp = record?.Lamp ?? BmsClearLamp.NoPlay;
            string ex = record is { BestExScore: > 0 } stored ? $" EX {stored.BestExScore}" : string.Empty;
            return $"{mode} {BmsGradeLampSummary.GetLampDisplayName(lamp)}{ex}";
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
            activeFilterCategory = BmsSongHeaderPanel.FromSortMode(context.SortPolicy.Mode, activeFilterCategory);
            navigator.ReloadPreservingLocation();
        }

        /// <summary>#417 step 4: selecting a category in the top-right filter bar updates the BMS sort/filter mode.</summary>
        internal void ToggleFilterPanel() => filterOverlayPanel.ToggleVisibility();

        private void selectFilterCategory(BmsSongFilterCategory category)
        {
            activeFilterCategory = category;
            context.SortPolicy.SetMode(BmsSongHeaderPanel.ToSortMode(category));
            navigator.ReloadPreservingLocation();

            if (category == BmsSongFilterCategory.Custom)
                filterOverlayPanel.Show();
        }

        /// <summary>Same as key 1 on the dedicated screen.</summary>
        private void cycleKeyMode()
        {
            context.KeyModeFilter.CycleNext();
            navigator.ReloadPreservingLocation();
        }

        /// <summary>Focus the difficulty list and move to the next difficulty of the selected song.</summary>
        private void changeDifficulty()
        {
            if (navigator.DifficultyBars.Count <= 1)
                return;

            navigator.FocusDifficulty();
            navigator.MoveDifficulty(1);
        }

        private BmsScoreRank? getDjLevel(BmsSongBar diff)
        {
            try
            {
                string? hash = getContentHash(diff);
                ScoreInfo? best = getBestLocalScore(diff, hash);
                if (best == null)
                    return null;

                BmsLampRecord? lampRecord = getLampRecordForSummary(diff, hash, best);
                return BmsScoreDataSummary.FromLocalData(best, 1, lampRecord, diff.Summary.TotalNotes).DjLevel;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Clicking a difficulty pad button switches selection to that difficulty.</summary>
        private void selectDifficulty(Guid beatmapId)
        {
            navigator.SelectDifficulty(beatmapId);
        }

        /// <summary>Confirm the current selection, shared by keyboard input and the bottom bar Confirm button.</summary>
        internal void ConfirmSelection()
        {
            if (navigator.FocusPane == BmsSongSelectFocusPane.Source)
            {
                navigator.ActivateSource();
                return;
            }

            if (navigator.FocusPane == BmsSongSelectFocusPane.List && navigator.GetSelectedListBar() is BmsDirectoryBar)
            {
                navigator.ActivateList();
                return;
            }

            if (navigator.GetSelectedSong() != null)
                RequestPlay?.Invoke();
            else if (navigator.GetSelectedMissingChart()?.Entry.HasDownloadUrl == true)
                RequestOpenDownload?.Invoke();
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (GetContainingInputManager()?.FocusedDrawable is TextBox)
                return false;

            switch (e.Key)
            {
                case Key.Up:
                    moveFocusedSelection(-1);
                    return true;

                case Key.Down:
                    moveFocusedSelection(1);
                    return true;

                case Key.Left:
                    navigator.TryGoBack();
                    return true;

                case Key.Right:
                    switch (navigator.FocusPane)
                    {
                        case BmsSongSelectFocusPane.Source:
                            if (navigator.GetSelectedSourceBar() is BmsDirectoryBar)
                                navigator.ActivateSource();
                            else if (navigator.ListBars.Count > 0)
                                navigator.FocusList();
                            break;

                        case BmsSongSelectFocusPane.List:
                            if (navigator.GetSelectedListBar() is BmsDirectoryBar)
                                navigator.ActivateList();
                            break;

                        case BmsSongSelectFocusPane.Difficulty:
                            navigator.FocusList();
                            break;
                    }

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
                LeaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_SELECT_CHART);
                return;
            }

            // Local scores are re-read on every refresh. The online request is only repeated when the chart or a control changes.
            if (!force && leaderboardChartId == song.BeatmapId && LeaderboardPanel.Tab.Value == BmsScoreLeaderboardTab.Online)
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
                LeaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_NO_SCORES);
                return;
            }

            IReadOnlyList<Mod>? selectedMods = LeaderboardPanel.FilterBySelectedMods.Value ? mods?.Value ?? Array.Empty<Mod>() : null;

            if (LeaderboardPanel.Tab.Value == BmsScoreLeaderboardTab.Local)
            {
                List<ScoreInfo> scores;

                try
                {
                    scores = BmsScoreLeaderboardQuery.GetLocalScores(context.Realm, beatmap, LeaderboardPanel.Sorting.Value, selectedMods);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "[BMS] leaderboard local score lookup failed");
                    scores = new List<ScoreInfo>();
                }

                LeaderboardPanel.SetRows(BmsScoreLeaderboardQuery.BuildRows(scores), BmsStrings.BMS_SELECT_LEADERBOARD_NO_SCORES);
                return;
            }

            fetchOnlineLeaderboard(beatmap, selectedMods, generation);
        }

        private void fetchOnlineLeaderboard(BeatmapInfo beatmap, IReadOnlyList<Mod>? selectedMods, int generation)
        {
            if (api == null || rulesets == null)
            {
                LeaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_ONLINE_UNAVAILABLE);
                return;
            }

            if (!api.IsLoggedIn)
            {
                LeaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_NOT_LOGGED_IN);
                return;
            }

            if (!beatmap.Ruleset.IsLegacyRuleset())
            {
                LeaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_RULESET_UNAVAILABLE);
                return;
            }

            if (beatmap.OnlineID <= 0 || beatmap.Status <= BeatmapOnlineStatus.Pending)
            {
                LeaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_ONLINE_UNAVAILABLE);
                return;
            }

            LeaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_LOADING);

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
                LeaderboardPanel.SetRows(BmsScoreLeaderboardQuery.BuildRows(scores), BmsStrings.BMS_SELECT_LEADERBOARD_NO_SCORES);
            });

            request.Failure += ex => Schedule(() =>
            {
                if (IsDisposed || generation != leaderboardGeneration || !ReferenceEquals(request, leaderboardOnlineRequest))
                    return;

                leaderboardOnlineRequest = null;

                if (ex is not OperationCanceledException)
                    LeaderboardPanel.ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_FETCH_FAILED);
            });

            api.Queue(request);
        }

        /// <summary>
        /// Refreshes the non-upstream ratings, skill axes, and KPS timeline panel for the selected chart
        /// off the UI thread.
        /// </summary>
        private void updateChartAnalysis()
        {
            BmsSongBar? song = navigator.GetSelectedDifficulty() ?? navigator.GetSelectedSong();

            if (song == null)
            {
                cancelChartAnalysisLoad();
                analysisChartPath = null;
                ChartAnalysisPanel.SetSummary(BmsChartAnalysisSummary.NoChart());
                return;
            }

            string chartPath = song.Summary.ChartPath;
            BmsAnalyticsRecord? cached = !string.IsNullOrWhiteSpace(song.PathKey)
                                         && context.Analytics.TryGet(song.PathKey, out BmsAnalyticsRecord rec)
                ? rec
                : null;

            if (string.IsNullOrWhiteSpace(chartPath) || !File.Exists(chartPath))
            {
                cancelChartAnalysisLoad();
                analysisChartPath = null;
                ChartAnalysisPanel.SetSummary(BmsChartAnalysisSummary.Unavailable(cached));
                return;
            }

            if (string.Equals(chartPath, analysisChartPath, StringComparison.Ordinal))
                return;

            cancelChartAnalysisLoad();
            analysisChartPath = chartPath;
            int generation = ++analysisLoadGeneration;
            var cts = new CancellationTokenSource();
            analysisLoadCts = cts;
            CancellationToken token = cts.Token;

            ChartAnalysisPanel.SetSummary(BmsChartAnalysisSummary.Unavailable(cached));

            Task.Run(() =>
            {
                BmsChartAnalysisSummary summary;

                try
                {
                    summary = BmsChartAnalysisSummary.FromChartPath(chartPath, cached, token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "[BMS] chart analysis parse failed");
                    summary = BmsChartAnalysisSummary.Unavailable(cached);
                }

                if (token.IsCancellationRequested)
                    return;

                Schedule(() =>
                {
                    if (IsDisposed || generation != analysisLoadGeneration || !string.Equals(analysisChartPath, chartPath, StringComparison.Ordinal))
                        return;

                    ChartAnalysisPanel.SetSummary(summary);
                });
            }, token);
        }

        private void cancelChartAnalysisLoad()
        {
            analysisLoadGeneration++;
            analysisLoadCts?.Cancel();
            analysisLoadCts?.Dispose();
            analysisLoadCts = null;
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

        private sealed partial class SourceSwitchPill : OsuClickableContainer
        {
            private readonly Box background;
            private readonly OsuSpriteText label;

            public SourceSwitchPill(BmsLibrarySource source, Action action)
            {
                AutoSizeAxes = Axes.Both;
                Masking = true;
                CornerRadius = 3;
                Action = action;

                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = new Colour4(0.08f, 0.14f, 0.18f, 0.9f),
                    },
                    label = new OsuSpriteText
                    {
                        Margin = new MarginPadding { Horizontal = 7, Vertical = 2 },
                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                        Colour = Colour4.White.Opacity(0.75f),
                        Text = source.GetDescription().ToUpperInvariant(),
                    },
                };
            }

            public void SetSelected(bool selected)
            {
                background.Colour = selected ? accent_colour : new Colour4(0.08f, 0.14f, 0.18f, 0.9f);
                label.Colour = selected ? Colour4.Black : Colour4.White.Opacity(0.75f);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                songHeaderPanel.CategorySelected -= selectFilterCategory;
                GradeLampPanel.DifficultyActivated -= selectDifficulty;
                navigator.Changed -= refresh;
                cancelChartAnalysisLoad();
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


