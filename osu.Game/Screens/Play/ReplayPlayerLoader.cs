// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Screens;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Screens.Play
{
    public partial class ReplayPlayerLoader : PlayerLoader
    {
        public readonly ScoreInfo Score;
        public GameplayEnvironment? CourseEnvironment { get; }
        public double? CourseStartHealth { get; }

        public ReplayPlayerLoader(Score score)
            : this(score, null, null)
        {
        }

        public ReplayPlayerLoader(Score score, GameplayEnvironment courseEnvironment, double courseStartHealth)
            : this(score, courseEnvironment, (double?)courseStartHealth)
        {
        }

        internal static ReplayPlayer CreateCourseReplayPlayer(Score score, GameplayEnvironment environment, double startHealth)
            => new ReplayPlayer(score, environment, startHealth);

        private ReplayPlayerLoader(Score score, GameplayEnvironment? courseEnvironment, double? courseStartHealth)
            : base(() => courseEnvironment != null
                ? CreateCourseReplayPlayer(score, courseEnvironment, courseStartHealth!.Value)
                : new ReplayPlayer(score))
        {
            if (score.Replay == null)
                throw new ArgumentException($"{nameof(score)} must have a non-null {nameof(score.Replay)}.", nameof(score));

            if ((courseEnvironment == null) != !courseStartHealth.HasValue)
                throw new ArgumentException("Course replay environment and starting health must be supplied together.");

            if (courseStartHealth.HasValue && (!double.IsFinite(courseStartHealth.Value) || courseStartHealth.Value is < 0 or > 1))
                throw new ArgumentOutOfRangeException(nameof(courseStartHealth));

            Score = score.ScoreInfo;
            CourseEnvironment = courseEnvironment;
            CourseStartHealth = courseStartHealth;
            WindowShouldBeActiveForGameplayStart = false;
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            // these will be reverted thanks to PlayerLoader's lease.
            Mods.Value = Score.Mods;
            Ruleset.Value = Score.Ruleset;

            base.OnEntering(e);
        }
    }
}
