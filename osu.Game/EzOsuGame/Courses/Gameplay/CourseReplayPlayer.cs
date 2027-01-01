// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.Scoring;
using osu.Game.Screens.Play;

namespace osu.Game.EzOsuGame.Courses.Gameplay
{
    /// <summary>
    /// <see cref="ReplayPlayer"/> subclass for replays launched from Course/Dan results or history.
    /// Restores the track's recorded start health and frozen environment snapshot without mutating global config.
    /// </summary>
    public partial class CourseReplayPlayer : ReplayPlayer
    {
        public CourseEnvironmentSnapshot? FrozenEnvironment { get; }

        public double StartHealth { get; }

        public CourseReplayPlayer(
            Score score,
            CourseEnvironmentSnapshot? frozenEnvironment,
            double startHealth,
            PlayerConfiguration? configuration = null)
            : base(score, configuration)
        {
            FrozenEnvironment = frozenEnvironment;
            StartHealth = Math.Clamp(startHealth, 0.0, 1.0);
        }

        protected override void ApplyEzScoreProcessorEnvironment(bool forceStableClassic)
        {
            if (FrozenEnvironment != null
                && Enum.TryParse<EzEnumJudgeMode>(FrozenEnvironment.HitMode, ignoreCase: true, out var frozenJudgeMode))
            {
                ScoreProcessor.ApplyJudgeModeOverride(frozenJudgeMode);
                return;
            }

            base.ApplyEzScoreProcessorEnvironment(forceStableClassic);
        }

        protected override void ApplyEzHealthProcessorEnvironment()
        {
            if (FrozenEnvironment != null
                && Enum.TryParse<EzEnumHealthMode>(FrozenEnvironment.HealthMode, ignoreCase: true, out var frozenHealthMode))
                HealthProcessor.ApplyHealthMode(frozenHealthMode);
            else
                base.ApplyEzHealthProcessorEnvironment();

            HealthProcessor.ApplyInitialHealth(StartHealth);
        }
    }
}
