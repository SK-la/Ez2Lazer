// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Diagnostics;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Audio;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.EzOsuGame.ScriptedSkin;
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

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Lightweight <see cref="ScriptedSongSelectScreen"/> host for BMS that exposes
    /// <see cref="ISongSelectHierarchyHost"/> to scripted theme skins without constructing
    /// the dedicated <see cref="BmsBmsSongSelect"/> shell, navigator, background layer, or HUD regions.
    /// </summary>
    public partial class BmsScriptedHierarchySongSelect : ScriptedSongSelectScreen, ISongSelectDlbgExitState
    {
        private BMSBeatmapManager beatmapManager = null!;
        private BmsHierarchyThemeAdapter hierarchyHost = null!;
        private BmsBarContext barContext = null!;
        private BmsChartPreviewPlayer previewPlayer = null!;
        private EzHudSkinnableContainer skinnableContent = null!;

        private RulesetInfo bmsRulesetInfo = null!;
        private BmsDifficultyTableStore tableStore = null!;
        private readonly Bindable<bool> backbeatEnabled = new Bindable<bool>();
        private Bindable<SoloSongSelectSource>? soloSongSelectSource;
        private bool capturedMusicControllerState;
        private bool savedAllowTrackControl;
        private bool pendingInitialDlbgClosedByCaller;

        private BMSRulesetConfigManager? bmsConfig;
        private BmsLampSqliteRepository? lampRepository;
        private BmsAnalyticsSqliteRepository? analyticsRepository;
        private BmsFilterDatabaseSync? filterSync;
        private CancellationTokenSource? screenWorkCts;

        [Cached(typeof(IBmsLampScheme))]
        private readonly IBmsLampScheme lampScheme = new Lr2LampScheme();

        [Cached]
        private readonly BmsLampStore lampStore;

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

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

        [Resolved(canBeNull: true)]
        private Ez2ConfigManager? ezConfig { get; set; }

        [Resolved]
        private IRulesetConfigCache rulesetConfigCache { get; set; } = null!;

        [Resolved]
        private GameHost host { get; set; } = null!;

        public bool ExitedWithDlbgCurtain { get; private set; }

        public BmsScriptedHierarchySongSelect(bool dlbgClosedByCaller = false)
        {
            pendingInitialDlbgClosedByCaller = dlbgClosedByCaller;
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
            var barManager = new BmsBarManager(barContext, new BmsDifficultyTableRegistry(tableStore));
            barManager.ResetToRoot();

            hierarchyHost = new BmsHierarchyThemeAdapter(
                barContext,
                barManager,
                action => Schedule(action),
                onThemeTakeoverChanged,
                onHierarchyEffectiveSongChanged,
                tryStartHierarchySelectedChart,
                openHierarchySelectedChartDownload,
                refreshLibrary,
                syncBuiltinTables,
                promptAddTableUrl,
                openTablesFolder,
                onPreviewAudioSuppressedChanged,
                onHierarchyExitScreen,
                hasSkinSelectBgm: () => skinBgm?.HasSkinSelectBgm ?? false,
                requestThemeSongPreview: requestBmsThemeSongPreview,
                cancelThemeSongPreview: cancelBmsThemeSongPreview);

            skinnableContent = new EzHudSkinnableContainer(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.SongSelect))
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                RelativeSizeAxes = Axes.Both,
            };

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    previewPlayer = new BmsChartPreviewPlayer
                    {
                        EnabledBindable = { Value = true },
                    },
                    new HierarchySkinHostContainer(hierarchyHost)
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = skinnableContent,
                    },
                },
            };

            // 转盘转动 → 逐格选曲（等价 ↑/↓）
            AddInternal(new EzSongSelectScratchAxisHandler(this.IsCurrentScreen));
        }

        protected override void LoadComplete()
        {
            Ruleset.Value = bmsRulesetInfo;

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

            base.LoadComplete();

            refreshFilterDatabase();
            tableStore.Invalidate();
            hierarchyHost.ReloadPreservingLocation();
            ensureBackbeatLibrarySynced();
            backbeatEnabled.BindValueChanged(_ => rebuildHierarchyHost());
            Ruleset.BindValueChanged(onRulesetChanged);
            if (ezConfig != null)
            {
                soloSongSelectSource = ezConfig.GetBindable<SoloSongSelectSource>(Ez2Setting.SoloSongSelectSource).GetBoundCopy();
                soloSongSelectSource.BindValueChanged(onSoloSongSelectSourceChanged);
            }
        }

        private void onSoloSongSelectSourceChanged(ValueChangedEvent<SoloSongSelectSource> e)
        {
            if (!this.IsCurrentScreen())
                return;

            if (e.NewValue != SoloSongSelectSource.Script)
                this.Exit();
        }

        private void onRulesetChanged(ValueChangedEvent<RulesetInfo> e)
        {
            if (!this.IsCurrentScreen())
                return;

            if (string.Equals(e.NewValue.ShortName, BMSRuleset.SHORT_NAME, StringComparison.OrdinalIgnoreCase))
                return;

            this.Exit();
        }

        private void rebuildHierarchyHost()
        {
            previewPlayer.StopPreview();
            var previousHierarchyLocation = hierarchyHost.BarManager.CaptureLocation();
            rebuildBarContext();
            var rebuiltBarManager = new BmsBarManager(barContext, new BmsDifficultyTableRegistry(tableStore));
            hierarchyHost.Rebind(barContext, rebuiltBarManager, previousHierarchyLocation);
            ensureBackbeatLibrarySynced();
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);
            ExitedWithDlbgCurtain = false;
            skinBgm?.AttachSongSelect(this, startBmsPreviewForSkinBgm, stopBmsPreviewForSkinBgm, restoreDefaultBmsAudioFromSkinBgm, null);
            stopGlobalMusic();
            hierarchyHost.SetScreenActive(true);
            hierarchyHost.NotifyArrived(EzSongSelectArrivalReason.MainMenu, pendingInitialDlbgClosedByCaller);
            pendingInitialDlbgClosedByCaller = false;
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);
            ExitedWithDlbgCurtain = false;
            clearPreviewPlaybackSource();
            Ruleset.Value = bmsRulesetInfo;
            skinBgm?.AttachSongSelect(this, startBmsPreviewForSkinBgm, stopBmsPreviewForSkinBgm, restoreDefaultBmsAudioFromSkinBgm, null);
            stopGlobalMusic();
            hierarchyHost.SetScreenActive(true);
            hierarchyHost.ReloadPreservingLocation();
            onHierarchyEffectiveSongChanged();
            hierarchyHost.NotifyArrived(EzSongSelectArrivalReason.Results);
        }

        public override bool OnBackButton()
        {
            if (hierarchyHost.GoBack())
                return true;

            exitToParent(dlbgClosedByCaller: false);
            return true;
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            skinBgm?.DetachSongSelect(this);
            hierarchyHost.SetScreenActive(false);
            cancelBackgroundWork();
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();
            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            skinBgm?.DetachSongSelect(this);
            hierarchyHost.SetScreenActive(false);
            cancelBackgroundWork();
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();
            restoreGlobalMusicController();
            this.FadeOut(ExitedWithDlbgCurtain ? 0 : 200);
            return base.OnExiting(e);
        }

        private void onThemeTakeoverChanged(bool active)
        {
            Schedule(() =>
            {
                if (active)
                    onHierarchyEffectiveSongChanged();
            });
        }

        private void onPreviewAudioSuppressedChanged(bool suppressed)
        {
            Schedule(() =>
            {
                if (suppressed)
                {
                    previewPlayer.StopPreview();
                    clearPreviewPlaybackSource();
                }
                else
                {
                    onHierarchyEffectiveSongChanged();
                }
            });
        }

        private void onHierarchyEffectiveSongChanged()
        {
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();

            if (hierarchyHost.IsPreviewAudioSuppressed || skinBgm?.ShouldSuppressHostBeatmapPreview == true)
                return;

            if (hierarchyHost.GetEffectiveSelectedSong() is not BmsSongBar song)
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
                Logger.Error(ex, "[BMS] hierarchy preview failed");
            }
        }

        private void tryStartHierarchySelectedChart()
        {
            var song = hierarchyHost.GetEffectiveSelectedSong();

            if (song == null)
            {
                notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_SELECT_CHART_TO_PLAY });
                return;
            }

            previewPlayer.StopPreview();
            cancelBackgroundWork();

            ISongSelectPlayerLoaderTransition? transition = hierarchyHost.CreatePlayerLoaderTransition();

            if (song.BackbeatBundleId is string bundleId)
            {
                if (BmsSongSelectPlayHelper.TryResolveBackbeatSource(bundleId, realm, beatmapManager, bmsRulesetInfo, song.Summary.Title, BackbeatContentService.INSTANCE,
                        out BeatmapInfo? beatmapInfo, out string chartPath, out IBmsChartResourceProvider? resourceProvider))
                {
                    BmsSongSelectPlayHelper.TryLaunchFromChart(this, chartPath, null, beatmapInfo, audioManager, renderer, musicController, notifications, resourceProvider, transition: transition);
                }
                else
                {
                    notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_SOURCE_FILE_NOT_FOUND });
                }

                return;
            }

            if (beatmapManager.TryGetChart(song.BeatmapId, out BMSChartCache chart))
                BmsSongSelectPlayHelper.TryLaunchFromChart(this, chart.FullPath, chart, null, audioManager, renderer, musicController, notifications, null, transition: transition);
        }

        private void openHierarchySelectedChartDownload()
        {
            var missing = hierarchyHost.GetSelectedMissingChart();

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

        private void onHierarchyExitScreen(bool dlbgClosedByCaller)
        {
            if (!this.IsCurrentScreen())
                return;

            exitToParent(dlbgClosedByCaller);
        }

        private void exitToParent(bool dlbgClosedByCaller)
        {
            ExitedWithDlbgCurtain = dlbgClosedByCaller;

            if (this.GetParentScreen() is SoloSongSelect parent && parent.GetType() == typeof(SoloSongSelect))
                parent.ValidForResume = false;

            this.Exit();
        }

        private void requestBmsThemeSongPreview(string songKey, string? externalPreviewPath, double fallbackDurationSec)
        {
            if (skinBgm != null && skinBgm.IsActive)
            {
                skinBgm.RequestSongPreview(songKey, externalPreviewPath, fallbackDurationSec);
                return;
            }

            startBmsPreviewForSkinBgm();
        }

        private void cancelBmsThemeSongPreview(bool clearCompletedState)
        {
            skinBgm?.CancelSongPreview(clearCompletedState);
            stopBmsPreviewForSkinBgm();
        }

        private void startBmsPreviewForSkinBgm()
        {
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();

            if (hierarchyHost.GetEffectiveSelectedSong() is not BmsSongBar song)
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

            onHierarchyEffectiveSongChanged();
        }

        private void clearPreviewPlaybackSource()
        {
            if (musicController is { } music && ReferenceEquals(music.PreviewPlaybackSource, previewPlayer))
                music.SetPreviewPlaybackSource(null);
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

                        hierarchyHost.ReloadPreservingLocation();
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
                _ =>
                {
                    if (!this.IsCurrentScreen())
                        return;

                    var previousHierarchyLocation = hierarchyHost.BarManager.CaptureLocation();
                    rebuildBarContext();
                    tableStore.Invalidate();
                    var rebuiltBarManager = new BmsBarManager(barContext, new BmsDifficultyTableRegistry(tableStore));
                    hierarchyHost.Rebind(barContext, rebuiltBarManager, previousHierarchyLocation);
                    refreshFilterDatabase();
                },
                screenWorkCts.Token);
        }

        private void promptAddTableUrl()
        {
            notifications?.Post(new SimpleNotification
            {
                Text = BmsStrings.SONG_SELECT_TABLE_URL_HINT,
            });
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
                    hierarchyHost.ReloadPreservingLocation();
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

                        hierarchyHost.ReloadPreservingLocation();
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

            if (!IsLoaded)
                return;

            cancelBackgroundWork();
            screenWorkCts?.Dispose();
            screenWorkCts = null;
            backbeatEnabled.UnbindEvents();
            soloSongSelectSource?.UnbindAll();
            soloSongSelectSource = null;

            hierarchyHost.Dispose();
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

        private sealed partial class HierarchySkinHostContainer : Container
        {
            [Cached(typeof(ISongSelectHierarchyHost))]
            private readonly ISongSelectHierarchyHost host;

            public HierarchySkinHostContainer(ISongSelectHierarchyHost host)
            {
                this.host = host;
            }
        }
    }
}
