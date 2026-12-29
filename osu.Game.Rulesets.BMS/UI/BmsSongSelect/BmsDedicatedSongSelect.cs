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
using osu.Framework.Input.Events;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Audio;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics.UserInterface;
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
using osu.Game.Screens.Select;
using osu.Game.Skinning;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Qwilight-inspired BMS song select with independent difficulty tables. This is the BMS-owned entry for both the
    /// local library and the read-only Backbeat library, so it never depends on osu.Game's beatmap set carousel.
    /// </summary>
    public partial class BmsBmsSongSelect : OsuScreen, IEzCustomSongSelectHudScreen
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
            typeof(BmsNotesRadarHudComponent),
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

        [Cached(typeof(IBmsLampScheme))]
        private readonly IBmsLampScheme lampScheme = new Lr2LampScheme();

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

        [Resolved(canBeNull: true)]
        private EzSkinBgmController? skinBgm { get; set; }

        [Resolved]
        private IRulesetConfigCache rulesetConfigCache { get; set; } = null!;

        [Resolved]
        private GameHost host { get; set; } = null!;

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        public BmsBmsSongSelect()
        {
            lampStore = new BmsLampStore(lampScheme);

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
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                        RelativeSizeAxes = Axes.X,
                        // #417 step 4: sit left of the top-right song header instead of covering it.
                        RelativePositionAxes = Axes.X,
                        X = -0.37f,
                        Width = 0.16f,
                        Height = 40,
                        Margin = new MarginPadding { Top = 12 },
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

            // 独立 BMS 选曲界面：转盘转动 → 逐格选曲（等价 ↑/↓）
            AddInternal(new EzSongSelectScratchAxisHandler(this.IsCurrentScreen));

            shell.RequestPlay += tryStartSelectedChart;
            shell.RequestOpenDownload += openSelectedChartDownload;
            navigator.Changed += onSelectionChanged;
            searchTextBox.Current.ValueChanged += e => navigator.SetListFilter(e.NewValue);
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

            SongSelectHudContainer = new EzLayoutContainer(layoutStore, HUD_LAYOUT_FILE, null, GlobalSkinnableContainers.SongSelect)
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
                var components = SongSelectHudContainer.Components.OfType<Drawable>().ToList();

                if (components.Count == 0)
                {
                    addDefaultHudComponents();
                    components = SongSelectHudContainer.Components.OfType<Drawable>().ToList();
                }

                foreach (var (componentType, region, _) in allRegions())
                {
                    Drawable? component = components.FirstOrDefault(c => c.GetType() == componentType);

                    if (component == null)
                        continue;

                    detachRegion(region);
                }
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

        private static void copyLayout(Drawable from, Drawable to)
        {
            to.Anchor = from.Anchor;
            to.Origin = from.Origin;
            to.Position = from.Position;
            to.RelativeSizeAxes = from.RelativeSizeAxes;
            to.Size = from.Size;
            to.Scale = from.Scale;
            to.Rotation = from.Rotation;
            to.Margin = from.Margin;
            to.RelativePositionAxes = from.RelativePositionAxes;

            if (from is ISerialisableDrawable source && to is ISerialisableDrawable target)
                target.UsesFixedAnchor = source.UsesFixedAnchor;
        }

        private void addDefaultHudComponents()
        {
            if (SongSelectHudContainer == null)
                return;

            foreach (var (componentType, region, _) in allRegions())
            {
                var component = (ISerialisableDrawable)Activator.CreateInstance(componentType)!;
                copyLayout(region, (Drawable)component);

                detachRegion(region);
                SongSelectHudContainer.Add(component);
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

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
            skinBgm?.AttachSongSelect(this, startBmsPreviewForSkinBgm, stopBmsPreviewForSkinBgm, restoreDefaultBmsAudioFromSkinBgm, null);
            stopGlobalMusic();
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);
            clearPreviewPlaybackSource();
            skinBgm?.AttachSongSelect(this, startBmsPreviewForSkinBgm, stopBmsPreviewForSkinBgm, restoreDefaultBmsAudioFromSkinBgm, null);
            stopGlobalMusic();
            onSelectionChanged();
        }

        public override bool OnBackButton() => navigator.TryGoBack();

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            skinBgm?.DetachSongSelect(this);
            cancelBackgroundWork();
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();
            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            skinBgm?.DetachSongSelect(this);
            cancelBackgroundWork();
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();
            restoreGlobalMusicController();
            return base.OnExiting(e);
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Key == Key.F5 && e.ControlPressed)
            {
                refreshLibrary();
                return true;
            }

            if (e.Key == Key.Number1)
            {
                barContext.KeyModeFilter.CycleNext();
                navigator.ReloadPreservingLocation();
                return true;
            }

            if (e.Key == Key.Number2)
            {
                barContext.SortPolicy.CycleNext();
                navigator.ReloadPreservingLocation();
                return true;
            }

            if (e.Key == Key.Enter && searchTextBox.HasFocus)
            {
                // Global search when not inside a table level; otherwise list filter already applied.
                if (navigator.ActiveLevel == null)
                    navigator.AddSearch(searchTextBox.Text);
                searchTextBox.Text = string.Empty;
                return true;
            }

            if (e.Key == Key.Enter && !searchTextBox.HasFocus)
            {
                // Shell handles Enter for navigation/play when focused.
            }

            return base.OnKeyDown(e);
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
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();

            if (skinBgm?.ShouldSuppressHostBeatmapPreview == true)
                return;

            if (navigator.GetSelectedSong() is not BmsSongBar song)
            {
                chartBackground.ClearChart();
                return;
            }

            try
            {
                BMSWorkingBeatmap? working = createWorkingBeatmap(song, out int previewTime);

                if (working == null)
                {
                    chartBackground.ClearChart();
                    return;
                }

                chartBackground.SetFromWorking(working);
                previewPlayer.OverridePreviewStartTime = previewTime >= 0 ? previewTime : 0;
                if (previewPlayer.StartPreview(working))
                    musicController?.SetPreviewPlaybackSource(previewPlayer);
            }
            catch (Exception ex)
            {
                chartBackground.ClearChart();
                Logger.Error(ex, "[BMS] preview failed");
            }
        }

        private void startBmsPreviewForSkinBgm()
        {
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();

            if (navigator.GetSelectedSong() is not BmsSongBar song)
                return;

            try
            {
                BMSWorkingBeatmap? working = createWorkingBeatmap(song, out int previewTime);
                if (working == null)
                    return;

                previewPlayer.OverridePreviewStartTime = previewTime >= 0 ? previewTime : 0;
                if (previewPlayer.StartPreview(working))
                    musicController?.SetPreviewPlaybackSource(previewPlayer);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] skin bgm preview failed");
            }
        }

        private void stopBmsPreviewForSkinBgm()
        {
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();
        }

        private void restoreDefaultBmsAudioFromSkinBgm()
        {
            if (!this.IsCurrentScreen())
                return;

            onSelectionChanged();
        }

        private void clearPreviewPlaybackSource()
        {
            if (musicController is { } music && ReferenceEquals(music.PreviewPlaybackSource, previewPlayer))
                music.SetPreviewPlaybackSource(null);
        }

        private void tryStartSelectedChart()
        {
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
