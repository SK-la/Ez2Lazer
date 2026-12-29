// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Diagnostics;
using System.Linq;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Audio;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Online;
using osu.Game.EzOsuGame.Overlays;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.EzOsuGame.Screens.Visualizer;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.EzOsuGame.Skills.SSR;
using osu.Game.EzOsuGame.Startup;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Input.Bindings;
using osu.Game.IO;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.Matchmaking;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Overlays.Volume;
using osu.Game.Rulesets;
using osu.Game.Screens.Backgrounds;
using osu.Game.Screens.Edit;
using osu.Game.Screens.OnlinePlay.DailyChallenge;
using osu.Game.Screens.OnlinePlay.Matchmaking.Intro;
using osu.Game.Screens.OnlinePlay.Multiplayer;
using osu.Game.Screens.OnlinePlay.Playlists;
using osu.Game.Screens.Select;
using osu.Game.Seasonal;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Menu
{
    public partial class MainMenu : OsuScreen, IHandlePresentBeatmap, IKeyBindingHandler<GlobalAction>, ISamplePlaybackDisabler, IMainMenuThemeHost
    {
        public const float FADE_IN_DURATION = 300;

        public const float FADE_OUT_DURATION = 400;

        public override bool HideOverlaysOnEnter => Buttons == null || Buttons.State == ButtonSystemState.Initial;

        public override bool AllowUserExit => false;

        public override bool AllowExternalScreenChange => true;

        public override bool? AllowGlobalTrackControl => true;

        protected ButtonSystem Buttons;

        [Resolved]
        private GameHost host { get; set; }

        [Resolved]
        private INotificationOverlay notifications { get; set; }

        [Resolved]
        private MusicController musicController { get; set; }

        [Resolved]
        private Storage storage { get; set; }

        [Resolved(canBeNull: true)]
        private IDialogOverlay dialogOverlay { get; set; }

        [Resolved(canBeNull: true)]
        private IAPIProvider api { get; set; }

        [Resolved(canBeNull: true)]
        private LoginOverlay loginOverlay { get; set; }

        // used to stop kiai fountain samples when navigating to other screens
        IBindable<bool> ISamplePlaybackDisabler.SamplePlaybackDisabled => samplePlaybackDisabled;
        private readonly Bindable<bool> samplePlaybackDisabled = new Bindable<bool>();

        protected override BackgroundScreen CreateBackground() => new BackgroundScreenDefault(isMainMenu: true);

        protected override bool PlayExitSound => false;

        private Bindable<double> holdDelay;
        private Bindable<bool> loginDisplayed;
        private Bindable<bool> showMobileDisclaimer;
        private Bindable<bool> hideMainMenuOnlineBanner;
        private Bindable<bool> festiveTheming;

        private HoldToExitGameOverlay holdToExitGameOverlay;

        private bool exitConfirmedViaDialog;
        private bool exitConfirmedViaHoldOrClick;

        private ParallaxContainer buttonsContainer;
        private SongTicker songTicker;
        private Container logoTarget;
        private EzHudSkinnableContainer mainMenuTheme;
        private bool isThemeMenuActive;
        private bool lastResumeWasFromSongSelect;
        private bool lastResumeDlbgClosedByCaller;
        private bool keepThemeVisualDuringSongSelectTransition;
        private bool isMainMenuThemeAvailable =>
            mainMenuTheme?.ComponentsLoaded == true
            && mainMenuTheme.Components.Any(component => component is IMainMenuThemeDrawable);
        private SoloSongSelect themePreloadedSongSelect;
        private bool themeSongSelectPreloadScheduled;
        private bool themePreloadCancelled;
        private OnlineMenuBanner onlineMenuBanner;
        private MenuTipDisplay menuTipDisplay;
        private FillFlowContainer bottomElementsFlow;

        private Sample reappearSampleSwoosh;

        [Resolved(CanBeNull = true)]
        private IEzStartupWorkCoordinator startupWorkCoordinator { get; set; }

        [Resolved(CanBeNull = true)]
        private IEzStartupContentPreloader startupContentPreloader { get; set; }

        [Resolved(canBeNull: true)]
        private SkinEditorOverlay skinEditor { get; set; }

        [Resolved(canBeNull: true)]
        private EzSkinBgmController skinBgm { get; set; }

        [CanBeNull]
        private IDisposable logoProxy;

        [Cached(typeof(IMainMenuThemeHost))]
        private IMainMenuThemeHost cachedThemeHost => this;

        [BackgroundDependencyLoader(true)]
        private void load(BeatmapListingOverlay beatmapListing, SettingsOverlay settings, OsuConfigManager config, SessionStatics statics, AudioManager audio, Ez2ConfigManager ezConfig)
        {
            holdDelay = config.GetBindable<double>(OsuSetting.UIHoldActivationDelay);
            loginDisplayed = statics.GetBindable<bool>(Static.LoginOverlayDisplayed);
            showMobileDisclaimer = config.GetBindable<bool>(OsuSetting.ShowMobileDisclaimer);
            hideMainMenuOnlineBanner = ezConfig.GetBindable<bool>(Ez2Setting.HideMainMenuOnlineBanner);
            festiveTheming = config.GetBindable<bool>(OsuSetting.FestiveTheming);

            if (host.CanExit)
            {
                AddInternal(holdToExitGameOverlay = new HoldToExitGameOverlay
                {
                    Action = () =>
                    {
                        exitConfirmedViaHoldOrClick = holdDelay.Value > 0;
                        this.Exit();
                    }
                });
            }

            AddRangeInternal(new[]
            {
                new ScrollAdjustsVolume(),
                buttonsContainer = new ParallaxContainer
                {
                    ParallaxAmount = 0.01f,
                    Children = new Drawable[]
                    {
                        Buttons = new ButtonSystem
                        {
                            OnEditBeatmap = () =>
                            {
                                Beatmap.SetDefault();
                                this.Push(new EditorLoader());
                            },
                            OnEditSkin = () =>
                            {
                                skinEditor?.Show();
                            },
                            OnSolo = () => loadSongSelect(false),
                            OnMultiplayer = () => this.Push(new Multiplayer()),
                            OnQuickPlay = loadQuickPlay,
                            OnRankedPlay = loadRankedPlay,
                            OnPlaylists = () => this.Push(new Playlists()),
                            OnDailyChallenge = room =>
                            {
                                if (statics.Get<bool>(Static.DailyChallengeIntroPlayed))
                                    this.Push(new DailyChallenge(room));
                                else
                                    this.Push(new DailyChallengeIntro(room));
                            },
                            OnExit = e =>
                            {
                                exitConfirmedViaHoldOrClick = e is MouseEvent;
                                this.Exit();
                            }
                        }
                    }
                },
                logoTarget = new Container { RelativeSizeAxes = Axes.Both, },
                songTicker = new SongTicker
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Margin = new MarginPadding { Right = 15, Top = 5 },
                    Depth = -1,
                },
                bottomElementsFlow = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Depth = -1,
                    Spacing = new Vector2(5),
                    Children = new Drawable[]
                    {
                        menuTipDisplay = new MenuTipDisplay
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                        },
                        onlineMenuBanner = new OnlineMenuBanner
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                        }
                    }
                },
                holdToExitGameOverlay?.CreateProxy() ?? Empty()
            });

            Buttons.OnSettings = () => settings?.ToggleVisibility();
            Buttons.OnBeatmapListing = () => beatmapListing?.ToggleVisibility();

            mainMenuTheme = new EzHudSkinnableContainer(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.MainMenu));
            mainMenuTheme.OnComponentsLoaded += onMainMenuThemeLoaded;
            AddInternal(mainMenuTheme);
            Buttons.StateChanged += _ => updateMainMenuThemeVisibility();
            updateMainMenuThemeVisibility();

            reappearSampleSwoosh = audio.Samples.Get(@"Menu/reappear-swoosh");
        }

        public bool IsThemeMenuActive => isThemeMenuActive;

        public bool LastThemeActivationFromSongSelect => lastResumeWasFromSongSelect;

        public bool LastThemeActivationDlbgClosedByCaller => lastResumeDlbgClosedByCaller;

        public bool IsSongSelectPreloadedForTheme =>
            (preloadedSongSelect != null && !songSelectConsumed && preloadedSongSelect.LoadState >= LoadState.Ready)
            || (themePreloadedSongSelect != null && themePreloadedSongSelect.LoadState >= LoadState.Ready);

        public event Action<bool> ThemeMenuVisibilityChanged;

        public void OpenSettingsFromTheme() => Buttons.OnSettings?.Invoke();

        public void OpenSoloFromTheme() => OpenSoloFromTheme(false);

        public void OpenSoloFromTheme(bool dlbgClosedByCaller)
        {
            if (dlbgClosedByCaller)
                keepThemeVisualDuringSongSelectTransition = true;

            loadSongSelect(dlbgClosedByCaller);
        }

        public void PreloadSongSelectFromTheme()
        {
            if (IsSongSelectPreloadedForTheme || songSelectPreloadScheduled || themeSongSelectPreloadScheduled)
                return;

            if (songSelectScreenFactory != null)
            {
                ScheduleSongSelectPreload();
                return;
            }

            themeSongSelectPreloadScheduled = true;
            themePreloadCancelled = false;

            var pending = new SoloSongSelect();
            LoadComponentAsync(pending, loaded =>
            {
                themeSongSelectPreloadScheduled = false;

                if (themePreloadCancelled || IsDisposed)
                {
                    loaded.Dispose();
                    return;
                }

                themePreloadedSongSelect?.Dispose();
                themePreloadedSongSelect = loaded;
            });
        }

        public void OpenMultiFromTheme()
        {
            if (api != null && !api.State.Value.IsSessionActive())
            {
                loginOverlay?.Show();
                return;
            }

            Buttons.OnMultiplayer?.Invoke();
        }

        public void OpenPlaylistsFromTheme()
        {
            if (api != null && api.State.Value != APIState.Online)
            {
                loginOverlay?.Show();
                return;
            }

            Buttons.OnPlaylists?.Invoke();
        }

        public void OpenBeatmapEditorFromTheme() => Buttons.OnEditBeatmap?.Invoke();

        public void OpenSkinEditorFromTheme() => Buttons.OnEditSkin?.Invoke();

        public void ExitFromTheme()
        {
            exitConfirmedViaHoldOrClick = false;
            this.Exit();
        }

        public void ExitFromTheme(UIEvent e)
        {
            Buttons.OnExit?.Invoke(e);
        }

        public void ReturnToLogoFromTheme() => Buttons.State = ButtonSystemState.Initial;

        private void onMainMenuThemeLoaded(Drawable _)
        {
            bool themeAvailable = mainMenuTheme.Components.Any(component => component is IMainMenuThemeDrawable);
            Logger.Log($"IIDX main menu skin loaded: components={mainMenuTheme.Components.Count}, themeAvailable={themeAvailable}", LoggingTarget.Runtime);
            updateMainMenuThemeVisibility();
        }

        private void updateMainMenuThemeVisibility()
        {
            bool active = Buttons.State == ButtonSystemState.TopLevel && isMainMenuThemeAvailable;

            if (!active && keepThemeVisualDuringSongSelectTransition && Buttons.State == ButtonSystemState.EnteringMode)
            {
                Buttons.ThemeMenuActive = true;
                Buttons.Alpha = 0;
                skinBgm?.SetModeSelectBgmLayer(false);
                return;
            }

            Buttons.ThemeMenuActive = active;
            Buttons.Alpha = active ? 0 : 1;

            if (isThemeMenuActive == active)
                return;

            isThemeMenuActive = active;
            Logger.Log($"IIDX main menu takeover: active={active}, state={Buttons.State}", LoggingTarget.Runtime);
            skinBgm?.SetModeSelectBgmLayer(active);
            ThemeMenuVisibilityChanged?.Invoke(active);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Buttons.StateChanged += _ => updateState();

            festiveTheming.BindValueChanged(theming => Scheduler.AddOnce(() =>
            {
                updateState();

                // Necessary elements will be reinitialised, so begin by clearing the slate.
                foreach (var d in InternalChildren)
                {
                    switch (d)
                    {
                        // For now, this is too much alongside the seasonal lighting.
                        case KiaiMenuFountains:
                        case MainMenuSeasonalLighting:
                        case MenuSideFlashes:
                            d.FadeOut(500).Expire();
                            break;
                    }
                }

                if (SeasonalUIConfig.Enabled && theming.NewValue)
                {
                    AddInternal(new MainMenuSeasonalLighting { Depth = float.MaxValue });
                }
                else
                {
                    AddInternal(new KiaiMenuFountains());
                }
            }), true);

            void updateState()
            {
                float baseDim = festiveTheming.Value && SeasonalUIConfig.Enabled ? 0.84f : 1;

                switch (Buttons.State)
                {
                    case ButtonSystemState.Initial:
                    case ButtonSystemState.Exit:
                        ApplyToBackground(b => b.FadeColour(OsuColour.Gray(baseDim), 500, Easing.OutSine));
                        break;

                    default:
                        ApplyToBackground(b => b.FadeColour(OsuColour.Gray(baseDim * 0.8f), 500, Easing.OutSine));
                        break;
                }

                updateOnlineMenuBannerVisibility(Buttons.State);
            }

            hideMainMenuOnlineBanner.BindValueChanged(_ => updateOnlineMenuBannerVisibility(Buttons.State), true);
            GetContainingInputManager();
        }

        private void updateOnlineMenuBannerVisibility(ButtonSystemState state)
        {
            bool shouldShow = !hideMainMenuOnlineBanner.Value
                              && state != ButtonSystemState.Initial
                              && state != ButtonSystemState.Exit;

            onlineMenuBanner.State.Value = shouldShow ? Visibility.Visible : Visibility.Hidden;
        }

        public void ReturnToOsuLogo() => Buttons.State = ButtonSystemState.Initial;

        public override void OnEntering(ScreenTransitionEvent e)
        {
            double enterBegin = Clock.CurrentTime;
            lastResumeWasFromSongSelect = false;
            lastResumeDlbgClosedByCaller = false;
            keepThemeVisualDuringSongSelectTransition = false;

            base.OnEntering(e);
            setBackgroundAtmosphereContext(isMainMenu: true);
            skinBgm?.SetScreenContext(EzSkinBgmScreenContext.MainMenu);

            NotifyMainMenuEnteredForStartup();
            startupWorkCoordinator?.OnMainMenuEntered(this);

            if (EzStartupFrameSampler.TryClaimSessionAttach())
                AddInternal(new EzStartupFrameSampler { Depth = float.MinValue });
            Buttons.FadeInFromZero(500);

            Scheduler.Add(() =>
                EzStartupTrace.Log($"MainMenu.OnEntering frameCost={(Clock.CurrentTime - enterBegin):0}ms"));

            if (skinBgm?.IsActive != true && e.Last is IntroScreen && musicController.TrackLoaded)
            {
                var track = musicController.CurrentTrack;

                // presume the track is the current beatmap's track. not sure how correct this assumption is but it has worked until now.
                if (!track.IsRunning)
                {
                    Beatmap.Value.PrepareTrackForPreview(false);
                    track.Restart();
                }
            }

            if (storage is OsuStorage osuStorage && osuStorage.Error != OsuStorageError.None)
                dialogOverlay?.Push(new StorageErrorDialog(osuStorage, osuStorage.Error));
        }

        [CanBeNull]
        private ScheduledDelegate mobileDisclaimerSchedule;

        protected override void LogoArriving(OsuLogo logo, bool resuming)
        {
            base.LogoArriving(logo, resuming);

            Buttons.SetOsuLogo(logo);

            bool suppressLogoAndFade = resuming && lastResumeWasFromSongSelect && isMainMenuThemeAvailable;

            logo.FadeColour(Color4.White, 100, Easing.OutQuint);
            if (suppressLogoAndFade)
                logo.Alpha = 0;
            else
                logo.FadeIn(100, Easing.OutQuint);

            logoProxy = logo.ProxyToContainer(logoTarget);
            logo.ActionOnFullyShrunk = tryEnterVisualizer;

            if (resuming)
            {
                Buttons.State = ButtonSystemState.TopLevel;

                double fadeInDuration = suppressLogoAndFade ? 0 : FADE_IN_DURATION;
                this.FadeIn(fadeInDuration, Easing.OutQuint);
                buttonsContainer.MoveTo(new Vector2(0, 0), fadeInDuration, Easing.OutQuint);
            }
            else
            {
                // copy out old action to avoid accidentally capturing logo.Action in closure, causing a self-reference loop.
                var previousAction = logo.Action;

                // we want to hook into logo.Action to display certain overlays, but also preserve the return value of the old action.
                // therefore pass the old action to displayLogin, so that it can return that value.
                // this ensures that the OsuLogo sample does not play when it is not desired.
                logo.Action = () => onLogoClick(previousAction);
            }
        }

        private bool tryEnterVisualizer()
        {
            switch (Buttons.State)
            {
                case ButtonSystemState.Exit:
                case ButtonSystemState.EnteringMode:
                    return false;
            }

            this.Push(new EzVisualizerScreen());
            return true;
        }

        private bool onLogoClick(Func<bool> originalAction)
        {
            if (showMobileDisclaimer.Value)
            {
                mobileDisclaimerSchedule?.Cancel();
                mobileDisclaimerSchedule = Scheduler.AddDelayed(() =>
                {
                    dialogOverlay.Push(new MobileDisclaimerDialog(() =>
                    {
                        showMobileDisclaimer.Value = false;
                        displayLoginIfApplicable();
                    }));
                }, 500);
            }
            else
                displayLoginIfApplicable();

            return originalAction.Invoke();
        }

        private void displayLoginIfApplicable()
        {
            // 已禁用自动弹出登录界面
            // if (loginDisplayed.Value) return;
            //
            // if (!api.IsLoggedIn || api.State.Value == APIState.RequiresSecondFactorAuth)
            // {
            //     Scheduler.AddDelayed(() => login?.Show(), 500);
            //     loginDisplayed.Value = true;
            // }
        }

        protected override void LogoSuspending(OsuLogo logo)
        {
            logo.ActionOnFullyShrunk = null;

            if (keepThemeVisualDuringSongSelectTransition)
            {
                logo.FinishTransforms();
                logo.FadeOut(0);

                logoProxy?.Dispose();
                logoProxy = null;

                Buttons.SetOsuLogo(null);
                return;
            }

            var seq = logo.FadeOut(300, Easing.InSine)
                          .ScaleTo(0.2f, 300, Easing.InSine);

            logoProxy?.Dispose();
            logoProxy = null;

            seq.OnComplete(_ => Buttons.SetOsuLogo(null));
            seq.OnAbort(_ => Buttons.SetOsuLogo(null));
        }

        protected override void LogoExiting(OsuLogo logo)
        {
            base.LogoExiting(logo);

            logo.ActionOnFullyShrunk = null;

            logoProxy?.Dispose();
            logoProxy = null;
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            lastResumeWasFromSongSelect = false;
            lastResumeDlbgClosedByCaller = false;
            setBackgroundAtmosphereContext(isMainMenu: false);
            base.OnSuspending(e);

            Buttons.State = ButtonSystemState.EnteringMode;

            this.FadeOut(keepThemeVisualDuringSongSelectTransition ? 0 : FADE_OUT_DURATION, Easing.InSine);
            buttonsContainer.MoveTo(new Vector2(-800, 0), FADE_OUT_DURATION, Easing.InSine);

            bottomElementsFlow
                .ScaleTo(0.9f, 1000, Easing.OutQuint)
                .FadeOut(500, Easing.OutQuint);

            samplePlaybackDisabled.Value = true;
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            // 必须在 base.OnResuming 触发 LogoArriving -> Buttons.State = TopLevel -> ThemeMenuVisibilityChanged(true) 之前更新来源标记。
            keepThemeVisualDuringSongSelectTransition = false;
            lastResumeWasFromSongSelect = e.Last is SongSelect or ScriptedSongSelectScreen or IEzCustomSongSelectHudScreen;
            lastResumeDlbgClosedByCaller = (e.Last is SongSelect exitedSelect && exitedSelect.ExitedWithDlbgCurtain)
                                           || (e.Last is ISongSelectDlbgExitState exitedCustom && exitedCustom.ExitedWithDlbgCurtain);
            if (isThemeMenuActive && lastResumeWasFromSongSelect && isMainMenuThemeAvailable)
                isThemeMenuActive = false;

            base.OnResuming(e);
            setBackgroundAtmosphereContext(isMainMenu: true);
            skinBgm?.SetScreenContext(EzSkinBgmScreenContext.MainMenu);

            // Ensures any playing `ButtonSystem` samples are stopped when returning to MainMenu (as to not overlap with the 'back' sample)
            Buttons.StopSamplePlayback();
            reappearSampleSwoosh?.Play();

            ApplyToBackground(b => (b as BackgroundScreenDefault)?.Next());

            if (skinBgm?.IsActive != true)
                musicController.EnsurePlayingSomething();

            // Cycle tip on resuming
            menuTipDisplay.ShowNextTip();

            bottomElementsFlow
                .ScaleTo(1, 1000, Easing.OutQuint)
                .FadeIn(1000, Easing.OutQuint);

            samplePlaybackDisabled.Value = false;
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            // A pending Sunny recompute outranks the generic prompts: it is the only one whose cost is paid on the
            // next launch rather than here, so it is also the only one the user can still avoid.
            bool sunnyRecomputePending = EzSSRTuningSnapshot.IsPending;

            bool requiresConfirmation =
                // we need to have a dialog overlay to confirm in the first place.
                dialogOverlay != null
                // if the dialog has already displayed and been accepted by the user, we are good.
                && !exitConfirmedViaDialog
                // Only require confirmation if a restart, recompute, or operation is pending, or the user exited via a non-hold escape press.
                && (Game.SoftRestartPending || sunnyRecomputePending || notifications.HasOngoingOperations || !exitConfirmedViaHoldOrClick);

            if (requiresConfirmation)
            {
                if (dialogOverlay.CurrentDialog is EzSunnyRecomputeExitDialog recomputeDialog)
                {
                    // A new exit request (alt-f4 / hold) supersedes a pending soft restart.
                    Game.CancelSoftRestart();

                    if (recomputeDialog.Buttons.OfType<PopupDialogOkButton>().FirstOrDefault() != null)
                        recomputeDialog.PerformOkAction();
                    else
                        recomputeDialog.Flash();
                }
                else if (dialogOverlay.CurrentDialog is ConfirmExitDialog exitDialog)
                {
                    // A new exit request (alt-f4 / hold) supersedes a pending soft restart.
                    Game.CancelSoftRestart();

                    if (exitDialog.Buttons.OfType<PopupDialogOkButton>().FirstOrDefault() != null)
                        exitDialog.PerformOkAction();
                    else
                        exitDialog.Flash();
                }
                else if (sunnyRecomputePending)
                {
                    dialogOverlay.Push(new EzSunnyRecomputeExitDialog(() =>
                    {
                        Game.ConfirmSoftRestart();
                        exitConfirmedViaDialog = true;
                        this.Exit();
                    }, () =>
                    {
                        holdToExitGameOverlay.Abort();
                        Game.CancelRestartOnExit();
                        Game.CancelSoftRestart();
                    }));
                }
                else
                {
                    dialogOverlay.Push(new ConfirmExitDialog(
                        () =>
                        {
                            Game.ConfirmSoftRestart();
                            exitConfirmedViaDialog = true;
                            this.Exit();
                        },
                        () =>
                        {
                            holdToExitGameOverlay.Abort();
                            Game.CancelRestartOnExit();
                            Game.CancelSoftRestart();
                        },
                        Game.SoftRestartPending));
                }

                return true;
            }

            Buttons.State = ButtonSystemState.Exit;
            OverlayActivationMode.Value = OverlayActivation.Disabled;
            skinBgm?.SetScreenContext(EzSkinBgmScreenContext.None);

            songTicker.Hide();

            this.FadeOut(3000);

            bottomElementsFlow
                .FadeOut(500, Easing.OutQuint);

            return base.OnExiting(e);
        }

        public void PresentBeatmap(WorkingBeatmap beatmap, RulesetInfo ruleset)
        {
            Logger.Log($"{nameof(MainMenu)} completing {nameof(PresentBeatmap)} with beatmap {beatmap} ruleset {ruleset}");

            Beatmap.Value = beatmap;
            Ruleset.Value = ruleset;

            Schedule(() => loadSongSelect(false));
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Repeat)
                return false;

            switch (e.Action)
            {
                case GlobalAction.Back:
                    // In the case of a host being able to exit, the back action is handled by ExitConfirmOverlay.
                    Debug.Assert(!host.CanExit);

                    return host.SuspendToBackground();
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        private void loadSongSelect(bool dlbgClosedByCaller)
        {
            startupContentPreloader?.LogStatus("MainMenu.loadSongSelect");

            bool preloadHit = TryConsumePreloadedSongSelect(out var screen);

            if (!preloadHit && themePreloadedSongSelect != null && themePreloadedSongSelect.LoadState >= LoadState.Ready)
            {
                screen = themePreloadedSongSelect;
                themePreloadedSongSelect = null;
                preloadHit = true;
            }

            EzSongSelectEnterTrace.RecordPlayPressed(preloadHit);

            if (!preloadHit)
                screen = new SoloSongSelect();

            if (dlbgClosedByCaller)
                screen.MarkNextArrivalDlbgClosedByCaller();

            this.Push(screen);
        }

        private void cleanupThemePreloadedSongSelect()
        {
            themePreloadCancelled = true;
            themeSongSelectPreloadScheduled = false;
            themePreloadedSongSelect?.Dispose();
            themePreloadedSongSelect = null;
        }

        protected override void Dispose(bool isDisposing)
        {
            cleanupThemePreloadedSongSelect();
            base.Dispose(isDisposing);
        }

        private void setBackgroundAtmosphereContext(bool isMainMenu)
        {
            if (CurrentBackgroundScreen is BackgroundScreenDefault background)
                background.SetMainMenuContext(isMainMenu);
        }

        private void loadQuickPlay() => this.Push(new ScreenIntro(MatchmakingPoolType.QuickPlay));

        private void loadRankedPlay() => this.Push(new ScreenIntro(MatchmakingPoolType.RankedPlay));

        private partial class MobileDisclaimerDialog : PopupDialog
        {
            public MobileDisclaimerDialog(Action confirmed)
            {
                HeaderText = ButtonSystemStrings.MobileDisclaimerHeader;
                BodyText = ButtonSystemStrings.MobileDisclaimerBody;

                Icon = FontAwesome.Solid.SmileBeam;

                Buttons = new PopupDialogButton[]
                {
                    new PopupDialogOkButton
                    {
                        Text = ButtonSystemStrings.MobileDisclaimerOkButton,
                        Action = confirmed,
                    },
                };
            }
        }
    }
}
