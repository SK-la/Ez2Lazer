// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Screens;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Evaluation;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Play;

namespace osu.Game.EzOsuGame.Courses.Gameplay
{
    /// <summary>
    /// Outcome payload emitted once by <see cref="CoursePlayer"/> when a Course/Dan track finishes, fails, or is exited.
    /// </summary>
    public sealed class CourseTrackPlayOutcome
    {
        public CourseTrackLaunchContext LaunchContext { get; init; } = new CourseTrackLaunchContext();

        public ScoreInfo? ScoreInfo { get; init; }

        public double EndHealth { get; init; }

        public bool Failed { get; init; }

        public bool Aborted { get; init; }

        public DanScoreEvidence? DanEvidence { get; init; }
    }

    /// <summary>
    /// Narrow <see cref="SoloPlayer"/> subclass used to play an individual track inside a Course/Dan run.
    /// Enforces retry prohibition, frozen environment snapshot injection, and cross-track initial health carryover
    /// without mutating global user configuration or affecting normal gameplay.
    /// </summary>
    public partial class CoursePlayer : SoloPlayer
    {
        public CourseTrackLaunchContext LaunchContext { get; }

        /// <summary>
        /// When true, completing a track returns directly to <see cref="UI.CourseStageScreen"/> via a lightweight
        /// transition screen after score import, so the stage screen can drive dual-policy intermission seamlessly.
        /// </summary>
        public bool ReturnDirectlyToStage { get; init; } = true;

        /// <summary>
        /// Invoked at most once when the track reaches a terminal state (passed, failed, or aborted).
        /// </summary>
        public event Action<CourseTrackPlayOutcome>? TrackFinished;

        private ScoreInfo? importedScore;
        private double capturedEndHealth;
        private int outcomeReported;

        public CoursePlayer(CourseTrackLaunchContext launchContext, PlayerConfiguration? configuration = null)
            : base(createCourseConfiguration(configuration))
        {
            LaunchContext = launchContext ?? throw new ArgumentNullException(nameof(launchContext));
            capturedEndHealth = launchContext.StartHealth;
        }

        private static PlayerConfiguration createCourseConfiguration(PlayerConfiguration? baseConfiguration)
        {
            var config = baseConfiguration ?? new PlayerConfiguration();
            // Retry is unconditionally blocked across pause overlay, fail overlay, and quick-restart hotkey.
            config.AllowRestart = false;
            return config;
        }

        protected override void ApplyEzScoreProcessorEnvironment(bool forceStableClassic)
        {
            if (Enum.TryParse<EzEnumJudgeMode>(LaunchContext.FrozenEnvironment.HitMode, ignoreCase: true, out var frozenJudgeMode))
            {
                ScoreProcessor.ApplyJudgeModeOverride(frozenJudgeMode);
                return;
            }

            base.ApplyEzScoreProcessorEnvironment(forceStableClassic);
        }

        protected override void ApplyEzHealthProcessorEnvironment()
        {
            if (Enum.TryParse<EzEnumHealthMode>(LaunchContext.FrozenEnvironment.HealthMode, ignoreCase: true, out var frozenHealthMode))
                HealthProcessor.ApplyHealthMode(frozenHealthMode);
            else
                base.ApplyEzHealthProcessorEnvironment();

            HealthProcessor.ApplyInitialHealth(LaunchContext.StartHealth);
        }

        protected override async Task ImportScore(Score score)
        {
            await base.ImportScore(score).ConfigureAwait(false);
            importedScore = score.ScoreInfo;
            capturedEndHealth = Math.Clamp(HealthProcessor?.Health.Value ?? LaunchContext.StartHealth, 0.0, 1.0);
        }

        protected override IOsuScreen CreateResults(ScoreInfo score)
        {
            bool hasFailed = GameplayState?.HasFailed == true;
            double endHealth = hasFailed ? 0.0 : Math.Clamp(HealthProcessor?.Health.Value ?? capturedEndHealth, 0.0, 1.0);
            reportOutcomeOnce(score, endHealth, failed: hasFailed, aborted: false);

            if (ReturnDirectlyToStage)
                return new CourseTrackReturnScreen();

            return EzResultsScreenFactory.Create(score, UseResultsV2.Value, ResultsPageType, canRetry: false, isLocalPlay: true);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            bool exiting = base.OnExiting(e);

            if (!exiting)
            {
                bool hasPassed = GameplayState?.HasPassed == true;
                bool hasFailed = GameplayState?.HasFailed == true;
                bool aborted = !hasPassed && !hasFailed;
                double endHealth = hasFailed
                    ? 0.0
                    : Math.Clamp(HealthProcessor?.Health.Value ?? capturedEndHealth, 0.0, 1.0);

                reportOutcomeOnce(importedScore, endHealth, failed: hasFailed, aborted: aborted);
            }

            return exiting;
        }

        private void reportOutcomeOnce(ScoreInfo? score, double endHealth, bool failed, bool aborted)
        {
            if (Interlocked.Exchange(ref outcomeReported, 1) != 0)
                return;

            var evidence = score != null
                ? DanScoreEvidence.FromScoreInfo(
                    score,
                    LaunchContext.TrackOrder,
                    LaunchContext.StartHealth,
                    endHealth,
                    LaunchContext.FrozenEnvironment,
                    failed: failed,
                    isDanMode: true)
                : null;

            TrackFinished?.Invoke(new CourseTrackPlayOutcome
            {
                LaunchContext = LaunchContext,
                ScoreInfo = score,
                EndHealth = endHealth,
                Failed = failed,
                Aborted = aborted,
                DanEvidence = evidence,
            });
        }

        private partial class CourseTrackReturnScreen : OsuScreen
        {
            public CourseTrackReturnScreen()
            {
                ValidForResume = false;
            }

            public override bool HideOverlaysOnEnter => true;

            public override void OnEntering(ScreenTransitionEvent e)
            {
                base.OnEntering(e);
                Schedule(this.Exit);
            }
        }
    }
}
