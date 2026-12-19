// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Diagnostics;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Analysis;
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
using osu.Game.Screens.Backgrounds;
using osu.Game.Screens.Footer;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Qwilight-inspired BMS song select with independent difficulty tables. This is the BMS-owned entry for both the
    /// local library and the read-only Backbeat library, so it never depends on osu.Game's beatmap set carousel.
    /// </summary>
    public partial class BmsBmsSongSelect : OsuScreen
    {
        private BMSBeatmapManager beatmapManager = null!;
        private BmsSongSelectNavigator navigator = null!;
        private BmsBarContext barContext = null!;
        private BmsSongSelectShell shell = null!;
        private BmsSongSelectBackgroundLayer chartBackground = null!;
        private BmsChartPreviewPlayer previewPlayer = null!;
        private TextBox searchTextBox = null!;
        private RulesetInfo bmsRulesetInfo = null!;
        private BmsDifficultyTableStore tableStore = null!;
        private readonly Bindable<bool> backbeatEnabled = new Bindable<bool>();
        private readonly object rowBackgroundLock = new object();
        private readonly Dictionary<string, BmsBackgroundTextureSource?> rowBackgroundCache = new Dictionary<string, BmsBackgroundTextureSource?>();
        private readonly Dictionary<string, Task<BmsBackgroundTextureSource?>> rowBackgroundTasks = new Dictionary<string, Task<BmsBackgroundTextureSource?>>();
        private readonly SemaphoreSlim rowBackgroundGate = new SemaphoreSlim(2, 2);
        private Task<BmsBackgroundTextureSource?>? pendingArtworkTask;
        private int pendingArtworkVersion;
        private int artworkVersion;
        private bool previewEnabled = true;

        private BMSRulesetConfigManager? bmsConfig;

        private BmsLampSqliteRepository? lampRepository;
        private BmsAnalyticsSqliteRepository? analyticsRepository;
        private BmsFilterDatabaseSync? filterSync;
        private CancellationTokenSource? screenWorkCts;

        [Cached(typeof(IBmsLampScheme))]
        private readonly IBmsLampScheme lampScheme = new BeatorajaLampScheme();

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
            lampStore = new BmsLampStore(lampScheme);

            FooterContent.Value = ScreenFooterContent.Argon(leftButtons: CreateFooterButtons);
        }

        internal static BackgroundScreen CreateDefaultBackgroundForTesting() => new BackgroundScreenBeatmap();

        protected override BackgroundScreen? CreateBackground() => new BackgroundScreenBeatmap(Beatmap.Value);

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

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Bottom = ScreenFooter.HEIGHT },
                Children = new Drawable[]
                {
                    chartBackground = new BmsSongSelectBackgroundLayer(),
                    shell = new BmsSongSelectShell(navigator, barContext)
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                    new Container
                    {
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                        Size = new Vector2(280, 36),
                        Margin = new MarginPadding { Top = 12, Right = 26 },
                        Masking = true,
                        Child = searchTextBox = new OsuTextBox
                        {
                            PlaceholderText = BmsStrings.RAJA_SEARCH_PLACEHOLDER,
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

            shell.RequestPlay += tryStartSelectedChart;
            shell.RequestOpenDownload += openSelectedChartDownload;
            shell.RequestTogglePreview += togglePreview;
            shell.RequestClearSearch += clearSearch;
            shell.SongBackgroundResolver = getOrLoadSongBackgroundAsync;
            navigator.Changed += onSelectionChanged;
            searchTextBox.Current.ValueChanged += e => navigator.SetListFilter(e.NewValue);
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
                    Logger.Error(ex, "[BMS] Raja initial library sync failed");
                }
            }

            refreshFilterDatabase();
            navigator.OpenRootCategory(BmsRajaRootCategory.Backbeat);
            ensureBackbeatLibrarySynced();
            backbeatEnabled.BindValueChanged(_ => rebuildNavigator());
        }

        // The settings overlay can be opened on top of this screen, so the Backbeat source has to follow the toggle live.
        private void rebuildNavigator()
        {
            previewPlayer.StopPreview();
            navigator.Changed -= onSelectionChanged;
            rebuildBarContext();
            navigator = new BmsSongSelectNavigator(barContext, new BmsDifficultyTableRegistry(tableStore));
            navigator.Changed += onSelectionChanged;
            shell.Rebind(navigator, barContext);
            navigator.OpenRootCategory(BmsRajaRootCategory.Backbeat);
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
            stopGlobalMusic();
            analyticsRepository?.InvalidateCache();
            onSelectionChanged();
        }

        protected override void Update()
        {
            base.Update();

            if (pendingArtworkTask == null || !pendingArtworkTask.IsCompleted)
                return;

            Task<BmsBackgroundTextureSource?> task = pendingArtworkTask;
            int version = pendingArtworkVersion;
            pendingArtworkTask = null;

            if (version != artworkVersion)
                return;

            if (task.IsCompletedSuccessfully)
            {
                BmsBackgroundTextureSource? source = task.GetResultSafely();
                chartBackground.SetTexture(source?.Acquire());
                shell.SetSelectedArtwork(source?.Acquire());
                return;
            }

            chartBackground.ClearChart();
            shell.SetSelectedArtwork(null);
        }

        public override bool OnBackButton() => navigator.TryGoBack();

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            cancelBackgroundWork();
            previewPlayer.StopPreview();
            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            cancelBackgroundWork();
            previewPlayer.StopPreview();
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
                navigator.Reset();
                return true;
            }

            if (e.Key == Key.Number2)
            {
                barContext.SortPolicy.CycleNext();
                navigator.Reset();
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
                    Text = BmsStrings.SONG_SELECT_BACK,
                    Icon = FontAwesome.Solid.SignOutAlt,
                    TooltipText = BmsStrings.SONG_SELECT_EXIT_TOOLTIP,
                    Action = () =>
                    {
                        if (!navigator.TryGoBack())
                            this.Exit();
                    },
                },
            };
        }

        private void onSelectionChanged()
        {
            previewPlayer.StopPreview();
            int version = ++artworkVersion;
            pendingArtworkTask = null;

            if (navigator.GetSelectedSong() is not BmsSongBar song)
            {
                chartBackground.ClearChart();
                shell.SetSelectedArtwork(null);
                return;
            }

            try
            {
                BMSWorkingBeatmap? working = createWorkingBeatmap(song, out int previewTime);

                if (working == null)
                {
                    chartBackground.ClearChart();
                    shell.SetSelectedArtwork(null);
                    return;
                }

                pendingArtworkTask = getOrLoadSongBackgroundAsync(song);
                pendingArtworkVersion = version;

                if (!previewEnabled)
                    return;

                previewPlayer.OverridePreviewStartTime = previewTime >= 0 ? previewTime : 0;
                previewPlayer.StartPreview(working);
            }
            catch (Exception ex)
            {
                chartBackground.ClearChart();
                shell.SetSelectedArtwork(null);
                Logger.Error(ex, "[BMS] Raja preview failed");
            }
        }

        private Task<BmsBackgroundTextureSource?> getOrLoadSongBackgroundAsync(BmsSongBar song)
        {
            string key = song.PathKey;

            lock (rowBackgroundLock)
            {
                if (rowBackgroundCache.TryGetValue(key, out BmsBackgroundTextureSource? cached))
                    return Task.FromResult(cached);

                if (rowBackgroundTasks.TryGetValue(key, out Task<BmsBackgroundTextureSource?>? existing))
                    return existing;

                Task<BmsBackgroundTextureSource?> task = Task.Run(async () =>
                {
                    await rowBackgroundGate.WaitAsync().ConfigureAwait(false);

                    try
                    {
                        return loadSongBackgroundCore(song);
                    }
                    finally
                    {
                        rowBackgroundGate.Release();
                    }
                });
                rowBackgroundTasks[key] = task;
                _ = task.ContinueWith(completed =>
                {
                    BmsBackgroundTextureSource? result = completed.Status == TaskStatus.RanToCompletion ? completed.GetResultSafely() : null;

                    lock (rowBackgroundLock)
                    {
                        rowBackgroundTasks.Remove(key);

                        if (rowBackgroundCache.Count >= 64)
                            rowBackgroundCache.Clear();

                        rowBackgroundCache[key] = result;
                    }
                }, TaskScheduler.Default);
                return task;
            }
        }

        private BmsBackgroundTextureSource? loadSongBackgroundCore(BmsSongBar song)
        {
            try
            {
                lock (rowBackgroundLock)
                {
                    if (rowBackgroundCache.TryGetValue(song.PathKey, out BmsBackgroundTextureSource? cached))
                        return cached;
                }

                if (song.BackbeatBundleId is string bundleId)
                {
                    BackbeatBmsChart? chart = BackbeatContentService.INSTANCE.TryOpenChart(bundleId);

                    if (chart == null)
                        return null;

                    var working = new BMSWorkingBeatmap(
                        BackbeatVirtualLibrary.GetVirtualChartPath(bundleId, chart.Extension),
                        audioManager,
                        renderer,
                        null,
                        null,
                        chart,
                        null);
                    BmsBackgroundTextureSource? source = working.GetBackgroundSource();
                    source?.Prepare();
                    return source;
                }

                if (!beatmapManager.TryGetChart(song.BeatmapId, out BMSChartCache chartCache))
                    return null;

                var localWorking = new BMSWorkingBeatmap(chartCache.FullPath, audioManager, renderer, chartCache);
                BmsBackgroundTextureSource? localSource = localWorking.GetBackgroundSource();
                localSource?.Prepare();
                return localSource;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] Raja song background failed");
                return null;
            }
        }

        private void togglePreview()
        {
            previewEnabled = !previewEnabled;

            if (previewEnabled)
                onSelectionChanged();
            else
                previewPlayer.StopPreview();

            shell.SetPreviewState(previewEnabled);
        }

        private void clearSearch()
        {
            searchTextBox.Text = string.Empty;
            navigator.SetListFilter(string.Empty);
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

                previewTime = song.Summary.PreviewTime;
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
                    BackbeatSyncResult syncResult = await BmsBackbeatLibrarySynchronizer.SynchronizeAsync(
                        storage,
                        realm,
                        bmsRulesetInfo,
                        BackbeatContentService.INSTANCE,
                        force: false,
                        CancellationToken.None).ConfigureAwait(false);

                    if (syncResult.Changed)
                        context.InvalidateBackbeatCatalog();

                    context.BuildBackbeatHashIndex();

                    if (!syncResult.Changed)
                        return;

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
                    Logger.Error(ex, "[BMS] Raja Backbeat auto sync failed");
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

                    navigator.Changed -= onSelectionChanged;
                    rebuildBarContext();
                    tableStore.Invalidate();
                    navigator = new BmsSongSelectNavigator(barContext, new BmsDifficultyTableRegistry(tableStore));
                    navigator.Changed += onSelectionChanged;
                    shell.Rebind(navigator, barContext);
                    refreshFilterDatabase();
                    navigator.Reset();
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
                    {
                        analyticsRepository?.InvalidateCache();
                        navigator.Reset();
                    }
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
                    navigator.Reset();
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
                    navigator.Reset();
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
                    int applied = filterSync.ApplyPendingDelta(beatmapManager, lampRepository, realm, analyticsRepository, token);

                    if (applied <= 0)
                        return;

                    Schedule(() =>
                    {
                        if (token.IsCancellationRequested || !this.IsCurrentScreen())
                            return;

                        navigator.RefreshAfterFilterSync();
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
            shell.RequestTogglePreview -= togglePreview;
            shell.RequestClearSearch -= clearSearch;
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
            musicController?.ResetTrackAdjustments();
            musicController?.Stop();
            musicController?.AllowTrackControl.Value = false;
        }
    }
}
