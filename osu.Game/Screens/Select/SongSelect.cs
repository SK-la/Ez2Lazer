// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Development;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Input.StateChanges;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.EzOsuGame.Audio;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Online;
using osu.Game.EzOsuGame.Overlays;
using osu.Game.EzOsuGame.Pets;
using osu.Game.EzOsuGame.Startup;
using osu.Game.EzOsuGame.UI;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Volume;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Backgrounds;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;
using osu.Game.Screens.Ranking;
using osu.Game.Skinning;
using osu.Game.Storyboards;
using osu.Game.Utils;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Screens.Select
{
    public abstract partial class SongSelect : ScreenWithBeatmapBackground, IKeyBindingHandler<GlobalAction>, ISongSelect, IHandlePresentBeatmap, IProvideCursor
    {
        /// <summary>
        /// A debounce that governs how long after a panel is selected before the rest of song select (and the game at large)
        /// updates to show that selection.
        ///
        /// This is intentionally slightly higher than key repeat, but low enough to not impede user experience.
        /// </summary>
        public const int SELECTION_DEBOUNCE = 150;

        /// <summary>
        /// A general "global" debounce to be applied to anything aggressive difficulty calculation at song select,
        /// either after selection or after a panel comes on screen. Value should be low enough that users don't complain,
        /// but otherwise as high as possible to reduce overheads.
        /// </summary>
        public const int DIFFICULTY_CALCULATION_DEBOUNCE = 150;

        private const float logo_scale = 0.4f;
        private const double fade_duration = 300;

        public const float WEDGE_CONTENT_MARGIN = CORNER_RADIUS_HIDE_OFFSET + OsuGame.SCREEN_EDGE_MARGIN;
        public const float CORNER_RADIUS_HIDE_OFFSET = 20f;
        public const float ENTER_DURATION = 600;

        /// <summary>
        /// Whether this song select instance should take control of the global track,
        /// applying looping and preview offsets.
        /// </summary>
        protected bool ControlGlobalMusic { get; init; } = true;

        /// <summary>
        /// Whether this song select instance should allow scoping down to a specific beatmap set,
        /// exposing other difficulties that are otherwise hidden by filter criteria.
        /// </summary>
        protected bool SupportScoping { init => scopedBeatmapSet.Disabled = !value; }

        /// <summary>
        /// Whether the osu! logo should be shown at the bottom-right of the screen.
        /// </summary>
        protected bool ShowOsuLogo { get; init; } = true;

        /// <summary>
        /// Additional padding to be added to the title wedge.
        /// Generally set to show external content in this space.
        /// </summary>
        public float TopPadding { get; init; }

        private ModSelectOverlay modSelectOverlay = null!;
        private ModSpeedHotkeyHandler modSpeedHotkeyHandler = null!;
        private readonly EzModSelectionRestoreController modRestoreController = new EzModSelectionRestoreController();
        private FooterButtonMods footerButtonMods = null!;

        // Blue is the most neutral choice, so I'm using that for now.
        // Purple makes the most sense to match the "gameplay" flow, but it's a bit too strong for the current design.
        // TODO: Colour scheme choice should probably be customisable by the user.
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Cached]
        private readonly Bindable<EzRadarDisplayMode> rightRadarModeForSkillTags = new Bindable<EzRadarDisplayMode>(EzRadarDisplayMode.MSDSkillDual);

        private Container carouselContainer = null!;
        private Container detailsAreaContainer = null!;

        protected FilterControl FilterControl { get; private set; } = null!;

        private BeatmapTitleWedge titleWedge = null!;
        private BeatmapDetailsArea? detailsArea;
        private FillFlowContainer wedgesContainer = null!;
        private Box rightGradientBackground = null!;
        private Container mainContent = null!;
        private SkinnableContainer skinnableContent = null!;

        private GridContainer mainGridContainer = null!;
        private float lastLeftColumnMaxSize = float.NaN;
        private float lastRightColumnMaxSize = float.NaN;

        private NoResultsPlaceholder noResultsPlaceholder = null!;

        public override bool? ApplyModTrackAdjustments => true;

        private Sample? errorSample;

        [Resolved]
        private OsuGameBase? game { get; set; }

        [Resolved]
        private OsuLogo? logo { get; set; }

        [Resolved]
        private BeatmapSetOverlay? beatmapOverlay { get; set; }

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private ManageCollectionsDialog? collectionsDialog { get; set; }

        [Resolved]
        private DifficultyRecommender? difficultyRecommender { get; set; }

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        [Resolved]
        private IOverlayManager? overlayManager { get; set; }

        [Resolved]
        private EzAnalysisCache ezAnalysisCache { get; set; } = null!;

        [Resolved]
        private EzLayoutLayer? ezLayoutLayer { get; set; }

        [Resolved(CanBeNull = true)]
        private IEzStartupContentPreloader? startupContentPreloader { get; set; }

        [Resolved]
        private EzDesktopPetLayer? ezDesktopPetLayer { get; set; }

        private InputManager inputManager = null!;

        private readonly RealmPopulatingOnlineLookupSource onlineLookupSource = new RealmPopulatingOnlineLookupSource();

        private Bindable<bool> configBackgroundBlur = null!;
        private Bindable<EzMaterialUiMode> materialUiMode = null!;
        private Bindable<bool> useEzBackground = null!;
        private Bindable<bool> showConvertedBeatmaps = null!;
        private Bindable<KeySoundPreviewMode> keySoundPreview = null!;
        private EzPreviewTrackManager ezPreviewManager = null!;

        private EzBeatmapPreviewOverlay ezBeatmapPreviewOverlay = null!;
        private EzDanBackgroundOverlay ezDanBackgroundOverlay = null!;
        private ModSettingChangeTracker? previewOverlayModSettingTracker;
        private CancellationTokenSource? previewPlayableCancellation;
        private ScheduledDelegate? previewModReloadDebounce;

        // Mod 设置拖动滑块会连续触发变更；等手停下来再转谱，避免每帧重建 DrawableRuleset。
        private const int preview_mod_reload_debounce = 220;

        private IDisposable? modSelectOverlayRegistration;
        private bool modSelectOverlayLoadStarted;
        private bool modSelectOverlayRegistered;
        private bool footerButtonsCreated;
        private bool deferInitialDetailsAreaLoad;
        private bool initialDetailsAreaRevealPending;
        private bool settingsPreloadPausedForEntry;
        private bool carouselInitialisationDeferralRequested;
        private bool initialCarouselRevealPending;
        private bool filterControlInitialisationScheduled;
        private bool initialGlobalBeatmapValidationScheduled;
        private bool initialGlobalBeatmapValidationDeferred;
        private bool initialGlobalBeatmapValidationCompleted;
        private bool noResultsGradientExpanded;
        private bool carouselSubtreeAttached;
        private bool carouselLoadStarted;
        private FilterCriteria? initialCarouselFilterCriteria;

        internal ModSelectOverlay ModSelectOverlayForTest { get; private set; } = null!;
        internal FilterControl FilterControlForTest => FilterControl;
        internal BeatmapCarousel CarouselForTest { get; private set; } = null!;

        internal bool CarouselInitialisationDeferred { get; private set; }

        internal bool InitialGlobalBeatmapValidationCompletedForTest
            => !initialGlobalBeatmapValidationDeferred || initialGlobalBeatmapValidationCompleted;

        internal bool CarouselVisibleForTest => carouselContainer.Alpha > 0;
        internal bool InitialDetailsAreaReadyForTest => detailsArea?.InitialContentReadyForTest == true;
        internal BeatmapTitleWedge TitleWedgeForTest => titleWedge;
        internal BeatmapDetailsArea? DetailsAreaForTest => detailsArea;
        internal double MaxNewItemsPresentedMsForTest { get; private set; }
        internal double MaxCarouselReadyTraceMsForTest { get; private set; }
        internal double MaxNoResultsPlaceholderUpdateMsForTest { get; private set; }
        internal double MaxNoResultsVisibilityUpdateMsForTest { get; private set; }
        internal double MaxResultGradientUpdateMsForTest { get; private set; }
        internal double MaxFilterStatusUpdateMsForTest { get; private set; }
        internal double MaxInitialSelectionPreparationMsForTest { get; private set; }
        internal double MaxWedgeVisibilityUpdateMsForTest { get; private set; }
        internal string MaxNewItemsPresentedPhaseSummaryForTest { get; private set; } = string.Empty;

        internal string NewItemsPresentedPhaseSummaryForTest
            =>
                $"{MaxNewItemsPresentedPhaseSummaryForTest} selectionDeferred={initialGlobalBeatmapValidationDeferred}";

        internal double MaxEnsureGlobalBeatmapValidMsForTest { get; private set; }
        internal double MaxGetWorkingBeatmapForSelectionMsForTest { get; private set; }
        internal double MaxCheckBeatmapValidForSelectionMsForTest { get; private set; }
        internal double MaxNextRandomForSelectionMsForTest { get; private set; }
        internal string MaxNextRandomSelectionContextForTest { get; private set; } = string.Empty;
        internal double MaxGlobalBeatmapPresenceCheckMsForTest { get; private set; }
        internal double MaxDebouncedSelectionCommitMsForTest { get; private set; }
        internal double MaxDebouncedWorkingBeatmapLookupMsForTest { get; private set; }
        internal double MaxDebouncedSelectionValidationMsForTest { get; private set; }
        internal double MaxBeatmapValueUpdateMsForTest { get; private set; }
        internal double MaxUpdateMsForTest { get; private set; }
        internal double MaxUpdateSubtreeMsForTest { get; private set; }
        internal long MaxUpdateSubtreeAtTimestampForTest { get; private set; }

        public override bool UpdateSubTree()
        {
            long updateStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            bool updated = base.UpdateSubTree();

            if (updateStart == 0)
                return updated;

            long updateEnd = Stopwatch.GetTimestamp();
            double updateMs = Stopwatch.GetElapsedTime(updateStart, updateEnd).TotalMilliseconds;

            if (updateMs > MaxUpdateSubtreeMsForTest)
            {
                MaxUpdateSubtreeMsForTest = updateMs;
                MaxUpdateSubtreeAtTimestampForTest = updateEnd;
            }

            return updated;
        }

        internal void RequestCarouselInitialisationDeferral()
        {
            carouselInitialisationDeferralRequested = true;
        }

        protected SongSelect()
        {
            if (EzStartupTuning.DeferSongSelectFooterInitialisation)
                FooterContent.Value = ScreenFooterContent.Argon();
            else
                createFooterButtons();
        }

        private void createFooterButtons(bool loadAsynchronously = false)
        {
            if (footerButtonsCreated)
                return;

            footerButtonsCreated = true;
            FooterContent.Value = ScreenFooterContent.Argon(leftButtons: CreateFooterButtons, loadButtonsAsynchronously: loadAsynchronously);
        }

        [BackgroundDependencyLoader]
        private void load(AudioManager audio, OsuConfigManager config, Ez2ConfigManager ezConfig)
        {
            deferInitialDetailsAreaLoad = EzStartupTuning.DeferSongSelectDetailsAreaInitialisation;
            CarouselInitialisationDeferred = carouselInitialisationDeferralRequested;
            errorSample = audio.Samples.Get(@"UI/generic-error");
            detailsAreaContainer = new Container
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
            };

            if (!deferInitialDetailsAreaLoad)
                createDetailsArea();

            CarouselForTest = new BeatmapCarousel
            {
                InitialPanelCreationBudgetPerUpdate = CarouselInitialisationDeferred
                    ? EzStartupTuning.SongSelectInitialPanelCreationBudgetPerUpdate
                    : int.MaxValue,
                BleedTop = FilterControl.HEIGHT_FROM_SCREEN_TOP + 5,
                BleedBottom = ScreenFooter.HEIGHT + 5,
                RelativeSizeAxes = Axes.Both,
                RequestPresentBeatmap = b => SelectAndRun(b, OnStart),
                RequestSelection = queueBeatmapSelection,
                RequestRecommendedSelection = requestRecommendedSelection,
                NewItemsPresented = newItemsPresented,
            };
            noResultsPlaceholder = new NoResultsPlaceholder
            {
                RequestClearFilterText = () => FilterControl.Search(string.Empty)
            };
            carouselContainer = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding
                {
                    Top = FilterControl.HEIGHT_FROM_SCREEN_TOP + 5,
                    Bottom = 5,
                },
                Alpha = CarouselInitialisationDeferred ? 0 : 1,
            };

            if (CarouselInitialisationDeferred)
                CarouselForTest.DeferOffscreenPreloadForInitialEntry();

            if (!CarouselInitialisationDeferred)
                attachCarouselSubtree();

            AddRangeInternal(new Drawable[]
            {
                ezDanBackgroundOverlay = new EzDanBackgroundOverlay { Depth = 1, },
                new ScrollAdjustsVolume(),
                onlineLookupSource,
                mainContent = new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Bottom = ScreenFooter.HEIGHT },
                    Child = new OsuContextMenuContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = new PopoverContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Width = 0.6f,
                                    Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.3f), Color4.Black.Opacity(0f)),
                                },
                                mainGridContainer = new GridContainer // used for max width implementation
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Content = new[]
                                    {
                                        new[]
                                        {
                                            new Container
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                // Ensure the left components are on top of the carousel both visually (although they should never overlay)
                                                // but more importantly, for input purposes to allow the scroll-to-selection logic to override carousel's
                                                // screen-wide scroll handling.
                                                Depth = float.MinValue,
                                                Shear = OsuGame.SHEAR,
                                                Padding = new MarginPadding
                                                {
                                                    Top = -CORNER_RADIUS_HIDE_OFFSET,
                                                    Left = -CORNER_RADIUS_HIDE_OFFSET,
                                                },
                                                Children = new Drawable[]
                                                {
                                                    new Container
                                                    {
                                                        // Pad enough to only reset scroll when well into the left wedge areas.
                                                        Padding = new MarginPadding { Right = 40 },
                                                        RelativeSizeAxes = Axes.Both,
                                                        Child = new LeftSideInteractionContainer(() =>
                                                        {
                                                            if (!CarouselForTest.UserScrolling)
                                                                CarouselForTest.ScrollToSelection();
                                                        })
                                                        {
                                                            RelativeSizeAxes = Axes.Both,
                                                        },
                                                    },
                                                    wedgesContainer = new FillFlowContainer
                                                    {
                                                        RelativeSizeAxes = Axes.Both,
                                                        Direction = FillDirection.Vertical,
                                                        Children = new Drawable[]
                                                        {
                                                            new ShearAligningWrapper(titleWedge = new BeatmapTitleWedge
                                                            {
                                                                TopPadding = TopPadding,
                                                            }),
                                                            new InputBlockingContainer
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                Height = 4
                                                            },
                                                            new ShearAligningWrapper(detailsAreaContainer),
                                                        },
                                                    },
                                                }
                                            },
                                            Empty(),
                                            new Container
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Children = new Drawable[]
                                                {
                                                    rightGradientBackground = new Box
                                                    {
                                                        Anchor = Anchor.TopRight,
                                                        Origin = Anchor.TopRight,
                                                        Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.0f), Color4.Black.Opacity(0.5f)),
                                                        RelativeSizeAxes = Axes.Both,
                                                    },
                                                    carouselContainer,
                                                    FilterControl = new FilterControl
                                                    {
                                                        Anchor = Anchor.TopRight,
                                                        Origin = Anchor.TopRight,
                                                        RelativeSizeAxes = Axes.X,
                                                        ScopedBeatmapSet = { BindTarget = ScopedBeatmapSet },
                                                        RightRadarMode = { BindTarget = rightRadarModeForSkillTags },
                                                    },
                                                }
                                            },
                                        },
                                    }
                                },
                                ezPreviewManager = new EzPreviewTrackManager()
                            }
                        },
                    }
                },
                skinnableContent = new EzHudSkinnableContainer(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.SongSelect))
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                },
                ezBeatmapPreviewOverlay = new EzBeatmapPreviewOverlay
                {
                    RelativeSizeAxes = Axes.Both,
                    Depth = float.MinValue,
                    DefaultPanelRightEdgeInScreenSpace = () => titleWedge.ScreenSpaceDrawQuad.AABBFloat.Right,
                    ActiveMods = Mods,
                    OpenModSelect = () => modSelectOverlay.Show(),
                },
                modSpeedHotkeyHandler = new ModSpeedHotkeyHandler(),
            });

            modSelectOverlay = CreateModSelectOverlay();
            ModSelectOverlayForTest = modSelectOverlay;

            if (!LoadModSelectOverlayAsync)
                LoadComponent(modSelectOverlay);

            EzMaterialOverlayAlpha.BindHiddenWhenAcrylic(rightGradientBackground, ezConfig.GetBindable<EzMaterialUiMode>(Ez2Setting.MaterialUiMode));

            materialUiMode = ezConfig.GetBindable<EzMaterialUiMode>(Ez2Setting.MaterialUiMode);
            materialUiMode.BindValueChanged(_ =>
            {
                if (!this.IsCurrentScreen())
                    return;

                updateBackgroundDim();
            });

            useEzBackground = ezConfig.GetBindable<bool>(Ez2Setting.SongSelectUseEzBackground);
            useEzBackground.BindValueChanged(_ =>
            {
                if (!this.IsCurrentScreen())
                    return;

                RefreshBackground();
                updateBackgroundDim();
            });

            configBackgroundBlur = config.GetBindable<bool>(OsuSetting.SongSelectBackgroundBlur);
            configBackgroundBlur.BindValueChanged(_ =>
            {
                if (!this.IsCurrentScreen())
                    return;

                updateBackgroundDim();
            });

            keySoundPreview = ezConfig.GetBindable<KeySoundPreviewMode>(Ez2Setting.KeySoundPreviewMode);
            showConvertedBeatmaps = config.GetBindable<bool>(OsuSetting.ShowConvertedBeatmaps);
        }

        // Colour scheme for mod overlay is left as default (green) to match mods button.
        // Not sure about this, but we'll iterate based on feedback.
        protected virtual ModSelectOverlay CreateModSelectOverlay() => new EzUserModSelectOverlay
        {
            ShowPresets = true,
            RestoreController = modRestoreController,
        };

        private void requestRecommendedSelection(IEnumerable<GroupedBeatmap> groupedBeatmaps)
        {
            var recommendedBeatmap = difficultyRecommender?.GetRecommendedBeatmap(groupedBeatmaps.Select(gb => gb.Beatmap)) ?? groupedBeatmaps.First().Beatmap;
            queueBeatmapSelection(groupedBeatmaps.First(bug => bug.Beatmap.Equals(recommendedBeatmap)));
        }

        /// <summary>
        /// Called when a selection is made to progress away from the song select screen.
        ///
        /// This is the default action which should be provided to <see cref="SelectAndRun"/>.
        /// </summary>
        protected abstract void OnStart();

        public virtual IReadOnlyList<ScreenFooterButton> CreateFooterButtons()
        {
            footerButtonMods = new FooterButtonMods(modSelectOverlay)
            {
                Hotkey = GlobalAction.ToggleModSelection,
                Mods = Mods,
                Ruleset = Ruleset,
                RequestDeselectAllMods = () => modRestoreController.ClearOrRestore(Mods, modSelectOverlay),
            };
            footerButtonMods.Add(new EzModFooterAltHint());

            return new ScreenFooterButton[]
            {
                footerButtonMods,
                new FooterButtonRandom
                {
                    NextRandom = () =>
                    {
                        if (!CarouselForTest.NextRandom())
                            errorSample?.Play();
                    },
                    PreviousRandom = () =>
                    {
                        if (!CarouselForTest.PreviousRandom())
                            errorSample?.Play();
                    }
                },
                new FooterButtonOptions
                {
                    Hotkey = GlobalAction.ToggleBeatmapOptions,
                },
                new FooterButtonEzExport(
                    CarouselForTest.GetFilteredBeatmaps,
                    () => Beatmap.IsDefault ? null : Beatmap.Value.BeatmapInfo),
                new FooterButtonEzPreView(
                    () =>
                    {
                        ezBeatmapPreviewOverlay.Toggle();
                        updateBeatmapPreviewSelection();
                    },
                    ezBeatmapPreviewOverlay.ExpandedState)
            };
        }

        protected override void LoadComplete()
        {
            if (!LoadModSelectOverlayAsync)
            {
                modSelectOverlayRegistered = true;
                modSelectOverlayRegistration = overlayManager?.RegisterBlockingOverlay(modSelectOverlay);
            }

            base.LoadComplete();

            rightRadarModeForSkillTags.BindValueChanged(mode => ezAnalysisCache.SetSkillTagRadarMode(mode.NewValue), true);

            inputManager = GetContainingInputManager()!;

            FilterControl.CriteriaChanged += criteriaChanged;
            initialDetailsAreaRevealPending = deferInitialDetailsAreaLoad;
            initialCarouselRevealPending = CarouselInitialisationDeferred;

            if (CarouselInitialisationDeferred)
                startDeferredCarouselLoad();

            // 全屏预览会铺满屏幕，隐藏游戏级 Ez 布局层的选歌 HUD 与桌宠（含 Live2D），避免被其遮挡。
            ezBeatmapPreviewOverlay.FullMapFocusState.BindValueChanged(e =>
            {
                ezLayoutLayer?.SongSelectLayoutSuppressed = e.NewValue;
                ezDesktopPetLayer?.TemporaryHidden = e.NewValue;
            });

            modSelectOverlay.State.BindValueChanged(v =>
            {
                if (LoadModSelectOverlayAsync && v.NewValue == Visibility.Visible)
                    loadAndRegisterModSelectOverlay();

                if (!this.IsCurrentScreen())
                    return;

                if (ShowOsuLogo)
                    logo?.FadeTo(v.NewValue == Visibility.Visible ? 0f : 1f, 200, Easing.OutQuint);
            });

            keySoundPreview.BindValueChanged(e =>
            {
                if (!this.IsCurrentScreen())
                    return;

                Logger.Log("[Key sound preview mode] changed to " + e.NewValue, Ez2ConfigManager.LOGGER_NAME, LogLevel.Debug);
                ezPreviewManager.EnabledBindable.Value = e.NewValue != 0;
                ensureTrackLooping(Beatmap.Value, TrackChangeDirection.None);
                ensurePlayingSelected();
            }, true);

            var keyboardHandler = EzSongSelectKeyboardHandler.ForSongSelect(modRestoreController, Mods, modSelectOverlay);
            keyboardHandler.Depth = float.MinValue;
            AddInternal(keyboardHandler);
        }

        private void loadAndRegisterModSelectOverlay()
        {
            if (modSelectOverlayLoadStarted || modSelectOverlayRegistered || overlayManager == null)
                return;

            modSelectOverlayLoadStarted = true;

            LoadComponentAsync(modSelectOverlay, loaded =>
            {
                if (IsDisposed)
                {
                    loaded.Expire();
                    return;
                }

                modSelectOverlayRegistered = true;
                modSelectOverlayRegistration = overlayManager.RegisterBlockingOverlay(loaded);
            });
        }

        protected override void Update()
        {
            long updateStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            base.Update();

            detailsArea?.Height = wedgesContainer.ChildSize.Y - titleWedge.LayoutSize.Y - 4;

            if (initialDetailsAreaRevealPending
                && this.IsCurrentScreen()
                && (!CarouselInitialisationDeferred
                    || CarouselForTest.IsLoaded && CarouselItemsPresented && !IsFiltering && CarouselForTest.PendingPanelCountForTest == 0))
            {
                initialDetailsAreaRevealPending = false;
                Scheduler.AddDelayed(() =>
                {
                    if (IsDisposed)
                        return;

                    if (!this.IsCurrentScreen())
                    {
                        initialDetailsAreaRevealPending = true;
                        return;
                    }

                    loadDetailsArea();
                }, EzStartupTuning.SongSelectDetailsAreaInitialisationDelayMs);
            }

            if (initialCarouselRevealPending && this.IsCurrentScreen())
            {
                initialCarouselRevealPending = false;
                Scheduler.AddDelayed(() =>
                {
                    if (IsDisposed)
                        return;

                    if (!this.IsCurrentScreen())
                    {
                        initialCarouselRevealPending = true;
                        return;
                    }

                    loadCarouselSubtree();
                }, EzStartupTuning.SongSelectCarouselInitialisationDelayMs);
            }

            if (CarouselInitialisationDeferred
                && CarouselForTest.InitialPanelCreationBudgetActive
                && CarouselForTest.IsLoaded
                && CarouselItemsPresented
                && !IsFiltering
                && CarouselForTest.PendingPanelCountForTest == 0
                && CarouselForTest.AreVisibleSetSpreadsReady()
                && detailsArea?.InitialContentReadyForTest == true)
                CarouselForTest.CompleteInitialPanelCreationBudget();

            if (!filterControlInitialisationScheduled
                && EzStartupTuning.DeferSongSelectSecondaryFilterInitialisation
                && FilterControl.FilteringControlsInitialisationPending
                && this.IsCurrentScreen())
            {
                filterControlInitialisationScheduled = true;
                Scheduler.AddDelayed(() =>
                {
                    if (IsDisposed)
                        return;

                    if (!this.IsCurrentScreen())
                    {
                        filterControlInitialisationScheduled = false;
                        return;
                    }

                    FilterControl.BeginFilteringControlsInitialisation();
                }, 1);
            }

            if (filterControlInitialisationScheduled
                && FilterControl.FilteringControlsInitialisationInProgress
                && this.IsCurrentScreen())
                FilterControl.AdvanceFilteringControlsInitialisation();

            if (CarouselInitialisationDeferred && initialCarouselFilterCriteria != null && CarouselForTest.IsLoaded)
            {
                FilterCriteria criteria = initialCarouselFilterCriteria;
                initialCarouselFilterCriteria = null;
                criteriaChanged(criteria);
            }

            float widescreenBonusWidth = Math.Max(0, DrawWidth / DrawHeight - 2f);
            float leftMax = 700 + widescreenBonusWidth * 100;
            float rightMax = 700 + widescreenBonusWidth * 300;

            // GridContainer.ColumnDimensions uses array reference equality; Dimension is a class.
            if (leftMax != lastLeftColumnMaxSize || rightMax != lastRightColumnMaxSize)
            {
                lastLeftColumnMaxSize = leftMax;
                lastRightColumnMaxSize = rightMax;
                mainGridContainer.ColumnDimensions = new[]
                {
                    new Dimension(GridSizeMode.Relative, 0.5f, maxSize: leftMax),
                    new Dimension(),
                    new Dimension(GridSizeMode.Relative, 0.5f, minSize: 500, maxSize: rightMax),
                };
            }

            if (this.IsCurrentScreen())
                updateDebounce();

            if (updateStart != 0)
                MaxUpdateMsForTest = Math.Max(MaxUpdateMsForTest, Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds);
        }

        private void createDetailsArea()
        {
            var area = new BeatmapDetailsArea(EzStartupTuning.DeferSongSelectDetailsInitialisation);
            area.RightRadarMode.BindTarget = rightRadarModeForSkillTags;
            detailsArea = area;
            detailsAreaContainer.Child = area;
        }

        private void loadDetailsArea()
        {
            if (detailsArea != null)
                return;

            var area = new BeatmapDetailsArea(EzStartupTuning.DeferSongSelectDetailsInitialisation);
            area.RightRadarMode.BindTarget = rightRadarModeForSkillTags;

            LoadComponentAsync(area, loaded =>
            {
                if (IsDisposed)
                {
                    loaded.Expire();
                    return;
                }

                loaded.Height = wedgesContainer.ChildSize.Y - titleWedge.LayoutSize.Y - 4;
                detailsArea = loaded;
                detailsAreaContainer.Child = loaded;

                if (this.IsCurrentScreen())
                    updateWedgeVisibility();
            });
        }

        internal void PreloadDeferredCarousel(Scheduler scheduler, Action<bool> onLoaded)
        {
            if (IsDisposed)
            {
                onLoaded(false);
                return;
            }

            if (!CarouselInitialisationDeferred || CarouselForTest.LoadState >= LoadState.Ready)
            {
                carouselLoadStarted = false;
                attachCarouselSubtree();
                onLoaded(true);
                return;
            }

            carouselLoadStarted = true;
            LoadComponentAsync(CarouselForTest, loaded =>
            {
                carouselLoadStarted = false;

                if (IsDisposed)
                {
                    loaded.Expire();
                    onLoaded(false);
                    return;
                }

                CarouselForTest = loaded;
                attachCarouselSubtree();
                onLoaded(true);
            }, scheduler: scheduler);
        }

        private void loadCarouselSubtree()
        {
            carouselContainer.Alpha = 1;

            if (carouselSubtreeAttached)
                return;

            if (CarouselForTest.LoadState < LoadState.Ready)
            {
                startDeferredCarouselLoad();
                return;
            }

            attachCarouselSubtree();
        }

        private void startDeferredCarouselLoad()
        {
            if (carouselSubtreeAttached || carouselLoadStarted)
                return;

            if (CarouselForTest.LoadState >= LoadState.Ready)
            {
                attachCarouselSubtree();
                return;
            }

            carouselLoadStarted = true;
            LoadComponentAsync(CarouselForTest, loaded =>
            {
                carouselLoadStarted = false;

                if (IsDisposed)
                {
                    loaded.Expire();
                    return;
                }

                CarouselForTest = loaded;
                attachCarouselSubtree();

                if (!initialCarouselRevealPending)
                    carouselContainer.Alpha = 1;
            });
        }

        private void attachCarouselSubtree()
        {
            if (carouselSubtreeAttached)
                return;

            carouselContainer.AddRange(new Drawable[] { CarouselForTest, noResultsPlaceholder });
            carouselSubtreeAttached = true;
        }

        #region Selection debounce

        private BeatmapInfo? debounceQueuedSelection;
        private BeatmapInfo? scopedSelectionRestorePending;
        private double debounceElapsedTime;
        private bool isEnsuringGlobalBeatmapValid;
        private bool preserveGlobalBeatmapSelectionUntilFilterSettles;

        private void debounceQueueSelection(BeatmapInfo beatmap)
        {
            debounceQueuedSelection = beatmap;
            debounceElapsedTime = 0;
        }

        private void updateDebounce()
        {
            if (debounceQueuedSelection == null) return;

            double elapsed = Clock.ElapsedFrameTime;

            // When a key is being held, assume the user is traversing the carousel using key repeat.
            // We want to change panels less often in this state (basically making debounce longer than initial key repeat, at least).
            double debounceInterval = inputManager.CurrentState.Keyboard.Keys.HasAnyButtonPressed ? SELECTION_DEBOUNCE * 2 : SELECTION_DEBOUNCE;

            // avoid debounce running early if there's a single long frame.
            if (!DebugUtils.IsNUnitRunning && Clock.FramesPerSecond > 0)
                elapsed = Math.Min(1000 / Clock.FramesPerSecond, elapsed);

            debounceElapsedTime += elapsed;

            if (debounceElapsedTime >= debounceInterval)
                performDebounceSelection();
        }

        private bool performDebounceSelection()
        {
            long selectionCommitStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;

            try
            {
                BeatmapInfo? selection = debounceQueuedSelection;

                if (selection == null)
                    return false;

                debounceQueuedSelection = null;
                debounceElapsedTime = 0;

                if (scopedSelectionRestorePending?.Equals(selection) == true)
                    scopedSelectionRestorePending = null;

                if (Beatmap.Value.BeatmapInfo.Equals(selection))
                    return false;

                long workingBeatmapStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
                var workingBeatmap = beatmaps.GetWorkingBeatmap(selection);

                if (workingBeatmapStart != 0)
                    MaxDebouncedWorkingBeatmapLookupMsForTest = Math.Max(MaxDebouncedWorkingBeatmapLookupMsForTest, Stopwatch.GetElapsedTime(workingBeatmapStart).TotalMilliseconds);

                long validationStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
                bool isValid = checkBeatmapValidForSelection(workingBeatmap.BeatmapInfo);

                if (validationStart != 0)
                    MaxDebouncedSelectionValidationMsForTest = Math.Max(MaxDebouncedSelectionValidationMsForTest, Stopwatch.GetElapsedTime(validationStart).TotalMilliseconds);

                if (!isValid)
                    return false;

                long beatmapUpdateStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
                Beatmap.Value = workingBeatmap;

                if (beatmapUpdateStart != 0)
                    MaxBeatmapValueUpdateMsForTest = Math.Max(MaxBeatmapValueUpdateMsForTest, Stopwatch.GetElapsedTime(beatmapUpdateStart).TotalMilliseconds);

                return true;
            }
            finally
            {
                if (selectionCommitStart != 0)
                    MaxDebouncedSelectionCommitMsForTest = Math.Max(MaxDebouncedSelectionCommitMsForTest, Stopwatch.GetElapsedTime(selectionCommitStart).TotalMilliseconds);
            }
        }

        private void cancelDebounceSelection()
        {
            debounceQueuedSelection = null;
            scopedSelectionRestorePending = null;
            debounceElapsedTime = 0;
        }

        #endregion

        #region Audio

        [Resolved]
        private MusicController music { get; set; } = null!;

        private readonly WeakReference<ITrack?> lastTrack = new WeakReference<ITrack?>(null);

        /// <summary>
        /// Ensures some music is playing for the current track.
        /// Will resume playback from a manual user pause if the track has changed.
        /// </summary>
        private void ensurePlayingSelected()
        {
            if (!ControlGlobalMusic)
                return;

            ITrack track = music.CurrentTrack;

            bool isNewTrack = !lastTrack.TryGetTarget(out var last) || last != track;

            if (!track.IsRunning && (music.UserPauseRequested != true || isNewTrack))
            {
                Logger.Log($"Song select decided to {nameof(ensurePlayingSelected)}");

                // Only restart playback if a new track.
                // This is important so that when exiting gameplay, the track is not restarted back to the preview point.
                music.Play(isNewTrack);
            }

            lastTrack.SetTarget(track);
        }

        private bool isHandlingLooping;

        private void beginLooping()
        {
            Debug.Assert(!isHandlingLooping);

            isHandlingLooping = true;

            ensureTrackLooping(Beatmap.Value, TrackChangeDirection.None);

            music.TrackChanged += ensureTrackLooping;
        }

        private void endLooping()
        {
            // may be called multiple times during screen exit process.
            if (!isHandlingLooping)
                return;

            ezPreviewManager.StopPreview();

            music.CurrentTrack.Looping = isHandlingLooping = false;

            music.TrackChanged -= ensureTrackLooping;
        }

        private void ensureTrackLooping(IWorkingBeatmap beatmap, TrackChangeDirection changeDirection)
        {
            // 主 BGM 在 storyboard 里的谱面，预览开关关了也得让 storyboard 把音乐播出来。
            // BMS 用自己的 BmsChartPreviewPlayer（ControlGlobalMusic=false），那条路本来就无条件播，不走这里。
            bool storyboardCarriesMusic = ControlGlobalMusic && StoryboardSampleInfoExtensions.CarriesBackgroundMusicIn(beatmap);

            if (!ezPreviewManager.StartPreview(beatmap, ignoreEnabled: storyboardCarriesMusic) && keySoundPreview.Value == 0)
            {
                ezPreviewManager.StopPreview();
            }
        }

        #endregion

        #region Selection handling

        /// <summary>
        /// Finalises selection on the given <see cref="BeatmapInfo"/> and runs the provided action if possible.
        /// </summary>
        /// <param name="beatmap">The beatmap which should be selected. If not provided, the current globally selected beatmap will be used.</param>
        /// <param name="startAction">The action to perform if conditions are met to be able to proceed. May not be invoked if in an invalid state.</param>
        /// <param name="refetchWorkingBeatmap">
        /// Whether to force a new <see cref="WorkingBeatmap"/> from the database before <paramref name="startAction"/>.
        /// Required for the editor so difficulty files are re-read. Gameplay leaves this false so <see cref="PlayerLoader"/> can appear first.
        /// </param>
        protected void SelectAndRun(BeatmapInfo beatmap, Action startAction, bool refetchWorkingBeatmap = false)
        {
            if (!this.IsCurrentScreen())
                return;

            if (!checkBeatmapValidForSelection(beatmap))
                return;

            // To ensure sanity, cancel any pending selection as we are about to force a selection.
            // Carousel selection will update to the forced selection via a call of `ensureGlobalBeatmapValid` below, or when song select becomes current again.
            cancelDebounceSelection();

            Beatmap.Value = beatmaps.GetWorkingBeatmap(beatmap, refetchWorkingBeatmap);

            if (Beatmap.IsDefault)
                return;

            onEzGameplayStart();

            startAction();
        }

        /// <summary>
        /// Prepares the proposed beatmap for global selection based on a carousel user-performed action.
        /// </summary>
        /// <remarks>
        /// Calling this method will:
        /// - Immediately update the selection the carousel.
        /// - After <see cref="SELECTION_DEBOUNCE"/>, update the global beatmap. This in turn causes song select visuals (title, details, leaderboard) to update.
        ///   This debounce is intended to avoid high overheads from churning lookups while a user is changing selection via rapid keyboard operations.
        /// </remarks>
        /// <param name="groupedBeatmap">The beatmap to be selected.</param>
        private void queueBeatmapSelection(GroupedBeatmap groupedBeatmap)
        {
            if (!this.IsCurrentScreen())
                return;

            if (preserveGlobalBeatmapSelectionUntilFilterSettles)
            {
                preserveGlobalBeatmapSelection();
                return;
            }

            if (scopedSelectionRestorePending != null && !groupedBeatmap.Beatmap.Equals(scopedSelectionRestorePending))
            {
                CarouselForTest.CurrentGroupedBeatmap = new GroupedBeatmap(null, scopedSelectionRestorePending);
                return;
            }

            CarouselForTest.CurrentGroupedBeatmap = groupedBeatmap;

            // Debounce consideration is to avoid beatmap churn on key repeat selection.
            debounceQueueSelection(groupedBeatmap.Beatmap);
        }

        private bool ensureGlobalBeatmapValid(bool refetch = false)
        {
            if (!this.IsCurrentScreen() || isEnsuringGlobalBeatmapValid)
                return false;

            if (!CarouselForTest.IsLoaded)
            {
                preserveGlobalBeatmapSelection();
                return false;
            }

            isEnsuringGlobalBeatmapValid = true;

            try
            {
                // The queued carousel selection was already resolved and validated before updating the global beatmap.
                // Avoid resolving the same beatmap again during the result-publication update.
                if (performDebounceSelection())
                    return true;

                // While filtering, let's not ever attempt to change selection.
                // Preserve a valid explicit selection so the filter can remap it when results are presented.
                if (IsFiltering)
                {
                    preserveGlobalBeatmapSelection();
                    return false;
                }

                // Refetch only if explicitly requested (e.g. when returning to screen after potential external changes).
                // Avoid refetching during normal beatmap selection to prevent unnecessary cache invalidation and memory spikes.
                if (!refetch && !Beatmap.IsDefault)
                {
                    var id = Beatmap.Value.BeatmapInfo.ID;

                    long presenceCheckStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
                    bool stillPresent = realm.Run(r =>
                    {
                        var found = r.Find<BeatmapInfo>(id);
                        return found?.BeatmapSet is { DeletePending: false };
                    });

                    if (presenceCheckStart != 0)
                        MaxGlobalBeatmapPresenceCheckMsForTest = Math.Max(MaxGlobalBeatmapPresenceCheckMsForTest, Stopwatch.GetElapsedTime(presenceCheckStart).TotalMilliseconds);

                    if (!stillPresent)
                    {
                        Beatmap.SetDefault();
                        long randomSelectionStart = Stopwatch.GetTimestamp();
                        bool picked = CarouselForTest.NextRandom();
                        recordNextRandomSelection(randomSelectionStart, refetch, "missing-beatmap");
                        performDebounceSelection();
                        return picked;
                    }
                }

                long workingBeatmapStart = Stopwatch.GetTimestamp();
                var currentBeatmap = beatmaps.GetWorkingBeatmap(Beatmap.Value.BeatmapInfo, refetch);
                MaxGetWorkingBeatmapForSelectionMsForTest = Math.Max(MaxGetWorkingBeatmapForSelectionMsForTest, Stopwatch.GetElapsedTime(workingBeatmapStart).TotalMilliseconds);

                long validityCheckStart = Stopwatch.GetTimestamp();
                bool validSelection = checkBeatmapValidForSelection(currentBeatmap.BeatmapInfo);
                MaxCheckBeatmapValidForSelectionMsForTest = Math.Max(MaxCheckBeatmapValidForSelectionMsForTest, Stopwatch.GetElapsedTime(validityCheckStart).TotalMilliseconds);

                if (validSelection)
                {
                    CarouselForTest.CurrentBeatmap = currentBeatmap.BeatmapInfo;
                    return true;
                }

                // If there was no beatmap selected, pick a random one.
                if (Beatmap.IsDefault)
                {
                    long randomSelectionStart = Stopwatch.GetTimestamp();
                    validSelection = CarouselForTest.NextRandom();
                    recordNextRandomSelection(randomSelectionStart, refetch, "default-beatmap");
                    performDebounceSelection();
                    return validSelection;
                }

                // If a previous non-default selection became non-valid, it was likely hidden or deleted.
                if (!validSelection)
                {
                    // In the case a difficulty was hidden or removed, prefer selecting another difficulty from the same set.
                    var activeSet = currentBeatmap.BeatmapSetInfo;

                    var validBeatmaps = activeSet.Beatmaps.Where(checkBeatmapValidForSelection).ToArray();

                    if (validBeatmaps.Any())
                    {
                        var beatmap = difficultyRecommender?.GetRecommendedBeatmap(validBeatmaps) ?? validBeatmaps.First();
                        CarouselForTest.CurrentBeatmap = beatmap;
                        debounceQueueSelection(beatmap);
                        return true;
                    }
                }

                // If all else fails, use the default beatmap, then try a random selection.
                Beatmap.SetDefault();
                long fallbackSelectionStart = Stopwatch.GetTimestamp();
                validSelection = CarouselForTest.NextRandom();
                recordNextRandomSelection(fallbackSelectionStart, refetch, "invalid-selection-fallback");
                performDebounceSelection();

                return validSelection;
            }
            finally
            {
                isEnsuringGlobalBeatmapValid = false;
            }
        }

        private void recordNextRandomSelection(long startTimestamp, bool refetch, string path)
        {
            double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
            if (elapsedMs <= MaxNextRandomForSelectionMsForTest)
                return;

            MaxNextRandomForSelectionMsForTest = elapsedMs;
            MaxNextRandomSelectionContextForTest =
                $"path={path};refetch={refetch};carouselLoaded={CarouselForTest.IsLoaded};"
                + $"carouselDeferred={CarouselInitialisationDeferred};filterCount={CarouselForTest.FilterCount};"
                + $"filtering={IsFiltering};presented={CarouselItemsPresented};beatmapDefault={Beatmap.IsDefault}";
        }

        private void preserveGlobalBeatmapSelection()
            => preserveGlobalBeatmapSelection(Ruleset.Value, showConvertedBeatmaps.Value);

        private void preserveGlobalBeatmapSelection(RulesetInfo? ruleset, bool allowConvertedBeatmaps)
        {
            if (Beatmap.IsDefault || !checkBeatmapValidForSelection(Beatmap.Value.BeatmapInfo, ruleset, allowConvertedBeatmaps))
                return;

            preserveGlobalBeatmapSelectionUntilFilterSettles = true;
            cancelDebounceSelection();
            CarouselForTest.CurrentGroupedBeatmap = new GroupedBeatmap(null, Beatmap.Value.BeatmapInfo);
        }

        private bool checkBeatmapValidForSelection(BeatmapInfo beatmap)
            => checkBeatmapValidForSelection(beatmap, Ruleset.Value, showConvertedBeatmaps.Value);

        private bool checkBeatmapValidForSelection(BeatmapInfo beatmap, RulesetInfo? ruleset, bool allowConvertedBeatmaps)
        {
            if (ruleset != null && !beatmap.AllowGameplayWithRuleset(ruleset, allowConvertedBeatmaps))
                return false;

            if (beatmap.Hidden)
                return false;

            if (beatmap.BeatmapSet == null)
                return false;

            if (beatmap.BeatmapSet.Protected || beatmap.BeatmapSet.DeletePending)
                return false;

            return true;
        }

        #endregion

        #region Transitions

        public override void OnEntering(ScreenTransitionEvent e)
        {
            if (EzStartupTuning.PauseSettingsPreloadDuringSongSelectWork)
            {
                settingsPreloadPausedForEntry = true;
                startupContentPreloader?.PauseSettingsPreload();
            }

            onEzSongSelectEntering(e);
            base.OnEntering(e);
            setBackgroundWeatherContext(isMainMenu: false);

            this.FadeIn();
            onArrivingAtScreen();
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            createFooterButtons();
            base.OnResuming(e);
            setBackgroundWeatherContext(isMainMenu: false);

            this.FadeIn(fade_duration, Easing.OutQuint);
            onArrivingAtScreen();

            // 保持原样
            ensureGlobalBeatmapValid(refetch: true);

            if (detailsArea?.IsLoaded == true)
                detailsArea.Refresh();

            if (ControlGlobalMusic)
            {
                // restart playback on returning to song select, regardless.
                // not sure this should be a permanent thing (we may want to leave a user pause paused even on returning)
                music.ResetTrackAdjustments();
                music.Play(requestedByUser: true);
            }
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            resumeSettingsPreloadForEntry();

            CarouselForTest.VisuallyFocusSelected = true;

            this.FadeOut(fade_duration, Easing.OutQuint);
            onLeavingScreen();

            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            resumeSettingsPreloadForEntry();

            this.FadeOut(fade_duration, Easing.OutQuint);
            onLeavingScreen();

            return base.OnExiting(e);
        }

        private void resumeSettingsPreloadForEntry()
        {
            if (!settingsPreloadPausedForEntry)
                return;

            settingsPreloadPausedForEntry = false;
            startupContentPreloader?.ResumeSettingsPreload();
        }

        /// <summary>
        /// 获取当前过滤后的谱面列表（无谱包头，仅难度）。
        /// 直接委托给 BeatmapCarousel.GetFilteredBeatmaps()，利用其内部优化。
        /// </summary>
        private IReadOnlyList<BeatmapInfo> getFilteredBeatmaps()
        {
            return CarouselForTest.GetFilteredBeatmaps();
        }

        private void onArrivingAtScreen()
        {
            manageCollectionsDialog?.FilteredBeatmapsProvider = getFilteredBeatmaps;

            modSelectOverlay.Beatmap.BindTo(Beatmap);
            modSelectOverlay.Ruleset.BindTo(Ruleset);
            // required due to https://github.com/ppy/osu-framework/issues/3218
            modSelectOverlay.SelectedMods.Disabled = false;
            modSelectOverlay.SelectedMods.BindTo(Mods);

            CarouselForTest.VisuallyFocusSelected = false;

            updateWedgeVisibility();

            if (ControlGlobalMusic)
            {
                // Avoid abruptly starting playback at preview point.
                // Importantly, this should be done before looping is setup to ensure we get the correct imminent `IsPlaying` state.
                if (!music.IsPlaying)
                {
                    music.DuckMomentarily(0, new DuckParameters
                    {
                        DuckDuration = 0,
                        DuckVolumeTo = 0,
                        RestoreDuration = 800,
                        RestoreEasing = Easing.OutQuint
                    });
                }

                beginLooping();
            }

            Beatmap.BindValueChanged(updateVariousState, true);
            Ruleset.BindValueChanged(updateBeatmapPreviewSelection);
            Mods.BindValueChanged(updatePreviewSelectionFromModsChange, true);
        }

        private void updateVariousState(ValueChangedEvent<WorkingBeatmap> e)
        {
            if (!this.IsCurrentScreen())
                return;

            // An explicit global selection supersedes any pending carousel suggestion.
            cancelDebounceSelection();
            ensureGlobalBeatmapValid();

            ensurePlayingSelected();
            updateBackgroundDim();
            updateWedgeVisibility();
            fetchOnlineInfo(force: ReferenceEquals(e.OldValue, e.NewValue));

            updateBeatmapPreviewSelection();
        }

        private void updateBeatmapPreviewSelection(ValueChangedEvent<RulesetInfo> _)
            => updateBeatmapPreviewSelection();

        private void updatePreviewSelectionFromModsChange(ValueChangedEvent<IReadOnlyList<Mod>> e)
        {
            previewOverlayModSettingTracker?.Dispose();
            previewOverlayModSettingTracker = null;

            if (e.NewValue.Any())
            {
                previewOverlayModSettingTracker = new ModSettingChangeTracker(e.NewValue);
                previewOverlayModSettingTracker.SettingChanged += _ => Scheduler.AddOnce(schedulePreviewSelectionReload);
            }

            schedulePreviewSelectionReload();
        }

        private void schedulePreviewSelectionReload()
        {
            previewModReloadDebounce?.Cancel();
            previewModReloadDebounce = Scheduler.AddDelayed(() =>
            {
                previewModReloadDebounce = null;
                updateBeatmapPreviewSelection(forceReload: true);
            }, preview_mod_reload_debounce);
        }

        private void updateBeatmapPreviewSelection(bool forceReload = false)
        {
            cancelScheduledPreviewSelectionReload();

            if (!this.IsCurrentScreen())
                return;

            if (!ezBeatmapPreviewOverlay.ExpandedState.Value)
                return;

            previewPlayableCancellation?.Cancel();
            previewPlayableCancellation?.Dispose();
            previewPlayableCancellation = new CancellationTokenSource();
            var token = previewPlayableCancellation.Token;

            var workingBeatmap = Beatmap.Value;
            var ruleset = Ruleset.Value;
            var selectedMods = Mods.Value;

            Task.Run(() =>
            {
                try
                {
                    if (token.IsCancellationRequested) return;

                    var playable = workingBeatmap.GetPlayableBeatmap(ruleset, selectedMods, token);

                    Schedule(() => ezBeatmapPreviewOverlay.UpdateSelection(playable, ruleset, forceReload));
                }
                catch (OperationCanceledException)
                {
                    // ignore
                }
            }, token);
        }

        private void cancelScheduledPreviewSelectionReload()
        {
            previewModReloadDebounce?.Cancel();
            previewModReloadDebounce = null;
        }

        private void onLeavingScreen()
        {
            EzDisplayTagAltHighlight.Reset();
            modRestoreController.Reset();

            restoreBackground();

            manageCollectionsDialog?.FilteredBeatmapsProvider = null;

            ezBeatmapPreviewOverlay.SuspendForScreenExit();

            Beatmap.ValueChanged -= updateVariousState;
            Ruleset.ValueChanged -= updateBeatmapPreviewSelection;
            Mods.ValueChanged -= updatePreviewSelectionFromModsChange;

            previewOverlayModSettingTracker?.Dispose();
            previewOverlayModSettingTracker = null;

            cancelScheduledPreviewSelectionReload();

            previewPlayableCancellation?.Cancel();
            previewPlayableCancellation?.Dispose();
            previewPlayableCancellation = null;

            modSelectOverlay.SelectedMods.UnbindFrom(Mods);
            modSelectOverlay.Ruleset.UnbindFrom(Ruleset);
            modSelectOverlay.Beatmap.UnbindFrom(Beatmap);
            modSelectOverlay.Hide();

            updateWedgeVisibility();

            endLooping();
        }

        protected override void LogoArriving(OsuLogo logo, bool resuming)
        {
            base.LogoArriving(logo, resuming);

            if (!ShowOsuLogo)
                return;

            if (logo.Alpha > 0.8f && resuming)
                Footer?.StartTrackingLogo(logo, 400, Easing.OutQuint);
            else
            {
                logo.Hide();
                logo.ScaleTo(0.2f);
                Footer?.StartTrackingLogo(logo);
            }

            logo.FadeIn(240, Easing.OutQuint);
            logo.ScaleTo(logo_scale, 240, Easing.OutQuint);

            logo.Action = () =>
            {
                ensureGlobalBeatmapValid();
                SelectAndRun(Beatmap.Value.BeatmapInfo, OnStart);
                return false;
            };
        }

        protected override void LogoSuspending(OsuLogo logo)
        {
            base.LogoSuspending(logo);

            if (!ShowOsuLogo)
                return;

            Footer?.StopTrackingLogo();
        }

        protected override void LogoExiting(OsuLogo logo)
        {
            base.LogoExiting(logo);

            if (!ShowOsuLogo)
                return;

            Footer?.StopTrackingLogo();

            logo.ScaleTo(0.2f, 120, Easing.Out);
            logo.FadeOut(120, Easing.Out);
        }

        private void updateWedgeVisibility()
        {
            // Ensure we don't show an invalid selection before the carousel has finished initially filtering.
            // This avoids a flicker of a placeholder or invalid beatmap before a proper selection.
            //
            // After the carousel finishes filtering, it will attempt a selection then call this method again.
            if (!CarouselItemsPresented && !checkBeatmapValidForSelection(Beatmap.Value.BeatmapInfo))
            {
                FilterControl.Show();
                return;
            }

            if (CarouselForTest.VisuallyFocusSelected)
            {
                titleWedge.Hide();
                detailsArea?.Hide();
                FilterControl.Hide();
            }
            else
            {
                titleWedge.Show();
                detailsArea?.Show();
                FilterControl.Show();
            }
        }

        protected override BackgroundScreen? CreateBackground()
        {
            // While the Ez skin editor is open, keep the global (main menu) background alive.
            if (EzSkinEditorActiveState.Active)
                return null;

            return useEzBackground.Value
                ? new BackgroundScreenDefault()
                : new BackgroundScreenBeatmap(Beatmap.Value, BackgroundWeatherUsage.SongSelect);
        }

        private void setBackgroundWeatherContext(bool isMainMenu)
        {
            if (CurrentBackgroundScreen is BackgroundScreenDefault background)
                background.SetMainMenuContext(isMainMenu);
        }

        // Drops the beatmap background already on screen and hides the menu background resumed under it.
        internal void SuspendForSkinEditor()
        {
            DetachOwnedBackground();
            EzSkinEditorActiveState.SuppressBackgroundDraw(CurrentBackgroundScreen);
            ezBeatmapPreviewOverlay.SetPlaybackSuspended(true);
        }

        internal void ResumeFromSkinEditor()
        {
            EzSkinEditorActiveState.RestoreBackgroundDraw();
            ezBeatmapPreviewOverlay.SetPlaybackSuspended(false);
        }

        private void updateBackgroundDim()
        {
            // Reapplying dim here would push blur back onto a beatmap background the editor just dropped,
            // and ApplyToBackground throws once that background is gone.
            if (useEzBackground.Value || EzSkinEditorActiveState.Active || CurrentBackgroundScreen == null)
                return;

            ApplyToBackground(backgroundModeBeatmap =>
            {
                backgroundModeBeatmap.Beatmap = Beatmap.Value;

                // [Ez] Only while acrylic UI is on: apply gameplay DimLevel / BlurLevel.
                // Off = official IgnoreUserSettings path (fixed 0.1 dim; SongSelectBackgroundBlur only).
                // 关掉用户变暗后仍回到选歌的 0.1。亚克力开着时选歌本身用用户设置，但这个回退值要留着。
                backgroundModeBeatmap.DimWhenUserSettingsIgnored.Value = 0.1f;

                if (EzMaterialOverlayAlpha.IsEnabled(materialUiMode.Value))
                    backgroundModeBeatmap.IgnoreUserSettings.Value = false;
                else
                    backgroundModeBeatmap.IgnoreUserSettings.Value = true;

                // Required to undo results screen dimming the background.
                // Probably needs more thought because this needs to be in every `ApplyToBackground` currently to restore sane defaults.
                backgroundModeBeatmap.FadeColour(Color4.White, 250);

                bool backgroundRevealActive = revealBackgroundDelegate?.State == ScheduledDelegate.RunState.Running || revealBackgroundDelegate?.State == ScheduledDelegate.RunState.Complete;
                backgroundModeBeatmap.BlurAmount.Value = configBackgroundBlur.Value && !backgroundRevealActive ? 20 : 0f;
            });
        }

        #endregion

        #region Filtering

        /// <summary>
        /// Whether the carousel has finished initial presentation of beatmap panels.
        /// </summary>
        public bool CarouselItemsPresented { get; private set; }

        /// <summary>
        /// Whether the carousel is or will be undergoing a filter operation.
        /// </summary>
        public bool IsFiltering => CarouselForTest.IsFiltering || filterDebounce?.State == ScheduledDelegate.RunState.Waiting;

        private const double filter_delay = 250;
        public const double REVEAL_BACKGROUND_DELAY = 200;

        private ScheduledDelegate? filterDebounce;

        private void criteriaChanged(FilterCriteria criteria)
        {
            if (CarouselInitialisationDeferred && !CarouselForTest.IsLoaded)
            {
                initialCarouselFilterCriteria = criteria;
                return;
            }

            initialCarouselFilterCriteria = null;
            filterDebounce?.Cancel();

            // The first filter needs to be applied immediately as this triggers the initial carousel load.
            bool isFirstFilter = filterDebounce == null;

            // Criteria change may have included a ruleset change which made the current selection invalid.
            bool isSelectionValid = checkBeatmapValidForSelection(Beatmap.Value.BeatmapInfo, criteria.Ruleset, criteria.AllowConvertedBeatmaps);
            bool selectionCompatibilityChanged = CarouselForTest.Criteria is { } previousCriteria
                                                 && (!EqualityComparer<RulesetInfo?>.Default.Equals(previousCriteria.Ruleset, criteria.Ruleset)
                                                     || previousCriteria.AllowConvertedBeatmaps != criteria.AllowConvertedBeatmaps);

            if (isSelectionValid
                && selectionCompatibilityChanged
                && scopedSelectionRestorePending == null
                && criteria.SelectedBeatmapSet == null
                && criteria.SearchTerms.Length == 0)
                preserveGlobalBeatmapSelection(criteria.Ruleset, criteria.AllowConvertedBeatmaps);

            filterDebounce = Scheduler.AddDelayed(() => CarouselForTest.Filter(criteria, !isSelectionValid), GetFilterScheduleDelay(isFirstFilter, isSelectionValid));
        }

        /// <summary>
        /// Delay before applying carousel filter. Overridable for startup enter-path staggering.
        /// </summary>
        protected virtual double GetFilterScheduleDelay(bool isFirstFilter, bool isSelectionValid)
        {
            double? ezDelay = onEzGetFilterScheduleDelay(isFirstFilter);
            if (ezDelay.HasValue)
                return ezDelay.Value;

            return isFirstFilter || !isSelectionValid ? 0 : filter_delay;
        }

        partial void onEzSongSelectEntering(ScreenTransitionEvent e);

        partial void onEzSongSelectBackgroundRevealed(bool revealed);

        private partial double? onEzGetFilterScheduleDelay(bool isFirstFilter);

        partial void onEzCarouselItemsPresented();

        partial void onEzGameplayStart();

        private void newItemsPresented(IEnumerable<CarouselItem> carouselItems)
        {
            if (CarouselForTest.Criteria == null)
                return;

            long presentationStart = Stopwatch.GetTimestamp();
            long phaseStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            double traceMs = 0;
            double noResultsMs = 0;
            double statusMs = 0;
            double selectionMs = 0;
            double wedgeMs = 0;

            CarouselItemsPresented = true;
            onEzCarouselItemsPresented();

            if (phaseStart != 0)
            {
                traceMs = Stopwatch.GetElapsedTime(phaseStart).TotalMilliseconds;
                MaxCarouselReadyTraceMsForTest = Math.Max(MaxCarouselReadyTraceMsForTest, traceMs);
            }

            phaseStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            (double noResultsVisibilityMs, double resultGradientMs) = updateNoResultsPlaceholder();

            if (phaseStart != 0)
            {
                noResultsMs = Stopwatch.GetElapsedTime(phaseStart).TotalMilliseconds;
                MaxNoResultsPlaceholderUpdateMsForTest = Math.Max(MaxNoResultsPlaceholderUpdateMsForTest, noResultsMs);
                MaxNoResultsVisibilityUpdateMsForTest = Math.Max(MaxNoResultsVisibilityUpdateMsForTest, noResultsVisibilityMs);
                MaxResultGradientUpdateMsForTest = Math.Max(MaxResultGradientUpdateMsForTest, resultGradientMs);
            }

            phaseStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            FilterControl.StatusText = SongSelectStrings.MatchesCount(CarouselForTest.MatchedBeatmapsCount);

            if (phaseStart != 0)
            {
                statusMs = Stopwatch.GetElapsedTime(phaseStart).TotalMilliseconds;
                MaxFilterStatusUpdateMsForTest = Math.Max(MaxFilterStatusUpdateMsForTest, statusMs);
            }

            bool deferInitialSelectionValidation = CarouselInitialisationDeferred
                                                   && CarouselForTest.FilterCount == 1
                                                   && !preserveGlobalBeatmapSelectionUntilFilterSettles
                                                   && debounceQueuedSelection == null;
            phaseStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;

            // If there's already a selection update in progress, let's not interrupt it.
            // Interrupting could cause the debounce interval to be reduced.
            //
            // `ensureGlobalBeatmapValid` is run post-selection which will resolve any pending incompatibilities (see `Beatmap` bindable callback).
            if (preserveGlobalBeatmapSelectionUntilFilterSettles)
            {
                long validationStart = Stopwatch.GetTimestamp();
                ensureGlobalBeatmapValid();
                MaxEnsureGlobalBeatmapValidMsForTest = Math.Max(MaxEnsureGlobalBeatmapValidMsForTest, Stopwatch.GetElapsedTime(validationStart).TotalMilliseconds);

                if (!CarouselForTest.IsFiltering)
                    preserveGlobalBeatmapSelectionUntilFilterSettles = false;
            }
            else if (deferInitialSelectionValidation)
                scheduleInitialGlobalBeatmapValidation();
            else if (debounceQueuedSelection == null)
            {
                long validationStart = Stopwatch.GetTimestamp();
                ensureGlobalBeatmapValid();
                MaxEnsureGlobalBeatmapValidMsForTest = Math.Max(MaxEnsureGlobalBeatmapValidMsForTest, Stopwatch.GetElapsedTime(validationStart).TotalMilliseconds);
            }

            if (phaseStart != 0)
            {
                selectionMs = Stopwatch.GetElapsedTime(phaseStart).TotalMilliseconds;
                MaxInitialSelectionPreparationMsForTest = Math.Max(MaxInitialSelectionPreparationMsForTest, selectionMs);
            }

            if (!deferInitialSelectionValidation)
            {
                phaseStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
                updateWedgeVisibility();

                if (phaseStart != 0)
                {
                    wedgeMs = Stopwatch.GetElapsedTime(phaseStart).TotalMilliseconds;
                    MaxWedgeVisibilityUpdateMsForTest = Math.Max(MaxWedgeVisibilityUpdateMsForTest, wedgeMs);
                }
            }

            double presentationMs = Stopwatch.GetElapsedTime(presentationStart).TotalMilliseconds;

            if (presentationMs > MaxNewItemsPresentedMsForTest)
            {
                MaxNewItemsPresentedMsForTest = presentationMs;
                MaxNewItemsPresentedPhaseSummaryForTest =
                    $"trace={traceMs:F1}ms noResults={noResultsMs:F1}ms visibility={noResultsVisibilityMs:F1}ms gradient={resultGradientMs:F1}ms "
                    + $"status={statusMs:F1}ms selection={selectionMs:F1}ms wedge={wedgeMs:F1}ms";
            }
        }

        private void scheduleInitialGlobalBeatmapValidation()
        {
            if (initialGlobalBeatmapValidationScheduled)
                return;

            initialGlobalBeatmapValidationScheduled = true;
            initialGlobalBeatmapValidationDeferred = true;
            Scheduler.AddDelayed(() =>
            {
                initialGlobalBeatmapValidationScheduled = false;

                if (IsDisposed || !this.IsCurrentScreen() || !CarouselItemsPresented)
                    return;

                long validationStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
                ensureGlobalBeatmapValid();
                initialGlobalBeatmapValidationCompleted = true;

                if (validationStart != 0)
                    MaxEnsureGlobalBeatmapValidMsForTest = Math.Max(MaxEnsureGlobalBeatmapValidMsForTest, Stopwatch.GetElapsedTime(validationStart).TotalMilliseconds);

                updateWedgeVisibility();
            }, 1);
        }

        private (double visibilityMs, double gradientMs) updateNoResultsPlaceholder()
        {
            long visibilityStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            int count = CarouselForTest.MatchedBeatmapsCount;

            if (count == 0)
            {
                if (noResultsPlaceholder.State.Value == Visibility.Hidden)
                {
                    // Duck audio temporarily when the no results placeholder becomes visible.
                    //
                    // Temporary ducking makes it easier to avoid scenarios where the ducking interacts badly
                    // with other global UI components (like overlays).
                    music.DuckMomentarily(400, new DuckParameters
                    {
                        DuckVolumeTo = 1,
                        DuckCutoffTo = 500,
                        DuckDuration = 250,
                        RestoreDuration = 2000,
                    });

                    noResultsPlaceholder.Show();
                }

                noResultsPlaceholder.Filter = CarouselForTest.Criteria!;
            }
            else if (noResultsPlaceholder.State.Value != Visibility.Hidden)
            {
                noResultsPlaceholder.Hide();
            }

            double visibilityMs = visibilityStart == 0 ? 0 : Stopwatch.GetElapsedTime(visibilityStart).TotalMilliseconds;
            long gradientStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            bool expandGradient = count == 0;

            if (noResultsGradientExpanded != expandGradient)
            {
                rightGradientBackground.ResizeWidthTo(expandGradient ? 3 : 1, expandGradient ? 1000 : 400, Easing.OutPow10);
                noResultsGradientExpanded = expandGradient;
            }

            double gradientMs = gradientStart == 0 ? 0 : Stopwatch.GetElapsedTime(gradientStart).TotalMilliseconds;

            return (visibilityMs, gradientMs);
        }

        #endregion

        #region Background reveal

        private ScheduledDelegate? revealBackgroundDelegate;

        public CursorContainer? Cursor => null;
        bool IProvideCursor.ProvidingUserCursor => revealBackgroundDelegate?.Completed == true;

        protected override bool OnHover(HoverEvent e) => true;

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            var containingInputManager = GetContainingInputManager();

            // I don't know why this works, but it does.
            // If the carousel panels are hovered, hovered no longer contains the screen.
            // Maybe there's a better way of doing this, but I couldn't immediately find a good setup.
            bool mouseDownPriority = containingInputManager!.HoveredDrawables.Contains(this);

            // Touch input synthesises right clicks, which allow absolute scroll of the carousel.
            // For simplicity, disable this functionality on mobile.
            bool isTouchInput = e.CurrentState.Mouse.LastSource is ISourcedFromTouch;

            if (CarouselForTest.IsLoaded && !CarouselForTest.AbsoluteScrolling && !isTouchInput && mouseDownPriority && revealBackgroundDelegate == null)
            {
                revealBackgroundDelegate = Scheduler.AddDelayed(() =>
                {
                    if (containingInputManager.DraggedDrawable != null)
                    {
                        revealBackgroundDelegate = null;
                        return;
                    }

                    mainContent.ResizeWidthTo(1.2f, 600, Easing.OutQuint);
                    mainContent.ScaleTo(1.2f, 600, Easing.OutQuint);
                    mainContent.FadeOut(200, Easing.OutQuint);

                    skinnableContent.ResizeWidthTo(1.2f, 600, Easing.OutQuint);
                    skinnableContent.ScaleTo(1.2f, 600, Easing.OutQuint);
                    skinnableContent.FadeOut(200, Easing.OutQuint);

                    ezBeatmapPreviewOverlay.SetSongSelectBackgroundRevealed(true);
                    onEzSongSelectBackgroundRevealed(true);

                    updateBackgroundDim();

                    Footer?.Hide();
                }, REVEAL_BACKGROUND_DELAY);
            }

            return base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseUpEvent e)
        {
            restoreBackground();
            base.OnMouseUp(e);
        }

        private void restoreBackground()
        {
            if (revealBackgroundDelegate == null)
                return;

            if (revealBackgroundDelegate.State == ScheduledDelegate.RunState.Complete)
            {
                mainContent.ResizeWidthTo(1f, 500, Easing.OutQuint);
                mainContent.ScaleTo(1, 500, Easing.OutQuint);
                mainContent.FadeIn(500, Easing.OutQuint);

                skinnableContent.ResizeWidthTo(1f, 500, Easing.OutQuint);
                skinnableContent.ScaleTo(1, 500, Easing.OutQuint);
                skinnableContent.FadeIn(500, Easing.OutQuint);

                ezBeatmapPreviewOverlay.SetSongSelectBackgroundRevealed(false);
                onEzSongSelectBackgroundRevealed(false);

                Footer?.Show();
            }

            revealBackgroundDelegate.Cancel();
            revealBackgroundDelegate = null;

            updateBackgroundDim();
        }

        partial void onEzSongSelectBackgroundRevealed(bool revealed)
        {
            ezDanBackgroundOverlay.BackgroundRevealed.Value = revealed;
        }

        #endregion

        #region Input

        public virtual bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (!this.IsCurrentScreen()) return false;

            if (game == null)
                return false;

            var flattenedMods = ModUtils.FlattenMods(game.AvailableMods.Value.SelectMany(kv => kv.Value));

            switch (e.Action)
            {
                case GlobalAction.Select:
                    // in most circumstances this is handled already by the carousel itself, but there are cases where it will not be.
                    // one of which is filtering out all visible beatmaps and attempting to start gameplay.
                    // in that case, users still expect a `Select` press to advance to gameplay anyway, using the ambient selected beatmap if there is one,
                    // which matches the behaviour resulting from clicking the osu! cookie in that scenario.
                    ensureGlobalBeatmapValid();
                    SelectAndRun(Beatmap.Value.BeatmapInfo, OnStart);
                    return true;

                case GlobalAction.IncreaseModSpeed:
                    return modSpeedHotkeyHandler.ChangeSpeed(0.05, flattenedMods);

                case GlobalAction.DecreaseModSpeed:
                    return modSpeedHotkeyHandler.ChangeSpeed(-0.05, flattenedMods);
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Repeat) return false;

            switch (e.Key)
            {
                case Key.Delete:
                    if (e.ShiftPressed)
                    {
                        if (!Beatmap.IsDefault)
                            Delete(Beatmap.Value.BeatmapSetInfo);
                        return true;
                    }

                    break;
            }

            return base.OnKeyDown(e);
        }

        #endregion

        #region Online lookups

        public enum BeatmapSetLookupStatus
        {
            InProgress,
            Completed,
        }

        public class BeatmapSetLookupResult
        {
            public BeatmapSetLookupStatus Status { get; }
            public APIBeatmapSet? Result { get; }

            private BeatmapSetLookupResult(BeatmapSetLookupStatus status, APIBeatmapSet? result)
            {
                Status = status;
                Result = result;
            }

            public static BeatmapSetLookupResult InProgress() => new BeatmapSetLookupResult(BeatmapSetLookupStatus.InProgress, null);
            public static BeatmapSetLookupResult Completed(APIBeatmapSet? beatmapSet) => new BeatmapSetLookupResult(BeatmapSetLookupStatus.Completed, beatmapSet);
        }

        /// <summary>
        /// Result of the latest online beatmap set lookup.
        /// Note that this being <see langword="null"/> or <see cref="BeatmapSetLookupResult.InProgress"/> is different from
        /// being a <see cref="BeatmapSetLookupResult.Completed"/> with a <see cref="BeatmapSetLookupResult.Result"/> of null.
        /// The former indicates a lookup never occurring or being in progress, while the latter indicates a completed lookup with no result.
        /// </summary>
        [Cached(typeof(IBindable<BeatmapSetLookupResult?>))]
        private readonly Bindable<BeatmapSetLookupResult?> lastLookupResult = new Bindable<BeatmapSetLookupResult?>();

        private CancellationTokenSource? onlineLookupCancellation;
        private Task<APIBeatmapSet?>? currentOnlineLookup;
        private readonly HashSet<int> requestedOnlineLookupSetIds = new HashSet<int>();
        private readonly Dictionary<int, APIBeatmapSet?> onlineLookupCache = new Dictionary<int, APIBeatmapSet?>();
        private const int max_online_lookup_sets_per_session = 120;

        private void fetchOnlineInfo(bool force = false)
        {
            var beatmapSetInfo = Beatmap.Value.BeatmapSetInfo;
            int onlineSetId = beatmapSetInfo.OnlineID;

            if (lastLookupResult.Value?.Result?.OnlineID == onlineSetId && !force)
                return;

            onlineLookupCancellation?.Cancel();
            onlineLookupCancellation?.Dispose();
            onlineLookupCancellation = null;

            if (onlineSetId < 0)
            {
                lastLookupResult.Value = BeatmapSetLookupResult.Completed(null);
                return;
            }

            if (!force && onlineLookupCache.TryGetValue(onlineSetId, out var cached))
            {
                lastLookupResult.Value = BeatmapSetLookupResult.Completed(cached);
                return;
            }

            bool isNewLookupSet = requestedOnlineLookupSetIds.Add(onlineSetId);

            if (isNewLookupSet && requestedOnlineLookupSetIds.Count > max_online_lookup_sets_per_session)
            {
                requestedOnlineLookupSetIds.Remove(onlineSetId);
                Logger.Log($"Skipping online beatmap set lookup for {onlineSetId}: per-session lookup cap ({max_online_lookup_sets_per_session}) reached.", LoggingTarget.Network);
                lastLookupResult.Value = BeatmapSetLookupResult.Completed(null);
                return;
            }

            lastLookupResult.Value = BeatmapSetLookupResult.InProgress();
            onlineLookupCancellation = new CancellationTokenSource();
            currentOnlineLookup = onlineLookupSource.GetBeatmapSetAsync(onlineSetId, onlineLookupCancellation.Token);
            currentOnlineLookup.ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    APIBeatmapSet? result = t.GetResultSafely();
                    Schedule(() =>
                    {
                        onlineLookupCache[onlineSetId] = result;
                        lastLookupResult.Value = BeatmapSetLookupResult.Completed(result);
                    });
                }

                if (t.Exception != null)
                {
                    // 本地账号无法访问 osu! 服务器是预期行为，勿当网络错误刷日志（同 FavouriteButton）。
                    if (!t.Exception.Flatten().InnerExceptions.OfType<LocalOnlyUnavailableException>().Any())
                        Logger.Log($"Error when fetching online beatmap set: {t.Exception}", LoggingTarget.Network);

                    Schedule(() =>
                    {
                        onlineLookupCache[onlineSetId] = null;
                        lastLookupResult.Value = BeatmapSetLookupResult.Completed(null);
                    });
                }
            });
        }

        #endregion

        #region Implementation of ISongSelect

        void ISongSelect.AddToSearch(string query) => FilterControl.AddToSearch(query);

        bool ISongSelect.CanPresentScore => true;

        void ISongSelect.PresentScore(ScoreInfo score, ScorePresentType presentType)
        {
            switch (presentType)
            {
                case ScorePresentType.Results:
                    Debug.Assert(Beatmap.Value.BeatmapInfo.Equals(score.BeatmapInfo));
                    Debug.Assert(Ruleset.Value.Equals(score.Ruleset));

                    this.Push(new SoloResultsScreen(score));
                    break;

                case ScorePresentType.Gameplay:
                    (game as OsuGame)?.PresentScore(score, presentType);
                    break;
            }
        }

        #endregion

        #region IHandlePresentBeatmap

        void IHandlePresentBeatmap.PresentBeatmap(WorkingBeatmap workingBeatmap, RulesetInfo ruleset)
        {
            unscopeBeatmapSet(restorePreviousSelection: false);
            cancelDebounceSelection();

            var beatmapInfo = workingBeatmap.BeatmapInfo;

            // Don't change the local ruleset if the user is on another ruleset and is showing converted beatmaps.
            // Eventually we probably want to check whether conversion is actually possible for the current ruleset.
            bool requiresRulesetSwitch = !beatmapInfo.Ruleset.Equals(Ruleset.Value)
                                         && (beatmapInfo.Ruleset.OnlineID > 0 || !showConvertedBeatmaps.Value);

            if (requiresRulesetSwitch)
            {
                Ruleset.Value = beatmapInfo.Ruleset;
                Beatmap.Value = workingBeatmap;

                Logger.Log($"Completing {nameof(IHandlePresentBeatmap.PresentBeatmap)} with beatmap {workingBeatmap} ruleset {beatmapInfo.Ruleset}");
            }
            else
            {
                Beatmap.Value = workingBeatmap;

                Logger.Log($"Completing {nameof(IHandlePresentBeatmap.PresentBeatmap)} with beatmap {workingBeatmap} (maintaining ruleset)");
            }
        }

        #endregion

        #region Beatmap management

        [Resolved]
        private ManageCollectionsDialog? manageCollectionsDialog { get; set; }

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        public virtual IEnumerable<OsuMenuItem> GetForwardActions(BeatmapInfo beatmap)
        {
            yield return new OsuMenuItem(GlobalActionKeyBindingStrings.Select, MenuItemType.Highlighted, () => SelectAndRun(beatmap, OnStart))
            {
                Icon = FontAwesome.Solid.Check
            };

            yield return new OsuMenuItemSpacer();

            if (beatmap.OnlineID > 0)
            {
                yield return new OsuMenuItem(LocalisableString.Interpolate($@"{CommonStrings.Details}..."), MenuItemType.Standard, () => beatmapOverlay?.FetchAndShowBeatmap(beatmap.OnlineID));

                if (beatmap.GetOnlineURL(api, Ruleset.Value) is string url)
                    yield return new OsuMenuItem(CommonStrings.CopyLink, MenuItemType.Standard, () => (game as OsuGame)?.CopyToClipboard(url));
            }

            yield return new OsuMenuItemSpacer();

            foreach (var i in CreateCollectionMenuActions(beatmap))
                yield return i;
        }

        protected IEnumerable<OsuMenuItem> CreateCollectionMenuActions(BeatmapInfo beatmap)
        {
            var collectionItems = realm.Realm.All<BeatmapCollection>()
                                       .OrderBy(c => c.Name)
                                       .AsEnumerable()
                                       .Select(c => new CollectionToggleMenuItem(c.ToLive(realm), beatmap)).Cast<OsuMenuItem>().ToList();

            collectionItems.Add(new OsuMenuItem(LocalisableString.Interpolate($@"{CommonStrings.Manage}..."), MenuItemType.Standard, () => manageCollectionsDialog?.Show()));

            yield return new OsuMenuItem(CommonStrings.Collections) { Items = collectionItems };
        }

        public void ManageCollections() => collectionsDialog?.Show();

        public void Delete(BeatmapSetInfo beatmapSet) => dialogOverlay?.Push(new BeatmapDeleteDialog(beatmapSet));

        public void RestoreAllHidden(BeatmapSetInfo beatmapSet) => beatmaps.Restore(beatmapSet);

        private GroupedBeatmap? beforeScopedSelection;

        private readonly Bindable<BeatmapSetInfo?> scopedBeatmapSet = new Bindable<BeatmapSetInfo?>();
        public IBindable<BeatmapSetInfo?> ScopedBeatmapSet => scopedBeatmapSet;

        public void ScopeToBeatmapSet(BeatmapSetInfo beatmapSet)
        {
            beforeScopedSelection = CarouselForTest.CurrentGroupedBeatmap;

            scopedBeatmapSet.Value = beatmapSet;
        }

        public void UnscopeBeatmapSet() => unscopeBeatmapSet(restorePreviousSelection: true);

        private void unscopeBeatmapSet(bool restorePreviousSelection)
        {
            if (scopedBeatmapSet.Value == null)
                return;

            if (beforeScopedSelection != null && restorePreviousSelection)
            {
                preserveGlobalBeatmapSelectionUntilFilterSettles = false;
                scopedSelectionRestorePending = beforeScopedSelection.Beatmap;
                queueBeatmapSelection(beforeScopedSelection);
            }

            scopedBeatmapSet.Value = null;
            beforeScopedSelection = null;
        }

        #endregion

        protected override void Dispose(bool isDisposing)
        {
            if (IsLoaded)
                ezAnalysisCache.SetSkillTagRadarMode(null);

            base.Dispose(isDisposing);
            modSelectOverlayRegistration?.Dispose();
            onlineLookupCancellation?.Cancel();
            onlineLookupCancellation?.Dispose();
            onlineLookupCancellation = null;
        }
    }
}
