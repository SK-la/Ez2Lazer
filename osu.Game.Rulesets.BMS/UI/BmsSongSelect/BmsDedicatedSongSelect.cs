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
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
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
            typeof(EzHUDNpsProgress),
            typeof(EzHUDSpritePlus),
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
        private readonly Bindable<BmsLibrarySource> activeLibrarySource = new Bindable<BmsLibrarySource>(BmsLibrarySource.Local);
        private long sourceGeneration;
        private readonly Lock backbeatSyncLock = new Lock();
        private CancellationTokenSource? backbeatSyncCts;
        private Task? backbeatSyncTask;
        private bool backbeatSyncForced;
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
                activeLibrarySource.BindTo(bmsConfig.GetBindable<BmsLibrarySource>(BMSRulesetSetting.ActiveLibrarySource));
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
                        Origin = Anchor.TopLeft,
                        RelativeSizeAxes = Axes.X,
                        // Fill the space between the horizontal centre and the top-right song header.
                        Width = BmsSongSelectShell.SEARCH_WIDTH,
                        Height = BmsSongSelectShell.SEARCH_HEIGHT,
                        Position = Vector2.Zero,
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

            navigator.SwitchLibrarySourceRequested += switchLibrarySource;
            shell.RequestPlay += tryStartSelectedChart;
            shell.FilterSourceSelectionChanged += followFilterSourceSelection;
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
            hostFilterPopupAboveHud();
        }

        // HUD regions are drawn after the shell, so the popups must live on the screen root.
        private void hostFilterPopupAboveHud()
        {
            if (InternalChild is not Container root)
                return;

            hostPopupAboveHud(root, shell.FilterPopup, shell.DetachFilterPopup);
            hostPopupAboveHud(root, shell.TablePopup, shell.DetachTablePopup);
        }

        private static void hostPopupAboveHud(Container root, Drawable popup, Action detachFromShell)
        {
            if (ReferenceEquals(popup.Parent, root))
            {
                if (ReferenceEquals(root.Children.LastOrDefault(), popup))
                    return;

                root.Remove(popup, false);
                root.Add(popup);
                return;
            }

            detachFromShell();
            root.Add(popup);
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

                hostFilterPopupAboveHud();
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

            // Background artwork is first so that every interactive panel is drawn above it.
            // The artwork is an optional user resource; the sprite stays empty when it is not installed.
            SongSelectHudContainer.Add(new EzHUDSpritePlus
            {
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
                Position = new Vector2(140, 0),
                Scale = new Vector2(0.5f),
                ModifyPath = { Value = "Tachie" },
                SpriteName = { Value = "両島原線_105571232_p0" },
                Blend = { Value = EzHUDSpritePlus.BlendMode.Mixture },
            });

            foreach (var (componentType, region, _) in allRegions())
            {
                detachRegion(region);

                // The leaderboard is not part of the default layout, but can still be added in the HUD editor.
                if (componentType == typeof(BmsScoreLeaderboardHudComponent))
                    continue;

                var component = (ISerialisableDrawable)Activator.CreateInstance(componentType)!;
                SongSelectHudContainer.Add(component);
            }

            SongSelectHudContainer.Add(new EzHUDBeatmapTitleWedge
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Position = new Vector2(BmsSongSelectShell.TITLE_WEDGE_X, BmsSongSelectShell.TITLE_WEDGE_TOP_Y),
                Size = new Vector2(BmsSongSelectShell.TITLE_WEDGE_WIDTH, BmsSongSelectShell.TITLE_WEDGE_HEIGHT),
            });

            SongSelectHudContainer.Add(new EzHUDNpsProgress
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Position = new Vector2(BmsSongSelectShell.TITLE_WEDGE_X, BmsSongSelectShell.NPS_TOP_Y),
                Size = new Vector2(400, 100),
                Scale = new Vector2(BmsSongSelectShell.NPS_SCALE),
                GraphType = { Value = EzNpsGraphType.Bars },
                UseRelativeSize = { Value = false },
            });

            SongSelectHudContainer.Add(new EzHUDChartPreview
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                Position = new Vector2(BmsSongSelectShell.CHART_PREVIEW_X, -BmsSongSelectShell.CONTENT_BOTTOM_OFFSET),
                Size = new Vector2(BmsSongSelectShell.CHART_PREVIEW_WIDTH, BmsSongSelectShell.CHART_PREVIEW_HEIGHT),
                PreviewMode = { Value = EzHudChartPreviewMode.FullMap },
                Density = { Value = 1f },
                BackgroundOpacity = { Value = 0.75f },
            });

            SongSelectHudContainer.Add(new EzHUDRadarPanel
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Position = new Vector2(BmsSongSelectShell.RADAR_CENTRE_OFFSET_X, BmsSongSelectShell.ANALYSIS_CENTRE_OFFSET_Y),
                Scale = new Vector2(BmsSongSelectShell.RADAR_SCALE),
                RadarDisplayMode = { Value = EzRadarDisplayMode.KeyPattern },
            });

            ((BmsDedicatedHudLayoutContainer)SongSelectHudContainer).TrackDefaultLayout();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // 与 BmsSoloSongSelect 一样，在 LoadComplete（更新线程）切换全局规则集，避免加载线程修改全局 Bindable。
            // 此时尚未监听规则集变化，切到 BMS 不会触发退出。
            ensureBmsRuleset();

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
            backbeatEnabled.BindValueChanged(_ => onBackbeatEnabledChanged());
            activeLibrarySource.BindValueChanged(_ => rebuildNavigator(preserveLocation: false));
        }

        private void switchLibrarySource(BmsLibrarySource target)
        {
            if (activeLibrarySource.Value == target)
                return;

            activeLibrarySource.Value = target;
        }

        // The filter popup's source selection also chooses the library pool.
        // Selecting Backbeat opens the Backbeat pool. Selecting a local source, or clearing Backbeat, returns to the local pool.
        // Select-all and clearing every source leave the current pool unchanged.
        private void followFilterSourceSelection(BmsChartSourceKind? changedSource)
        {
            if (changedSource == null)
                return;

            var sources = barContext.ClassificationFilter.Sources;
            bool selected = sources.Contains(changedSource.Value);
            BmsLibrarySource? target = null;

            if (changedSource == BmsChartSourceKind.Backbeat)
                target = selected ? BmsLibrarySource.Backbeat : BmsLibrarySource.Local;
            else if (selected)
                target = BmsLibrarySource.Local;
            else if (!sources.Contains(BmsChartSourceKind.Bms)
                     && !sources.Contains(BmsChartSourceKind.Bmson)
                     && !sources.Contains(BmsChartSourceKind.Course)
                     && sources.Contains(BmsChartSourceKind.Backbeat))
                target = BmsLibrarySource.Backbeat;

            if (target == null || activeLibrarySource.Value == target.Value)
                return;

            classificationFilterToRestore = barContext.ClassificationFilter.Clone();
            switchLibrarySource(target.Value);
            classificationFilterToRestore = null;
        }

        private BmsClassificationFilter? classificationFilterToRestore;

        // Rebuilds the bar context and navigator for the active library source.
        // Switching sources always resets location, cursors, filters, search history, and discards in-flight work.
        private void rebuildNavigator(bool preserveLocation)
        {
            Interlocked.Increment(ref sourceGeneration);
            cancelBackgroundWork();
            previewPlayer.StopPreview();
            clearPreviewPlaybackSource();

            var previousLocation = preserveLocation ? navigator.CaptureLocation() : null;
            navigator.Changed -= onSelectionChanged;
            navigator.SwitchLibrarySourceRequested -= switchLibrarySource;
            rebuildBarContext();

            if (classificationFilterToRestore != null)
            {
                barContext.ClassificationFilter.CopyFrom(classificationFilterToRestore);
                classificationFilterToRestore = null;
            }

            navigator = new BmsSongSelectNavigator(barContext, new BmsDifficultyTableRegistry(tableStore));
            navigator.Changed += onSelectionChanged;
            navigator.SwitchLibrarySourceRequested += switchLibrarySource;
            shell.Rebind(navigator, barContext);

            if (previousLocation != null)
                navigator.RestoreLocation(previousLocation);
            else
                navigator.Reset();

            ensureBackbeatLibrarySynced();
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);
            ensureBmsRuleset();
            stopGlobalMusic();
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            // 游玩期间本屏处于挂起状态，期间的规则集变化不会让本屏退出；恢复前先回到 BMS，
            // 否则 HUD 会在非 BMS 规则集下继续工作。工具栏在加载器和游玩界面中禁止切换规则集，
            // 所以这里不会撤销用户主动切走规则集的操作。
            ensureBmsRuleset();
            base.OnResuming(e);
            clearPreviewPlaybackSource();
            stopGlobalMusic();
            onSelectionChanged();
        }

        /// <summary>
        /// 专用选歌只在全局规则集为 BMS 时工作；从设置等入口进入时全局规则集可能仍是其他规则集。
        /// 已经是 BMS（含原生 BMS）时不做修改。
        /// </summary>
        private void ensureBmsRuleset()
        {
            if (string.Equals(Ruleset.Value.ShortName, BMSRuleset.SHORT_NAME, StringComparison.OrdinalIgnoreCase))
                return;

            Ruleset.Value = bmsRulesetInfo;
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

            if (e.Key == Key.Escape && shell.FilterPopupVisible)
            {
                shell.HideFilterPanel();
                return true;
            }

            if (e.Key == Key.Escape && shell.TablePopupVisible)
            {
                shell.HideTablePanelOrPrompt();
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
            if (e.Action == GlobalAction.Back)
            {
                if (shell.FilterPopupVisible)
                {
                    shell.HideFilterPanel();
                    return true;
                }

                if (shell.TablePopupVisible)
                {
                    shell.HideTablePanelOrPrompt();
                    return true;
                }
            }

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

            if (!barContext.ActiveSource.TryResolvePlayback(
                    song,
                    realm,
                    bmsRulesetInfo,
                    out BeatmapInfo? beatmapInfo,
                    out string chartPath,
                    out BMSChartCache? chartCache,
                    out IBmsChartResourceProvider? resourceProvider))
            {
                notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_SOURCE_FILE_NOT_FOUND });
                return;
            }

            BmsSongSelectPlayHelper.TryLaunchFromChart(this, chartPath, chartCache, beatmapInfo, audioManager, renderer, musicController, notifications, resourceProvider);
        }

        private BMSWorkingBeatmap? createWorkingBeatmap(BmsSongBar song, out int previewTime)
        {
            previewTime = -1;

            if (!barContext.ActiveSource.TryResolvePlayback(
                    song,
                    realm,
                    bmsRulesetInfo,
                    out BeatmapInfo? beatmapInfo,
                    out string chartPath,
                    out BMSChartCache? chartCache,
                    out IBmsChartResourceProvider? resourceProvider))
                return null;

            previewTime = chartCache?.PreviewTime ?? -1;
            return new BMSWorkingBeatmap(chartPath, audioManager, renderer, chartCache, beatmapInfo, resourceProvider, null);
        }

        internal static bool ShouldRebuildForBackbeatEnabledChange(BmsLibrarySource activeSource)
            => activeSource == BmsLibrarySource.Backbeat;

        internal static bool ShouldRebuildUnavailableBackbeatOnRefresh(BmsLibrarySource activeSource, bool activeSourceAvailable)
            => activeSource == BmsLibrarySource.Backbeat && !activeSourceAvailable;

        /// <summary>
        /// A running, uncancelled sync already satisfies a non-forced request, and a running forced sync satisfies a forced one.
        /// A forced request still follows a running automatic sync, which the synchronizer serializes.
        /// </summary>
        internal static bool ShouldSkipBackbeatSyncRequest(bool syncRunning, bool syncCancelled, bool runningSyncForced, bool requestedForce)
            => syncRunning && !syncCancelled && (!requestedForce || runningSyncForced);

        // The Backbeat enabled setting only affects the Backbeat source; rebuilding under Local would cancel an in-flight local refresh.
        private void onBackbeatEnabledChanged()
        {
            if (ShouldRebuildForBackbeatEnabledChange(activeLibrarySource.Value))
                rebuildNavigator(preserveLocation: false);
        }

        private void ensureBackbeatLibrarySynced(bool force = false)
        {
            if (barContext.LibrarySourceKind != BmsLibrarySource.Backbeat || !barContext.ActiveSource.IsAvailable || barContext.BackbeatContentSource == null)
                return;

            BmsBarContext context = barContext;
            long generation = Interlocked.Read(ref sourceGeneration);
            CancellationToken token;

            lock (backbeatSyncLock)
            {
                // Repeated refreshes must not queue parallel forced rebuilds of the same index.
                if (ShouldSkipBackbeatSyncRequest(backbeatSyncTask is { IsCompleted: false }, backbeatSyncCts is { IsCancellationRequested: true }, backbeatSyncForced, force))
                    return;

                if (backbeatSyncCts == null || backbeatSyncCts.IsCancellationRequested)
                {
                    backbeatSyncCts = new CancellationTokenSource();
                }

                token = backbeatSyncCts.Token;
                backbeatSyncForced = force;
                backbeatSyncTask = Task.Run(() => runBackbeatSyncAsync(context, generation, force, token), token);
            }
        }

        private async Task runBackbeatSyncAsync(BmsBarContext context, long generation, bool force, CancellationToken token)
        {
            try
            {
                await BmsBackbeatLibrarySynchronizer.SynchronizeAsync(
                    storage,
                    realm,
                    bmsRulesetInfo,
                    BackbeatContentService.INSTANCE,
                    force: force,
                    token).ConfigureAwait(false);

                if (generation != Interlocked.Read(ref sourceGeneration))
                    return;

                context.BuildBackbeatHashIndex();

                Schedule(() =>
                {
                    if (!this.IsCurrentScreen() || context != barContext || generation != Interlocked.Read(ref sourceGeneration))
                        return;

                    navigator.RefreshOpenBackbeatSource();
                    navigator.RefreshOpenTableLevel();
                });
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Source switch, exit, or disposal cancelled this sync.
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] Backbeat auto sync failed");
            }
        }

        private void refreshLibrary()
        {
            if (activeLibrarySource.Value == BmsLibrarySource.Backbeat)
            {
                // Availability is evaluated when the context is built; rebuild so a reader that became available is picked up.
                if (ShouldRebuildUnavailableBackbeatOnRefresh(activeLibrarySource.Value, barContext.ActiveSource.IsAvailable))
                    rebuildNavigator(preserveLocation: false);

                ensureBackbeatLibrarySynced(force: true);
                return;
            }

            syncConfiguredPaths();
            screenWorkCts?.Cancel();
            screenWorkCts?.Dispose();
            screenWorkCts = new CancellationTokenSource();
            long generation = Interlocked.Read(ref sourceGeneration);

            BmsSongSelectLibraryOperations.RunLibraryRefresh(
                Scheduler,
                beatmapManager,
                storage,
                realm,
                bmsRulesetInfo,
                notifications,
                operationId =>
                {
                    if (!this.IsCurrentScreen() || generation != Interlocked.Read(ref sourceGeneration))
                        return;

                    var previousLocation = navigator.CaptureLocation();
                    navigator.Changed -= onSelectionChanged;
                    navigator.SwitchLibrarySourceRequested -= switchLibrarySource;
                    rebuildBarContext();
                    tableStore.Invalidate();
                    navigator = new BmsSongSelectNavigator(barContext, new BmsDifficultyTableRegistry(tableStore));
                    navigator.Changed += onSelectionChanged;
                    navigator.SwitchLibrarySourceRequested += switchLibrarySource;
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
            backbeatSyncCts?.Cancel();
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
            var sqlQuery = new BmsSqlSongQuery(filterPath, beatmapManager);
            var analytics = analyticsRepository ?? new BmsAnalyticsSqliteRepository(BmsStoragePaths.GetAnalyticsDatabasePath(storage));

            if (activeLibrarySource.Value == BmsLibrarySource.Backbeat)
            {
                bool enabled = bmsConfig?.Get<bool>(BMSRulesetSetting.BackbeatLibraryEnabled) == true;
                string? unavailableReason = null;

                if (enabled && !BackbeatContentService.INSTANCE.TryGetReader(out _, out string? readerError))
                    unavailableReason = readerError;

                var backbeatIndex = new BmsBackbeatIndexRepository(BmsStoragePaths.GetBackbeatIndexDatabasePath(storage));
                var backbeatSource = new BmsBackbeatLibrarySource(
                    beatmapManager,
                    backbeatIndex,
                    enabled ? BackbeatContentService.INSTANCE : null,
                    enabled,
                    unavailableReason);

                barContext = new BmsBarContext
                {
                    BeatmapManager = beatmapManager,
                    FolderTree = folderTree,
                    SqlQuery = sqlQuery,
                    FilterDatabasePath = filterPath,
                    Analytics = analytics,
                    LampStore = lampStore,
                    Realm = realm,
                    BackbeatIndexRepository = backbeatSource.IsAvailable ? backbeatIndex : null,
                    BackbeatContentSource = backbeatSource.IsAvailable ? BackbeatContentService.INSTANCE : null,
                    BackbeatKeyCountLookup = backbeatSource.IsAvailable ? getBackbeatKeyCounts : null,
                    ActiveSource = backbeatSource,
                    TableStore = tableStore,
                    TableGroupingPath = BmsStoragePaths.GetTableGroupingPath(storage),
                };
                barContext.TableGrouping.Load(barContext.TableGroupingPath);
                return;
            }

            var localSource = new BmsLocalLibrarySource(beatmapManager, folderTree, sqlQuery);
            barContext = new BmsBarContext
            {
                BeatmapManager = beatmapManager,
                FolderTree = folderTree,
                SqlQuery = sqlQuery,
                FilterDatabasePath = filterPath,
                Analytics = analytics,
                LampStore = lampStore,
                Realm = realm,
                BackbeatIndexRepository = null,
                BackbeatContentSource = null,
                BackbeatKeyCountLookup = null,
                ActiveSource = localSource,
                TableStore = tableStore,
                TableGroupingPath = BmsStoragePaths.GetTableGroupingPath(storage),
            };
            barContext.TableGrouping.Load(barContext.TableGroupingPath);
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
