// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input.Bindings;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Audio;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Performance;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Scoring.Bonus;
using osu.Game.EzOsuGame.Screens.Play;
using osu.Game.EzOsuGame.Screens.Rotation;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.EzOsuGame.Startup;
using osu.Game.Graphics.Containers;
using osu.Game.IO.Archives;
using osu.Game.Online.API;
using osu.Game.Overlays;
using osu.Game.Replays.Legacy;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Replays.Types;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Rulesets.UI.Scrolling;
using osu.Game.Scoring;
using osu.Game.Screens.Backgrounds;
using osu.Game.Screens.Edit.GameplayTest;
using osu.Game.Screens.OnlinePlay.Multiplayer;
using osu.Game.Skinning;
using osu.Game.Users;
using osu.Game.Utils;
using osuTK.Graphics;
using AtmosphereEffectContainer = osu.Framework.Graphics.Containers.AtmosphereEffectContainer;
using AtmosphereEffectScope = osu.Framework.Graphics.Containers.AtmosphereEffectScope;

namespace osu.Game.Screens.Play
{
    [Cached]
    public abstract partial class Player : ScreenWithBeatmapBackground, ISamplePlaybackDisabler, ILocalUserPlayInfo
    {
        internal override BackgroundAtmosphereUsage AtmosphereUsage => BackgroundAtmosphereUsage.Gameplay;

        /// <summary>
        /// The delay upon completion of the beatmap before displaying the results screen.
        /// </summary>
        public const double RESULTS_DISPLAY_DELAY = 1000.0;

        /// <summary>
        /// Raised after <see cref="StartGameplay"/> is called.
        /// </summary>
        public event Action OnGameplayStarted;

        public override bool AllowUserExit => false; // handled by HoldForMenuButton

        /// <summary>
        /// Raised after all gameplay has finished.
        /// </summary>
        public event Action OnShowingResults;

        protected override bool PlayExitSound => !isRestarting;

        protected override UserActivity InitialActivity => new UserActivity.InSoloGame(Beatmap.Value.BeatmapInfo, Ruleset.Value);

        public override float BackgroundParallaxAmount => 0.1f;

        public override bool HideOverlaysOnEnter => true;

        public override bool HideMenuCursorOnNonMouseInput => true;

        public override bool RequiresPortraitOrientation
        {
            get
            {
                if (!LoadedBeatmapSuccessfully)
                    return false;

                return DrawableRuleset!.RequiresPortraitOrientation;
            }
        }

        protected override OverlayActivation InitialOverlayActivationMode => OverlayActivation.UserTriggered;

        // We are managing our own adjustments (see OnEntering/OnExiting).
        public override bool? ApplyModTrackAdjustments => false;

        private readonly IBindable<bool> gameActive = new Bindable<bool>(true);

        private readonly Bindable<bool> samplePlaybackDisabled = new Bindable<bool>();

        private AtmosphereEffectContainer playfieldAtmosphereContainer;
        private AtmosphereEffectSettingsBinding playfieldAtmosphereSettings;

        /// <summary>
        /// Whether gameplay should pause when the game window focus is lost.
        /// </summary>
        protected virtual bool PauseOnFocusLost => true;

        public Action<bool> PrepareLoaderForRestart;

        private bool isRestarting;
        private bool skipExitTransition;

        // 公开以供外部检查当前状态。
        public readonly Bindable<bool> StoryboardReplacesBackground = new Bindable<bool>();

        [Cached(typeof(IBackdropCaptureSourceProvider))]
        public readonly GameplayBackdropSource BackdropSource = new GameplayBackdropSource();

        public class GameplayBackdropSource : IBackdropCaptureSourceProvider
        {
            private readonly List<Drawable> captureSources = new List<Drawable>();

            public Drawable BeatmapBackgroundSource { get; private set; }

            public Drawable StoryboardSource { get; private set; }

            public event Action SourcesChanged;

            public IReadOnlyList<Drawable> CaptureSources => captureSources;

            public void SetStoryboardSource(DimmableStoryboard source)
            {
                if (StoryboardSource == source)
                    return;

                StoryboardSource = source;
                updateCaptureSources();
                SourcesChanged?.Invoke();
            }

            public void SetBeatmapBackgroundSource(Drawable source)
            {
                if (BeatmapBackgroundSource == source)
                    return;

                BeatmapBackgroundSource = source;
                updateCaptureSources();
                SourcesChanged?.Invoke();
            }

            private void updateCaptureSources()
            {
                captureSources.Clear();

                if (BeatmapBackgroundSource != null)
                    captureSources.Add(BeatmapBackgroundSource);

                if (StoryboardSource != null && StoryboardSource != BeatmapBackgroundSource)
                    captureSources.Add(StoryboardSource);
            }
        }

        public IBindable<bool> LocalUserPlaying => localUserPlaying;

        private readonly Bindable<bool> localUserPlaying = new Bindable<bool>();
        private readonly Bindable<LocalUserPlayingState> playingState = new Bindable<LocalUserPlayingState>();

        public int RestartCount;

        /// <summary>
        /// Whether the <see cref="HUDOverlay"/> is currently visible.
        /// </summary>
        public IBindable<bool> ShowingOverlayComponents = new Bindable<bool>();

        protected IBindable<bool> UseResultsV2 => useResultsV2;
        private readonly Bindable<bool> useResultsV2 = new Bindable<bool>();

        /// <summary>
        /// A flag which can be checked to decide whether we are in a state where settings that affect
        /// game balance should be allowed to be applied at the current point in time.
        /// </summary>
        public virtual bool AllowCriticalSettingsAdjustment { get; } = true;

        // Should match PlayerLoader for consistency. Cached here for the rare case we push a Player
        // without the loading screen (one such usage is the skin editor's scene library).
        [Cached]
        private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Purple);

        [Resolved(canBeNull: true)]
        private EzAnalysisCache ezAnalysisCache { get; set; }

        [Resolved]
        private ScoreManager scoreManager { get; set; }

        [Resolved]
        private IAPIProvider api { get; set; }

        [Resolved]
        private MusicController musicController { get; set; }

        [Resolved]
        private OsuGameBase game { get; set; }

        [Resolved(canBeNull: true)]
        private INotificationOverlay notificationOverlay { get; set; }

        // [Ez] Local score analysis: a settled play is folded in at the same point its score reaches Realm.
        [Resolved(canBeNull: true)]
        private EzLocalProfileService ezLocalProfileService { get; set; }

        [Resolved(canBeNull: true)]
        private EzConfigLayoutStore ezLayoutStore { get; set; }

        protected EzResultsPageType ResultsPageType => ezLayoutStore?.GetResultsPageType() ?? EzResultsPageType.EzV2;

        public GameplayState GameplayState { get; private set; }

        private Ruleset ruleset;

        public BreakOverlay BreakOverlay;

        private LetterboxOverlay letterboxOverlay;

        /// <summary>
        /// Whether the gameplay is currently in a break.
        /// </summary>
        public readonly IBindable<bool> IsBreakTime = new BindableBool();

        private BreakTracker breakTracker;

        protected SkipOverlay SkipIntroOverlay { get; private set; }
        private SkipOverlay skipOutroOverlay;
        private EzScriptedOutroSkipHandler scriptedOutroSkipHandler;
        private EzScriptedSkinGameplayPolicy scriptedSkinGameplayPolicy = EzScriptedSkinGameplayPolicy.Default;
        private ScriptedSkinWrapper scriptedSkinWrapper;
        private MasterGameplayClockContainer scriptedIntroHoldClock;
        private IBindable<bool> scriptedIntroAdjustActive;
        private IBindable<int> scriptedIntroAdjustPulse;
        private IBindable<double> scriptedIntroScrollTimeRange;
        private double skipIntroOverlayStartTime;

        protected ScoreProcessor ScoreProcessor { get; private set; }

        protected HealthProcessor HealthProcessor { get; private set; }

        protected DrawableRuleset DrawableRuleset { get; private set; }

        protected HUDOverlay HUDOverlay { get; private set; }

        public bool LoadedBeatmapSuccessfully => DrawableRuleset?.Objects.Any() == true;

        protected GameplayClockContainer GameplayClockContainer { get; private set; }

        protected InputAudioLatencyTracker LatencyTracker { get; private set; }

        public DimmableStoryboard DimmableStoryboard { get; private set; }

        /// <summary>
        /// Whether failing should be allowed.
        /// By default, this checks whether all selected mods allow failing.
        /// </summary>
        protected virtual bool CheckModsAllowFailure() => GameplayState.Mods.OfType<IApplicableFailOverride>().All(m => m.PerformFail());

        public readonly PlayerConfiguration Configuration;

        /// <summary>
        /// The score for the current play session.
        /// Available only after the player is loaded.
        /// </summary>
        public Score Score { get; private set; }

        /// <summary>
        /// Create a new player instance.
        /// </summary>
        protected Player(PlayerConfiguration configuration = null)
        {
            Configuration = configuration ?? new PlayerConfiguration();
        }

        private ScreenSuspensionHandler screenSuspension;

        private DependencyContainer dependencies;

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            => dependencies = new DependencyContainer(base.CreateChildDependencies(parent));

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (!LoadedBeatmapSuccessfully)
                return;

            PrepareReplay();
            setupScriptedIntroHold();

            ScoreProcessor.NewJudgement += _ => ScoreProcessor.PopulateScore(Score.ScoreInfo);
            ScoreProcessor.OnResetFromReplayFrame += () =>
            {
                ScoreProcessor.PopulateScore(Score.ScoreInfo);
                scriptedOutroComboBreaks = EzScriptedSkinGameplayPolicy.CountComboBreaksFromStatistics(ScoreProcessor.Statistics);
            };

            HealthProcessor.NewJudgement += _ => HealthProcessor.PopulateScore(Score.ScoreInfo);

            gameActive.BindValueChanged(_ => updatePauseOnFocusLostState(), true);
        }

        /// <summary>
        /// Run any recording / playback setup for replays.
        /// </summary>
        protected virtual void PrepareReplay()
        {
            DrawableRuleset.SetRecordTarget(Score);
        }

        [BackgroundDependencyLoader(true)]
        private void load(OsuConfigManager config, OsuGameBase game, CancellationToken cancellationToken, Ez2ConfigManager ez2Config, EzConfigStore configStore, SkinManager skinManager)
        {
            var gameplayMods = Mods.Value.Select(m => m.DeepClone()).ToArray();

            if (gameplayMods.Any(m => m is UnknownMod))
            {
                Logger.Log("Gameplay was started with an unknown mod applied.", level: LogLevel.Important);
                return;
            }

            if (Beatmap.Value is DummyWorkingBeatmap)
                return;

            IBeatmap playableBeatmap = loadPlayableBeatmap(gameplayMods, cancellationToken);

            if (playableBeatmap == null)
                return;

            if (!ModUtils.CheckModsBelongToRuleset(ruleset, gameplayMods))
            {
                Logger.Log($@"Gameplay was started with a mod belonging to a ruleset different than '{ruleset.Description}'.", level: LogLevel.Important);
                return;
            }

            if (game != null)
                gameActive.BindTo(game.IsActive);

            // [Ez] 进局前一口断定：诊断套件（总开关 + EZ_DIAG_PROBES 子项）与结算流程时序追踪。
            // 之后局内任何代码只读冻结值、不再读配置。放在这里而不是启动时，是为了让设置改完下一局即生效。
            EzOsuGame.Diagnostics.EzDiagnosticSwitches.Enabled = ez2Config.Get<bool>(Ez2Setting.EzJudgmentDiagEnabled);
            EzOsuGame.Diagnostics.EzTimingTrace.Enabled = ez2Config.Get<bool>(Ez2Setting.EzTimingTraceEnabled);

            // [Ez] 进局一次性冻结脚本皮肤游玩时序与失败演出策略；非脚本皮肤零开销回落默认值。
            scriptedSkinWrapper = skinManager?.CurrentSkin.Value as ScriptedSkinWrapper;
            scriptedSkinGameplayPolicy = EzScriptedSkinGameplayPolicy.Read(scriptedSkinWrapper);

            DrawableRuleset = ruleset.CreateDrawableRulesetWith(playableBeatmap, gameplayMods);
            dependencies.CacheAs(DrawableRuleset);

            if (DrawableRuleset is IDrawableScrollingRuleset scrollingRuleset)
                dependencies.CacheAs(scrollingRuleset.ScrollingInfo);

            ScoreProcessor = ruleset.CreateScoreProcessor();

            // [Ez] aspire 谱面按 stable 的规则游玩，判定档随之固定。只作用于本局的内存值，不写回配置：
            // ApplyEzGameplayEnvironment 内部的 `??=` 会让这个强制值优先，退出对局后配置原样。
            bool aspireBeatmap = gameplayMods.Any(m => m.Acronym == "ASP");

            // [Ez] 冻结当前全局游玩环境（JudgeMode 等）；必须先于 ApplyBeatmap 的全谱模拟。
            ScoreProcessor.ApplyEzGameplayEnvironment(aspireBeatmap);
            ScoreProcessor.Mods.Value = gameplayMods;
            ScoreProcessor.ApplyBeatmap(playableBeatmap);

            dependencies.CacheAs(ScoreProcessor);

            // 初始化InputAudioLatencyTracker
            if (GlobalConfigStore.EzConfig.Get<bool>(Ez2Setting.InputAudioLatencyTracker))
            {
                LatencyTracker = new InputAudioLatencyTracker(ez2Config, notificationOverlay);
                dependencies.CacheAs(LatencyTracker);
                LatencyTracker.Initialize(ScoreProcessor);
                LatencyTracker.Start();
            }

            EzOsuGame.Timing.EzSubFrameCorrection.Enabled = ez2Config.Get<bool>(Ez2Setting.EzSubFrameCorrectionEnabled);

            HealthProcessor = gameplayMods.OfType<IApplicableHealthProcessor>().FirstOrDefault()?.CreateHealthProcessor(playableBeatmap.HitObjects[0].StartTime);
            HealthProcessor ??= ruleset.CreateHealthProcessor(playableBeatmap.HitObjects[0].StartTime);
            // [Ez] 与 ScoreProcessor 同源：冻结当前全局游玩环境（血量模式等）；必须先于 ApplyBeatmap。
            HealthProcessor.ApplyEzGameplayEnvironment();
            HealthProcessor.ApplyBeatmap(playableBeatmap);

            dependencies.CacheAs(HealthProcessor);

            InternalChildren = new Drawable[]
            {
                GameplayClockContainer = CreateGameplayClockContainer(Beatmap.Value, DrawableRuleset.GameplayStartTime),
            };

            skipIntroOverlayStartTime = DrawableRuleset.GameplayStartTime;

            if (GameplayClockContainer is MasterGameplayClockContainer masterClock
                && scriptedSkinGameplayPolicy.IntroLeadInMs > 0
                && allowScriptedIntroLeadIn())
            {
                double modRate = ModUtils.CalculateRateWithMods(gameplayMods);

                if (!double.IsFinite(modRate) || modRate <= 0)
                    modRate = 1;

                double leadInBeatmapMs = scriptedSkinGameplayPolicy.IntroLeadInMs * modRate;
                double firstObjectTime = playableBeatmap.HitObjects[0].StartTime;

                if (masterClock.ApplyMinimumIntroLeadIn(
                        leadInBeatmapMs,
                        firstObjectTime,
                        anchorBeforeTrackStart: scriptedSkinGameplayPolicy.IntroHoldOnAdjust) is double skipDestination)
                    skipIntroOverlayStartTime = skipDestination + MasterGameplayClockContainer.MINIMUM_SKIP_TIME;
            }

            AddInternal(screenSuspension = new ScreenSuspensionHandler(GameplayClockContainer));

            Score = CreateScore(playableBeatmap);

            // ensure the score is in a consistent state with the current player.
            Score.ScoreInfo.BeatmapInfo = Beatmap.Value.BeatmapInfo;
            Score.ScoreInfo.BeatmapHash = Beatmap.Value.BeatmapInfo.Hash;
            Score.ScoreInfo.Ruleset = ruleset.RulesetInfo;
            Score.ScoreInfo.Mods = gameplayMods;

            dependencies.CacheAs(GameplayState = new GameplayState(playableBeatmap, ruleset, gameplayMods, Score, ScoreProcessor, HealthProcessor, Beatmap.Value.Storyboard, PlayingState));

            var rulesetSkinProvider = new RulesetSkinProvidingContainer(ruleset, playableBeatmap, Beatmap.Value.Skin);
            config.BindWith(OsuSetting.BeatmapSkins, rulesetSkinProvider.BeatmapSkins);
            config.BindWith(OsuSetting.BeatmapColours, rulesetSkinProvider.BeatmapColours);
            config.BindWith(OsuSetting.BeatmapHitsounds, rulesetSkinProvider.BeatmapHitsounds);

            GameplayClockContainer.Add(new GameplayScrollWheelHandling());

            // needs to exist in frame stable content, but is used by underlay layers so make sure assigned early.
            breakTracker = new BreakTracker(DrawableRuleset.GameplayStartTime, ScoreProcessor)
            {
                Breaks = Beatmap.Value.Beatmap.Breaks
            };

            // load the skinning hierarchy first.
            // this is intentionally done in two stages to ensure things are in a loaded state before exposing the ruleset to skin sources.
            GameplayClockContainer.Add(rulesetSkinProvider);

            if (cancellationToken.IsCancellationRequested)
                return;

            rulesetSkinProvider.AddRange(new Drawable[]
            {
                failAnimationContainer = new FailAnimationContainer(DrawableRuleset)
                {
                    DisableVisualAnimation = scriptedSkinGameplayPolicy.DisableFailAnimation,
                    FailDuration = scriptedSkinGameplayPolicy.FailDurationMs,
                    FailAudioMode = scriptedSkinGameplayPolicy.FailAudioMode,
                    OnComplete = onFailComplete,
                    Children = new[]
                    {
                        // underlay and gameplay should have access to the skinning sources.
                        createUnderlayComponents(Beatmap.Value),
                        createGameplayComponents()
                    }
                },
                FailOverlay = new FailOverlay
                {
                    SaveReplay = Configuration.AllowUserInteraction ? async () => await prepareAndImportScoreAsync(true).ConfigureAwait(false) : null,
                    OnRetry = Configuration.AllowUserInteraction ? () => Restart() : null,
                    OnQuit = () => PerformExitWithConfirmation(),
                },
            });

            playfieldAtmosphereSettings = new AtmosphereEffectSettingsBinding(
                playfieldAtmosphereContainer,
                configStore.Atmosphere,
                AtmosphereConfigScope.Playfield);

            if (cancellationToken.IsCancellationRequested)
                return;

            GameplayClockContainer.Add(exitOverlay = new HotkeyExitOverlay
            {
                Depth = float.MinValue,
                Action = () =>
                {
                    if (!this.IsCurrentScreen()) return;

                    PerformExit(skipTransition: true);
                },
            });

            if (Configuration.AllowRestart)
            {
                GameplayClockContainer.Add(retryOverlay = new HotkeyRetryOverlay
                {
                    Depth = float.MinValue,
                    Action = () =>
                    {
                        if (!this.IsCurrentScreen()) return;

                        Restart(true);
                    },
                });
            }

            dependencies.CacheAs(DrawableRuleset.FrameStableClock);
            dependencies.CacheAs<IGameplayClock>(DrawableRuleset.FrameStableClock);

            letterboxOverlay.Clock = DrawableRuleset.FrameStableClock;
            letterboxOverlay.ProcessCustomClock = false;

            // add the overlay components as a separate step as they proxy some elements from the above underlay/gameplay components.
            // also give the overlays the ruleset skin provider to allow rulesets to potentially override HUD elements (used to disable combo counters etc.)
            // we may want to limit this in the future to disallow rulesets from outright replacing elements the user expects to be there.
            failAnimationContainer.Add(createOverlayComponents());

            // Used by ReplaySettingsOverlay for button positioning.
            dependencies.CacheAs(HUDOverlay);

            if (!DrawableRuleset.AllowGameplayOverlays)
            {
                HUDOverlay.ShowHud.Value = false;
                HUDOverlay.ShowHud.Disabled = true;
                BreakOverlay.Hide();
            }

            DrawableRuleset.FrameStableClock.WaitingOnFrames.BindValueChanged(waiting =>
            {
                if (waiting.NewValue)
                    GameplayClockContainer.Stop();
                else
                    GameplayClockContainer.Start();
            });

            DrawableRuleset.IsPaused.BindValueChanged(_ =>
            {
                updateGameplayState();
                updateSampleDisabledState();
            });

            DrawableRuleset.FrameStableClock.IsCatchingUp.BindValueChanged(_ => updateSampleDisabledState());

            DrawableRuleset.HasReplayLoaded.BindValueChanged(hasReplay =>
            {
                if (hasReplay.NewValue)
                {
                    scriptedIntroHoldClock?.ReleaseIntroAdjustmentHold();
                    unbindScriptedIntroHold();
                }

                updateGameplayState();
            });

            // bind clock into components that require it
            ((IBindable<bool>)DrawableRuleset.IsPaused).BindTo(GameplayClockContainer.IsPaused);

            DrawableRuleset.NewResult += r =>
            {
                HealthProcessor.ApplyResult(r);
                ScoreProcessor.ApplyResult(r);
                GameplayState.ApplyResult(r);

                if (EzScriptedSkinGameplayPolicy.IsComboBreakingResult(r) && (!r.FailedAtJudgement || ScoreProcessor.ApplyNewJudgementsWhenFailed))
                    scriptedOutroComboBreaks++;
            };

            DrawableRuleset.RevertResult += r =>
            {
                HealthProcessor.RevertResult(r);
                ScoreProcessor.RevertResult(r);

                if (EzScriptedSkinGameplayPolicy.IsComboBreakingResult(r) && (!r.FailedAtJudgement || ScoreProcessor.ApplyNewJudgementsWhenFailed))
                    scriptedOutroComboBreaks = Math.Max(0, scriptedOutroComboBreaks - 1);
            };

            DimmableStoryboard.HasStoryboardEnded.ValueChanged += _ => checkScoreCompleted();

            // Bind the judgement processors to ourselves
            ScoreProcessor.HasCompleted.BindValueChanged(_ => checkScoreCompleted());
            HealthProcessor.Failed += onFail;

            // Provide judgement processors to mods after they're loaded so that they're on the gameplay clock,
            // this is required for mods that apply transforms to these processors.
            ScoreProcessor.OnLoadComplete += _ =>
            {
                foreach (var mod in gameplayMods.OfType<IApplicableToScoreProcessor>())
                    mod.ApplyToScoreProcessor(ScoreProcessor);
            };

            HealthProcessor.OnLoadComplete += _ =>
            {
                foreach (var mod in gameplayMods.OfType<IApplicableToHealthProcessor>())
                    mod.ApplyToHealthProcessor(HealthProcessor);
            };

            IsBreakTime.BindTo(breakTracker.IsBreakTime);
            IsBreakTime.BindValueChanged(onBreakTimeChanged, true);

            config.BindWith(OsuSetting.UseResultsV2, useResultsV2);
        }

        protected virtual GameplayClockContainer CreateGameplayClockContainer(WorkingBeatmap beatmap, double gameplayStart) => new MasterGameplayClockContainer(beatmap, gameplayStart);

        private Drawable createUnderlayComponents(WorkingBeatmap working)
        {
            DimmableStoryboard = new DimmableStoryboard(GameplayState.Storyboard, GameplayState.Mods)
            {
                RelativeSizeAxes = Axes.Both
            };

            letterboxOverlay = new LetterboxOverlay
            {
                BreakTracker = breakTracker,
                Alpha = working.Beatmap.LetterboxInBreaks ? 1 : 0,
            };

            var children = new List<Drawable> { DimmableStoryboard, letterboxOverlay };

            // [Ez] 喷泉没有对应的用户设置，只能在极速模式下直接不构造。
            if (!EzTurboMode.Active)
                children.Add(new KiaiGameplayFountains());

            var container = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = children,
            };

            // Provide a stable background capture source for rulesets that require backdrop effects.
            dependencies.CacheAs(DimmableStoryboard);
            BackdropSource.SetStoryboardSource(DimmableStoryboard);

            return container;
        }

        private Drawable createGameplayComponents() => new ScalingContainer(ScalingMode.Gameplay)
        {
            Children = new Drawable[]
            {
                playfieldAtmosphereContainer = new AtmosphereEffectContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Scope = AtmosphereEffectScope.Gameplay,
                    IsGameplay = true,
                    Child = DrawableRuleset.With(r =>
                        r.FrameStableComponents.Children = new Drawable[]
                        {
                            ScoreProcessor,
                            HealthProcessor,
                            new ComboEffects(ScoreProcessor),
                            breakTracker,
                        }),
                },
            }
        };

        private Drawable createOverlayComponents()
        {
            bool allowGameplayKeySkip = GlobalConfigStore.EzConfig.Get<bool>(Ez2Setting.SkipWithGameplayKeys);
            var gameplaySkipKeys = allowGameplayKeySkip ? buildGameplaySkipKeySet() : null;

            var container = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new[]
                {
                    DimmableStoryboard.OverlayLayerContainer.CreateProxy(),
                    HUDOverlay = new HUDOverlay(DrawableRuleset, GameplayState.Mods, Configuration)
                    {
                        HoldToQuit =
                        {
                            Action = () => PerformExitWithConfirmation(),
                            IsPaused = { BindTarget = GameplayClockContainer.IsPaused },
                            ReplayLoaded = { BindTarget = DrawableRuleset.HasReplayLoaded },
                        },
                        InputCountController =
                        {
                            IsCounting =
                            {
                                Value = false
                            },
                        },
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre
                    },
                    BreakOverlay = new BreakOverlay(ScoreProcessor)
                    {
                        Clock = DrawableRuleset.FrameStableClock,
                        ProcessCustomClock = false,
                        BreakTracker = breakTracker,
                    },
                    // display the cursor above some HUD elements.
                    DrawableRuleset.Cursor?.CreateProxy() ?? new Container(),
                    SkipIntroOverlay = CreateSkipOverlay(skipIntroOverlayStartTime).With(o =>
                    {
                        o.RequestSkip = RequestIntroSkip;
                        o.AllowGameplayKeySkip = allowGameplayKeySkip;
                        o.AdditionalSkipKeys = gameplaySkipKeys;
                    }),
                    skipOutroOverlay = new SkipOverlay(GameplayState.Storyboard.LatestEventTime ?? 0)
                    {
                        RequestSkip = requestOutroSkip,
                        AllowGameplayKeySkip = !scriptedSkinGameplayPolicy.HasCustomOutroDelay && allowGameplayKeySkip,
                        AdditionalSkipKeys = scriptedSkinGameplayPolicy.HasCustomOutroDelay ? null : gameplaySkipKeys,
                        Alpha = 0
                    },
                    scriptedOutroSkipHandler = new EzScriptedOutroSkipHandler
                    {
                        RequestSkip = skipScriptedOutro,
                    },
                    DrawableRuleset.ResumeOverlay?.CreateProxy() ?? new Container(),
                    PauseOverlay = new PauseOverlay
                    {
                        OnResume = Resume,
                        Retries = RestartCount,
                        OnRetry = () => Restart(),
                        OnQuit = () => PerformExitWithConfirmation(),
                    },
                },
            };

            if (!Configuration.AllowSkipping || !DrawableRuleset.AllowGameplayOverlays)
            {
                SkipIntroOverlay.Expire();
                skipOutroOverlay.Expire();
            }

            return container;
        }

        protected virtual SkipOverlay CreateSkipOverlay(double startTime) => new SkipOverlay(startTime);

        private HashSet<InputKey> buildGameplaySkipKeySet()
        {
            var keys = new HashSet<InputKey>();

            try
            {
                int variant = ruleset.GetVariantForBeatmap(Beatmap.Value.BeatmapInfo, GameplayState.Mods);
                foreach (var binding in ruleset.GetDefaultKeyBindings(variant))
                    appendBindingKeys(keys, binding);
            }
            catch (Exception ex)
            {
                Logger.Log($"[SkipOverlay] Failed to build gameplay skip key set, falling back to default skip hotkey only. {ex.Message}", level: LogLevel.Debug);
            }

            return keys;
        }

        private static void appendBindingKeys(HashSet<InputKey> keys, IKeyBinding binding)
        {
            foreach (InputKey key in binding.KeyCombination.Keys)
            {
                if (key == InputKey.None || !key.IsPhysical() || KeyCombination.IsModifierKey(key))
                    continue;

                keys.Add(key);
            }
        }

        private void onBreakTimeChanged(ValueChangedEvent<bool> isBreakTime)
        {
            updateGameplayState();
            updatePauseOnFocusLostState();
            HUDOverlay.InputCountController.IsCounting.Value = !isBreakTime.NewValue;
        }

        private void updateGameplayState()
        {
            bool inGameplay = !DrawableRuleset.HasReplayLoaded.Value && !GameplayState.HasPassed && !GameplayState.HasFailed;
            bool inBreak = breakTracker.IsBreakTime.Value || DrawableRuleset.IsPaused.Value;

            if (inGameplay)
                playingState.Value = inBreak ? LocalUserPlayingState.Break : LocalUserPlayingState.Playing;
            else
                playingState.Value = LocalUserPlayingState.NotPlaying;

            localUserPlaying.Value = playingState.Value == LocalUserPlayingState.Playing;
            OverlayActivationMode.Value = playingState.Value == LocalUserPlayingState.Playing ? OverlayActivation.Disabled : OverlayActivation.UserTriggered;
        }

        private void updateSampleDisabledState()
        {
            samplePlaybackDisabled.Value = DrawableRuleset.FrameStableClock.IsCatchingUp.Value || GameplayClockContainer.IsPaused.Value;
        }

        private void updatePauseOnFocusLostState()
        {
            if (!PauseOnFocusLost || !pausingSupportedByCurrentState || breakTracker.IsBreakTime.Value)
                return;

            if (gameActive.Value == false)
            {
                bool paused = Pause();

                // if the initial pause could not be satisfied, the pause cooldown may be active.
                // reschedule the pause attempt until it can be achieved.
                if (!paused)
                    Scheduler.AddOnce(updatePauseOnFocusLostState);
            }
        }

        private IBeatmap loadPlayableBeatmap(Mod[] gameplayMods, CancellationToken cancellationToken)
        {
            IBeatmap playable;

            try
            {
                if (Beatmap.Value.Beatmap == null)
                    throw new InvalidOperationException("Beatmap was not loaded");

                var rulesetInfo = Ruleset.Value ?? Beatmap.Value.BeatmapInfo.Ruleset;
                ruleset = rulesetInfo.CreateInstance();

                if (ruleset == null)
                    throw new RulesetLoadException("Instantiation failure");

                try
                {
                    playable = Beatmap.Value.GetPlayableBeatmap(ruleset.RulesetInfo, gameplayMods, cancellationToken);
                }
                catch (BeatmapInvalidForRulesetException)
                {
                    Logger.Log($"The current beatmap is not playable in {ruleset.RulesetInfo.Name}!", level: LogLevel.Important);
                    return null;
                }

                if (playable.HitObjects.Count == 0)
                {
                    Logger.Log("Beatmap contains no hit objects!", level: LogLevel.Important);
                    return null;
                }
            }
            catch (OperationCanceledException)
            {
                // Load has been cancelled. No logging is required.
                return null;
            }
            catch (Exception e)
            {
                Logger.Error(e, "Could not load beatmap successfully!");
                //couldn't load, hard abort!
                return null;
            }

            return playable;
        }

        /// <summary>
        /// Attempts to complete a user request to exit gameplay, with confirmation.
        /// </summary>
        /// <remarks>
        /// <list type="bullet">
        /// <item>This should only be called in response to a user interaction. Exiting is not guaranteed.</item>
        /// <item>This will interrupt any pending progression to the results screen, even if the transition has begun.</item>
        /// </list>
        ///
        /// This method will show the pause or fail dialog before performing an exit.
        /// If a dialog is not yet displayed, the exit will be blocked and the relevant dialog will display instead.
        /// </remarks>
        /// <returns>Whether this call resulted in a final exit.</returns>
        protected bool PerformExitWithConfirmation()
        {
            bool pauseOrFailDialogVisible =
                PauseOverlay.State.Value == Visibility.Visible || FailOverlay.State.Value == Visibility.Visible;

            if (!pauseOrFailDialogVisible)
            {
                // if the fail animation is currently in progress, accelerate it (it will show the pause dialog on completion).
                if (ValidForResume && GameplayState.HasFailed)
                {
                    failAnimationContainer.FinishTransforms(true);
                    return false;
                }

                // even if this call has requested a dialog, there is a chance the current player mode doesn't support pausing.
                if (pausingSupportedByCurrentState)
                {
                    // in the case a dialog needs to be shown, attempt to pause and show it.
                    // this may fail (see internal checks in Pause()) but the fail cases are temporary, so don't fall through to Exit().
                    Pause();
                    return false;
                }
            }

            return PerformExit();
        }

        /// <summary>
        /// Attempts to complete a user request to exit gameplay.
        /// </summary>
        /// <remarks>
        /// <list type="bullet">
        /// <item>This should only be called in response to a user interaction. Exiting is not guaranteed.</item>
        /// <item>This will interrupt any pending progression to the results screen, even if the transition has begun.</item>
        /// </list>
        /// </remarks>
        /// <param name="skipTransition">Whether the exit should perform without a transition, because the screen had faded to black already.</param>
        /// <returns>Whether this call resulted in a final exit.</returns>
        protected bool PerformExit(bool skipTransition = false)
        {
            // Matching osu!stable behaviour, if the results screen is pending and the user requests an exit,
            // show the results instead.
            if (GameplayState.HasPassed && !isRestarting)
            {
                progressToResults(false);
                return false;
            }

            // import current score if possible.
            prepareAndImportScoreAsync();

            if (this.IsCurrentScreen())
            {
                skipExitTransition = skipTransition;

                // The actual exit is performed if
                // - the pause / fail dialog was not requested
                // - the pause / fail dialog was requested but is already displayed (user showing intention to exit).
                // - the pause / fail dialog was requested but couldn't be displayed due to the type or state of this Player instance.
                this.Exit();
            }
            else
            {
                // May be restarting from results screen.
                if (this.GetChildScreen() != null)
                    this.MakeCurrent();
            }

            return true;
        }

        protected virtual void RequestIntroSkip()
        {
            PerformIntroSkip();
        }

        /// <summary>
        /// Skip forward to the next valid skip point.
        /// </summary>
        /// <param name="fullLength"><c>true</c> to skip as close to gameplay as possible, or <c>false</c> to skip only to the next valid skip point.</param>
        protected void PerformIntroSkip(bool fullLength = false)
        {
            // user requested skip
            // disable sample playback to stop currently playing samples and perform skip
            samplePlaybackDisabled.Value = true;

            (GameplayClockContainer as MasterGameplayClockContainer)?.Skip(fullLength);

            // return samplePlaybackDisabled.Value to what is defined by the beatmap's current state
            updateSampleDisabledState();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                unbindScriptedIntroHold();
                scriptedSkinWrapper = null;

                playfieldAtmosphereSettings?.Dispose();

                LatencyTracker?.Dispose();
                LatencyTracker = null;

                // 清理 BackdropSource 的引用，防止阻止 Drawable 的 GC 回收
                BackdropSource.SetBeatmapBackgroundSource(null);
                BackdropSource.SetStoryboardSource(null);
            }

            base.Dispose(isDisposing);
        }

        /// <summary>
        /// Seek to a specific time in gameplay.
        /// </summary>
        /// <param name="time">The destination time to seek to.</param>
        public void Seek(double time) => GameplayClockContainer.Seek(time);

        private ScheduledDelegate frameStablePlaybackResetDelegate;

        /// <summary>
        /// Specify and seek to a custom start time from which gameplay should be observed.
        /// </summary>
        /// <remarks>
        /// This performs a non-frame-stable seek. Intermediate hitobject judgements may not be applied or reverted correctly during this seek.
        /// </remarks>
        /// <param name="time">The destination time to seek to.</param>
        protected void SetGameplayStartTime(double time)
        {
            if (frameStablePlaybackResetDelegate?.Cancelled == false && !frameStablePlaybackResetDelegate.Completed)
                frameStablePlaybackResetDelegate.RunTask();

            bool wasFrameStable = DrawableRuleset.FrameStablePlayback;
            DrawableRuleset.FrameStablePlayback = false;

            GameplayClockContainer.Reset(time);

            // Delay resetting frame-stable playback for one frame to give the FrameStabilityContainer a chance to seek.
            frameStablePlaybackResetDelegate = ScheduleAfterChildren(() => DrawableRuleset.FrameStablePlayback = wasFrameStable);
        }

        /// <summary>
        /// Restart gameplay via a parent <see cref="PlayerLoader"/>.
        /// <remarks>This can be called from a child screen in order to trigger the restart process.</remarks>
        /// </summary>
        /// <param name="quickRestart">Whether a quick restart was requested (skipping intro etc.).</param>
        /// <returns>Whether this call resulted in a restart.</returns>
        public bool Restart(bool quickRestart = false)
        {
            if (!Configuration.AllowRestart)
                return false;

            isRestarting = true;

            // at the point of restarting the track should either already be paused or the volume should be zero.
            // stopping here is to ensure music doesn't become audible after exiting back to PlayerLoader.
            musicController.Stop();

            skipExitTransition = quickRestart;
            PrepareLoaderForRestart?.Invoke(quickRestart);

            return PerformExit(quickRestart);
        }

        /// <summary>
        /// This delegate, when set, means the results screen has been queued to appear.
        /// The display of the results screen may be delayed by any work being done in <see cref="PrepareScoreForResultsAsync"/>.
        /// </summary>
        /// <remarks>
        /// Once set, this can *only* be cancelled by rewinding, ie. if <see cref="JudgementProcessor.HasCompleted">ScoreProcessor.HasCompleted</see> becomes <see langword="false"/>.
        /// Even if the user requests an exit, it will forcefully proceed to the results screen (see special case in <see cref="OnExiting"/>).
        /// A timeout fallback is used to force preparation if the results flow stalls.
        /// </remarks>
        private ScheduledDelegate resultsDisplayDelegate;

        /// <summary>
        /// [Ez] When set, allows results preparation even if <see cref="JudgementProcessor.HasCompleted"/> is still false after a forced completion.
        /// </summary>
        private bool ezForceResultsImport;

        /// <summary>
        /// The Time.Current value when the results were queued. Used for pause force-results availability checks.
        /// </summary>
        private double resultsDisplayQueuedTime;

        /// <summary>
        /// The Time.Current value when score preparation wait actually began. Used for fallback timeout checks so
        /// scripted outro delays longer than 5 seconds do not falsely trigger forced imports.
        /// </summary>
        private double? resultsImportWaitStartTime;

        private double? scriptedOutroStartTime;
        private double? scriptedOutroTargetEndTime;
        private bool scriptedOutroSkipped;
        private int scriptedOutroComboBreaks;

        /// <summary>
        /// A task which asynchronously prepares a completed score for display at results.
        /// This may include performing net requests or importing the score into the database, generally to ensure things are in a sane state for the play session.
        /// </summary>
        private Task<ScoreInfo> prepareScoreForDisplayTask;

        private bool allowScriptedIntroLeadIn() =>
            !(this is MultiplayerPlayer || this is SpectatorPlayer || this is EditorPlayer);

        private bool allowScriptedIntroHold() =>
            allowScriptedIntroLeadIn()
            && !(this is ReplayPlayer)
            && !DrawableRuleset.HasReplayLoaded.Value
            && !GameplayState.Mods.Any(m => m is ModAutoplay)
            && !Configuration.AutomaticallySkipIntro;

        private void setupScriptedIntroHold()
        {
            if (!scriptedSkinGameplayPolicy.IntroHoldOnAdjust || !allowScriptedIntroHold())
                return;

            if (!(GameplayClockContainer is MasterGameplayClockContainer masterClock) || masterClock.StartTime >= -10)
                return;

            double modRate = ModUtils.CalculateRateWithMods(GameplayState.Mods);

            if (!double.IsFinite(modRate) || modRate <= 0)
                modRate = 1;

            double readyBufferBeatmapMs = scriptedSkinGameplayPolicy.IntroHoldReadyMs * modRate;
            double holdGateTime = Math.Min(-10.0, -readyBufferBeatmapMs);

            masterClock.ConfigureIntroAdjustmentHold(
                holdGateTime,
                scriptedSkinGameplayPolicy.IntroHoldReleaseGraceMs,
                scriptedSkinGameplayPolicy.IntroHoldMaxMs);

            if (!masterClock.IsIntroHoldArmed)
                return;

            scriptedIntroHoldClock = masterClock;
            masterClock.IntroHoldGatePassed += unbindScriptedIntroHold;

            if (DrawableRuleset is IDrawableScrollingRuleset scrollingRuleset)
            {
                scriptedIntroScrollTimeRange = scrollingRuleset.ScrollingInfo.TimeRange.GetBoundCopy();
                scriptedIntroScrollTimeRange.BindValueChanged(e =>
                {
                    if (!masterClock.IsPaused.Value && Math.Abs(e.NewValue - e.OldValue) > 0.01)
                        masterClock.PulseIntroAdjustment();
                });
            }

            if (scriptedSkinWrapper != null)
            {
                if (scriptedSkinWrapper.GetConfig<string, bool>(EzScriptedSkinGameplayPolicy.KEY_INTRO_ADJUST_ACTIVE) is IBindable<bool> activeSource)
                {
                    scriptedIntroAdjustActive = activeSource.GetBoundCopy();
                    scriptedIntroAdjustActive.BindValueChanged(e => masterClock.SetIntroAdjustmentActive(e.NewValue), true);
                }

                if (scriptedSkinWrapper.GetConfig<string, int>(EzScriptedSkinGameplayPolicy.KEY_INTRO_ADJUST_PULSE) is IBindable<int> pulseSource)
                {
                    scriptedIntroAdjustPulse = pulseSource.GetBoundCopy();
                    scriptedIntroAdjustPulse.BindValueChanged(_ =>
                    {
                        if (!masterClock.IsPaused.Value)
                            masterClock.PulseIntroAdjustment();
                    });
                }
            }
        }

        private void unbindScriptedIntroHold()
        {
            if (scriptedIntroHoldClock != null)
            {
                scriptedIntroHoldClock.IntroHoldGatePassed -= unbindScriptedIntroHold;
                scriptedIntroHoldClock = null;
            }

            scriptedIntroScrollTimeRange?.UnbindAll();
            scriptedIntroScrollTimeRange = null;

            scriptedIntroAdjustActive?.UnbindAll();
            scriptedIntroAdjustActive = null;

            scriptedIntroAdjustPulse?.UnbindAll();
            scriptedIntroAdjustPulse = null;
        }

        private bool shouldApplyScriptedOutroDelay(out double delayMs)
        {
            delayMs = RESULTS_DISPLAY_DELAY;

            if (!Configuration.ShowResults
                || this is MultiplayerPlayer
                || this is EditorPlayer
                || EzQuickRotationCoordinator.Session.IsActive
                || EzFlowMode.ShouldSkipResults(this))
            {
                return false;
            }

            bool isFullCombo = EzScriptedSkinGameplayPolicy.IsFullCombo(ScoreProcessor, scriptedOutroComboBreaks);
            delayMs = scriptedSkinGameplayPolicy.GetOutroDelayMs(isFullCombo);
            return delayMs > RESULTS_DISPLAY_DELAY;
        }

        private void requestOutroSkip()
        {
            if (scriptedOutroSkipHandler?.IsActive == true)
            {
                scriptedOutroSkipHandler.TryTriggerSkip();
                return;
            }

            progressToResults(false);
        }

        private void skipScriptedOutro()
        {
            scriptedOutroSkipped = true;
            scriptedOutroSkipHandler?.Deactivate();
            skipOutroOverlay?.Hide();
            progressToResults(false);
        }

        /// <summary>
        /// Handles changes in player state which may progress the completion of gameplay / this screen's lifetime.
        /// </summary>
        private void checkScoreCompleted()
        {
            // If this player instance is in the middle of an exit, don't attempt any kind of state update.
            if (!this.IsCurrentScreen())
                return;

            // [Ez] Snapshot key state on every invocation to trace completion / revert races.
            EzOsuGame.Diagnostics.EzTimingTrace.Record(
                "CheckScoreCompleted",
                $"hasCompleted={ScoreProcessor.HasCompleted.Value} hasFailed={GameplayState.HasFailed} hasPassed={GameplayState.HasPassed} delegateNull={resultsDisplayDelegate == null}");

            // Handle cases of arriving at this method when not in a completed state.
            // - When a storyboard completion triggered this call earlier than gameplay finishes.
            // - When a replay has been rewound before a queued resultsDisplayDelegate has run.
            //
            // Currently, even if this scenario is hit, prepareAndImportScoreAsync has already been queued (and potentially run).
            // In the scenarios above, this is a non-issue, but it still feels a bit convoluted to have to cancel in this method.
            // Maybe this can be improved with further refactoring.
            if (!ScoreProcessor.HasCompleted.Value)
            {
                EzOsuGame.Diagnostics.EzTimingTrace.Record("CheckScoreCompleted.Revert", "HasCompleted=false – cancelling delegate, resetting HasPassed");
                resultsDisplayDelegate?.Cancel();
                resultsDisplayDelegate = null;
                resultsImportWaitStartTime = null;
                scriptedOutroStartTime = null;
                scriptedOutroTargetEndTime = null;
                scriptedOutroSkipped = false;
                scriptedOutroSkipHandler?.Deactivate();

                GameplayState.HasPassed = false;
                ValidForResume = true;
                skipOutroOverlay.Hide();
                return;
            }

            // Only show the completion screen if the player hasn't failed
            if (GameplayState.HasFailed)
            {
                EzOsuGame.Diagnostics.EzTimingTrace.Record("CheckScoreCompleted.Failed", "HasFailed=true – skipping results");
                return;
            }

            GameplayState.HasPassed = true;

            // Setting this early in the process means that even if something were to go wrong in the order of events following, there
            // is no chance that a user could return to the (already completed) Player instance from a child screen.
            ValidForResume = false;

            bool useScriptedOutro = shouldApplyScriptedOutroDelay(out double scriptedOutroDelayMs);

            if (useScriptedOutro)
            {
                if (scriptedOutroStartTime == null)
                {
                    scriptedOutroStartTime = Time.Current;
                    scriptedOutroTargetEndTime = Time.Current + scriptedOutroDelayMs;
                    scriptedOutroSkipped = false;
                    scriptedOutroSkipHandler?.Activate(Time.Current);
                }

                // Kick off score preparation/import immediately in parallel with the scripted outro pause.
                if (prepareScoreForDisplayTask == null)
                {
                    resultsImportWaitStartTime ??= Time.Current;
                    prepareAndImportScoreAsync();
                }

                if (scriptedOutroSkipped)
                {
                    if (resultsDisplayDelegate == null)
                        progressToResults(false);
                    return;
                }
            }

            bool storyboardStillRunning = DimmableStoryboard.ContentDisplayed && !DimmableStoryboard.HasStoryboardEnded.Value;

            // If the current beatmap has a storyboard, this method will be called again on storyboard completion.
            // Alternatively, the user may press the outro skip button, forcing immediate display of the results screen.
            if (storyboardStillRunning)
            {
                EzOsuGame.Diagnostics.EzTimingTrace.Record("CheckScoreCompleted.Storyboard", "Storyboard still running – waiting for outro");
                skipOutroOverlay.Show();
                return;
            }

            if (useScriptedOutro && scriptedOutroTargetEndTime.HasValue)
            {
                double remainingDelay = Math.Max(0, scriptedOutroTargetEndTime.Value - Time.Current);
                EzOsuGame.Diagnostics.EzTimingTrace.Record("CheckScoreCompleted.Passed", $"Queuing scripted outro delay ({remainingDelay:F0}ms remaining)");
                progressToResults(true, remainingDelay);
                return;
            }

            EzOsuGame.Diagnostics.EzTimingTrace.Record("CheckScoreCompleted.Passed", "Queuing progressToResults(withDelay=true)");
            progressToResults(true);
        }

        /// <summary>
        /// [Ez] Whether the pause-screen force-results button should be available.
        /// </summary>
        protected bool ShouldShowPauseForceResultsButton()
        {
            if (!Configuration.ShowResults || GameplayState.HasPassed || GameplayState.HasFailed)
                return false;

            const double near_end_buffer_ms = 5000;
            double lastObjectTime = GameplayState.Beatmap.GetLastObjectTime();

            if (GameplayClockContainer.CurrentTime >= lastObjectTime - near_end_buffer_ms)
                return true;

            int maxHits = ScoreProcessor.MaximumJudgements;
            if (maxHits > 0 && ScoreProcessor.JudgedHits >= maxHits * 0.95)
                return true;

            return resultsDisplayDelegate != null && Time.Current - resultsDisplayQueuedTime > 2000;
        }

        /// <summary>
        /// [Ez] Force-apply remaining misses and progress to the results screen from the pause menu.
        /// </summary>
        /// <param name="forceFailGrade">When true, the score is marked with <see cref="ScoreRank.F"/> regardless of accuracy.</param>
        protected void ForceCompleteGameplayAndProgressToResults(bool forceFailGrade)
        {
            if (!Configuration.ShowResults || GameplayState.HasPassed || GameplayState.HasFailed)
                return;

            EzOsuGame.Diagnostics.EzTimingTrace.Record(
                "ForceResults.Begin",
                $"forceFail={forceFailGrade} judged={ScoreProcessor.JudgedHits}/{ScoreProcessor.MaximumJudgements} hasCompleted={ScoreProcessor.HasCompleted.Value} time={GameplayClockContainer.CurrentTime:F0}");

            PauseOverlay.Hide();

            EzGameplayForceCompleter.CompleteRemainingJudgements(
                DrawableRuleset,
                ScoreProcessor,
                HealthProcessor,
                GameplayClockContainer,
                GameplayState.Beatmap);

            if (!ScoreProcessor.HasCompleted.Value)
            {
                ezForceResultsImport = true;
                EzOsuGame.Diagnostics.EzTimingTrace.Record(
                    "ForceResults.BypassHasCompleted",
                    $"judged={ScoreProcessor.JudgedHits}/{ScoreProcessor.MaximumJudgements} hasCompleted={ScoreProcessor.HasCompleted.Value}");
            }

            if (forceFailGrade)
                ScoreProcessor.FailScore(Score.ScoreInfo);

            GameplayState.HasPassed = true;
            ValidForResume = false;
            skipOutroOverlay.Hide();

            progressToResults(false);

            if (ezForceResultsImport)
                prepareAndImportScoreAsync(forceImport: true);

            EzOsuGame.Diagnostics.EzTimingTrace.Record(
                "ForceResults.End",
                $"judged={ScoreProcessor.JudgedHits}/{ScoreProcessor.MaximumJudgements} hasCompleted={ScoreProcessor.HasCompleted.Value} hasPassed={GameplayState.HasPassed} bypass={ezForceResultsImport} rank={ScoreProcessor.Rank.Value}");
        }

        /// <summary>
        /// Queue the results screen for display.
        /// </summary>
        /// <remarks>
        /// A final display will only occur once all work is completed in <see cref="PrepareScoreForResultsAsync"/>. This means that even after calling this method, the results screen will never be shown until <see cref="JudgementProcessor.HasCompleted">ScoreProcessor.HasCompleted</see> becomes <see langword="true"/>.
        /// </remarks>
        /// <param name="withDelay">Whether a minimum delay (<see cref="RESULTS_DISPLAY_DELAY"/>) should be added before the screen is displayed.</param>
        /// <param name="customDelayMs">Optional custom delay override (ms) when <paramref name="withDelay"/> is <see langword="true"/>.</param>
        private void progressToResults(bool withDelay, double? customDelayMs = null)
        {
            if (!Configuration.ShowResults)
                return;

            // Setting this early in the process means that even if something were to go wrong in the order of events following, there
            // is no chance that a user could return to the (already completed) Player instance from a child screen.
            ValidForResume = false;

            if (!withDelay)
            {
                scriptedOutroSkipHandler?.Deactivate();
                skipOutroOverlay?.Hide();
            }

            double delay = withDelay ? (customDelayMs ?? RESULTS_DISPLAY_DELAY) : 0;

            resultsDisplayDelegate?.Cancel();
            resultsDisplayQueuedTime = Time.Current;
            resultsImportWaitStartTime = null;

            resultsDisplayDelegate = new ScheduledDelegate(() =>
            {
                const double fallback_timeout_ms = 5000;

                // [Ez] Trace every delegate tick to diagnose result-screen stalls.
                // 刻意不插值：此处每帧执行，插值串会在 Record 判断开关之前就拼好并分配。
                EzOsuGame.Diagnostics.EzTimingTrace.Record("ResultsDelegate.Tick");

                // If prepare task hasn't been started yet, attempt to start it. If it still cannot be
                // started due to transient conditions (eg. HasCompleted flipping), force a preparation
                // after a timeout to avoid indefinite stalls.
                if (prepareScoreForDisplayTask == null)
                {
                    resultsImportWaitStartTime ??= Time.Current;

                    // Force prepare if we've been waiting too long since import wait began.
                    if (Time.Current - resultsImportWaitStartTime.Value > fallback_timeout_ms)
                    {
                        Logger.Log("[Player] results preparation delayed; forcing prepareAndImportScoreAsync(forceImport:true)", level: LogLevel.Important);
                        EzOsuGame.Diagnostics.EzTimingTrace.Record("ResultsDelegate.ForcedImport", $"Fallback triggered after {fallback_timeout_ms}ms");
                        prepareAndImportScoreAsync(forceImport: true);
                        return;
                    }

                    // Try importing score since the task hasn't been invoked yet.
                    prepareAndImportScoreAsync();
                    return;
                }

                if (!prepareScoreForDisplayTask.IsCompleted)
                    // If the asynchronous preparation has not completed, keep repeating this delegate.
                    return;

                resultsDisplayDelegate?.Cancel();
                scriptedOutroSkipHandler?.Deactivate();

                if (prepareScoreForDisplayTask.GetResultSafely() == null)
                {
                    // If score import did not occur, we do not want to show the results screen.
                    EzOsuGame.Diagnostics.EzTimingTrace.Record("ResultsDelegate.NullScore", "prepareScoreForDisplayTask returned null – results screen suppressed");
                    return;
                }

                if (!this.IsCurrentScreen())
                    // This player instance may already be in the process of exiting.
                    return;

                // [Ez] 快速轮换：会话进行中时进入抽卡/过渡界面。
                if (EzQuickRotationCoordinator.Session.IsActive)
                {
                    EzOsuGame.Diagnostics.EzTimingTrace.Record("ResultsDelegate.QuickRotation", "Navigating to quick rotation flow");
                    LatencyTracker?.GenerateLatencyReport(postNotification: true);
                    (GameplayClockContainer as MasterGameplayClockContainer)?.StopUsingBeatmapClock();

                    if (Beatmap.Value.TrackLoaded)
                        EzQuickRotationAudio.StopTrack(Beatmap.Value.Track);

                    musicController.Stop();
                    EzQuickRotationCoordinator.NavigateAfterPlay(this);
                    return;
                }

                // [Ez] 心流：从选歌进入的单人游玩跳过结算，成绩已导入后直接回选歌。
                if (EzFlowMode.ShouldSkipResults(this))
                {
                    EzOsuGame.Diagnostics.EzTimingTrace.Record("ResultsDelegate.FlowMode", "Skipping results screen – returning to song select");
                    LatencyTracker?.GenerateLatencyReport(postNotification: true);
                    EzFlowMode.ReturnToSongSelect(game as OsuGame);
                    return;
                }

                EzOsuGame.Diagnostics.EzTimingTrace.Record("ResultsDelegate.Push", "Navigating to results screen");
                LatencyTracker?.GenerateLatencyReport(postNotification: true);
                OnShowingResults?.Invoke();
                this.Push(CreateResults(prepareScoreForDisplayTask.GetResultSafely()));
            }, Time.Current + delay, 50);

            Scheduler.Add(resultsDisplayDelegate);
        }

        /// <summary>
        /// Asynchronously run score preparation operations (database import, online submission etc.).
        /// </summary>
        /// <param name="forceImport">Whether the score should be imported even if non-passing (or the current configuration doesn't allow for it).</param>
        /// <returns>The final score.</returns>
        [ItemCanBeNull]
        private Task<ScoreInfo> prepareAndImportScoreAsync(bool forceImport = false)
        {
            // Ensure we are not writing to the replay any more, as we are about to consume and store the score.
            DrawableRuleset.SetRecordTarget(null);

            if (prepareScoreForDisplayTask != null)
                return prepareScoreForDisplayTask;

            // We do not want to import the score in cases where we don't show results
            bool canShowResults = Configuration.ShowResults && GameplayState.HasPassed
                                                            && (ScoreProcessor.HasCompleted.Value || ezForceResultsImport);

            // [Ez] Trace the canShowResults decision to expose HasCompleted race conditions.
            EzOsuGame.Diagnostics.EzTimingTrace.Record(
                "PrepareAndImport",
                $"canShow={canShowResults} ShowResults={Configuration.ShowResults} hasCompleted={ScoreProcessor.HasCompleted.Value} hasPassed={GameplayState.HasPassed} force={forceImport}");

            if (!canShowResults && !forceImport)
                return Task.FromResult<ScoreInfo>(null);

            // Persist mania gameplay modes on the score before cloning for import/submission.
            Score.ScoreInfo.ApplyManiaGameplayModes(DrawableRuleset);

            // Clone score before beginning any async processing.
            // - Must be run synchronously as the score may potentially be mutated in the background.
            // - Must be cloned for the same reason.
            Score scoreCopy = Score.DeepClone();

            return prepareScoreForDisplayTask = Task.Run(async () =>
            {
                try
                {
                    await PrepareScoreForResultsAsync(scoreCopy).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, @"Score preparation failed!");
                }

                try
                {
                    await ImportScore(scoreCopy).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, @"Score import failed!");
                }

                return scoreCopy.ScoreInfo;
            });
        }

        #region Fail Logic

        protected FailOverlay FailOverlay { get; private set; }

        private FailAnimationContainer failAnimationContainer;

        private bool onFail()
        {
            // Failing after the quit sequence has started may cause weird side effects with the fail animation / effects.
            if (GameplayState.HasQuit)
                return false;

            if (!CheckModsAllowFailure())
                return false;

            PerformFail();
            return true;
        }

        /// <summary>
        /// Called when the player is determined to have failed.
        /// </summary>
        protected virtual void PerformFail()
        {
            Debug.Assert(!GameplayState.HasFailed);
            Debug.Assert(!GameplayState.HasPassed);
            Debug.Assert(!GameplayState.HasQuit);

            GameplayState.HasFailed = true;

            updateGameplayState();

            // There is a chance that we could be in a paused state as the ruleset's internal clock (see FrameStabilityContainer)
            // could process an extra frame after the GameplayClock is stopped.
            // In such cases we want the fail state to precede a user triggered pause.
            if (PauseOverlay.State.Value == Visibility.Visible)
                PauseOverlay.Hide();

            bool restartOnFail = GameplayState.Mods.OfType<IApplicableFailOverride>().Any(m => m.RestartOnFail);
            if (!restartOnFail)
                failAnimationContainer.Start();

            // Failures can be triggered either by a judgement, or by a mod.
            //
            // For the case of a judgement, due to ordering considerations, ScoreProcessor will not have received
            // the final judgement which triggered the failure yet (see DrawableRuleset.NewResult handling above).
            //
            // A schedule here ensures that any lingering judgements from the current frame are applied before we
            // finalise the score as "failed".
            Schedule(() =>
            {
                ConcludeFailedScore(Score);

                if (restartOnFail)
                    Restart(true);
            });
        }

        /// <summary>
        /// Performs last operations on the supplied <paramref name="score"/> before this <see cref="Player"/> is definitively exited due to failing.
        /// </summary>
        protected virtual void ConcludeFailedScore(Score score)
        {
            ScoreProcessor.FailScore(score.ScoreInfo);
        }

        /// <summary>
        /// Invoked when the fail animation has finished.
        /// </summary>
        private void onFailComplete()
        {
            GameplayClockContainer.Stop();

            FailOverlay.Retries = RestartCount;
            FailOverlay.Show();
        }

        #endregion

        #region Pause Logic

        public bool IsResuming { get; private set; }

        /// <summary>
        /// The amount of gameplay time after which a second pause is allowed.
        /// </summary>
        protected virtual double PauseCooldownDuration => 1000;

        protected PauseOverlay PauseOverlay { get; private set; }

        private double? lastPauseActionTime;

        private HotkeyRetryOverlay retryOverlay;
        private HotkeyExitOverlay exitOverlay;

        protected bool PauseCooldownActive =>
            PlayingState.Value == LocalUserPlayingState.Playing && lastPauseActionTime.HasValue && GameplayClockContainer.CurrentTime < lastPauseActionTime + PauseCooldownDuration;

        /// <summary>
        /// A set of conditionals which defines whether the current game state and configuration allows for
        /// pausing to be attempted via <see cref="Pause"/>. If false, the game should generally exit if a user pause
        /// is attempted.
        /// </summary>
        private bool pausingSupportedByCurrentState =>
            // must pass basic screen conditions (beatmap loaded, instance allows pause)
            LoadedBeatmapSuccessfully && Configuration.AllowPause && ValidForResume
            // replays cannot be paused and exit immediately
            && !DrawableRuleset.HasReplayLoaded.Value
            // cannot pause if we are already in a fail state
            && !GameplayState.HasFailed;

        private bool canResume =>
            // cannot resume from a non-paused state
            GameplayClockContainer.IsPaused.Value
            // cannot resume if we are already in a fail state
            && !GameplayState.HasFailed
            // already resuming
            && !IsResuming;

        public virtual bool Pause()
        {
            if (!pausingSupportedByCurrentState) return false;

            if (!IsResuming && PauseCooldownActive)
                return false;

            if (IsResuming)
            {
                DrawableRuleset.CancelResume();
                IsResuming = false;
            }

            GameplayClockContainer.Stop();
            PauseOverlay.Show();
            lastPauseActionTime = GameplayClockContainer.CurrentTime;
            return true;
        }

        public void Resume()
        {
            if (!canResume) return;

            IsResuming = true;
            PauseOverlay.Hide();

            // breaks and time-based conditions may allow instant resume.
            if (breakTracker.IsBreakTime.Value)
                completeResume();
            else
                DrawableRuleset.RequestResume(completeResume);

            void completeResume()
            {
                GameplayClockContainer.Start();
                IsResuming = false;
            }
        }

        #endregion

        #region Screen Logic

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);

            if (!LoadedBeatmapSuccessfully)
                return;

            EzSongSelectEnterTrace.RecordPlayerEntered();

            Alpha = 0;
            this
                .ScaleTo(0.7f)
                .ScaleTo(1, 750, Easing.OutQuint)
                .Delay(250)
                .FadeIn(250);

            ApplyToBackground(b =>
            {
                BackdropSource.SetBeatmapBackgroundSource(b.CaptureSource);

                b.IgnoreUserSettings.Value = false;
                b.BlurAmount.Value = 0;
                b.FadeColour(Color4.White, 250);

                // bind component bindables.
                ((IBindable<bool>)b.IsBreakTime).BindTo(breakTracker.IsBreakTime);

                b.StoryboardReplacesBackground.BindTo(StoryboardReplacesBackground);

                failAnimationContainer.Background = b;
            });

            HUDOverlay.IsPlaying.BindTo(localUserPlaying);
            ShowingOverlayComponents.BindTo(HUDOverlay.ShowHud);

            DimmableStoryboard.IsBreakTime.BindTo(breakTracker.IsBreakTime);

            StoryboardReplacesBackground.Value = GameplayState.Storyboard.ReplacesBackground && GameplayState.Storyboard.HasDrawable;

            foreach (var mod in GameplayState.Mods.OfType<IApplicableToPlayer>())
                mod.ApplyToPlayer(this);

            foreach (var mod in GameplayState.Mods.OfType<IApplicableToHUD>())
                mod.ApplyToHUD(HUDOverlay);

            foreach (var mod in GameplayState.Mods.OfType<IApplicableToTrack>())
                mod.ApplyToTrack(GameplayClockContainer.AdjustmentsFromMods);

            updateGameplayState();

            GameplayClockContainer.FadeInFromZero(750, Easing.OutQuint);

            StartGameplay();
            OnGameplayStarted?.Invoke();

            // [Ez] 探针名单与落盘时机都归 EzDiagnosticSession；这里只交代本局的开场事实。
            EzOsuGame.Diagnostics.EzDiagnosticSession.Begin($"beatmap={Beatmap.Value?.BeatmapInfo?.ToString() ?? "?"}");
        }

        /// <summary>
        /// Called to trigger the starting of the gameplay clock and underlying gameplay.
        /// This will be called on entering the player screen once. A derived class may block the first call to this to delay the start of gameplay.
        /// </summary>
        protected virtual void StartGameplay()
        {
            if (GameplayClockContainer.IsRunning)
                Logger.Error(new InvalidOperationException($"{nameof(StartGameplay)} should not be called when the gameplay clock is already running"), "Clock failure");

            GameplayClockContainer.Reset(startClock: true);

            if (Configuration.AutomaticallySkipIntro)
                SkipIntroOverlay.SkipWhenReady();
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            Debug.Assert(!ValidForResume);

            scriptedOutroSkipHandler?.Deactivate();
            screenSuspension?.RemoveAndDisposeImmediately();

            // If these are not disposed, audio volume dimming can get stuck.
            retryOverlay?.RemoveAndDisposeImmediately();
            exitOverlay?.RemoveAndDisposeImmediately();

            fadeOut();
            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            scriptedOutroSkipHandler?.Deactivate();
            screenSuspension?.RemoveAndDisposeImmediately();

            // Eagerly clean these up as disposal of child components is asynchronous and may leave sounds playing beyond user expectations.
            failAnimationContainer?.Stop();
            PauseOverlay?.StopAllSamples();
            FailOverlay?.StopAllSamples();

            if (GameplayState != null)
            {
                if (LoadedBeatmapSuccessfully && !GameplayState.HasPassed)
                {
                    Debug.Assert(resultsDisplayDelegate == null);

                    if (!GameplayState.HasFailed)
                        GameplayState.HasQuit = true;

                    if (DrawableRuleset.ReplayScore == null)
                        ScoreProcessor.FailScore(Score.ScoreInfo);
                }

                // [Ez] 局末落盘。时序追踪的结束事件与整段落盘都在 EzDiagnosticSession 里。
                EzOsuGame.Diagnostics.EzDiagnosticSession.End(
                    $"hasPassed={GameplayState.HasPassed} hasFailed={GameplayState.HasFailed} hasQuit={GameplayState.HasQuit}");
            }
            else
                EzOsuGame.Diagnostics.EzDiagnosticSession.End("gameplayState=null");

            // GameplayClockContainer performs seeks / start / stop operations on the beatmap's track.
            // as we are no longer the current screen, we cannot guarantee the track is still usable.
            (GameplayClockContainer as MasterGameplayClockContainer)?.StopUsingBeatmapClock();

            musicController.ResetTrackAdjustments();

            fadeOut();

            return base.OnExiting(e);
        }

        /// <summary>
        /// Creates the player's <see cref="Scoring.Score"/>.
        /// </summary>
        /// <param name="beatmap"></param>
        /// <returns>The <see cref="Scoring.Score"/>.</returns>
        protected virtual Score CreateScore(IBeatmap beatmap) => new Score
        {
            ScoreInfo = new ScoreInfo
            {
                User = api.LocalUser.Value,
                ClientVersion = game.Version,
            },
        };

        /// <summary>
        /// Imports the player's <see cref="Scoring.Score"/> to the local database.
        /// </summary>
        /// <param name="score">The <see cref="Scoring.Score"/> to import.</param>
        /// <returns>The imported score.</returns>
        protected virtual async Task ImportScore(Score score)
        {
            // Replays are already populated and present in the game's database, so should not be re-imported.
            if (DrawableRuleset.ReplayScore != null)
                return;

            ByteArrayArchiveReader replayReader = null;

            if (canStoreReplayFrames(score))
            {
                try
                {
                    // Internal source of truth: absolute-time frames. Round .osr is produced only on user export.
                    using (var stream = new MemoryStream())
                    {
                        EzHighPrecisionReplayFrames.Write(stream, score, GameplayState.Beatmap);
                        replayReader = new ByteArrayArchiveReader(stream.ToArray(), EzHighPrecisionReplayFrames.FILENAME);
                    }
                }
                catch (Exception e) when (!score.ScoreInfo.Ruleset.IsLegacyRuleset())
                {
                    Logger.Error(e, @"Failed to store replay frames");
                    replayReader = null;
                }
            }

            // Hidden skips bonus calculation only. The score itself still has to be imported.
            if (EzScoreBonusTracker.IsEnabled)
            {
                IReadOnlyList<double> cachedKps = null;

                if (ezAnalysisCache != null && score.ScoreInfo.BeatmapInfo is BeatmapInfo beatmapInfo)
                {
                    var analysis = await ezAnalysisCache.GetAnalysisAsync(beatmapInfo, score.ScoreInfo.Ruleset, score.ScoreInfo.Mods).ConfigureAwait(false);

                    if (analysis is EzAnalysisResult result && result.KpsList.Count > 0)
                        cachedKps = result.KpsList;
                }

                EzScoreBonusCalculator.Apply(score.ScoreInfo, GameplayState.Beatmap, cachedKps);
            }

            // the import process will re-attach managed beatmap/rulesets to this score. we don't want this for now, so create a temporary copy to import.
            var importableScore = score.ScoreInfo.DeepClone();

            int maniaJudgeMode = importableScore.JudgeMode;
            int maniaHealthMode = importableScore.HealthMode;

            var imported = scoreManager.Import(importableScore, replayReader);
            Debug.Assert(imported != null);

            imported!.PerformRead(s =>
            {
                // because of the clone above, it's required that we copy back the post-import hash/ID to use for availability matching.
                score.ScoreInfo.Hash = s.Hash;
                score.ScoreInfo.ID = s.ID;
                score.ScoreInfo.Files.AddRange(s.Files.Detach());
                score.ScoreInfo.JudgeMode = s.JudgeMode;
                score.ScoreInfo.HealthMode = s.HealthMode;
            });

            imported.PerformWrite(s =>
            {
                s.JudgeMode = maniaJudgeMode;
                s.HealthMode = maniaHealthMode;
            });

            if (EzScoreBonusTracker.IsEnabled)
                EzScoreBonusProvider.Store(score.ScoreInfo, score.ScoreInfo.EzBonus);

            // [Ez] The score is now in Realm, so fold it into the local profile analysis here — the same place the
            // score lands. Fire-and-forget: the call only touches SQLite and returns, and it is idempotent, while
            // the startup warmup re-derives the Realm-side skill rows from whatever the slice now holds.
            ezLocalProfileService?.IngestSettledScore(score.ScoreInfo.ID);
        }

        // Legacy rulesets always persist frames. Other rulesets persist when every recorded frame can round-trip
        // through the high-precision replay store (BMS mania-compatibility records ManiaReplayFrame).
        private bool canStoreReplayFrames(Score score)
        {
            if (score.ScoreInfo.Ruleset.IsLegacyRuleset())
                return true;

            var frames = score.Replay?.Frames;

            if (frames == null)
                return false;

            if (frames.Count == 0)
                return GameplayState.Ruleset.CreateConvertibleReplayFrame() != null;

            return frames.All(frame => frame is LegacyReplayFrame || frame is IConvertibleReplayFrame);
        }

        /// <summary>
        /// Prepare the <see cref="Scoring.Score"/> for display at results.
        /// </summary>
        /// <param name="score">The <see cref="Scoring.Score"/> to prepare.</param>
        /// <returns>A task that prepares the provided score. On completion, the score is assumed to be ready for display.</returns>
        protected virtual Task PrepareScoreForResultsAsync(Score score) => Task.CompletedTask;

        /// <summary>
        /// Creates the results screen for a <see cref="ScoreInfo"/>.
        /// </summary>
        /// <param name="score">The <see cref="ScoreInfo"/> to be displayed in the results screen.</param>
        protected abstract IOsuScreen CreateResults(ScoreInfo score);

        private void fadeOut()
        {
            if (!skipExitTransition)
                this.FadeOut(250);

            if (this.IsCurrentScreen())
            {
                ApplyToBackground(b =>
                {
                    b.IgnoreUserSettings.Value = true;

                    // May be null if the load never completed.
                    if (breakTracker != null)
                    {
                        b.IsBreakTime.UnbindFrom(breakTracker.IsBreakTime);
                        b.IsBreakTime.Value = false;
                    }
                });

                StoryboardReplacesBackground.Value = false;
            }
        }

        #endregion

        IBindable<bool> ISamplePlaybackDisabler.SamplePlaybackDisabled => samplePlaybackDisabled;

        public IBindable<LocalUserPlayingState> PlayingState => playingState;
    }
}
