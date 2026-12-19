// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Screens.Play;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.Play.PlayerSettings;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.Ranking.Expanded;
using osu.Game.Screens.RankingV2;
using osu.Game.Skinning;
using osu.Game.Users;

namespace osu.Game.Screens.Play
{
    [Cached]
    public partial class ReplayPlayer : Player, IKeyBindingHandler<GlobalAction>
    {
        public const double BASE_SEEK_AMOUNT = 1000;

        private readonly Func<IBeatmap, IReadOnlyList<Mod>, Score> createScore;
        private readonly GameplayEnvironment? courseEnvironment;
        private readonly double? courseStartHealth;

        public GameplayEnvironment? CourseEnvironment => courseEnvironment;
        public double? CourseStartHealth => courseStartHealth;

        [Cached(typeof(IGameplayLeaderboardProvider))]
        private readonly SoloGameplayLeaderboardProvider leaderboardProvider = new SoloGameplayLeaderboardProvider();

        protected override UserActivity? InitialActivity =>
            // score may be null if LoadedBeatmapSuccessfully is false.
            Score == null ? null : new UserActivity.WatchingReplay(Score.ScoreInfo);

        private bool isAutoplayPlayback => GameplayState.Mods.OfType<ModAutoplay>().Any();

        private double? lastFrameTime;

        private double userPlaybackRateBeforeFastForward;

        private ReplayFailIndicator? failIndicator;
        private PlaybackSettings? playbackSettings;

        public ReplayOverlay ReplayOverlay { get; private set; } = null!;

        protected override bool CheckModsAllowFailure()
        {
            // autoplay should be able to fail if the beatmap is not humanly beatable
            if (isAutoplayPlayback)
                return base.CheckModsAllowFailure();

            // non-autoplay replays should be able to fail, but only after they've exhausted their frames.
            // note that the rank isn't checked here - that's because it is generally unreliable.
            // stable replays, as well as lazer replays recorded prior to https://github.com/ppy/osu/pull/28058,
            // do not even *contain* the user's rank.
            // not to mention possible gameplay mechanics changes that could make a replay fail sooner than it really should.
            if (GameplayClockContainer.CurrentTime >= lastFrameTime)
                return base.CheckModsAllowFailure();

            return false;
        }

        public ReplayPlayer(Score score, PlayerConfiguration? configuration = null)
            : this((_, _) => score, null, null, configuration)
        {
        }

        internal ReplayPlayer(Score score, GameplayEnvironment courseEnvironment, double courseStartHealth, PlayerConfiguration? configuration = null)
            : this((_, _) => score, courseEnvironment ?? throw new ArgumentNullException(nameof(courseEnvironment)), courseStartHealth, configuration)
        {
        }

        public ReplayPlayer(Func<IBeatmap, IReadOnlyList<Mod>, Score> createScore, PlayerConfiguration? configuration = null)
            : this(createScore, null, null, configuration)
        {
        }

        private ReplayPlayer(
            Func<IBeatmap, IReadOnlyList<Mod>, Score> createScore,
            GameplayEnvironment? courseEnvironment,
            double? courseStartHealth,
            PlayerConfiguration? configuration)
            : base(configuration)
        {
            if ((courseEnvironment == null) != !courseStartHealth.HasValue)
                throw new ArgumentException("Course replay environment and starting health must be supplied together.");

            if (courseStartHealth.HasValue && (!double.IsFinite(courseStartHealth.Value) || courseStartHealth.Value is < 0 or > 1))
                throw new ArgumentOutOfRangeException(nameof(courseStartHealth));

            this.createScore = createScore;
            this.courseEnvironment = courseEnvironment;
            this.courseStartHealth = courseStartHealth;
            Configuration.ShowLeaderboard = true;
        }

        protected override GameplayEnvironment? EzGameplayEnvironmentSnapshot => courseEnvironment;

        /// <summary>
        /// Add a settings group to the HUD overlay. Intended to be used by rulesets to add replay-specific settings.
        /// </summary>
        /// <param name="settings">The settings group to be shown.</param>
        public void AddSettings(PlayerSettingsGroup settings) => Schedule(() => ReplayOverlay.Settings.Add(settings));

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            if (!LoadedBeatmapSuccessfully)
                return;

            // Player has applied the playable beatmap to HealthProcessor by this loader stage.
            // Restore the course track's initial health before the replay clock begins.
            ApplyCourseStartHealth(HealthProcessor, courseStartHealth);

            AddInternal(leaderboardProvider);

            GameplayClockContainer.Add(ReplayOverlay = new ReplayOverlay());

            playbackSettings = new PlaybackSettings
            {
                Depth = float.MaxValue,
                Expanded = { BindTarget = config.GetBindable<bool>(OsuSetting.ReplayPlaybackControlsExpanded) }
            };

            if (GameplayClockContainer is MasterGameplayClockContainer master)
                playbackSettings.UserPlaybackRate.BindTo(master.UserPlaybackRate);

            ReplayOverlay.Settings.AddAtStart(playbackSettings);

            // [Ez] Replay/autoplay playback cannot be paused, so the pause-screen force-results button is unreachable.
            // Expose the same hold-to-confirm action at the bottom of the sidebar so a replay that never settles can
            // still be forced through to results.
            ReplayOverlay.Settings.AddAtEnd(new EzForceResultsSettingsGroup
            {
                Action = () => ForceCompleteGameplayAndProgressToResults(GameplayClockContainer.CurrentTime < GameplayState.Beatmap.GetLastObjectTime()),
            });

            OsuTextFlowContainer message = new OsuTextFlowContainer(cp => cp.Font = OsuFont.Style.Body) { AutoSizeAxes = Axes.Both };
            message.AddText("Watching ");
            message.AddText(Score.ScoreInfo.User.Username, s => s.Font = s.Font.With(weight: FontWeight.SemiBold));
            message.AddText(" play ");
            message.AddText(Beatmap.Value.BeatmapInfo.GetDisplayTitleRomanisable(), s => s.Font = s.Font.With(weight: FontWeight.SemiBold));
            message.AddText(" on ");
            message.AddArbitraryDrawable(new PlayedOnText(Score.ScoreInfo.Date, false)
            {
                Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
            });

            ReplayOverlay.SetMessage(new ScrollingMessage(message)
            {
                Y = 96,
                Anchor = Anchor.TopCentre,
                Origin = Anchor.TopCentre,
            });

            RulesetSkinProvidingContainer rulesetSkinProvider;
            AddInternal(rulesetSkinProvider = new RulesetSkinProvidingContainer(GameplayState.Ruleset, GameplayState.Beatmap, Beatmap.Value.Skin)
            {
                Child = failIndicator = new ReplayFailIndicator(GameplayClockContainer)
                {
                    GoToResults = () =>
                    {
                        if (!this.IsCurrentScreen())
                            return;

                        ValidForResume = false;
                        this.Push(new SoloResultsScreen(Score.ScoreInfo));
                    }
                }
            });
            config.BindWith(OsuSetting.BeatmapSkins, rulesetSkinProvider.BeatmapSkins);
            config.BindWith(OsuSetting.BeatmapColours, rulesetSkinProvider.BeatmapColours);
            config.BindWith(OsuSetting.BeatmapHitsounds, rulesetSkinProvider.BeatmapHitsounds);
        }

        protected override void PrepareReplay()
        {
            DrawableRuleset?.SetReplayScore(Score);
            lastFrameTime = Score.Replay.Frames.LastOrDefault()?.Time;
        }

        internal static void ApplyCourseStartHealth(HealthProcessor healthProcessor, double? startHealth)
        {
            ArgumentNullException.ThrowIfNull(healthProcessor);

            if (startHealth.HasValue)
                healthProcessor.Health.Value = startHealth.Value;
        }

        protected override Score CreateScore(IBeatmap beatmap) => createScore(beatmap, Mods.Value);

        // Don't re-import replay scores as they're already present in the database.
        protected override Task ImportScore(Score score) => Task.CompletedTask;

        protected override IOsuScreen CreateResults(ScoreInfo score)
        {
            if (UseResultsV2.Value)
            {
                var results = new SoloResultsScreenV2(score)
                {
                    AllowWatchingReplay = !isAutoplayPlayback,
                    CanRetry = isAutoplayPlayback,
                };
                if (!score.User.IsBot)
                    results.StartAnimating();
                return results;
            }

            return new SoloResultsScreen(score)
            {
                // Only show the relevant button otherwise things look silly.
                AllowWatchingReplay = !isAutoplayPlayback,
                AllowRetry = isAutoplayPlayback,
            };
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (!LoadedBeatmapSuccessfully)
                return false;

            switch (e.Action)
            {
                case GlobalAction.StepReplayBackward:
                    StepFrame(-1);
                    return true;

                case GlobalAction.StepReplayForward:
                    StepFrame(1);
                    return true;

                case GlobalAction.SeekReplayBackward:
                    SeekInDirection(-5 * (float)playbackSettings!.UserPlaybackRate.Value);
                    return true;

                case GlobalAction.SeekReplayForward:
                    SeekInDirection(5 * (float)playbackSettings!.UserPlaybackRate.Value);
                    return true;

                case GlobalAction.TogglePauseReplay:
                    if (GameplayClockContainer.IsPaused.Value)
                        GameplayClockContainer.Start();
                    else
                        GameplayClockContainer.Stop();
                    return true;

                case GlobalAction.FastForwardReplay:
                    if (e.Repeat) return false;

                    userPlaybackRateBeforeFastForward = playbackSettings!.UserPlaybackRate.Value;
                    playbackSettings!.UserPlaybackRate.Value *= 2;
                    return true;
            }

            return false;
        }

        public void StepFrame(int direction)
        {
            GameplayClockContainer.Stop();

            var frames = GameplayState.Score.Replay.Frames;

            if (frames.Count == 0)
                return;

            GameplayClockContainer.Seek(direction < 0
                ? (frames.LastOrDefault(f => f.Time < GameplayClockContainer.CurrentTime) ?? frames.First()).Time
                : (frames.FirstOrDefault(f => f.Time > GameplayClockContainer.CurrentTime) ?? frames.Last()).Time
            );
        }

        public void SeekInDirection(float amount)
        {
            double target = Math.Clamp(GameplayClockContainer.CurrentTime + amount * BASE_SEEK_AMOUNT, 0, GameplayState.Beatmap.GetLastObjectTime());

            Seek(target);
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
            switch (e.Action)
            {
                case GlobalAction.FastForwardReplay:
                    playbackSettings!.UserPlaybackRate.Value = userPlaybackRateBeforeFastForward;
                    return;
            }
        }

        protected override void PerformFail()
        {
            // base logic intentionally suppressed - we have our own custom fail interaction
            ScoreProcessor.FailScore(Score.ScoreInfo);
            failIndicator!.Display();
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            stopAllAudioEffects();
            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            // safety against filters or samples from the indicator playing long after the screen is exited
            failIndicator?.RemoveAndDisposeImmediately();
            return base.OnExiting(e);
        }

        private void stopAllAudioEffects()
        {
            // safety against filters or samples from the indicator playing long after the screen is exited
            failIndicator?.RemoveAndDisposeImmediately();

            if (GameplayClockContainer is MasterGameplayClockContainer master)
            {
                playbackSettings?.UserPlaybackRate.UnbindFrom(master.UserPlaybackRate);
                master.UserPlaybackRate.SetDefault();
            }
        }
    }
}
