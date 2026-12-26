// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Overlays;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Notifications;
using osu.Game.Overlays.Volume;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Mods;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;
using osu.Game.Rulesets.BMS.UI.SongSelect;
using osu.Game.Rulesets.Filter;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Backgrounds;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;
using osu.Game.Screens.Select;
using osu.Game.Screens.Select.Filter;
using osu.Game.Skinning;
using osu.Game.Users;
using osuTK.Graphics;
using osuTK.Input;
using Bar = osu.Game.Rulesets.BMS.UI.CarouselSongSelect.BmsNavigationCarousel.Bar;
using SoloScreen = osu.Game.Screens.Select.SongSelect;

namespace osu.Game.Rulesets.BMS.UI.CarouselSongSelect
{
    internal sealed partial class BmsCarouselSongSelectScreen : ScreenWithBeatmapBackground, ISongSelect
    {
        private const double fade_duration = 300;
        private readonly RulesetInfo bmsRuleset = new BMSRuleset().RulesetInfo;
        private readonly Bindable<IReadOnlyList<Mod>> selectedMods = new Bindable<IReadOnlyList<Mod>>(Array.Empty<Mod>());
        private readonly Bindable<BeatmapSetInfo?> scopedBeatmapSet = new Bindable<BeatmapSetInfo?>();
        private readonly Bar library = new Bar(0, "曲库");
        private readonly Bar backbeat = new Bar(1, "Backbeat 曲库");
        private Bar tablesBar = new Bar(2, "难度表");
        private Bar collectionsBar = new Bar(3, "收藏夹");
        private readonly List<TableNode> tables = new List<TableNode>();
        private TableNode? expandedTable;
        private readonly List<(Bar Bar, Guid Id)> collections = new List<(Bar, Guid)>();
        private IReadOnlyList<BeatmapInfo> initialBackbeatCharts = Array.Empty<BeatmapInfo>();
        private Bar? expanded;
        private Bar? activeSource;
        private SourceCriteria? sourceCriteria;
        private TableLevelNode? activeTableLevel;
        private IReadOnlyList<Mod>? previousMods;
        private RulesetInfo? previousRuleset;
        private WorkingBeatmap? previousBeatmap;
        private bool activatingChart;
        private ScheduledDelegate? filterTask;
        private ScheduledDelegate? selectionTask;
        private bool useResultsV2;
        private float lastWideBonus = float.NaN;
        private Sample? errorSample;
        private bool backbeatEnabled;
        private bool useEzBackground;
        private bool backgroundReady;
        private bool pendingRandom;
        private bool waitingForSourceResults;

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Cached(typeof(IBindable<SoloScreen.BeatmapSetLookupResult?>))]
        private readonly Bindable<SoloScreen.BeatmapSetLookupResult?> onlineLookup = new Bindable<SoloScreen.BeatmapSetLookupResult?>(SoloScreen.BeatmapSetLookupResult.Completed(null));

        [Cached(typeof(IBmsLampScheme))]
        private readonly IBmsLampScheme lampScheme = new BeatorajaLampScheme();

        [Cached]
        private readonly BmsLampStore lampStore;

        [Cached(typeof(IPanelAccentColourProvider))]
        private readonly BmsLampAccentColourProvider lampColours;

        [Resolved]
        private Storage storage { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private AudioManager audio { get; set; } = null!;

        [Resolved]
        private IRenderer renderer { get; set; } = null!;

        [Resolved]
        private MusicController music { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notifications { get; set; }

        [Resolved(canBeNull: true)]
        private IDialogOverlay? dialogs { get; set; }

        [Resolved(canBeNull: true)]
        private ManageCollectionsDialog? collectionsDialog { get; set; }

        [Resolved(canBeNull: true)]
        private EzLayoutLayer? globalLayout { get; set; }

        private BMSBeatmapManager libraryManager = null!;
        private BmsDifficultyTableStore tableStore = null!;
        private BmsChartPreviewPlayer preview = null!;
        private ChartCarousel carousel = null!;
        private BmsNavigationCarousel bars = null!;
        private BmsSoloFilterControl filter = null!;
        private GridContainer mainGrid = null!;
        private FillFlowContainer wedges = null!;
        private BeatmapTitleWedge title = null!;
        private BmsSoloDetailsArea details = null!;
        private NoResultsPlaceholder noResults = null!;
        private ModSelectOverlay modsOverlay = null!;
        private Container carouselViewport = null!;
        private IBindable<bool> backgroundBlur = null!;
        private IBindable<EzMaterialUiMode> materialMode = null!;
        private CancellationTokenSource? backbeatSync;

        protected override UserActivity InitialActivity => new UserActivity.ChoosingBeatmap();

        public override bool? AllowGlobalTrackControl => false;

        public BmsCarouselSongSelectScreen()
        {
            lampStore = new BmsLampStore(lampScheme);
            lampColours = new BmsLampAccentColourProvider(lampStore);
            FooterContent.Value = ScreenFooterContent.Argon(leftButtons: createFooterButtons);
        }

        [BackgroundDependencyLoader]
        private void load(IRulesetConfigCache configCache, OsuConfigManager config, Ez2ConfigManager ezConfig)
        {
            libraryManager = BMSBeatmapManager.GetShared(storage);
            if (configCache.GetConfigFor(new BMSRuleset()) is BMSRulesetConfigManager bmsConfig)
            {
                var paths = bmsConfig.GetLibraryPaths();
                libraryManager.SetRootPaths(paths.Count > 0 ? paths : libraryManager.GetIndexedRootPaths());
                BackbeatContentService.SetManualStoreDirectory(bmsConfig.Get<string>(BMSRulesetSetting.BackbeatStoreDirectory));
                backbeatEnabled = bmsConfig.Get<bool>(BMSRulesetSetting.BackbeatLibraryEnabled);
            }

            tableStore = new BmsDifficultyTableStore(storage);
            initialBackbeatCharts = readStandaloneBackbeat();
            lampStore.AttachRepository(new BmsLampSqliteRepository(BmsStoragePaths.GetLampDatabasePath(storage)));
            backgroundBlur = config.GetBindable<bool>(OsuSetting.SongSelectBackgroundBlur);
            useResultsV2 = config.Get<bool>(OsuSetting.UseResultsV2);
            materialMode = ezConfig.GetBindable<EzMaterialUiMode>(Ez2Setting.MaterialUiMode);
            useEzBackground = ezConfig.Get<bool>(Ez2Setting.SongSelectUseEzBackground);
            errorSample = audio.Samples.Get(@"UI/generic-error");

            carousel = new ChartCarousel
            {
                Alpha = 0,
                RelativeSizeAxes = Axes.Both,
                BleedBottom = ScreenFooter.HEIGHT + 5,
                RequestSelection = queueSelection,
                RequestRecommendedSelection = candidates => queueSelection(candidates.First()),
                RequestPresentBeatmap = play,
                NewItemsPresented = chartsPresented,
            };
            bars = new BmsNavigationCarousel
            {
                RelativeSizeAxes = Axes.Both,
                BleedBottom = ScreenFooter.HEIGHT + 5,
                OpenBar = activateBar,
            };

            var rightGradient = new Box
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0), Color4.Black.Opacity(0.5f)),
                RelativeSizeAxes = Axes.Both,
            };
            EzMaterialOverlayAlpha.BindHiddenWhenAcrylic(rightGradient, materialMode);

            // Solo's sheared two-column shell, without its context-menu container.
            AddRangeInternal(new Drawable[]
            {
                new EzDanBackgroundOverlay { Depth = 1 },
                new ScrollAdjustsVolume(),
                new PopoverContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Width = 0.6f,
                            Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.3f), Color4.Black.Opacity(0)),
                        },
                        mainGrid = new GridContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            Content = new[]
                            {
                                new Drawable[]
                                {
                                    new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Depth = float.MinValue,
                                        Shear = OsuGame.SHEAR,
                                        Padding = new MarginPadding { Top = -SoloScreen.CORNER_RADIUS_HIDE_OFFSET, Left = -SoloScreen.CORNER_RADIUS_HIDE_OFFSET },
                                        Child = wedges = new FillFlowContainer
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Direction = FillDirection.Vertical,
                                            Children = new Drawable[]
                                            {
                                                new ShearAligningWrapper(title = new BeatmapTitleWedge()),
                                                new InputBlockingContainer { RelativeSizeAxes = Axes.X, Height = 4 },
                                                new ShearAligningWrapper(details = new BmsSoloDetailsArea()),
                                            },
                                        },
                                    },
                                    Empty(),
                                    new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Children = new Drawable[]
                                        {
                                            rightGradient,
                                            carouselViewport = new Container
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Masking = true,
                                                Children = new Drawable[]
                                                {
                                                    bars,
                                                    carousel,
                                                    noResults = new NoResultsPlaceholder { RequestClearFilterText = () => filter.Query.Value = string.Empty },
                                                },
                                            },
                                            filter = new BmsSoloFilterControl
                                            {
                                                Anchor = Anchor.TopRight,
                                                Origin = Anchor.TopRight,
                                                RelativeSizeAxes = Axes.X,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
                new EzHudSkinnableContainer(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.SongSelect))
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                },
                new SongSelectTouchInputDetector(),
                new EzSongSelectScratchAxisHandler(this.IsCurrentScreen),
                preview = new BmsChartPreviewPlayer { EnabledBindable = { Value = true } },
                modsOverlay = new AutoOnlyModOverlay(),
            });

            if (globalLayout != null)
                AddInternal(new EzLayoutContainer(globalLayout.Store, EzLayoutFiles.SONG_SELECT, null) { Depth = -0.5f });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            filter.Query.BindValueChanged(_ => scheduleRefilter());
            filter.LaneCount.BindValueChanged(_ => scheduleRefilter());
            scopedBeatmapSet.BindValueChanged(_ => scheduleRefilter());
            Beatmap.BindValueChanged(_ => selectionChanged());
            backgroundBlur.BindValueChanged(_ => updateBackground());
            materialMode.BindValueChanged(_ => updateBackground());
            modsOverlay.State.BindValueChanged(e =>
            {
                if (e.NewValue == Visibility.Visible)
                    filter.ReleaseSearchFocus();
                updateCarouselInput();
            });
        }

        protected override void Update()
        {
            base.Update();
            details.Height = Math.Max(0, wedges.ChildSize.Y - title.LayoutSize.Y - 4);

            if (DrawHeight > 0)
            {
                float bonus = Math.Max(0, DrawWidth / DrawHeight - 2.14f);
                if (bonus != lastWideBonus)
                {
                    lastWideBonus = bonus;
                    mainGrid.ColumnDimensions = new[]
                    {
                        new Dimension(GridSizeMode.Relative, 0.5f, maxSize: 700 + bonus * 100),
                        new Dimension(),
                        new Dimension(GridSizeMode.Relative, 0.5f, minSize: 500, maxSize: 700 + bonus * 300),
                    };
                }
            }

            // Crop the carousel at the bottom edge of the two-row filter, not at Solo's old four-row offset.
            float top = Math.Max(0, filter.DrawHeight - FilterControl.CORNER_RADIUS);
            var viewportMargin = new MarginPadding { Top = top, Bottom = 5 };
            if (!carouselViewport.Margin.Equals(viewportMargin))
            {
                carouselViewport.Margin = viewportMargin;
                bars.BleedTop = carousel.BleedTop = top;
            }
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            previousMods = Mods.Value.ToArray();
            previousRuleset = Ruleset.Value;
            previousBeatmap = Beatmap.Value;
            Ruleset.Value = bmsRuleset;
            Beatmap.Value = (WorkingBeatmap)beatmaps.DefaultBeatmap;
            modsOverlay.Beatmap.BindTo(Beatmap);
            modsOverlay.Ruleset.BindTo(Ruleset);
            modsOverlay.SelectedMods.BindTo(selectedMods);
            selectedMods.BindValueChanged(ev =>
            {
                if (this.IsCurrentScreen())
                    Mods.Value = ev.NewValue;
            }, true);

            base.OnEntering(e);
            backgroundReady = true;
            music.Stop();
            this.FadeIn();
            title.Show();
            details.Show();
            filter.Show();
            reloadSources();
            presentBars();
            carousel.ReplaceStandaloneBackbeat(initialBackbeatCharts);
            initialBackbeatCharts = Array.Empty<BeatmapInfo>();
            updateBackground();
            Scheduler.AddOnce(syncLibrary);
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            Ruleset.Value = bmsRuleset;
            Mods.Value = selectedMods.Value;
            if (carousel.CurrentBeatmap is BeatmapInfo chart && activeSource != null)
                Beatmap.Value = getWorkingBeatmap(chart, true);

            base.OnResuming(e);
            music.Stop();
            this.FadeIn(fade_duration, Easing.OutQuint);
            carousel.VisuallyFocusSelected = false;
            details.Refresh();
            if (activeSource == null)
            {
                bool tablesWereExpanded = ReferenceEquals(expanded, tablesBar);
                bool collectionsWereExpanded = ReferenceEquals(expanded, collectionsBar);
                string? expandedTablePath = expandedTable?.Table.SourcePath;
                reloadSources();
                expanded = tablesWereExpanded ? tablesBar : collectionsWereExpanded ? collectionsBar : null;
                expandedTable = tablesWereExpanded && expandedTablePath != null
                    ? tables.Find(entry => StringComparer.OrdinalIgnoreCase.Equals(entry.Table.SourcePath, expandedTablePath))
                    : null;
                presentBars(expandedTable?.Bar ?? expanded);
            }
            else
                refilter();

            selectionChanged();
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            stopSelection();
            carousel.VisuallyFocusSelected = true;
            this.FadeOut(fade_duration, Easing.OutQuint);
            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            stopSelection();
            backbeatSync?.Cancel();
            backgroundReady = false;
            if (previousRuleset != null)
                Ruleset.Value = previousRuleset;
            if (previousBeatmap != null)
                Beatmap.Value = previousBeatmap;
            if (previousMods != null)
                Mods.Value = previousMods;

            this.FadeOut(fade_duration, Easing.OutQuint);
            return base.OnExiting(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                backbeatSync?.Cancel();
                backbeatSync?.Dispose();
            }

            base.Dispose(isDisposing);
        }

        protected override void LogoArriving(OsuLogo logo, bool resuming)
        {
            base.LogoArriving(logo, resuming);
            if (logo.Alpha > 0.8f && resuming)
                Footer?.StartTrackingLogo(logo, 400, Easing.OutQuint);
            else
            {
                logo.Hide();
                logo.ScaleTo(0.2f);
                Footer?.StartTrackingLogo(logo);
            }

            logo.FadeIn(240, Easing.OutQuint);
            logo.ScaleTo(0.4f, 240, Easing.OutQuint);
            logo.Action = () =>
            {
                if (carousel.CurrentBeatmap is BeatmapInfo chart)
                    play(chart);
                return false;
            };
        }

        protected override void LogoSuspending(OsuLogo logo)
        {
            base.LogoSuspending(logo);
            Footer?.StopTrackingLogo();
        }

        protected override void LogoExiting(OsuLogo logo)
        {
            base.LogoExiting(logo);
            Footer?.StopTrackingLogo();
            logo.ScaleTo(0.2f, 120, Easing.Out);
            logo.FadeOut(120, Easing.Out);
        }

        protected override BackgroundScreen? CreateBackground() => useEzBackground ? new BackgroundScreenDefault() : base.CreateBackground();

        private void updateBackground()
        {
            if (!this.IsCurrentScreen() || useEzBackground || !backgroundReady)
                return;

            ApplyToBackground(background =>
            {
                background.Beatmap = Beatmap.Value;
                background.DimWhenUserSettingsIgnored.Value = 0.1f;
                background.IgnoreUserSettings.Value = !EzMaterialOverlayAlpha.IsEnabled(materialMode.Value);
                background.BlurAmount.Value = backgroundBlur.Value ? 20 : 0;
                background.FadeColour(Color4.White, 250);
            });
        }

        private void syncLibrary()
        {
            if (!this.IsCurrentScreen())
                return;

            try
            {
                if (libraryManager.NeedsRealmSynchronization && libraryManager.HasIndexedCharts)
                    BMSOsuLibrarySynchronizer.Synchronize(libraryManager, storage, realm, bmsRuleset);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] Solo navigation index sync failed");
            }

            if (!backbeatEnabled)
                return;

            backbeatSync = new CancellationTokenSource();
            var token = backbeatSync.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    var result = await BmsBackbeatLibrarySynchronizer.SynchronizeAsync(storage, realm, bmsRuleset, BackbeatContentService.INSTANCE, false, token).ConfigureAwait(false);
                    if (!result.Changed || token.IsCancellationRequested)
                        return;

                    var updated = readStandaloneBackbeat();
                    Schedule(() =>
                    {
                        if (!token.IsCancellationRequested)
                            carousel.ReplaceStandaloneBackbeat(updated);
                    });
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "[BMS] Solo navigation Backbeat sync failed");
                }
            }, token);
        }

        private IReadOnlyList<BeatmapInfo> readStandaloneBackbeat() => realm.Run(r => r.All<BeatmapInfo>()
            .Where(b => b.BeatmapSet == null)
            .AsEnumerable()
            .Where(b => b.Ruleset.ShortName == "bms" && BackbeatVirtualLibrary.IsBackbeatBeatmap(b))
            .Select(b =>
            {
                var detached = b.Detach();
                BackbeatVirtualLibrary.TryGetBundleId(detached, out string bundleId);

                // The stock carousel requires a set even for single-difficulty charts. This wrapper is display-only.
                detached.BeatmapSet = new BeatmapSetInfo(new[] { detached })
                {
                    ID = BackbeatVirtualLibrary.CreateSetId(bundleId),
                    Status = detached.Status,
                };
                return detached;
            }).ToArray());

        private WorkingBeatmap getWorkingBeatmap(BeatmapInfo chart, bool refetch = false)
        {
            // A global cache hit may return the original set-less Realm projection instead of the UI wrapper.
            if (BackbeatVirtualLibrary.TryGetBundleId(chart, out string bundleId))
            {
                if (BmsSongSelectPlayHelper.TryResolveSource(libraryManager, chart, out string path, out var cache, out var provider))
                    return new BMSWorkingBeatmap(path, audio, renderer, cache, chart, provider, null);

                return new BMSWorkingBeatmap(BackbeatVirtualLibrary.GetVirtualChartPath(bundleId, chart.DifficultyName), audio, renderer, beatmapInfoOverride: chart);
            }

            return beatmaps.GetWorkingBeatmap(chart, refetch);
        }

        private void reloadSources()
        {
            tables.Clear();
            collections.Clear();

            int index = 4;
            foreach (BmsDifficultyTable table in tableStore.GetTables(forceReload: true))
            {
                var tableBar = new Bar(index++, table.Name, table.Levels.Count, Indent: 1);
                var levels = new List<TableLevelNode>(table.Levels.Count);

                var tableNode = new TableNode(tableBar, table, levels);
                foreach (BmsTableLevel level in table.Levels)
                    levels.Add(new TableLevelNode(new Bar(index++, level.Name, level.Entries.Count, Indent: 2), level, tableNode));

                tables.Add(tableNode);
            }

            foreach (var collection in realm.Run(r => r.All<BeatmapCollection>().OrderBy(c => c.Name).AsEnumerable().Select(c => (c.ID, c.Name, c.BeatmapMD5Hashes.Count)).ToArray()))
                collections.Add((new Bar(index++, collection.Name, collection.Count, Indent: 1), collection.ID));

            tablesBar = tablesBar with { Count = tables.Count };
            collectionsBar = collectionsBar with { Count = collections.Count };
        }

        private void presentBars(Bar? selected = null)
        {
            var visible = new List<Bar> { library, backbeat, tablesBar };
            if (ReferenceEquals(expanded, tablesBar))
            {
                if (expandedTable is TableNode selectedTable)
                {
                    // The selected difficulty table is the first hierarchy level; only its levels are shown beneath it.
                    visible.Add(selectedTable.Bar);
                    visible.AddRange(selectedTable.Levels.Select(level => level.Bar));
                }
                else
                {
                    visible.AddRange(tables.Select(table => table.Bar));
                }
            }

            visible.Add(collectionsBar);
            if (ReferenceEquals(expanded, collectionsBar))
                visible.AddRange(collections.Select(c => c.Bar));

            bars.Present(visible, selected, expanded, expandedTable?.Bar);
        }

        private void activateBar(Bar bar)
        {
            if (ReferenceEquals(bar, tablesBar) || ReferenceEquals(bar, collectionsBar))
            {
                expanded = ReferenceEquals(expanded, bar) ? null : bar;
                expandedTable = null;
                // Do not rebuild the list from inside the pooled panel's click handler.
                Schedule(() => presentBars(bar));
                return;
            }

            if (ReferenceEquals(bar, library) || ReferenceEquals(bar, backbeat))
            {
                expanded = null;
                expandedTable = null;
                openSource(bar, new SourceCriteria(ReferenceEquals(bar, backbeat), filter.LaneCount.Value));
                return;
            }

            if (ReferenceEquals(expanded, tablesBar))
            {
                if (expandedTable?.Levels.FirstOrDefault(level => ReferenceEquals(level.Bar, bar)) is TableLevelNode selectedLevel)
                {
                    openTableLevel(selectedLevel);
                    return;
                }

                TableNode? table = tables.Find(entry => ReferenceEquals(entry.Bar, bar));
                if (table != null)
                {
                    expandedTable = ReferenceEquals(expandedTable, table) ? null : table;
                    Schedule(() => presentBars(bar));
                    return;
                }

                return;
            }

            Guid collectionId = collections.Find(entry => entry.Bar == bar).Id;
            if (collectionId != Guid.Empty)
            {
                var hashes = realm.Run(r => r.Find<BeatmapCollection>(collectionId)?.BeatmapMD5Hashes.ToHashSet(StringComparer.OrdinalIgnoreCase));
                openSource(bar, new SourceCriteria(null, filter.LaneCount.Value, hashes ?? new HashSet<string>()));
            }
        }

        private sealed record TableNode(Bar Bar, BmsDifficultyTable Table, IReadOnlyList<TableLevelNode> Levels);

        private sealed record TableLevelNode(Bar Bar, BmsTableLevel Level, TableNode Parent);

        private void openTableLevel(TableLevelNode level)
        {
            var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BmsTableEntry entry in level.Level.Entries)
            {
                if (entry.Sha256.Length > 0)
                    hashes.Add(entry.Sha256);
                if (entry.Md5.Length > 0)
                    hashes.Add(entry.Md5);
            }

            var ids = new HashSet<Guid>();
            foreach (string hash in hashes)
            {
                if (libraryManager.TryGetChartSummaryByContentHash(hash, out var summary))
                    ids.Add(summary.BeatmapId);
            }

            expandedTable = level.Parent;
            openSource(level.Bar, new SourceCriteria(null, filter.LaneCount.Value, hashes, ids), level);
        }

        private void openSource(Bar bar, SourceCriteria criteria, TableLevelNode? tableLevel = null)
        {
            activeSource = bar;
            activeTableLevel = tableLevel;
            sourceCriteria = criteria;
            waitingForSourceResults = true;
            updateCarouselInput();
            filter.ReleaseSearchFocus();
            bars.Hide();
            noResults.Hide();
            carousel.Hide();
            // Keep the carousel scheduler alive until the async filter can present its result.
            carousel.AlwaysPresent = true;
            carousel.CurrentBeatmap = null;
            filter.Status = tableLevel == null ? bar.Label : $"{expandedTable?.Bar.Label} / {bar.Label}";
            refilter();
        }

        private void scheduleRefilter()
        {
            filterTask?.Cancel();
            if (activeSource != null)
                filterTask = Scheduler.AddDelayed(refilter, 200);
        }

        private void refilter()
        {
            if (sourceCriteria == null)
                return;

            carousel.AlwaysPresent = true;
            carousel.Filter(new FilterCriteria
            {
                Group = GroupMode.None,
                Sort = SortMode.Title,
                SortDirection = SortDirection.Ascending,
                Ruleset = bmsRuleset,
                Mods = selectedMods.Value,
                // Native set scoping bypasses ruleset filters, so never use it inside a table level.
                SelectedBeatmapSet = activeTableLevel == null ? scopedBeatmapSet.Value : null,
                RulesetCriteria = sourceCriteria.WithMode(filter.LaneCount.Value),
                SearchText = filter.Query.Value,
            });
        }

        private void chartsPresented(IEnumerable<CarouselItem> items)
        {
            if (activeSource == null || carousel.Criteria is not FilterCriteria criteria)
                return;

            waitingForSourceResults = false;
            updateCarouselInput();
            int count = carousel.MatchedBeatmapsCount;
            filter.Status = activeTableLevel != null
                ? osu.Framework.Localisation.LocalisableString.Interpolate($"{expandedTable?.Bar.Label} / {activeTableLevel.Bar.Label} · {SongSelectStrings.MatchesCount(count)}")
                : SongSelectStrings.MatchesCount(count);
            if (count == 0)
            {
                carousel.Hide();
                noResults.Filter = criteria;
                noResults.Show();
                selectionTask?.Cancel();
                Beatmap.Value = (WorkingBeatmap)beatmaps.DefaultBeatmap;
                pendingRandom = false;
                return;
            }

            noResults.Hide();
            if (carousel.Alpha == 0)
                carousel.FadeIn(160, Easing.OutQuint);

            if (pendingRandom)
            {
                pendingRandom = false;
                if (carousel.NextRandom())
                    return;
            }

            var selection = carousel.CurrentGroupedBeatmap;
            if (selection != null && items.Any(item => item.Model is GroupedBeatmap grouped && grouped.Equals(selection)))
                return;

            if (items.Select(item => item.Model).OfType<GroupedBeatmap>().FirstOrDefault() is GroupedBeatmap first)
                queueSelection(first);
        }

        private void queueSelection(GroupedBeatmap selection)
        {
            if (activeSource == null || waitingForSourceResults)
                return;

            carousel.CurrentGroupedBeatmap = selection;
            selectionTask?.Cancel();
            selectionTask = Scheduler.AddDelayed(() =>
            {
                if (this.IsCurrentScreen() && activeSource != null)
                    Beatmap.Value = getWorkingBeatmap(selection.Beatmap);
            }, SoloScreen.SELECTION_DEBOUNCE);
        }

        private void selectionChanged()
        {
            preview.StopPreview();
            updateBackground();

            if (!this.IsCurrentScreen() || activatingChart || !CanPresentScore || BmsAnalyticsScanService.IsRunning)
                return;

            var info = Beatmap.Value.BeatmapInfo;
            try
            {
                if (!BmsSongSelectPlayHelper.TryResolveSource(libraryManager, info, out string path, out var cache, out var provider))
                    return;

                preview.OverridePreviewStartTime = Math.Max(0, cache?.PreviewTime ?? 0);
                preview.StartPreview(new BMSWorkingBeatmap(path, audio, renderer, cache, provider == null ? null : info, provider, null));
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] Solo navigation preview failed");
            }
        }

        private void play(BeatmapInfo chart)
        {
            if (!this.IsCurrentScreen() || activeSource == null || waitingForSourceResults || !carousel.GetFilteredBeatmaps().Contains(chart))
                return;

            selectionTask?.Cancel();
            Mods.Value = selectedMods.Value;
            preview.StopPreview();
            activatingChart = true;
            try
            {
                if (BmsSongSelectPlayHelper.TryLaunchFromBeatmapInfo(this, chart, libraryManager, audio, renderer, music, notifications))
                    return;
            }
            finally
            {
                activatingChart = false;
            }

            selectionChanged();
        }

        private void stopSelection()
        {
            filterTask?.Cancel();
            selectionTask?.Cancel();
            modsOverlay.Hide();
            preview.StopPreview();
        }

        public override bool OnBackButton()
        {
            if (modsOverlay.State.Value == Visibility.Visible)
            {
                modsOverlay.Hide();
                return true;
            }

            if (scopedBeatmapSet.Value != null)
            {
                UnscopeBeatmapSet();
                return true;
            }

            if (activeSource is Bar leaving)
            {
                activeSource = null;
                activeTableLevel = null;
                sourceCriteria = null;
                pendingRandom = false;
                stopSelection();
                carousel.CurrentBeatmap = null;
                carousel.Hide();
                carousel.AlwaysPresent = false;
                updateCarouselInput();
                noResults.Hide();
                filter.Status = string.Empty;
                Beatmap.Value = (WorkingBeatmap)beatmaps.DefaultBeatmap;
                bars.FadeIn(160, Easing.OutQuint);
                presentBars(leaving);
                return true;
            }

            if (expandedTable is TableNode table)
            {
                expandedTable = null;
                Schedule(() => presentBars(table.Bar));
                return true;
            }

            if (expanded is Bar collapsing)
            {
                expanded = null;
                presentBars(collapsing);
                return true;
            }

            return base.OnBackButton();
        }

        protected override bool OnKeyDown(KeyDownEvent e) => (e.Key == Key.Escape && !e.Repeat && OnBackButton()) || base.OnKeyDown(e);

        private IEnumerable<ScreenFooterButton> createFooterButtons()
        {
            var colours = Dependencies.Get<OsuColour>();
            yield return new FooterButtonMods(modsOverlay)
            {
                Hotkey = GlobalAction.ToggleModSelection,
                Mods = selectedMods,
                Ruleset = Ruleset,
                RequestDeselectAllMods = modsOverlay.DeselectAll,
            };
            yield return new FooterButtonRandom
            {
                NextRandom = () =>
                {
                    if (activeSource == null)
                    {
                        pendingRandom = true;
                        activateBar(library);
                    }
                    else if (waitingForSourceResults || !carousel.NextRandom())
                        errorSample?.Play();
                },
                PreviousRandom = () =>
                {
                    if (activeSource == null || waitingForSourceResults || !carousel.PreviousRandom())
                        errorSample?.Play();
                },
            };
            yield return new FooterButtonOptions();
            yield return new ScreenFooterButton { Text = "导出", Icon = FontAwesome.Solid.Toolbox, AccentColour = colours.Orange1 };
            yield return new ScreenFooterButton { Text = "预览", Icon = FontAwesome.Solid.Eye, AccentColour = colours.Blue1 };
        }

        public bool CanPresentScore => activeSource != null && !Beatmap.IsDefault && Beatmap.Value.BeatmapInfo.Ruleset.ShortName == bmsRuleset.ShortName;

        public IBindable<BeatmapSetInfo?> ScopedBeatmapSet => scopedBeatmapSet;

        public void ScopeToBeatmapSet(BeatmapSetInfo beatmapSet)
        {
            if (activeTableLevel == null)
                scopedBeatmapSet.Value = beatmapSet;
        }

        public void UnscopeBeatmapSet() => scopedBeatmapSet.Value = null;

        public void AddToSearch(string query) => filter.Query.Value = $"{filter.Query.Value} {query}".Trim();

        public void ManageCollections() => collectionsDialog?.Show();

        public void Delete(BeatmapSetInfo beatmapSet)
        {
            if (!beatmapSet.Beatmaps.Any(BackbeatVirtualLibrary.IsBackbeatBeatmap))
                dialogs?.Push(new BeatmapDeleteDialog(beatmapSet));
        }

        public void RestoreAllHidden(BeatmapSetInfo beatmapSet) => beatmaps.Restore(beatmapSet);

        public IEnumerable<OsuMenuItem> GetForwardActions(BeatmapInfo beatmap)
        {
            yield return new OsuMenuItem("开始游玩", MenuItemType.Highlighted, () => play(beatmap)) { Icon = FontAwesome.Solid.Check };
        }

        public void PresentScore(ScoreInfo score, ScorePresentType presentType)
        {
            if (CanPresentScore && this.IsCurrentScreen() && presentType == ScorePresentType.Results)
                this.Push(EzResultsScreenFactory.Create(score, useResultsV2));
        }

        private void updateCarouselInput()
        {
            bool overlayClosed = modsOverlay.State.Value == Visibility.Hidden;
            bars.InputEnabled = overlayClosed && activeSource == null;
            carousel.InputEnabled = overlayClosed && activeSource != null && !waitingForSourceResults;
        }

        private sealed partial class ChartCarousel : BeatmapCarousel
        {
            private HashSet<Guid> standaloneIds = new HashSet<Guid>();

            public bool InputEnabled { get; set; }

            public void ReplaceStandaloneBackbeat(IReadOnlyList<BeatmapInfo> charts)
            {
                Items.RemoveAll(chart => standaloneIds.Contains(chart.ID));
                standaloneIds = charts.Select(chart => chart.ID).ToHashSet();
                Items.AddRange(charts);
            }

            public override bool PropagateNonPositionalInputSubTree => InputEnabled && base.PropagateNonPositionalInputSubTree;
            public override bool PropagatePositionalInputSubTree => InputEnabled && base.PropagatePositionalInputSubTree;
        }

        private sealed class SourceCriteria : IRulesetFilterCriteria
        {
            private readonly bool? backbeat;
            private readonly int lanes;
            private readonly IReadOnlySet<string>? hashes;
            private readonly IReadOnlySet<Guid>? ids;

            public SourceCriteria(bool? backbeat, int lanes, IReadOnlySet<string>? hashes = null, IReadOnlySet<Guid>? ids = null)
            {
                this.backbeat = backbeat;
                this.lanes = lanes;
                this.hashes = hashes;
                this.ids = ids;
            }

            public SourceCriteria WithMode(int mode) => new SourceCriteria(backbeat, mode, hashes, ids);

            public bool Matches(BeatmapInfo beatmap, FilterCriteria criteria)
            {
                if (beatmap.Ruleset.ShortName != "bms")
                    return false;

                bool isBackbeat = BackbeatVirtualLibrary.IsBackbeatBeatmap(beatmap);
                if (backbeat.HasValue && backbeat.Value != isBackbeat)
                    return false;

                if (hashes != null && !hashes.Contains(beatmap.MD5Hash) && !hashes.Contains(beatmap.Hash) && ids?.Contains(beatmap.ID) != true)
                    return false;

                // Backbeat stores the lane count, while the local index stores the non-scratch key count.
                int expected = isBackbeat ? lanes : lanes switch { 8 => 7, 16 => 14, _ => 0 };
                return lanes == 0 || (int)beatmap.Difficulty.CircleSize == expected;
            }

            public bool TryParseCustomKeywordCriteria(string key, Operator op, string value) => false;

            public bool FilterMayChangeFromMods(FilterCriteria criteria, ValueChangedEvent<IReadOnlyList<Mod>> mods) => false;
        }

        private sealed partial class AutoOnlyModOverlay : ModSelectOverlay
        {
            private ModColumn? automation;

            protected override bool AllowCustomisation => false;

            public AutoOnlyModOverlay() => IsValidMod = mod => mod is BMSModAutoplay;

            protected override ModColumn CreateModColumn(ModType modType)
            {
                var column = base.CreateModColumn(modType);
                if (modType == ModType.Automation)
                    automation = column;
                return column;
            }

            protected override void AssignModsToColumns()
            {
                if (automation != null)
                    automation.AvailableMods = AllAvailableMods.Where(mod => mod.Mod is BMSModAutoplay).ToArray();
            }
        }

    }
}
