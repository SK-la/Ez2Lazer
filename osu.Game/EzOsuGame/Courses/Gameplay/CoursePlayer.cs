// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.Screens.Play;

namespace osu.Game.EzOsuGame.Courses.Gameplay
{
    /// <summary>
    /// Narrow <see cref="SoloPlayer"/> subclass used to play an individual track inside a Course/Dan run.
    /// Enforces retry prohibition, frozen environment snapshot injection, and cross-track initial health carryover
    /// without mutating global user configuration or affecting normal gameplay.
    /// </summary>
    public partial class CoursePlayer : SoloPlayer
    {
        public CourseTrackLaunchContext LaunchContext { get; }

        public CoursePlayer(CourseTrackLaunchContext launchContext, PlayerConfiguration? configuration = null)
            : base(createCourseConfiguration(configuration))
        {
            LaunchContext = launchContext ?? throw new ArgumentNullException(nameof(launchContext));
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
    }
}
