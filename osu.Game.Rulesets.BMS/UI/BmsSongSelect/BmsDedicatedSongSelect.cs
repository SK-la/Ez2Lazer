// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Diagnostics;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Skinning;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;
using osu.Game.Rulesets.BMS.UI.SongSelect;
using osu.Game.Screens;
using osu.Game.Screens.Footer;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Qwilight-inspired BMS song select with independent difficulty tables. This is the BMS-owned entry for both the
    /// local library and the read-only Backbeat library, so it never depends on osu.Game's beatmap set carousel.
    /// </summary>
    public partial class BmsBmsSongSelect : OsuScreen, IEzCustomSongSelectHudScreen, IKeyBindingHandler<GlobalAction>
    {
        private BMSBeatmapManager beatmapManager = null!;
        private BmsSongSelectNavigator navigator = null!;
        private BmsBarContext barContext = null!;
        private BmsSongSelectShell shell = null!;
        private BmsSongSelectBackgroundLayer chartBackground = null!;
        private BmsChartPreviewPlayer previewPlayer = null!;
        private TextBox searchTextBox = null!;
        private Container searchRegion = null!;

        /// <summary>Layout file of the dedicated BMS song select HUD, separate from the solo song select layout.</summary>
        public const string HUD_LAYOUT_FILE = "SongSelect.BmsDedicated.json";

        [Cached(typeof(BmsDedicatedSongSelectHudRegions))]
        private BmsDedicatedSongSelectHudRegions cachedHudRegions { get; } = new BmsDedicatedSongSelectHudRegions();

        [Resolved(canBeNull: true)]
        private EzConfigLayoutStore? layoutStore { get; set; }

        public string SongSelectHudLayoutFile => HUD_LAYOUT_FILE;

        public EzLayoutContainer? SongSelectHudContainer { get; private set; }

        public IReadOnlyList<Type> SongSelectHudComponentTypes { get; } = new[]
        {
            typeof(BmsScoreDataHudComponent),
            typeof(BmsGradeLampHudComponent),
            typeof(BmsScoreLeaderboardHudComponent),
            typeof(EzHUDRadarPanel),
            typeof(EzHUDBeatmapTitleWedge),
            typeof(EzHUDChartPreview),
            typeof(BmsSkillAxisHudComponent),
            typeof(BmsSongListHudComponent),
            typeof(BmsSongHeaderHudComponent),
            typeof(BmsBottomControlHudComponent),
            typeof(BmsSearchHudComponent),
            typeof(BmsSongSelectTitleHudComponent),
        };

        private RulesetInfo bmsRulesetInfo = null!;
        private BmsDifficultyTableStore tableStore = null!;
        private readonly Bindable<bool> backbeatEnabled = new Bindable<bool>();
        private bool capturedMusicControllerState;
        private bool savedAllowTrackControl;

        private BMSRulesetConfigManager? bmsConfig;

        private BmsLampSqliteRepository? lampRepository;
        private BmsAnalyticsSqliteRepository? analyticsRepository;
        private BmsFilterDatabaseSync? filterSync;
        private CancellationTokenSource? screenWorkCts;

        [Cached]
        private readonly BmsLampStore lampStore;

        [Resolved]
        private AudioManager audioManager { get; set; } = null!;

        [Resolved]
        private IRenderer renderer { get; set; } = null!;

        [Resolved]
        private Storage storage { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private EzAnalysisDatabase analysisDatabase { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notifications { get; set; }

        [Resolved(canBeNull: true)]
        private MusicController? musicController { get; set; }

        [Resolved]
        private IRulesetConfigCache rulesetConfigCache { get; set; } = null!;

        [Resolved]
        private GameHost host { get; set; } = null!;

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        public BmsBmsSongSelect()
        {
            lampStore = new BmsLampStore();

            FooterContent.Value = ScreenFooterContent.None;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var bmsRuleset = new BMSRuleset();
            bmsRulesetInfo = bmsRuleset.RulesetInfo;

            if (rulesetConfigCache.GetConfigFor(bmsRuleset) is BMSRulesetConfigManager config)
            {
                bmsConfig = config;
                bmsConfig.ApplyResolvedLibraryPaths(beatmapManager = BMSBeatmapManager.GetShared(storage));
                backbeatEnabled.BindTo(bmsConfig.GetBindable<bool>(BMSRulesetSetting.BackbeatLibraryEnabled));
            }
            else
            {
                beatmapManager = BMSBeatmapManager.GetShared(storage);
            }

            BmsStoragePaths.EnsureInitialized(storage);
            tableStore = new BmsDifficultyTableStore(storage);
            lampRepository = new BmsLampSqliteRepository(BmsStoragePaths.GetLampDatabasePath(storage));
            lampStore.AttachRepository(lampRepository);

            analyticsRepository = new BmsAnalyticsSqliteRepository(BmsStoragePaths.GetAnalyticsDatabasePath(storage));
            filterSync = new BmsFilterDatabaseSync(BmsStoragePaths.GetFilterDatabasePath(storage));
            BackbeatContentService.SetManualStoreDirectory(bmsConfig?.Get<string>(BMSRulesetSetting.BackbeatStoreDirectory));

            rebuildBarContext();
            navigator = new BmsSongSelectNavigator(barContext, new BmsDifficultyTableRegistry(tableStore));
            navigator.Reset();

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    chartBackground = new BmsSongSelectBackgroundLayer(),
                    shell = new BmsSongSelectShell(navigator, barContext)
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                    searchRegion = new Container
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopRight,
                        RelativeSizeAxes = Axes.X,
                        // #417 step 4: sit left of the top-right song header instead of covering it.
                        Width = BmsSongSelectShell.SEARCH_WIDTH,
                        Height = BmsSongSelectShell.SEARCH_HEIGHT,
                        Position = new Vector2(BmsSongSelectShell.SEARCH_CENTRE_OFFSET_X, 12),
                        Masking = true,
                        Child = searchTextBox = new OsuTextBox
                        {
                            PlaceholderText = BmsStrings.BMS_SELECT_SEARCH_PLACEHOLDER,
                            RelativeSizeAxes = Axes.X,
                            Width = 1,
                        },
                    },
                    previewPlayer = new BmsChartPreviewPlayer
                    {
                        EnabledBindable = { Value = true },
                    },
                },
            };

            createHudContainer();

            shell.RequestPlay += tryStartSelectedChart;
            shell.RequestOpenDownload += openSelectedChartDownload;
            navigator.Changed += onSelectionChanged;
            searchTextBox.Current.ValueChanged += e => navigator.SetListFilter(e.NewValue);
            // The text box consumes Enter itself, so search confirmation must go through its commit event.
            searchTextBox.OnCommit += onSearchCommitted;
        }

        /// <summary>
        /// Builds this screen's own song select HUD layer. Every region of the dedicated screen is hosted by a HUD
        /// component in that layer, so the skin editor can move and resize it. The layout is stored in
        /// <see cref="HUD_LAYOUT_FILE"/>, separate from the solo song select layout.
        /// </summary>
        private void createHudContainer()
        {
            if (layoutStore == null || InternalChild is not Container root)
                return;

            foreach (var (componentType, region, label) in shell.HudRegions)
                cachedHudRegions.Set(componentType, region, label);

            cachedHudRegions.Set(typeof(BmsSearchHudComponent), searchRegion, "SEARCH");

            SongSelectHudContainer = new BmsDedicatedHudLayoutContainer(layoutStore, HUD_LAYOUT_FILE)
            {
                RelativeSizeAxes = Axes.Both,
            };
            cachedHudRegions.Container = SongSelectHudContainer;
            SongSelectHudContainer.OnComponentsLoaded += _ => applyHudComponents();
            root.Add(SongSelectHudContainer);
        }

        private bool applyingHudComponents;

        private void applyHudComponents()
        {
            if (SongSelectHudContainer == null || applyingHudComponents || !SongSelectHudContainer.ComponentsLoaded)
                return;

            applyingHudComponents = true;

            try
            {
                if (SongSelectHudContainer.Components.Count == 0)
                    addDefaultHudComponents();

                // Every screen region belongs to the HUD layer once SongSelectHudContainer is active.
                // Regions whose HUD component was removed from the saved layout must also be detached
                // from the shell so they do not stay fixed on screen outside HUD editing.
                foreach (var (_, region, _) in allRegions())
                    detachRegion(region);
            }
            finally
            {
                applyingHudComponents = false;
            }
        }

        private IEnumerable<(Type ComponentType, Drawable Region, string Label)> allRegions()
            => shell.HudRegions.Append((typeof(BmsSearchHudComponent), (Drawable)searchRegion, "SEARCH"));

        private void detachRegion(Drawable region)
        {
            // Only detach a region that still sits in the screen. Once a HUD component hosts it, leave it there.
            for (Drawable? d = region.Parent; d != null; d = d.Parent)
            {
                if (ReferenceEquals(d, SongSelectHudContainer))
                    return;
            }

            if (region.Parent is Container<Drawable> parent)
                parent.Remove(region, false);
        }

        private void addDefaultHudComponents()
        {
            if (SongSelectHudContainer == null)
                return;

            foreach (var (componentType, region, _) in allRegions())
            {
                var component = (ISerialisableDrawable)Activator.CreateInstance(componentType)!;
                detachRegion(region);
                SongSelectHudContainer.Add(component);
            }

            SongSelectHudContainer.Add(new EzHUDBeatmapTitleWedge
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Position = new Vector2(BmsSongSelectShell.TITLE_WEDGE_X, BmsSongSelectShell.TITLE_WEDGE_TOP_Y),
                Size = new Vector2(BmsSongSelectShell.TITLE_WEDGE_WIDTH, BmsSongSelectShell.TITLE_WEDGE_HEIGHT),
            });

            SongSelectHudContainer.Add(new EzHUDChartPreview
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Position = new Vector2(BmsSongSelectShell.CHART_PREVIEW_X, BmsSongSelectShell.CHART_PREVIEW_TOP_Y),
                Size = new Vector2(BmsSongSelectShell.CHART_PREVIEW_WIDTH, BmsSongSelectShell.CHART_PREVIEW_HEIGHT),
            });

            SongSelectHudContainer.Add(new EzHUDRadarPanel
            {
                Anchor = Anchor.TopCentre,
                Origin = Anchor.TopCentre,
                Position = new Vector2(BmsSongSelectShell.RADAR_CENTRE_OFFSET_X, BmsSongSelectShell.RADAR_TOP_Y),
                RadarDisplayMode = { Value = EzRadarDisplayMode.SunnySRSkill },
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Ruleset.BindValueChanged(onRulesetChanged);

            if (beatmapManager.NeedsRealmSynchronization && beatmapManager.HasIndexedCharts)
            {
                try
                {
                    BMSOsuLibrarySynchronizer.Synchronize(beatmapManager, storage, realm, bmsRulesetInfo);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "[BMS] initial library sync failed");
                }
            }

            refreshFilterDatabase();
            tableStore.Invalidate();
            navigator.Reset();
            ensureBackbeatLibrarySynced();
            backbeatEnabled.BindValueChanged(_ => rebuildNavigator());
        }

        // The settings overlay can be opened on top of this screen, so the Backbeat source has to follow the toggle live.
        private void rebuildNavigator()
        {
            previewPlayer.StopPreview();
            var previousLocation = navigator.CaptureLocation();
            navigator.Changed -= onSelectionChanged;
            rebuildBarContext();
            navigator = new BmsSongSelectNavigator(barContext, new BmsDifficultyTableRegistry(tableStore));
            navigator.Changed += onSelectionChanged;
            shell.Rebind(navigator, barContext);
            navigator.RestoreLocation(previousLocation);
            ensureBackbeatLibrarySynced();
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);
            stopGlobalMusic();
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);
            clearPreviewPlaybackSource();
            stopGlobalMusic();
            onSelectionChanged();
        }

        private void onRulesetChanged(ValueChangedEvent<RulesetInfo> e)
        {
            if (ShouldExitOnRulesetChange(this.IsCurrentScreen(), e.NewValue))
                this.Exit();
        }

        /// <summary>
        /// The dedicated screen is pushed above the regular <see cref="osu.Game.Screens.Select.SoloSongSelect"/>, which only
        /// routes ruleset changes while it is the current screen. So when the user picks another ruleset from the toolbar,
        /// this screen has to leave by itself; the regular song select underneath then resumes for the new ruleset.
        /// Ruleset changes while this screen is suspended (gameplay, loader) are ignored.
        /// </summary>
        internal static bool ShouldExitOnRulesetChange(bool isCurrentScreen, RulesetInfo? newRuleset)
        {
            if (!isCurrentScreen || newRuleset == null)
                return false;

            return !string.Equals(newRuleset.ShortName, BMSRuleset.SHORT_NAME, StringComparison.OrdinalIgnoreCase);
        }

        public override bool OnBackButton() => navigator.TryGoBack();

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            cancelBackgroundWork();
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();
            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            cancelBackgroundWork();
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();
            restoreGlobalMusicController();
            return base.OnExiting(e);
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            bool typing = IsLoaded && GetContainingInputManager()?.FocusedDrawable is TextBox;

            if (e.Key == Key.F5 && e.ControlPressed)
            {
                refreshLibrary();
                return true;
            }

            if (!typing && e.Key == Key.Number1)
            {
                barContext.KeyModeFilter.CycleNext();
                navigator.ReloadPreservingLocation();
                return true;
            }

            if (!typing && e.Key == Key.Number2)
            {
                barContext.SortPolicy.CycleNext();
                navigator.ReloadPreservingLocation();
                return true;
            }

            if (e.Key is Key.Enter or Key.KeypadEnter)
            {
                if (e.AltPressed || e.ControlPressed || e.ShiftPressed || e.SuperPressed)
                    return base.OnKeyDown(e);

                return confirmFromKeyboard(e.Repeat);
            }

            return base.OnKeyDown(e);
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Action != GlobalAction.Select)
                return false;

            return confirmFromKeyboard(e.Repeat);
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        private bool confirmFromKeyboard(bool repeat)
        {
            if (!IsLoaded || !this.IsCurrentScreen())
                return false;

            if (GetContainingInputManager()?.FocusedDrawable is TextBox)
                return false;

            // Holding the key must not open a folder and then immediately start one of its charts.
            if (!repeat)
                shell.ConfirmSelection();

            return true;
        }

        private void onSearchCommitted(TextBox sender, bool newText)
        {
            if (!IsLoaded || !this.IsCurrentScreen())
                return;

            if (!string.IsNullOrWhiteSpace(searchTextBox.Text))
            {
                // A typed query submits the search or keeps the local filter; the next press confirms a result.
                if (navigator.ActiveLevel == null)
                {
                    navigator.AddSearch(searchTextBox.Text);
                    searchTextBox.Text = string.Empty;
                }

                return;
            }

            shell.ConfirmSelection();
        }

        public virtual IReadOnlyList<ScreenFooterButton> CreateFooterButtons()
        {
            return new[]
            {
                new ScreenFooterButton
                {
                    IconText = BmsStrings.SONG_SELECT_BACK,
                    TooltipText = BmsStrings.SONG_SELECT_EXIT_TOOLTIP,
                    Action = () =>
                    {
                        if (!navigator.TryGoBack())
                            this.Exit();
                    },
                },
                new ScreenFooterButton
                {
                    IconText = BmsStrings.SONG_SELECT_REFRESH_LIBRARY,
                    TooltipText = BmsStrings.SONG_SELECT_REFRESH_LIBRARY_TOOLTIP,
                    Action = refreshLibrary,
                },
                new ScreenFooterButton
                {
                    IconText = BmsStrings.SONG_SELECT_BUILD_ANALYTICS_SHORT,
                    TooltipText = BmsStrings.SONG_SELECT_BUILD_ANALYTICS_TOOLTIP,
                    Action = buildAnalytics,
                },
                new ScreenFooterButton
                {
                    IconText = BmsStrings.SONG_SELECT_SYNC_BUILTIN_TABLES,
                    TooltipText = BmsStrings.SONG_SELECT_SYNC_BUILTIN_TABLES_TOOLTIP,
                    Action = syncBuiltinTables,
                },
                new ScreenFooterButton
                {
                    IconText = BmsStrings.SONG_SELECT_ADD_TABLE_URL,
                    TooltipText = BmsStrings.SONG_SELECT_ADD_TABLE_URL_TOOLTIP,
                    Action = promptAddTableUrl,
                },
                new ScreenFooterButton
                {
                    IconText = BmsStrings.SONG_SELECT_OPEN_CHART_DOWNLOAD,
                    TooltipText = BmsStrings.SONG_SELECT_OPEN_CHART_DOWNLOAD_TOOLTIP,
                    Action = openSelectedChartDownload,
                },
                new ScreenFooterButton
                {
                    IconText = BmsStrings.SONG_SELECT_OPEN_TABLES_FOLDER,
                    TooltipText = BmsStrings.SONG_SELECT_OPEN_TABLES_FOLDER_TOOLTIP,
                    Action = openTablesFolder,
                },
            };
        }

        private void onSelectionChanged()
        {
            string keyword = barContext.ListFilterText;
            if (!searchTextBox.HasFocus && searchTextBox.Current.Value != keyword)
                searchTextBox.Current.Value = keyword;

            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();

            if (navigator.GetSelectedSong() is not BmsSongBar song)
            {
                chartBackground.ClearChart();
                setSelectedWorkingBeatmap(null);
                return;
            }

            try
            {
                BMSWorkingBeatmap? working = createWorkingBeatmap(song, out int previewTime);

                if (working == null)
                {
                    chartBackground.ClearChart();
                    setSelectedWorkingBeatmap(null);
                    return;
                }

                setSelectedWorkingBeatmap(working);
                chartBackground.SetFromWorking(working);
                previewPlayer.OverridePreviewStartTime = previewTime >= 0 ? previewTime : 0;
                if (previewPlayer.StartPreview(working))
                    musicController?.SetPreviewPlaybackSource(previewPlayer);
            }
            catch (Exception ex)
            {
                chartBackground.ClearChart();
                setSelectedWorkingBeatmap(null);
                Logger.Error(ex, "[BMS] preview failed");
            }
        }

        private void setSelectedWorkingBeatmap(WorkingBeatmap? working)
        {
            if (Beatmap.Disabled)
                return;

            Beatmap.Value = working ?? Beatmap.Default;
        }

        private void clearPreviewPlaybackSource()
        {
            if (musicController is { } music && ReferenceEquals(music.PreviewPlaybackSource, previewPlayer))
                music.SetPreviewPlaybackSource(null);
        }

        private void tryStartSelectedChart()
        {
            if (!this.IsCurrentScreen())
                return;

            var song = navigator.GetSelectedSong();

            if (song == null)
            {
                notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_SELECT_CHART_TO_PLAY });
                return;
            }

            previewPlayer.StopPreview();
            cancelBackgroundWork();

            if (song.BackbeatBundleId is string bundleId)
            {
                if (BmsSongSelectPlayHelper.TryResolveBackbeatSource(bundleId, realm, beatmapManager, bmsRulesetInfo, song.Summary.Title, BackbeatContentService.INSTANCE,
                        out BeatmapInfo? beatmapInfo, out string chartPath, out IBmsChartResourceProvider? resourceProvider))
                {
                    BmsSongSelectPlayHelper.TryLaunchFromChart(this, chartPath, null, beatmapInfo, audioManager, renderer, musicController, notifications, resourceProvider);
                }
                else
                {
                    notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_SOURCE_FILE_NOT_FOUND });
                }

                return;
            }

            if (beatmapManager.TryGetChart(song.BeatmapId, out BMSChartCache chart))
                BmsSongSelectPlayHelper.TryLaunchFromChart(this, chart.FullPath, chart, null, audioManager, renderer, musicController, notifications);
        }

        private BMSWorkingBeatmap? createWorkingBeatmap(BmsSongBar song, out int previewTime)
        {
            previewTime = -1;

            if (song.BackbeatBundleId is string bundleId)
            {
                if (!BmsSongSelectPlayHelper.TryResolveBackbeatSource(bundleId, realm, beatmapManager, bmsRulesetInfo, song.Summary.Title, BackbeatContentService.INSTANCE,
                        out BeatmapInfo? beatmapInfo, out string chartPath, out IBmsChartResourceProvider? resourceProvider))
                    return null;

                return new BMSWorkingBeatmap(chartPath, audioManager, renderer, null, beatmapInfo, resourceProvider, null);
            }

            if (!beatmapManager.TryGetChart(song.BeatmapId, out BMSChartCache chart))
                return null;

            previewTime = chart.PreviewTime;
            return new BMSWorkingBeatmap(chart.FullPath, audioManager, renderer, chart);
        }

        private void ensureBackbeatLibrarySynced()
        {
            if (barContext.BackbeatContentSource == null)
                return;

            BmsBarContext context = barContext;
            _ = Task.Run(async () =>
            {
                try
                {
                    await BmsBackbeatLibrarySynchronizer.SynchronizeAsync(
                        storage,
                        realm,
                        bmsRulesetInfo,
                        BackbeatContentService.INSTANCE,
                        force: false,
                        CancellationToken.None).ConfigureAwait(false);

                    context.BuildBackbeatHashIndex();

                    Schedule(() =>
                    {
                        if (!this.IsCurrentScreen() || context != barContext)
                            return;

                        navigator.RefreshOpenBackbeatSource();
                        navigator.RefreshOpenTableLevel();
                    });
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "[BMS] Backbeat auto sync failed");
                }
            });
        }

        private void refreshLibrary()
        {
            syncConfiguredPaths();
            ensureBackbeatLibrarySynced();
            screenWorkCts?.Cancel();
            screenWorkCts?.Dispose();
            screenWorkCts = new CancellationTokenSource();

            BmsSongSelectLibraryOperations.RunLibraryRefresh(
                Scheduler,
                beatmapManager,
                storage,
                realm,
                bmsRulesetInfo,
                notifications,
                operationId =>
                {
                    if (!this.IsCurrentScreen())
                        return;

                    var previousLocation = navigator.CaptureLocation();
                    navigator.Changed -= onSelectionChanged;
                    rebuildBarContext();
                    tableStore.Invalidate();
                    navigator = new BmsSongSelectNavigator(barContext, new BmsDifficultyTableRegistry(tableStore));
                    navigator.Changed += onSelectionChanged;
                    shell.Rebind(navigator, barContext);
                    refreshFilterDatabase();
                    navigator.RestoreLocation(previousLocation);
                },
                screenWorkCts.Token);
        }

        private void buildAnalytics()
        {
            if (analyticsRepository == null)
                return;

            screenWorkCts?.Cancel();
            screenWorkCts?.Dispose();
            screenWorkCts = new CancellationTokenSource();

            BmsSongSelectAnalyticsOperations.RunAnalyticsBuild(
                Scheduler,
                beatmapManager,
                analyticsRepository,
                audioManager,
                realm,
                notifications,
                analysisDatabase,
                onComplete: () => Schedule(() =>
                {
                    if (this.IsCurrentScreen())
                        navigator.ReloadPreservingLocation();
                }),
                cancellationToken: screenWorkCts.Token);
        }

        private void promptAddTableUrl()
        {
            // Lightweight prompt via notification + clipboard-less popup text box is heavy;
            // use a dedicated overlay popup dialog with text input when available.
            // Fallback: read from search box if it looks like a URL.
            string candidate = searchTextBox.Text.Trim();

            if (!candidate.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                notifications?.Post(new SimpleNotification
                {
                    Text = BmsStrings.SONG_SELECT_TABLE_URL_HINT,
                });
                return;
            }

            importTableUrl(candidate);
            searchTextBox.Text = string.Empty;
        }

        private void syncBuiltinTables()
        {
            screenWorkCts ??= new CancellationTokenSource();
            CancellationToken token = screenWorkCts.Token;
            notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_SYNCING });

            Task.Run(async () =>
            {
                BmsBuiltinTableSyncResult result = await tableStore.SyncBuiltinCatalogAsync(force: false, token).ConfigureAwait(false);

                Schedule(() =>
                {
                    if (token.IsCancellationRequested || !this.IsCurrentScreen())
                        return;

                    notifications?.Post(new SimpleNotification
                    {
                        Text = BmsStrings.SongSelect_TableSyncComplete(result.Succeeded, result.Failed, result.Skipped),
                    });
                    tableStore.Invalidate();
                    navigator.ReloadPreservingLocation();
                });
            }, token);
        }

        private void openSelectedChartDownload()
        {
            var missing = navigator.GetSelectedMissingChart();

            if (missing == null || !missing.Entry.HasDownloadUrl)
            {
                notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_NO_DOWNLOAD_URL });
                return;
            }

            try
            {
                host.OpenUrlExternally(missing.Entry.PreferredDownloadUrl);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] Open chart download URL failed");
            }
        }

        private void importTableUrl(string url)
        {
            screenWorkCts ??= new CancellationTokenSource();
            CancellationToken token = screenWorkCts.Token;
            notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_IMPORTING });

            Task.Run(async () =>
            {
                BmsDifficultyTable? table = await tableStore.ImportFromUrlAsync(url, token).ConfigureAwait(false);

                Schedule(() =>
                {
                    if (token.IsCancellationRequested || !this.IsCurrentScreen())
                        return;

                    if (table == null)
                    {
                        notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_IMPORT_FAILED });
                        return;
                    }

                    notifications?.Post(new SimpleNotification { Text = BmsStrings.SongSelect_TableImported(table.Name) });
                    tableStore.Invalidate();
                    navigator.ReloadPreservingLocation();
                });
            }, token);
        }

        private void openTablesFolder()
        {
            try
            {
                string path = tableStore.TablesDirectory;
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true,
                });
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] Open tables folder failed");
            }
        }

        private void refreshFilterDatabase()
        {
            if (filterSync == null || lampRepository == null)
                return;

            screenWorkCts ??= new CancellationTokenSource();
            CancellationToken token = screenWorkCts.Token;

            Task.Run(() =>
            {
                try
                {
                    filterSync.ApplyPendingDelta(beatmapManager, lampRepository, realm, analyticsRepository, token);
                    Schedule(() =>
                    {
                        if (token.IsCancellationRequested || !this.IsCurrentScreen())
                            return;

                        navigator.ReloadPreservingLocation();
                    });
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "[BMS] filter database sync failed");
                }
            }, token);
        }

        private void cancelBackgroundWork()
        {
            screenWorkCts?.Cancel();
            beatmapManager.CancelScan();
            BmsLibraryOperationGate.Shared.CancelCurrent();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            // 加载被中途取消时依赖、导航器和 shell 都还没建起来。
            if (!IsLoaded)
                return;

            cancelBackgroundWork();
            screenWorkCts?.Dispose();
            screenWorkCts = null;
            backbeatEnabled.UnbindEvents();

            navigator.Changed -= onSelectionChanged;

            shell.RequestPlay -= tryStartSelectedChart;
            shell.RequestOpenDownload -= openSelectedChartDownload;

            if (isDisposing)
            {
                foreach (var (_, region, _) in allRegions())
                {
                    if (region.Parent == null)
                        region.Dispose();
                }
            }
        }

        private void rebuildBarContext()
        {
            syncConfiguredPaths();

            var folderTree = BmsFolderTree.Build(beatmapManager.RootPaths);
            string filterPath = BmsStoragePaths.GetFilterDatabasePath(storage);
            bool enabled = bmsConfig?.Get<bool>(BMSRulesetSetting.BackbeatLibraryEnabled) == true;

            barContext = new BmsBarContext
            {
                BeatmapManager = beatmapManager,
                FolderTree = folderTree,
                SqlQuery = new BmsSqlSongQuery(filterPath, beatmapManager),
                FilterDatabasePath = filterPath,
                Analytics = analyticsRepository ?? new BmsAnalyticsSqliteRepository(BmsStoragePaths.GetAnalyticsDatabasePath(storage)),
                LampStore = lampStore,
                Realm = realm,
                BackbeatContentSource = enabled ? BackbeatContentService.INSTANCE : null,
                BackbeatKeyCountLookup = enabled ? getBackbeatKeyCounts : null,
            };
        }

        private IReadOnlyDictionary<string, int> getBackbeatKeyCounts(IReadOnlyCollection<string> bundleIds)
            => realm.Run(r =>
            {
                var counts = new Dictionary<string, int>(bundleIds.Count, StringComparer.Ordinal);

                foreach (string bundleId in bundleIds)
                {
                    BeatmapInfo? beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundleId));

                    if (beatmap != null)
                        counts[bundleId] = (int)beatmap.Difficulty.CircleSize;
                }

                return counts;
            });

        private void syncConfiguredPaths() => bmsConfig?.ApplyResolvedLibraryPaths(beatmapManager);

        private void stopGlobalMusic()
        {
            if (musicController != null && !capturedMusicControllerState)
            {
                savedAllowTrackControl = musicController.AllowTrackControl.Value;
                capturedMusicControllerState = true;
            }

            musicController?.ResetTrackAdjustments();
            musicController?.Stop();
            musicController?.SetPreviewPlaybackSource(null);
            musicController?.AllowTrackControl.Value = false;
        }

        private void restoreGlobalMusicController()
        {
            if (musicController == null || !capturedMusicControllerState)
                return;

            musicController.AllowTrackControl.Value = savedAllowTrackControl;
            capturedMusicControllerState = false;
        }
    }

    public sealed partial class BmsDedicatedSongSelect : BmsBmsSongSelect
    {
    }
}


