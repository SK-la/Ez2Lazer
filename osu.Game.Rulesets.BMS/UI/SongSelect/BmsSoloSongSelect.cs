// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Overlays;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Screens.Footer;
using osu.Game.Screens;
using osu.Game.Screens.Select;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.BMS.UI.SongSelect
{
    /// <summary>
    /// BMS 选歌屏：派生自 osu.Game 的 <see cref="SoloSongSelect"/>，复用全部官方 carousel/wedge/details/filter UI。
    ///
    /// 关键不同：
    /// 1. 进入时强制 <c>Ruleset.Value</c> = BMS，借助 <see cref="BeatmapInfoExtensions.AllowGameplayWithRuleset"/>
    ///    对外部托管谱面集的限制，让 carousel 只显示 BMS 谱面（其他 ruleset 的曲在 BMS 下不显示）。
    /// 2. 进入时通过 <see cref="BMSOsuLibrarySynchronizer"/> 刷一次，把外部 BMS 文件夹 sync 到 osu Realm，
    ///    让官方 <c>BeatmapStore</c> / <c>BeatmapCarousel</c> 能查询到。
    /// 3. 重写 <see cref="OnStart"/>：不走 <c>SoloSongSelect</c> 的标准 <c>PlayerLoader</c>，从选中 BeatmapInfo 反查
    ///    <see cref="BMSSourceReference"/> → 构造 <see cref="BMSWorkingBeatmap"/> → push <see cref="BMSPlayerLoader"/>。
    /// 4. <c>ControlGlobalMusic</c> 关闭，自接 <see cref="BmsChartPreviewPlayer"/>：用键音重建预览，
    ///    BMS 资源不进 Realm 文件存储所以走 <see cref="BMSWorkingBeatmap"/> 自带的外部目录解析。
    /// 5. footer 多一颗"刷新曲库"，触发 <c>BMSBeatmapManager.ScanLibraryAsync</c> + Synchronize。
    /// </summary>
    public partial class BmsSoloSongSelect : SoloSongSelect
    {
        private BMSBeatmapManager beatmapManager = null!;
        private BmsChartPreviewPlayer previewPlayer = null!;
        private BMSRulesetConfigManager? bmsConfig;
        private RulesetInfo bmsRulesetInfo = null!;

        // Lamp template wiring: scheme picks lamp-from-context rules, store keeps the best lamp per
        // beatmap, and the IPanelAccentColourProvider bridge feeds those colours into osu.Game's
        // panel accent strip. All three are [Cached] below so child UI (PanelBeatmap and any future
        // lamp HUD widgets) can [Resolved] them. Swap schemes here later — nothing else needs to change.
        // If osu.Game panels omit IPanelAccentColourProvider resolution, they use [Resolved(canBeNull: true)]
        // and fall back to star colours; BMS gameplay and this screen still run — lamp strip is optional UI only.
        [Cached(typeof(IBmsLampScheme))]
        private readonly IBmsLampScheme lampScheme = new BeatorajaLampScheme();

        [Cached]
        private readonly BmsLampStore lampStore;

        [Cached(typeof(IPanelAccentColourProvider))]
        private readonly BmsLampAccentColourProvider lampAccentColourProvider;

        // Backed by a private SQLite file under the BMS cache dir. Attached in BDL once we have
        // access to the resolved Storage. osu.Game's Realm is intentionally untouched — that
        // would force a schema-version bump and break clients without the BMS ruleset installed.
        private BmsLampSqliteRepository? lampRepository;
        private CancellationTokenSource? screenWorkCts;

        // Snapshot of the global MusicController state at entry; restored on exit so the main-menu music
        // resumes naturally after the user backs out of song select.
        private bool capturedMusicControllerState;
        private bool savedAllowTrackControl;

        [Resolved]
        private AudioManager audioManager { get; set; } = null!;

        [Resolved]
        private IRenderer renderer { get; set; } = null!;

        [Resolved]
        private Storage storage { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private MusicController? musicController { get; set; }

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notifications { get; set; }

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private SkinManager? skinManager { get; set; }

        private bool redirectedToDefaultScreen;

        internal bool AllowDefaultRedirect { get; }

        public BmsSoloSongSelect(bool allowDefaultRedirect = true)
        {
            AllowDefaultRedirect = allowDefaultRedirect;
            lampStore = new BmsLampStore(lampScheme);
            lampAccentColourProvider = new BmsLampAccentColourProvider(lampStore);

            // BMS audio is not stored in osu's RealmFileStore. Disable SongSelect's standard MusicController
            // preview loop and drive previews through BmsChartPreviewPlayer instead, which knows how to read
            // BMS folders + key-sound samples directly.
            ControlGlobalMusic = false;
        }

        [BackgroundDependencyLoader]
        private void load(IRulesetConfigCache configCache)
        {
            var bmsRuleset = new BMSRuleset();
            bmsRulesetInfo = bmsRuleset.RulesetInfo;
            var config = configCache.GetConfigFor(bmsRuleset);

            if (config is BMSRulesetConfigManager loadedConfig)
            {
                bmsConfig = loadedConfig;
                bmsConfig.ApplyResolvedLibraryPaths(beatmapManager = BMSBeatmapManager.GetShared(storage));
            }
            else
            {
                beatmapManager = BMSBeatmapManager.GetShared(storage);
            }

            // Lamp DB lives under EzBMS next to the chart index. Repository init is internally try/catch so
            // a corrupt sqlite file degrades to "no lamps" rather than blocking song-select from opening.
            string lampDbPath = BmsStoragePaths.GetLampDatabasePath(storage);
            lampRepository = new BmsLampSqliteRepository(lampDbPath);
            lampStore.AttachRepository(lampRepository);

            // BDL runs on the load thread, NOT the update thread. We deliberately don't mutate any global
            // Bindable here (Ruleset / Beatmap / etc) — doing so would synchronously invoke ValueChanged
            // subscribers whose update paths may transform Loaded drawables, throwing
            // InvalidThreadForMutationException. All such mutations are deferred to LoadComplete.
            AddInternal(previewPlayer = new BmsChartPreviewPlayer
            {
                EnabledBindable = { Value = true },
            });
        }

        protected override void LoadComplete()
        {
            // Ruleset must be BMS before base.LoadComplete builds the carousel; externally hosted sets return false
            // from AllowGameplayWithRuleset for non-BMS rulesets and would be filtered out entirely.
            Ruleset.Value = bmsRulesetInfo;

            syncConfiguredPaths();

            // Sync before base.LoadComplete so the carousel binds to up-to-date Realm rows (stable beatmap IDs).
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

            FilterControl.KeyModeFilterOverride = BmsSongSelectModeFilter.CreateOverride(
                bmsConfig?.GetBindable<string>(BMSRulesetSetting.SongSelectModeFilter));

            base.LoadComplete();

            SetExternalPreviewPlaybackSource(previewPlayer);

            ensureBeatmapInfoExistsInRealm();
            Scheduler.AddOnce(requestCarouselCriteriaRefresh);
            ensureBackbeatLibrarySynced();

            Beatmap.BindValueChanged(_ => updatePreview(), true);
            Ruleset.BindValueChanged(onRulesetChanged);
        }

        /// <summary>
        /// Rebind the global working beatmap to a Realm-backed instance when the current selection's
        /// <see cref="BeatmapInfo.ID"/> is missing (stale carousel item after catalog re-sync).
        /// </summary>
        private void ensureBeatmapInfoExistsInRealm()
        {
            var info = Beatmap.Value?.BeatmapInfo;

            if (info == null || info.Ruleset.ShortName != "bms")
                return;

            bool exists = realm.Run(r => r.Find<BeatmapInfo>(info.ID) != null);

            if (exists)
                return;

            if (beatmapManager.TryGetSourceReference(info.ID, out BMSSourceReference sourceRef))
            {
                string expectedRelative = BMSOsuLibrarySynchronizer.ComputeRelativeChartFilename(sourceRef.ChartPath, sourceRef.FolderPath);
                string fileNameOnly = Path.GetFileName(sourceRef.ChartPath);

                var replacement = realm.Run(r => r.All<BeatmapInfo>().AsEnumerable()
                                                  .FirstOrDefault(b => string.Equals(b.Ruleset.ShortName, "bms", StringComparison.Ordinal)
                                                                       && (BackbeatVirtualLibrary.IsBackbeatBeatmap(b)
                                                                           || (b.BeatmapSet != null && b.BeatmapSet.IsExternallyHosted
                                                                                                    && (string.Equals(b.Path, expectedRelative, StringComparison.OrdinalIgnoreCase)
                                                                                                        || string.Equals(b.Path, fileNameOnly, StringComparison.OrdinalIgnoreCase)
                                                                                                        || string.Equals(b.MD5Hash, sourceRef.Md5Hash, StringComparison.OrdinalIgnoreCase))))));

                if (replacement != null)
                    Beatmap.Value = beatmaps.GetWorkingBeatmap(replacement, true);
            }
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);
            suspendGlobalMusicController();

            var defaultMode = bmsConfig?.Get<BmsDefaultSongSelect>(BMSRulesetSetting.DefaultSongSelect) ?? BmsDefaultSongSelect.Solo;
            var redirectScreen = TryResolveDefaultRedirectScreen(AllowDefaultRedirect, defaultMode, skinManager?.CurrentSkin.Value, bmsRulesetInfo);

            if (redirectScreen != null)
            {
                redirectedToDefaultScreen = true;
                Schedule(() =>
                {
                    if (this.IsCurrentScreen())
                        this.Push(redirectScreen);
                });
                return;
            }

            if (!beatmapManager.HasIndexedCharts)
            {
                notifications?.Post(new SimpleNotification
                {
                    Text = BmsStrings.SONG_SELECT_EMPTY_INDEX,
                    Icon = FontAwesome.Solid.InfoCircle,
                });
            }
        }

        internal static OsuScreen? TryResolveDefaultRedirectScreen(bool allowDefaultRedirect, BmsDefaultSongSelect defaultMode, Skin? currentSkin, RulesetInfo? ruleset)
        {
            if (!allowDefaultRedirect)
                return null;

            return defaultMode switch
            {
                BmsDefaultSongSelect.Dedicated => new BmsDedicatedSongSelect(),
                BmsDefaultSongSelect.ScriptSkin => IScriptedSongSelectSkin.TryCreateScreen(currentSkin, ruleset),
                _ => null,
            };
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            if (redirectedToDefaultScreen)
            {
                redirectedToDefaultScreen = false;
                if (this.GetParentScreen() is SoloSongSelect parent && parent.GetType() == typeof(SoloSongSelect))
                    parent.ValidForResume = false;
                Schedule(() =>
                {
                    if (this.IsCurrentScreen())
                        this.Exit();
                });
                return;
            }

            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();

            // ManiaCompatibility gameplay pushes ManiaConvertedWorkingBeatmap into the global Beatmap bindable and
            // switches Ruleset to mania. Song select HUD (EzHUDRadarPanel, difficulty cache, …) may call
            // GetPlayableBeatmap from background threads on that shared wrapper → concurrent ApplyDefaults on the
            // same ManiaBeatmap → InvalidOperationException ("Collection was modified") or lifetime manager NRE.
            // Restore Realm-backed WorkingBeatmap + BMS ruleset before base.OnResuming runs ensureGlobalBeatmapValid /
            // external radar tasks.
            restoreBmsSelectionStateAfterGameplay();

            base.OnResuming(e);
            suspendGlobalMusicController();
            Scheduler.AddOnce(updatePreview);
        }

        /// <summary>
        /// After returning from <see cref="BMSPlayerLoader"/> / Player, global Beatmap may still reference
        /// <see cref="ManiaConvertedWorkingBeatmap"/> or <see cref="BMSWorkingBeatmap"/>; Ruleset may still be mania.
        /// Reset so SongSelect and overlays always see the standard library working beatmap for the selected chart.
        /// </summary>
        private void restoreBmsSelectionStateAfterGameplay()
        {
            Ruleset.Value = bmsRulesetInfo;

            var info = Beatmap.Value?.BeatmapInfo;
            if (info == null)
                return;

            Beatmap.Value = beatmaps.GetWorkingBeatmap(info, true);
        }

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

        protected override void OnStart()
        {
            var beatmapInfo = Beatmap.Value?.BeatmapInfo;

            if (beatmapInfo == null || beatmapInfo.Ruleset.ShortName != "bms")
            {
                notifications?.Post(new SimpleNotification
                {
                    Text = BmsStrings.SONG_SELECT_SELECT_CHART_FIRST,
                    Icon = FontAwesome.Solid.ExclamationTriangle,
                });
                return;
            }

            previewPlayer.StopPreview();
            cancelBackgroundWork();
            BmsSongSelectPlayHelper.TryLaunchFromBeatmapInfo(this, beatmapInfo, beatmapManager, audioManager, renderer, musicController, notifications);
        }

        public override IReadOnlyList<ScreenFooterButton> CreateFooterButtons()
        {
            // Strip osu/Ez2-only buttons that don't apply to BMS:
            // - FooterButtonEzExport: exports beatmaps as .osz, but BMS charts aren't packaged into osu's Realm files.
            // - FooterButtonEzPreView: opens an osu-format chart preview overlay; BMS uses BmsChartPreviewPlayer instead.
            var buttons = base.CreateFooterButtons()
                              .Where(button => button is not FooterButtonEzExport && button is not FooterButtonEzPreView)
                              .ToList();

            buttons.Add(new ScreenFooterButton
            {
                IconText = BmsStrings.SONG_SELECT_REFRESH_LIBRARY,
                TooltipText = BmsStrings.SONG_SELECT_REFRESH_LIBRARY_TOOLTIP,
                Action = refreshLibrary,
            });

            return buttons;
        }

        private void onRulesetChanged(ValueChangedEvent<RulesetInfo> e)
        {
            if (!this.IsCurrentScreen())
                return;

            if (string.Equals(e.NewValue.ShortName, "bms", StringComparison.OrdinalIgnoreCase))
                return;

            // External ruleset switch (e.g. via toolbar): exit out of BMS selection cleanly.
            this.Exit();
        }

        public override bool OnBackButton()
        {
            // Ruleset routing pushes this screen above a regular SoloSongSelect. Back should leave the selection flow entirely,
            // while switching to another ruleset still allows the regular screen to resume.
            if (this.GetParentScreen() is SoloSongSelect parent && parent.GetType() == typeof(SoloSongSelect))
                parent.ValidForResume = false;

            return base.OnBackButton();
        }

        private void updatePreview()
        {
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();

            if (!this.IsCurrentScreen())
                return;

            if (BmsAnalyticsScanService.IsRunning)
                return;

            var info = Beatmap.Value?.BeatmapInfo;

            if (info == null || info.Ruleset.ShortName != "bms")
                return;

            if (!tryResolveBmsSource(info, out string chartPath, out var chartCache, out var provider))
                return;

            try
            {
                var bmsWorking = new BMSWorkingBeatmap(chartPath, audioManager, renderer, chartCache, provider != null ? info.Detach() : null, provider, null);

                int previewTime = chartCache?.PreviewTime ?? -1;
                previewPlayer.OverridePreviewStartTime = previewTime >= 0 ? previewTime : 0;
                if (previewPlayer.StartPreview(bmsWorking))
                    musicController?.SetPreviewPlaybackSource(previewPlayer);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] preview start failed");
            }
        }

        private void clearPreviewPlaybackSource()
        {
            if (musicController is { } music && ReferenceEquals(music.PreviewPlaybackSource, previewPlayer))
                music.SetPreviewPlaybackSource(null);
        }

        private bool tryResolveBmsSource(BeatmapInfo info, out string chartPath, out BMSChartCache? chartCache, out IBmsChartResourceProvider? provider) =>
            BmsSongSelectPlayHelper.TryResolveSource(beatmapManager, info, out chartPath, out chartCache, out provider);

        private void syncConfiguredPaths() => bmsConfig?.ApplyResolvedLibraryPaths(beatmapManager);

        private void ensureBackbeatLibrarySynced()
        {
            if (bmsConfig == null || !bmsConfig.Get<bool>(BMSRulesetSetting.BackbeatLibraryEnabled))
                return;

            _ = Task.Run(async () =>
            {
                try
                {
                    var result = await BmsBackbeatLibrarySynchronizer.SynchronizeAsync(
                        storage,
                        realm,
                        bmsRulesetInfo,
                        BackbeatContentService.INSTANCE,
                        force: false,
                        CancellationToken.None).ConfigureAwait(false);

                    if (!result.Changed)
                        return;

                    Schedule(() =>
                    {
                        if (!this.IsCurrentScreen())
                            return;

                        ensureBeatmapInfoExistsInRealm();
                        requestCarouselCriteriaRefresh();
                    });
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "[BMS] Backbeat auto sync failed");
                }
            });
        }

        /// <summary>
        /// Re-run carousel filtering after Realm catalog changes without adding APIs to <see cref="FilterControl"/>.
        /// </summary>
        private void requestCarouselCriteriaRefresh()
        {
            const string sentinel = "\u200b";
            FilterControl.Search(sentinel);
            FilterControl.Search(string.Empty);
        }

        private void refreshLibrary()
        {
            syncConfiguredPaths();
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

                    ensureBeatmapInfoExistsInRealm();
                    requestCarouselCriteriaRefresh();
                },
                screenWorkCts.Token);
        }

        private void cancelBackgroundWork()
        {
            screenWorkCts?.Cancel();
            beatmapManager.CancelScan();
            BmsLibraryOperationGate.Shared.CancelCurrent();
        }

        private void suspendGlobalMusicController()
        {
            if (musicController == null)
                return;

            if (!capturedMusicControllerState)
            {
                savedAllowTrackControl = musicController.AllowTrackControl.Value;
                capturedMusicControllerState = true;
            }

            // Stop without flipping UserPauseRequested — we want main-menu auto-resume after exit.
            musicController.ResetTrackAdjustments();
            musicController.Stop();
            musicController.SetPreviewPlaybackSource(null);
            musicController.AllowTrackControl.Value = false;
        }

        private void restoreGlobalMusicController()
        {
            if (musicController == null || !capturedMusicControllerState)
                return;

            musicController.AllowTrackControl.Value = savedAllowTrackControl;
            capturedMusicControllerState = false;
        }
    }
}

