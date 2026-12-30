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
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Rendering;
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
using osu.Game.Audio;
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
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.EzOsuGame.Screens.Select;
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
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.Select.Filter;
using osu.Game.Skinning;
using osu.Game.Storyboards;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Screens.Select
{
    public abstract partial class SongSelect : ScreenWithBeatmapBackground, IKeyBindingHandler<GlobalAction>, ISongSelect, ISongSelectThemeHost, IHandlePresentBeatmap, IProvideCursor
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

        public override float BackgroundParallaxAmount => IsThemeTakeoverActive ? 0f : base.BackgroundParallaxAmount;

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

        private BeatmapCarousel carousel = null!;

        protected FilterControl FilterControl { get; private set; } = null!;

        private BeatmapTitleWedge titleWedge = null!;
        private BeatmapDetailsArea detailsArea = null!;
        private FillFlowContainer wedgesContainer = null!;
        private Box rightGradientBackground = null!;
        private ThemeTakeoverAwareContainer mainContent = null!;
        private SkinnableContainer skinnableContent = null!;

        private readonly EzSongSelectLocalScoreCache localScoreCache = new EzSongSelectLocalScoreCache();
        private int themeTakeoverCount;
        private bool hasSavedFooterContent;
        private ScreenFooterContent savedFooterContent = ScreenFooterContent.None;
        private Func<BeatmapInfo, ISongSelectPlayerLoaderTransition?>? playerLoaderTransitionProvider;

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
        private SkinManager skinManager { get; set; } = null!;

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

        [Resolved]
        private EzDesktopPetLayer? ezDesktopPetLayer { get; set; }

        private InputManager inputManager = null!;

        private readonly Bindable<IReadOnlyList<Mod>> mods = new Bindable<IReadOnlyList<Mod>>();

        private readonly RealmPopulatingOnlineLookupSource onlineLookupSource = new RealmPopulatingOnlineLookupSource();

        private Bindable<bool> configBackgroundBlur = null!;
        private Bindable<EzMaterialUiMode> materialUiMode = null!;
        private Bindable<bool> useEzBackground = null!;
        private Bindable<bool> configUseResultsV2 = null!;
        private Bindable<bool> showConvertedBeatmaps = null!;
        private Bindable<KeySoundPreviewMode> keySoundPreview = null!;
        private ScreenStack? arrivalScreenStack;
        private bool pendingResultsArrival;
        private bool nextArrivalDlbgClosedByCaller;
        private bool suspendingWithThemeTakeover;
        internal bool ExitedWithDlbgCurtain { get; private set; }
        private EzPreviewTrackManager ezPreviewManager = null!;

        private EzBeatmapPreviewOverlay ezBeatmapPreviewOverlay = null!;
        private EzDanBackgroundOverlay ezDanBackgroundOverlay = null!;
        private ModSettingChangeTracker? previewOverlayModSettingTracker;
        private CancellationTokenSource? previewPlayableCancellation;
        private ScheduledDelegate? previewModReloadDebounce;

        // Mod 设置拖动滑块会连续触发变更；等手停下来再转谱，避免每帧重建 DrawableRuleset。
        private const int preview_mod_reload_debounce = 220;

        private IDisposable? modSelectOverlayRegistration;
        private Bindable<SoloSongSelectSource> soloSongSelectSource = null!;
        private bool skipRulesetScreenRedirectOnResume;

        protected SongSelect()
        {
            FooterContent.Value = ScreenFooterContent.Argon(leftButtons: CreateFooterButtons);
        }

        [BackgroundDependencyLoader]
        private void load(AudioManager audio, OsuConfigManager config, Ez2ConfigManager ezConfig)
        {
            errorSample = audio.Samples.Get(@"UI/generic-error");
            soloSongSelectSource = ezConfig.GetBindable<SoloSongSelectSource>(Ez2Setting.SoloSongSelectSource);

            AddRangeInternal(new Drawable[]
            {
                ezDanBackgroundOverlay = new EzDanBackgroundOverlay { Depth = 1, },
                new ScrollAdjustsVolume(),
                onlineLookupSource,
                mainContent = new ThemeTakeoverAwareContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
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
                                                            if (!carousel.UserScrolling)
                                                                carousel.ScrollToSelection();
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
                                                            new ShearAligningWrapper(detailsArea = new BeatmapDetailsArea
                                                            {
                                                                RightRadarMode = { BindTarget = rightRadarModeForSkillTags },
                                                            }),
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
                                                    new Container
                                                    {
                                                        RelativeSizeAxes = Axes.Both,
                                                        Padding = new MarginPadding
                                                        {
                                                            Top = FilterControl.HEIGHT_FROM_SCREEN_TOP + 5,
                                                            Bottom = 5,
                                                        },
                                                        Children = new Drawable[]
                                                        {
                                                            carousel = new BeatmapCarousel
                                                            {
                                                                // TODO: Not sure this is actually required. At very least, it doesn't seem to be correct since the new footer was added.
                                                                BleedTop = FilterControl.HEIGHT_FROM_SCREEN_TOP + 5,
                                                                BleedBottom = ScreenFooter.HEIGHT + 5,
                                                                RelativeSizeAxes = Axes.Both,
                                                                RequestPresentBeatmap = b => SelectAndRun(b, OnStart),
                                                                RequestSelection = queueBeatmapSelection,
                                                                RequestRecommendedSelection = requestRecommendedSelection,
                                                                NewItemsPresented = newItemsPresented,
                                                            },
                                                            noResultsPlaceholder = new NoResultsPlaceholder
                                                            {
                                                                RequestClearFilterText = () => FilterControl.Search(string.Empty)
                                                            }
                                                        }
                                                    },
                                                    FilterControl = new FilterControl
                                                    {
                                                        Anchor = Anchor.TopRight,
                                                        Origin = Anchor.TopRight,
                                                        RelativeSizeAxes = Axes.X,
                                                        ScopedBeatmapSet = { BindTarget = ScopedBeatmapSet },
                                                        RightRadarMode = { BindTarget = detailsArea.RightRadarMode },
                                                    },
                                                }
                                            },
                                        },
                                    }
                                },
                            }
                        },
                    }
                },
                ezPreviewManager = new EzPreviewTrackManager(),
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

            LoadComponent(modSelectOverlay = CreateModSelectOverlay());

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
            configUseResultsV2 = config.GetBindable<bool>(OsuSetting.UseResultsV2);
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
                Mods = mods,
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
                        if (!carousel.NextRandom())
                            errorSample?.Play();
                    },
                    PreviousRandom = () =>
                    {
                        if (!carousel.PreviousRandom())
                            errorSample?.Play();
                    }
                },
                new FooterButtonOptions
                {
                    Hotkey = GlobalAction.ToggleBeatmapOptions,
                },
                new FooterButtonEzExport(
                    carousel.GetFilteredBeatmaps,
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
            base.LoadComplete();

            rightRadarModeForSkillTags.BindValueChanged(mode => ezAnalysisCache.SetSkillTagRadarMode(mode.NewValue), true);

            modSelectOverlayRegistration = overlayManager?.RegisterBlockingOverlay(modSelectOverlay);

            inputManager = GetContainingInputManager()!;

            FilterControl.CriteriaChanged += criteriaChanged;

            // 全屏预览会铺满屏幕，隐藏游戏级 Ez 布局层的选歌 HUD 与桌宠（含 Live2D），避免被其遮挡。
            ezBeatmapPreviewOverlay.FullMapFocusState.BindValueChanged(e =>
            {
                updateEzLayoutSuppressed();
                ezDesktopPetLayer?.TemporaryHidden = e.NewValue;
            });

            modSelectOverlay.State.BindValueChanged(v =>
            {
                if (!this.IsCurrentScreen())
                    return;

                if (ShowOsuLogo)
                    logo?.FadeTo(v.NewValue == Visibility.Visible || IsThemeTakeoverActive ? 0f : 1f, 200, Easing.OutQuint);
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

        protected override void Update()
        {
            base.Update();

            if (!IsThemeTakeoverActive)
                detailsArea.Height = wedgesContainer.ChildSize.Y - titleWedge.LayoutSize.Y - 4;

            // constant adjustment here is manually fine tuned based on requirements.
            float widescreenBonusWidth = Math.Max(0, DrawWidth / DrawHeight - 2.14f);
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
        }

        #region Selection debounce

        private BeatmapInfo? debounceQueuedSelection;
        private double debounceElapsedTime;
        private bool isEnsuringGlobalBeatmapValid;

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

        private void performDebounceSelection()
        {
            BeatmapInfo? selection = debounceQueuedSelection;

            if (selection == null)
                return;

            debounceQueuedSelection = null;
            debounceElapsedTime = 0;

            if (Beatmap.Value.BeatmapInfo.Equals(selection))
                return;

            var workingBeatmap = beatmaps.GetWorkingBeatmap(selection);
            if (!checkBeatmapValidForSelection(workingBeatmap.BeatmapInfo))
                return;

            Beatmap.Value = workingBeatmap;
        }

        private void cancelDebounceSelection()
        {
            debounceQueuedSelection = null;
            debounceElapsedTime = 0;
        }

        #endregion

        #region Audio

        [Resolved]
        private MusicController music { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private EzSkinBgmController? skinBgm { get; set; }

        protected bool IsPreviewAudioEffectivelySuppressed => isPreviewAudioEffectivelySuppressed;

        private bool isPreviewAudioEffectivelySuppressed =>
            previewAudioSuppressed || (skinBgm?.ShouldSuppressHostBeatmapPreview ?? false);

        private readonly WeakReference<ITrack?> lastTrack = new WeakReference<ITrack?>(null);

        /// <summary>
        /// Ensures some music is playing for the current track.
        /// Will resume playback from a manual user pause if the track has changed.
        /// </summary>
        private void ensurePlayingSelected()
        {
            if (!ControlGlobalMusic || isPreviewAudioEffectivelySuppressed)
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

        private void beginLooping(bool preserveCurrentTrackPosition = false)
        {
            Debug.Assert(!isHandlingLooping);

            isHandlingLooping = true;

            ensureTrackLooping(Beatmap.Value, TrackChangeDirection.None, preserveCurrentTrackPosition);

            music.TrackChanged += ensureTrackLooping;
        }

        private void endLooping()
        {
            // may be called multiple times during screen exit process.
            if (!isHandlingLooping)
                return;

            ezPreviewManager.StopPreview();
            SetExternalPreviewPlaybackSource(null);

            if (ReferenceEquals(music.PreviewPlaybackSource, ezPreviewManager))
                music.SetPreviewPlaybackSource(null);

            music.CurrentTrack.Looping = isHandlingLooping = false;

            music.TrackChanged -= ensureTrackLooping;
        }

        private void ensureTrackLooping(IWorkingBeatmap beatmap, TrackChangeDirection changeDirection)
            => ensureTrackLooping(beatmap, changeDirection, preserveCurrentTrackPosition: false);

        private void ensureTrackLooping(IWorkingBeatmap beatmap, TrackChangeDirection changeDirection, bool preserveCurrentTrackPosition)
        {
            if (isPreviewAudioEffectivelySuppressed)
                return;

            // 主 BGM 在 storyboard 里的谱面，预览开关关了也得让 storyboard 把音乐播出来。
            // BMS 用自己的 BmsChartPreviewPlayer（ControlGlobalMusic=false），那条路本来就无条件播，不走这里。
            bool storyboardCarriesMusic = ControlGlobalMusic && StoryboardSampleInfoExtensions.CarriesBackgroundMusicIn(beatmap);

            bool previewStarted = ezPreviewManager.StartPreview(beatmap,
                ignoreEnabled: storyboardCarriesMusic,
                preserveCurrentTrackPosition: preserveCurrentTrackPosition);

            SetExternalPreviewPlaybackSource(previewStarted ? ezPreviewManager : null);

            if (previewStarted)
                music.SetPreviewPlaybackSource(ezPreviewManager);
            else if (ReferenceEquals(music.PreviewPlaybackSource, ezPreviewManager))
                music.SetPreviewPlaybackSource(null);

            if (!previewStarted && keySoundPreview.Value == 0)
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

            FilterControl.SaveSearchHistory();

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

            carousel.CurrentGroupedBeatmap = groupedBeatmap;

            // Debounce consideration is to avoid beatmap churn on key repeat selection.
            debounceQueueSelection(groupedBeatmap.Beatmap);
        }

        private bool ensureGlobalBeatmapValid(bool refetch = false)
        {
            if (!this.IsCurrentScreen() || isEnsuringGlobalBeatmapValid)
                return false;

            isEnsuringGlobalBeatmapValid = true;

            try
            {
                performDebounceSelection();

                // While filtering, let's not ever attempt to change selection.
                // This will be resolved after the filter completes, see `newItemsPresented`.
                if (IsFiltering)
                    return false;

                // Refetch only if explicitly requested (e.g. when returning to screen after potential external changes).
                // Avoid refetching during normal beatmap selection to prevent unnecessary cache invalidation and memory spikes.
                if (!refetch && !Beatmap.IsDefault)
                {
                    var id = Beatmap.Value.BeatmapInfo.ID;

                    (bool stillPresent, bool hidden) = realm.Run(r =>
                    {
                        var found = r.Find<BeatmapInfo>(id);
                        return (found?.BeatmapSet is { DeletePending: false, Protected: false }, found?.Hidden == true);
                    });

                    if (!stillPresent)
                    {
                        Beatmap.SetDefault();
                        bool picked = carousel.NextRandom();
                        performDebounceSelection();
                        return picked;
                    }

                    if (hidden)
                        refetch = true;
                }

                var currentBeatmap = beatmaps.GetWorkingBeatmap(Beatmap.Value.BeatmapInfo, refetch);
                bool validSelection = checkBeatmapValidForSelection(currentBeatmap.BeatmapInfo);

                if (validSelection)
                {
                    carousel.CurrentBeatmap = currentBeatmap.BeatmapInfo;
                    return true;
                }

                // If there was no beatmap selected, pick a random one.
                if (Beatmap.IsDefault)
                {
                    validSelection = carousel.NextRandom();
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
                        carousel.CurrentBeatmap = beatmap;
                        debounceQueueSelection(beatmap);
                        return true;
                    }
                }

                // If all else fails, use the default beatmap, then try a random selection.
                Beatmap.SetDefault();
                validSelection = carousel.NextRandom();
                performDebounceSelection();

                return validSelection;
            }
            finally
            {
                isEnsuringGlobalBeatmapValid = false;
            }
        }

        private bool checkBeatmapValidForSelection(BeatmapInfo beatmap)
        {
            if (!beatmap.AllowGameplayWithRuleset(Ruleset.Value, showConvertedBeatmaps.Value))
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
            suspendingWithThemeTakeover = false;
            ExitedWithDlbgCurtain = false;
            listenForResultsScreenExits();
            onEzSongSelectEntering(e);
            base.OnEntering(e);
            setBackgroundAtmosphereContext(isMainMenu: false);

            this.FadeIn();
            onArrivingAtScreen(e.Last);
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            suspendingWithThemeTakeover = false;
            ExitedWithDlbgCurtain = false;
            base.OnResuming(e);
            setBackgroundAtmosphereContext(isMainMenu: false);
            reloadBackgroundFromSettings();

            this.FadeIn(fade_duration, Easing.OutQuint);
            bool skipRedirect = skipRulesetScreenRedirectOnResume;
            skipRulesetScreenRedirectOnResume = false;
            onArrivingAtScreen(e.Last, preserveCurrentTrackPosition: ControlGlobalMusic && music.IsPlaying, skipRulesetScreenRedirect: skipRedirect);

            // 保持原样
            ensureGlobalBeatmapValid(refetch: true);

            localScoreCache.Invalidate();
            LocalScoresInvalidated?.Invoke();

            detailsArea.Refresh();

            if (ControlGlobalMusic && !isPreviewAudioEffectivelySuppressed)
            {
                // restart playback on returning to song select, regardless.
                // not sure this should be a permanent thing (we may want to leave a user pause paused even on returning)
                music.ResetTrackAdjustments();

                if (music.Play(requestedByUser: true))
                {
                    // Seeking a completed track can leave its reported running state ahead of the audio backend.
                    music.CurrentTrack.StartAsync();
                }
            }
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            carousel.VisuallyFocusSelected = true;

            suspendingWithThemeTakeover = IsThemeTakeoverActive;
            this.FadeOut(suspendingWithThemeTakeover ? 0 : fade_duration, Easing.OutQuint);
            onLeavingScreen();

            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            suspendingWithThemeTakeover = false;
            this.FadeOut(ExitedWithDlbgCurtain ? 0 : fade_duration, Easing.OutQuint);
            onLeavingScreen();

            return base.OnExiting(e);
        }

        /// <summary>
        /// 获取当前过滤后的谱面列表（无谱包头，仅难度）。
        /// 直接委托给 BeatmapCarousel.GetFilteredBeatmaps()，利用其内部优化。
        /// </summary>
        private IReadOnlyList<BeatmapInfo> getFilteredBeatmaps()
        {
            return carousel.GetFilteredBeatmaps();
        }

        private void onArrivingAtScreen(IScreen? previousScreen, bool preserveCurrentTrackPosition = false, bool skipRulesetScreenRedirect = false)
        {
            isScreenActive = true;
            syncThemeBackgroundSuppression();
            skinBgm?.AttachSongSelect(
                this,
                startHostBeatmapPreviewForSkinBgm,
                stopHostBeatmapPreviewForSkinBgm,
                restoreDefaultAudioFromSkinBgm,
                ezBeatmapPreviewOverlay.ExpandedState);

            manageCollectionsDialog?.FilteredBeatmapsProvider = getFilteredBeatmaps;

            mods.BindTo(Mods);

            modSelectOverlay.Beatmap.BindTo(Beatmap);
            modSelectOverlay.Ruleset.BindTo(Ruleset);
            // required due to https://github.com/ppy/osu-framework/issues/3218
            modSelectOverlay.SelectedMods.Disabled = false;
            modSelectOverlay.SelectedMods.BindTo(mods);

            carousel.VisuallyFocusSelected = false;

            updateWedgeVisibility();

            if (ControlGlobalMusic)
            {
                // Avoid abruptly starting playback at preview point.
                // Importantly, this should be done before looping is setup to ensure we get the correct imminent `IsPlaying` state.
                if (!music.IsPlaying && skinBgm?.IsActive != true)
                {
                    music.DuckMomentarily(0, new DuckParameters
                    {
                        DuckDuration = 0,
                        DuckVolumeTo = 0,
                        RestoreDuration = 800,
                        RestoreEasing = Easing.OutQuint
                    });
                }

                beginLooping(preserveCurrentTrackPosition);
            }

            Beatmap.BindValueChanged(updateVariousState, true);
            Ruleset.BindValueChanged(updateBeatmapPreviewSelection);
            Mods.BindValueChanged(updatePreviewSelectionFromModsChange, true);

            if (!skipRulesetScreenRedirect && tryPushRulesetSoloSongSelect(Ruleset.Value))
                return;

            recordThemeArrival(previousScreen);
            ScreenActiveChanged?.Invoke(true);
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

        private void updateBeatmapPreviewSelection(ValueChangedEvent<RulesetInfo> change)
        {
            if (tryPushRulesetSoloSongSelect(change.NewValue))
                return;

            updateBeatmapPreviewSelection();
        }

        private bool tryPushRulesetSoloSongSelect(RulesetInfo ruleset)
        {
            if (!this.IsCurrentScreen() || GetType() != typeof(SoloSongSelect))
                return false;

            Ruleset rulesetInstance;

            try
            {
                rulesetInstance = ruleset.CreateInstance();

                if (soloSongSelectSource.Value == SoloSongSelectSource.Script)
                {
                    var scriptedScreen = IScriptedSongSelectSkin.TryCreateScreen(skinManager.CurrentSkin.Value, ruleset);

                    if (scriptedScreen != null)
                    {
                        nextArrivalDlbgClosedByCaller = false;
                        skipRulesetScreenRedirectOnResume = true;
                        this.Push(scriptedScreen);
                        return true;
                    }

                    if (IScriptedSongSelectSkin.FromSkin(skinManager.CurrentSkin.Value) != null
                        && rulesetInstance is IRulesetScriptedSongSelectHostFactory scriptedHostFactory)
                    {
                        bool dlbgClosed = nextArrivalDlbgClosedByCaller;
                        nextArrivalDlbgClosedByCaller = false;
                        var hostScreen = scriptedHostFactory.CreateScriptedSoloSongSelect(dlbgClosed);
                        skipRulesetScreenRedirectOnResume = true;
                        this.Push(hostScreen);
                        return true;
                    }
                }

                if (soloSongSelectSource.Value == SoloSongSelectSource.Dedicated
                    && rulesetInstance is IRulesetDedicatedSoloSongSelectFactory dedicatedFactory)
                {
                    try
                    {
                        var dedicatedScreen = dedicatedFactory.CreateDedicatedSoloSongSelect();
                        skipRulesetScreenRedirectOnResume = true;
                        this.Push(dedicatedScreen);
                        return true;
                    }
                    catch (Exception ex)
                    {
                        Logger.Error(ex, $"Failed to create dedicated solo song select for ruleset '{ruleset.ShortName}'. Falling back to the generic screen.");
                    }
                }

                if (rulesetInstance is not IRulesetSoloSongSelectFactory factory)
                    return false;

                var genericScreen = factory.CreateSoloSongSelect();
                skipRulesetScreenRedirectOnResume = true;
                this.Push(genericScreen);
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to create solo song select for ruleset '{ruleset.ShortName}'.");
                return false;
            }
        }

        /// <summary>
        /// Connects a ruleset-owned playback source to the beatmap preview overlay.
        /// </summary>
        /// <param name="source">The playback source, or <see langword="null" /> to use the global music track.</param>
        protected void SetExternalPreviewPlaybackSource(IExternalPreviewPlaybackSource? source)
            => ezBeatmapPreviewOverlay.SetExternalPlaybackSource(source);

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
            nextArrivalDlbgClosedByCaller = false;
            previewAudioSuppressed = false;
            skinBgm?.DetachSongSelect(this);

            if (isScreenActive)
            {
                isScreenActive = false;
                ScreenActiveChanged?.Invoke(false);
            }

            if (!ExitedWithDlbgCurtain && !suspendingWithThemeTakeover)
                syncThemeBackgroundSuppression();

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

            modSelectOverlay.SelectedMods.UnbindFrom(mods);
            modSelectOverlay.Ruleset.UnbindFrom(Ruleset);
            modSelectOverlay.Beatmap.UnbindFrom(Beatmap);
            modSelectOverlay.Hide();

            mods.UnbindBindings();

            if (!ExitedWithDlbgCurtain && !suspendingWithThemeTakeover)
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

            bool suppressLogoForTheme = IsThemeTakeoverActive
                                        || nextArrivalDlbgClosedByCaller
                                        || (LastArrival.Reason == EzSongSelectArrivalReason.MainMenu && LastArrival.DlbgClosedByCaller);
            logo.FadeTo(suppressLogoForTheme ? 0f : 1f, suppressLogoForTheme ? 0 : 240, Easing.OutQuint);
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
                return;

            if (carousel.VisuallyFocusSelected)
            {
                titleWedge.Hide();
                detailsArea.Hide();
                FilterControl.Hide();
            }
            else
            {
                titleWedge.Show();
                detailsArea.Show();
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
                : new BackgroundScreenBeatmap(Beatmap.Value, BackgroundAtmosphereUsage.SongSelect);
        }

        // The Ez skin editor detaches every beatmap background down to the global menu background.
        // Closing it only restores the background of the screen that is current at that moment. If the
        // editor is closed on a screen above song select (e.g. results), that screen exits with its
        // restored background and song select resumes over the menu background, and switching beatmaps
        // only updates an existing beatmap background. Re-apply song select's own background choice on
        // resume; CreateBackground decides from the user's settings (beatmap wallpaper or the Ez/menu
        // background), and an unchanged background is not pushed again.
        private void reloadBackgroundFromSettings()
        {
            if (EzSkinEditorActiveState.Active)
                return;

            RefreshBackground();
        }

        private void setBackgroundAtmosphereContext(bool isMainMenu)
        {
            if (CurrentBackgroundScreen is BackgroundScreenDefault background)
                background.SetMainMenuContext(isMainMenu);
        }

        // Drops the beatmap background already on screen and hides the menu background resumed under it.
        internal void SuspendForSkinEditor()
        {
            DetachOwnedBackground();
            EzSkinEditorActiveState.SuppressBackgroundDraw(CurrentBackgroundScreen);

            if (ezBeatmapPreviewOverlay.IsNotNull())
                ezBeatmapPreviewOverlay.SetPlaybackSuspended(true);
        }

        internal void ResumeFromSkinEditor()
        {
            EzSkinEditorActiveState.RestoreBackgroundDraw();

            if (ezBeatmapPreviewOverlay.IsNotNull())
                ezBeatmapPreviewOverlay.SetPlaybackSuspended(false);
        }

        private void updateBackgroundDim()
        {
            // Reapplying dim here would push blur back onto a beatmap background the editor just dropped,
            // and ApplyToBackground throws once that background is gone.
            if (IsThemeTakeoverActive || useEzBackground.Value || EzSkinEditorActiveState.Active || CurrentBackgroundScreen == null)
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
        public bool IsFiltering => carousel.IsFiltering || filterDebounce?.State == ScheduledDelegate.RunState.Waiting;

        private const double filter_delay = 250;
        public const double REVEAL_BACKGROUND_DELAY = 200;

        private ScheduledDelegate? filterDebounce;

        private bool initialCarouselFilterBound;

        private FilterCriteria? pendingInitialCriteria;

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            if (initialCarouselFilterBound || pendingInitialCriteria == null)
                return;

            // 高度还没排出来时用真实值，不能拿一个假的屏幕高度去居中。下一帧布局有效后再绑首屏。
            if (carousel.DrawHeight <= 1)
                return;

            // Consume the main-menu enter defer. The initial filter itself is no longer scheduled.
            onEzGetFilterScheduleDelay(true);

            initialCarouselFilterBound = true;
            FilterCriteria criteria = pendingInitialCriteria;
            pendingInitialCriteria = null;
            carousel.PresentInitialFilterSynchronously(criteria);
        }

        private void criteriaChanged(FilterCriteria criteria)
        {
            filterDebounce?.Cancel();

            if (!initialCarouselFilterBound)
            {
                pendingInitialCriteria = criteria;
                return;
            }

            // Criteria change may have included a ruleset change which made the current selection invalid.
            // Cancel any in-flight filter for the superseded criteria so it cannot apply stale results during debounce.
            carousel.CancelPendingFilter();
            bool isSelectionValid = checkBeatmapValidForSelection(Beatmap.Value.BeatmapInfo);

            filterDebounce = Scheduler.AddDelayed(() => carousel.Filter(criteria, !isSelectionValid), GetFilterScheduleDelay(false, isSelectionValid));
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
            if (carousel.Criteria == null)
                return;

            CarouselItemsPresented = true;
            onEzCarouselItemsPresented();

            updateNoResultsPlaceholder();

            FilterControl.StatusText = SongSelectStrings.MatchesCount(carousel.MatchedBeatmapsCount);

            // If there's already a selection update in progress, let's not interrupt it.
            // Interrupting could cause the debounce interval to be reduced.
            //
            // `ensureGlobalBeatmapValid` is run post-selection which will resolve any pending incompatibilities (see `Beatmap` bindable callback).
            if (debounceQueuedSelection == null)
                ensureGlobalBeatmapValid();

            updateWedgeVisibility();
            ItemsChanged?.Invoke();
        }

        private void updateNoResultsPlaceholder()
        {
            int count = carousel.MatchedBeatmapsCount;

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
                }

                noResultsPlaceholder.Show();
                noResultsPlaceholder.Filter = carousel.Criteria!;

                rightGradientBackground.ResizeWidthTo(3, 1000, Easing.OutPow10);
            }
            else
            {
                noResultsPlaceholder.Hide();

                rightGradientBackground.ResizeWidthTo(1, 400, Easing.OutPow10);
            }
        }

        #endregion

        #region Background reveal

        private ScheduledDelegate? revealBackgroundDelegate;

        public CursorContainer? Cursor => null;
        bool IProvideCursor.ProvidingUserCursor => revealBackgroundDelegate?.Completed == true;

        protected override bool OnHover(HoverEvent e) => true;

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (IsThemeTakeoverActive)
                return base.OnMouseDown(e);

            var containingInputManager = GetContainingInputManager();

            // I don't know why this works, but it does.
            // If the carousel panels are hovered, hovered no longer contains the screen.
            // Maybe there's a better way of doing this, but I couldn't immediately find a good setup.
            bool mouseDownPriority = containingInputManager!.HoveredDrawables.Contains(this);

            // Touch input synthesises right clicks, which allow absolute scroll of the carousel.
            // For simplicity, disable this functionality on mobile.
            bool isTouchInput = e.CurrentState.Mouse.LastSource is ISourcedFromTouch;

            if (!carousel.AbsoluteScrolling && !isTouchInput && mouseDownPriority && revealBackgroundDelegate == null)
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
                    if (IsThemeTakeoverActive)
                        return false;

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
            // Unbind earlier than `OnSuspending` to avoid footer button state updating on showing a replay.
            mods.UnbindBindings();

            switch (presentType)
            {
                case ScorePresentType.Results:
                    Debug.Assert(Beatmap.Value.BeatmapInfo.Equals(score.BeatmapInfo));
                    Debug.Assert(Ruleset.Value.Equals(score.Ruleset));

                    this.Push(EzResultsScreenFactory.Create(score, configUseResultsV2.Value, ezLayoutLayer?.Store.GetResultsPageType() ?? EzResultsPageType.EzV2));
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
            beforeScopedSelection = carousel.CurrentGroupedBeatmap;

            scopedBeatmapSet.Value = beatmapSet;
        }

        public void UnscopeBeatmapSet() => unscopeBeatmapSet(restorePreviousSelection: true);

        private void unscopeBeatmapSet(bool restorePreviousSelection)
        {
            if (scopedBeatmapSet.Value == null)
                return;

            if (beforeScopedSelection != null && restorePreviousSelection)
                queueBeatmapSelection(beforeScopedSelection);

            scopedBeatmapSet.Value = null;
            beforeScopedSelection = null;
        }

        #endregion

        public bool IsThemeTakeoverActive => themeTakeoverCount > 0;

        private bool isScreenActive;
        private bool previewAudioSuppressed;
        private BackgroundScreen? themeSuppressedBackground;
        private float savedThemeBackgroundAlpha = 1f;

        public bool IsScreenActive => isScreenActive;

        public EzSongSelectArrival LastArrival { get; private set; }

        public event Action<EzSongSelectArrival>? Arrived;

        public event Action<bool>? ScreenActiveChanged;

        public event Action? ItemsChanged;

        public event Action? LocalScoresInvalidated;

        /// <summary>
        /// 标记下一次进入选歌前台时，调用方已完成前半段关闭遮幕演出。
        /// </summary>
        internal void MarkNextArrivalDlbgClosedByCaller() => nextArrivalDlbgClosedByCaller = true;

        private void recordThemeArrival(IScreen? previousScreen)
        {
            var reason = pendingResultsArrival
                ? EzSongSelectArrivalReason.Results
                : previousScreen switch
                {
                    MainMenu => EzSongSelectArrivalReason.MainMenu,
                    SoloResultsScreenV2 => EzSongSelectArrivalReason.Results,
                    ResultsScreen => EzSongSelectArrivalReason.Results,
                    _ => EzSongSelectArrivalReason.Other,
                };

            pendingResultsArrival = false;
            bool dlbgClosed = nextArrivalDlbgClosedByCaller;
            nextArrivalDlbgClosedByCaller = false;
            LastArrival = new EzSongSelectArrival(LastArrival.Sequence + 1, reason, dlbgClosed);
            Arrived?.Invoke(LastArrival);
        }

        private void listenForResultsScreenExits()
        {
            if (arrivalScreenStack != null || game is not OsuGame osuGame)
                return;

            arrivalScreenStack = osuGame.ScreenStack;
            arrivalScreenStack.ScreenExited += onScreenExited;
        }

        private void onScreenExited(IScreen previousScreen, IScreen? nextScreen)
        {
            if (previousScreen is SoloResultsScreenV2 or ResultsScreen
                && nextScreen != null
                && isScreenInSongSelectBranch(nextScreen))
            {
                pendingResultsArrival = true;
                return;
            }

            if (pendingResultsArrival && !isScreenInSongSelectBranch(nextScreen))
                pendingResultsArrival = false;
        }

        private bool isScreenInSongSelectBranch(IScreen? screen)
        {
            for (IScreen? current = screen; current != null; current = current.GetParentScreen())
            {
                if (ReferenceEquals(current, this))
                    return true;
            }

            return false;
        }

        public bool HasSkinSelectBgm => skinBgm?.HasSkinSelectBgm ?? false;

        public void RequestThemeSongPreview(string songKey, string? externalPreviewPath = null, double fallbackDurationSec = 10.0)
        {
            if (skinBgm != null && skinBgm.IsActive)
            {
                skinBgm.RequestSongPreview(songKey, externalPreviewPath, fallbackDurationSec);
                return;
            }

            SetPreviewAudioSuppressed(false);
        }

        public void CancelThemeSongPreview(bool clearCompletedState = false)
        {
            skinBgm?.CancelSongPreview(clearCompletedState);
        }

        public void SuppressThemeSongPreviewForMissingTrack(string songKey)
        {
            skinBgm?.SuppressSongPreviewForMissingTrack(songKey);
        }

        private void startHostBeatmapPreviewForSkinBgm()
        {
            if (!isScreenActive)
                return;

            performDebounceSelection();
            StartHostBeatmapPreviewForSkinBgm();
        }

        protected virtual void StartHostBeatmapPreviewForSkinBgm()
        {
            if (!ControlGlobalMusic)
                return;

            ensureTrackLooping(Beatmap.Value, TrackChangeDirection.None, preserveCurrentTrackPosition: false);
            ensurePlayingSelected();
        }

        private void stopHostBeatmapPreviewForSkinBgm()
        {
            StopHostBeatmapPreviewForSkinBgm();
        }

        protected virtual void StopHostBeatmapPreviewForSkinBgm()
        {
            ezPreviewManager.StopPreview();
            if (music.CurrentTrack.IsRunning)
                music.CurrentTrack.Stop();
        }

        private void restoreDefaultAudioFromSkinBgm()
        {
            if (!isScreenActive || previewAudioSuppressed)
                return;

            RestoreDefaultAudioFromSkinBgm();
        }

        protected virtual void RestoreDefaultAudioFromSkinBgm()
        {
            if (!ControlGlobalMusic)
                return;

            ensureTrackLooping(Beatmap.Value, TrackChangeDirection.None, preserveCurrentTrackPosition: false);
            ensurePlayingSelected();
        }

        public void SetPreviewAudioSuppressed(bool suppressed)
        {
            if (previewAudioSuppressed == suppressed)
                return;

            previewAudioSuppressed = suppressed;

            if (suppressed)
            {
                ezPreviewManager.StopPreview();
                if (music.CurrentTrack.IsRunning)
                    music.CurrentTrack.Stop();
            }
            else if (isScreenActive && ControlGlobalMusic && !isPreviewAudioEffectivelySuppressed)
            {
                ensureTrackLooping(Beatmap.Value, TrackChangeDirection.None, preserveCurrentTrackPosition: false);
                ensurePlayingSelected();
            }
        }

        public IDisposable BeginThemeTakeover()
        {
            themeTakeoverCount++;
            applyThemeTakeoverState();
            return new ThemeTakeoverLease(this);
        }

        private void releaseThemeTakeover()
        {
            if (themeTakeoverCount <= 0)
                return;

            themeTakeoverCount--;
            applyThemeTakeoverState();
        }

        private void applyThemeTakeoverState()
        {
            bool active = IsThemeTakeoverActive;

            if (mainContent != null)
            {
                mainContent.ThemeTakeoverActive = active;
                mainContent.AlwaysPresent = active;
                mainContent.Alpha = active ? 0f : 1f;
            }

            if (wedgesContainer != null)
                wedgesContainer.Alpha = active ? 0f : 1f;

            if (ezDanBackgroundOverlay != null)
                ezDanBackgroundOverlay.Alpha = active ? 0f : 1f;

            FilterControl?.SetThemeTakeoverVisualHidden(active);

            if (carousel != null)
                carousel.SuppressPanelMaterialisation = active;

            syncThemeBackgroundSuppression();

            if (active)
            {
                if (!hasSavedFooterContent)
                {
                    savedFooterContent = FooterContent.Value;
                    hasSavedFooterContent = true;
                }

                // 绝不调用 FooterContent.BeginLease(true)：OsuScreen.FooterContent 与 ScreenStackFooter 双向绑定，
                // 置 Disabled=true 会污染 ScreenStackFooter 并在推入 PlayerLoader 或退回主菜单时抛出 InvalidOperationException。
                if (!FooterContent.Disabled)
                    FooterContent.Value = ScreenFooterContent.None;

                if (ShowOsuLogo)
                    logo?.FadeTo(0f, 120, Easing.OutQuint);
            }
            else
            {
                restoreFooterContentIfSaved();

                if (previewAudioSuppressed)
                    SetPreviewAudioSuppressed(false);

                if (ShowOsuLogo && this.IsCurrentScreen() && modSelectOverlay?.State.Value != Visibility.Visible)
                    logo?.FadeIn(200, Easing.OutQuint);

                if (isScreenActive && this.IsCurrentScreen())
                    updateBackgroundDim();
            }

            updateEzLayoutSuppressed();
        }

        private void syncThemeBackgroundSuppression()
        {
            bool shouldSuppress = IsThemeTakeoverActive
                                  && isScreenActive
                                  && !EzSkinEditorActiveState.Active
                                  && CurrentBackgroundScreen != null;

            if (shouldSuppress)
            {
                var bg = CurrentBackgroundScreen!;
                if (!ReferenceEquals(themeSuppressedBackground, bg))
                {
                    restoreThemeSuppressedBackground();
                    themeSuppressedBackground = bg;
                    savedThemeBackgroundAlpha = bg.Alpha;
                    bg.Alpha = 0f;
                }
            }
            else
            {
                restoreThemeSuppressedBackground();
            }
        }

        private void restoreThemeSuppressedBackground()
        {
            if (themeSuppressedBackground == null)
                return;

            if (!EzSkinEditorActiveState.Active)
                themeSuppressedBackground.Alpha = savedThemeBackgroundAlpha;

            themeSuppressedBackground = null;
        }

        private void restoreFooterContentIfSaved()
        {
            if (!hasSavedFooterContent)
                return;

            hasSavedFooterContent = false;

            if (!FooterContent.Disabled)
                FooterContent.Value = savedFooterContent;
        }

        private void updateEzLayoutSuppressed()
        {
            if (ezLayoutLayer != null)
                ezLayoutLayer.SongSelectLayoutSuppressed = (ezBeatmapPreviewOverlay?.FullMapFocusState.Value ?? false) || IsThemeTakeoverActive;
        }

        public IReadOnlyList<CarouselItem> GetCarouselItems() =>
            carousel?.GetCarouselItems() as IReadOnlyList<CarouselItem>
            ?? carousel?.GetCarouselItems()?.ToArray()
            ?? Array.Empty<CarouselItem>();

        public int MatchedBeatmapsCount => carousel?.MatchedBeatmapsCount ?? 0;

        public GroupedBeatmap? CurrentGroupedBeatmap => carousel?.CurrentGroupedBeatmap;

        public FilterCriteria? CurrentCriteria => carousel?.Criteria;

        public void SelectBeatmap(GroupedBeatmap groupedBeatmap) => queueBeatmapSelection(groupedBeatmap);

        public void SelectBeatmapInfo(BeatmapInfo beatmap, GroupDefinition? group = null) =>
            queueBeatmapSelection(new GroupedBeatmap(group ?? carousel?.CurrentGroupedBeatmap?.Group, beatmap));

        public void ActivateItem(CarouselItem item)
        {
            if (carousel == null)
                return;

            carousel.Activate(item);
            ItemsChanged?.Invoke();
        }

        public void StartBeatmap(BeatmapInfo beatmap) => SelectAndRun(beatmap, OnStart);

        public bool NextRandom()
        {
            bool ok = carousel?.NextRandom() ?? false;
            if (ok)
                ItemsChanged?.Invoke();
            else
                errorSample?.Play();
            return ok;
        }

        public bool PreviousRandom()
        {
            bool ok = carousel?.PreviousRandom() ?? false;
            if (ok)
                ItemsChanged?.Invoke();
            else
                errorSample?.Play();
            return ok;
        }

        public string SearchText
        {
            get => FilterControl?.CurrentSearchText ?? string.Empty;
            set => FilterControl?.Search(value ?? string.Empty);
        }

        public SortMode SortMode
        {
            get => FilterControl?.CurrentSortMode ?? SortMode.Title;
            set
            {
                if (FilterControl != null)
                    FilterControl.CurrentSortMode = value;
            }
        }

        public SortDirection SortDirection
        {
            get => FilterControl?.CurrentSortDirection ?? SortDirection.Ascending;
            set
            {
                if (FilterControl != null)
                    FilterControl.CurrentSortDirection = value;
            }
        }

        public GroupMode GroupMode
        {
            get => FilterControl?.CurrentGroupMode ?? GroupMode.None;
            set
            {
                if (FilterControl != null)
                    FilterControl.CurrentGroupMode = value;
            }
        }

        public string CollectionFilter
        {
            get => FilterControl?.CurrentCollectionFilter ?? string.Empty;
            set
            {
                if (FilterControl != null)
                    FilterControl.CurrentCollectionFilter = value ?? string.Empty;
            }
        }

        public IReadOnlyList<int> KeyModeFilter
        {
            get => FilterControl?.CurrentKeyModeFilter ?? Array.Empty<int>();
            set
            {
                if (FilterControl != null)
                    FilterControl.CurrentKeyModeFilter = value ?? Array.Empty<int>();
            }
        }

        public IReadOnlyList<string> GetCollectionNames() =>
            FilterControl?.GetCollectionNames() ?? Array.Empty<string>();

        public void OpenModSelect() => modSelectOverlay?.Show();

        public void OpenManageCollections() => ManageCollections();

        public void ToggleBeatmapPreview()
        {
            ezBeatmapPreviewOverlay?.Toggle();
            updateBeatmapPreviewSelection();
        }

        public void EditBeatmap(BeatmapInfo beatmap)
        {
            if (this is SoloSongSelect solo)
                solo.Edit(beatmap);
        }

        public void DeleteBeatmapSet(BeatmapSetInfo beatmapSet) => Delete(beatmapSet);

        public void PresentScore(ScoreInfo score, ScorePresentType presentType = ScorePresentType.Results) =>
            ((ISongSelect)this).PresentScore(score, presentType);

        public void ExitScreen() => ExitScreen(false);

        public void ExitScreen(bool dlbgClosedByCaller)
        {
            if (!this.IsCurrentScreen())
                return;

            ExitedWithDlbgCurtain = dlbgClosedByCaller;
            this.Exit();
        }

        public EzSongSelectLocalScoreSummary? GetLocalBestScore(Guid beatmapId) =>
            localScoreCache.GetBestScore(realm, Ruleset.Value.ShortName, api.LocalUser.Value.Id, beatmapId);

        public EzSongSelectPlayerSummary GetPlayerSummary() =>
            localScoreCache.GetPlayerSummary(realm, Ruleset.Value.ShortName, api.LocalUser.Value.Id);

        public void InvalidateLocalScoreCache()
        {
            localScoreCache.Invalidate();
            LocalScoresInvalidated?.Invoke();
        }

        public void SetPlayerLoaderTransitionProvider(Func<BeatmapInfo, ISongSelectPlayerLoaderTransition?>? provider)
        {
            playerLoaderTransitionProvider = provider;
        }

        protected ISongSelectPlayerLoaderTransition? CreatePlayerLoaderTransition(BeatmapInfo beatmap)
        {
            if (!IsThemeTakeoverActive || playerLoaderTransitionProvider == null)
                return null;

            try
            {
                return playerLoaderTransitionProvider(beatmap);
            }
            catch (Exception ex)
            {
                Logger.Log($"[SongSelect] Failed to create player loader transition overlay: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
                return null;
            }
        }

        private sealed class ThemeTakeoverLease : IDisposable
        {
            private SongSelect? host;

            public ThemeTakeoverLease(SongSelect host)
            {
                this.host = host;
            }

            public void Dispose()
            {
                var target = Interlocked.Exchange(ref host, null);
                target?.releaseThemeTakeover();
            }
        }

        private sealed partial class ThemeTakeoverAwareContainer : Container
        {
            private bool themeTakeoverActive;

            public bool ThemeTakeoverActive
            {
                get => themeTakeoverActive;
                set
                {
                    if (themeTakeoverActive == value)
                        return;

                    themeTakeoverActive = value;
                    Invalidate(Invalidation.DrawNode);
                }
            }

            public override bool PropagatePositionalInputSubTree => !themeTakeoverActive && base.PropagatePositionalInputSubTree;

            public override bool PropagateNonPositionalInputSubTree => !themeTakeoverActive && base.PropagateNonPositionalInputSubTree;

            public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) =>
                !themeTakeoverActive && base.ReceivePositionalInputAt(screenSpacePos);

            protected override DrawNode CreateDrawNode() => new ThemeTakeoverAwareDrawNode(this);

            private sealed class ThemeTakeoverAwareDrawNode : CompositeDrawableDrawNode
            {
                private new ThemeTakeoverAwareContainer Source => (ThemeTakeoverAwareContainer)base.Source;
                private bool themeTakeoverActive;

                public ThemeTakeoverAwareDrawNode(ThemeTakeoverAwareContainer source)
                    : base(source)
                {
                }

                public override bool AddChildDrawNodes => !themeTakeoverActive;

                public override void ApplyState()
                {
                    base.ApplyState();
                    themeTakeoverActive = Source.themeTakeoverActive;

                    if (themeTakeoverActive)
                        Children?.Clear();
                }

                protected override void Draw(IRenderer renderer)
                {
                    if (themeTakeoverActive)
                        return;

                    base.Draw(renderer);
                }
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (arrivalScreenStack != null)
            {
                arrivalScreenStack.ScreenExited -= onScreenExited;
                arrivalScreenStack = null;
            }

            skinBgm?.DetachSongSelect(this);
            restoreThemeSuppressedBackground();
            restoreFooterContentIfSaved();
            playerLoaderTransitionProvider = null;
            themeTakeoverCount = 0;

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
