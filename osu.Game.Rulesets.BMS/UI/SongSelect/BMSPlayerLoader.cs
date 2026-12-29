// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Play;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BMS.UI.SongSelect
{
    /// <summary>
    /// Loader screen that prepares and starts BMS gameplay.
    /// Uses BMS ruleset gameplay pipeline directly.
    /// </summary>
    public partial class BMSPlayerLoader : OsuScreen
    {
        public override bool DisallowExternalBeatmapRulesetChanges => true;

        private readonly BMSWorkingBeatmap workingBeatmap;
        private readonly BMSGameplayRoute? gameplayRouteOverride;
        private readonly ISongSelectPlayerLoaderTransition? transition;
        private FillFlowContainer loadingContent = null!;
        private LoadingSpinner loadingSpinner = null!;
        private OsuSpriteText statusText = null!;
        private OsuSpriteText titleText = null!;
        private ScheduledDelegate? scheduledLoadBeatmap;
        private ScheduledDelegate? scheduledPushPlayer;
        private ScheduledDelegate? scheduledExit;
        private bool transitionLoadStarted;
        private bool transitionPlayerReadyNotified;
        private bool transitionReadyToPush;
        private bool playerPushed;
        private bool transitionCancelled;

        /// <summary>
        /// The background keysound decode this loader is waiting on before starting gameplay.
        /// </summary>
        private Task? pendingPreload;

        [Resolved]
        private AudioManager audioManager { get; set; } = null!;

        [Resolved]
        private IRulesetConfigCache rulesetConfigCache { get; set; } = null!;

        [Resolved]
        private Bindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        /// <summary>
        /// Construct a player loader with an explicit route override (mainly used by tests or special entries).
        /// </summary>
        public BMSPlayerLoader(BMSWorkingBeatmap workingBeatmap, BMSGameplayRoute? gameplayRouteOverride = null, ISongSelectPlayerLoaderTransition? transition = null)
        {
            this.workingBeatmap = workingBeatmap;
            this.gameplayRouteOverride = gameplayRouteOverride;
            this.transition = transition;

            FooterContent.Value = transition != null
                ? ScreenFooterContent.None
                : ScreenFooterContent.Legacy(showBackButton: false);
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours)
        {
            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black,
                },
                loadingContent = new FillFlowContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Direction = FillDirection.Vertical,
                    AutoSizeAxes = Axes.Both,
                    Spacing = new Vector2(0, 20),
                    Children = new Drawable[]
                    {
                        new SpriteIcon
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Icon = FontAwesome.Solid.Music,
                            Size = new Vector2(64),
                            Colour = colours.Yellow,
                        },
                        titleText = new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Text = BmsStrings.LOADER_LOADING,
                            Font = OsuFont.GetFont(size: 32, weight: FontWeight.Bold),
                        },
                        statusText = new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Text = BmsStrings.LOADER_PARSING_BMS_FILE,
                            Font = OsuFont.GetFont(size: 18),
                            Colour = colours.Yellow,
                        },
                        loadingSpinner = new LoadingSpinner
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Size = new Vector2(50),
                        },
                    },
                },
            };

            if (transition != null)
            {
                loadingContent.Alpha = 0;
                transition.Overlay.RelativeSizeAxes = Axes.Both;
                transition.Overlay.Depth = -1;
                AddInternal(transition.Overlay);
            }
            else
            {
                loadingSpinner.Show();
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (transition != null)
                return;

            // Start loading after a brief delay
            scheduledLoadBeatmap = Scheduler.AddDelayed(loadBeatmap, 100);
        }

        private void loadBeatmap()
        {
            if (!this.IsCurrentScreen())
                return;

            try
            {
                statusText.Text = BmsStrings.LOADER_PARSING_BEATMAP;

                // Force load the beatmap
                var beatmap = workingBeatmap.Beatmap;

                if (beatmap == null || beatmap.HitObjects.Count == 0)
                {
                    statusText.Text = BmsStrings.LOADER_LOAD_FAILED;
                    loadingSpinner.Hide();
                    scheduleExit(2000);
                    return;
                }

                // Update title display
                var metadata = workingBeatmap.BeatmapInfo.Metadata;
                titleText.Text = string.IsNullOrEmpty(metadata.Title) ? "BMS" : metadata.Title;
                statusText.Text = BmsStrings.Loader_LoadComplete(beatmap.HitObjects.Count);

                bool preload = resolveAutoPreloadFromConfig();
                workingBeatmap.PrepareAudio(preload);

                Task? preloadTask = preload ? workingBeatmap.KeysoundManager?.PreloadTask : null;

                if (preloadTask is { IsCompleted: false })
                {
                    // Samples are decoded on a background thread. Wait here with the spinner still animating
                    // instead of freezing the update thread, and hand the chart to the player only once its
                    // drawables can resolve every keysound from memory.
                    pendingPreload = preloadTask;
                    return;
                }

                onPlayerReadyToPush();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to load BMS beatmap for play");
                statusText.Text = BmsStrings.Loader_LoadError(ex.Message);
                loadingSpinner.Hide();
                scheduleExit(3000);
            }
        }

        protected override void Update()
        {
            base.Update();

            if (!this.IsCurrentScreen())
                return;

            if (transition != null && !transitionLoadStarted)
            {
                if (transition.IsReadyToStartLoading || transition.IsReadyToEnterGameplay)
                {
                    transitionLoadStarted = true;
                    loadBeatmap();
                }

                return;
            }

            if (pendingPreload != null && pendingPreload.IsCompleted)
            {
                pendingPreload = null;
                onPlayerReadyToPush();
            }

            if (transitionReadyToPush && transition != null && transition.IsReadyToEnterGameplay)
            {
                transitionReadyToPush = false;
                pushPlayer();
            }
        }

        private void onPlayerReadyToPush()
        {
            if (transition == null)
            {
                schedulePushPlayer();
                return;
            }

            if (!transitionPlayerReadyNotified)
            {
                transitionPlayerReadyNotified = true;
                transition.OnPlayerReady();
            }

            if (transition.IsReadyToEnterGameplay)
                pushPlayer();
            else
                transitionReadyToPush = true;
        }

        private void schedulePushPlayer()
        {
            // Small delay then push to player
            scheduledPushPlayer = Scheduler.AddDelayed(() =>
            {
                if (!this.IsCurrentScreen())
                    return;

                loadingSpinner.Hide();
                pushPlayer();
            }, 500);
        }

        private void pushPlayer()
        {
            if (!this.IsCurrentScreen())
                return;

            try
            {
                BMSGameplayRoute route = gameplayRouteOverride ?? resolveRouteFromConfig();

                if (route == BMSGameplayRoute.BmsNative)
                {
                    Beatmap.Value = workingBeatmap;
                    Ruleset.Value = new BMSNativeRuleset().RulesetInfo;
                }
                else
                {
                    bool preload = resolveAutoPreloadFromConfig();
                    var maniaWorkingBeatmap = new ManiaConvertedWorkingBeatmap(workingBeatmap, audioManager, preload);
                    Beatmap.Value = maniaWorkingBeatmap;
                    // Keep BMS ruleset so song-select mods (e.g. BMSModAutoplay) pass Player validation.
                    // Drawable still uses Mania via BMSRuleset.CreateDrawableRulesetWith.
                    Ruleset.Value = new BMSRuleset().RulesetInfo;
                }

                var playerLoader = new PlayerLoader(createPlayer);

                // Gameplay returns through PlayerLoader. Remaining on this screen would require a second exit to reach song select.
                playerPushed = true;
                ValidForResume = false;
                this.Push(playerLoader);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to push BMS player");
                statusText.Text = BmsStrings.Loader_LaunchFailed(ex.Message);
                scheduleExit(3000);
            }
        }

        private Player createPlayer()
        {
            var replayGeneratingMod = mods.Value.OfType<ICreateReplayData>().FirstOrDefault();

            if (replayGeneratingMod != null)
                return new BmsReplayPlayer(replayGeneratingMod.CreateScoreFromReplayData);

            return new BmsPlayer();
        }

        private bool resolveAutoPreloadFromConfig()
        {
            try
            {
                if (rulesetConfigCache.GetConfigFor(new BMSRuleset()) is BMSRulesetConfigManager bmsConfig)
                    return bmsConfig.Get<bool>(BMSRulesetSetting.AutoPreloadKeysounds);
            }
            catch (Exception ex)
            {
                Logger.Log($"BMSPlayerLoader: failed to read AutoPreloadKeysounds: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
            }

            return true;
        }

        private BMSGameplayRoute resolveRouteFromConfig()
        {
            try
            {
                if (rulesetConfigCache.GetConfigFor(new BMSRuleset()) is BMSRulesetConfigManager bmsConfig)
                    return bmsConfig.Get<BMSGameplayRoute>(BMSRulesetSetting.GameplayRoute);
            }
            catch (Exception ex)
            {
                Logger.Log($"BMSPlayerLoader: failed to read GameplayRoute config: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
            }

            return BMSGameplayRoute.ManiaCompatibility;
        }

        private void scheduleExit(double delay)
        {
            scheduledExit?.Cancel();
            scheduledExit = Scheduler.AddDelayed(() =>
            {
                if (this.IsCurrentScreen())
                    this.Exit();
            }, delay);
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);

            if (transition == null)
                this.FadeInFromZero(300);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            scheduledLoadBeatmap?.Cancel();
            scheduledPushPlayer?.Cancel();
            scheduledExit?.Cancel();

            if (transition != null && !playerPushed && !transitionCancelled)
            {
                transitionCancelled = true;
                transition.OnCancelled();
            }

            this.FadeOut(200);
            return base.OnExiting(e);
        }
    }
}
