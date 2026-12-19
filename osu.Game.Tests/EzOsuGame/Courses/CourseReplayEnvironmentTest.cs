// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Replays;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseReplayEnvironmentTest
    {
        [Test]
        public void PresentScorePassesStoredEnvironmentAndStartHealth()
        {
            var environment = new GameplayEnvironment
            {
                JudgeMode = EzEnumJudgeMode.IIDX_HD,
                HealthMode = EzEnumHealthMode.IIDX_HD,
                JudgePrecedence = EzEnumJudgePrecedence.Combo,
                OffsetPlusMania = 0.3,
                OffsetPlusNonMania = -0.2,
                BmsPoorHitResultEnable = true,
                ApplyInputOffsetViaReplayFrameShift = true,
                DanHealthMode = true,
            };
            var score = createReplayScore();

            Assert.That(OsuGame.CanPlayCourseReplay(score, environment, 0.37), Is.True);

            ReplayPlayerLoader loader = OsuGame.CreateCourseReplayLoader(score, environment, 0.37);
            Assert.That(loader.CourseEnvironment, Is.EqualTo(environment));
            Assert.That(loader.CourseStartHealth, Is.EqualTo(0.37));

            ReplayPlayer player = ReplayPlayerLoader.CreateCourseReplayPlayer(score, loader.CourseEnvironment!, loader.CourseStartHealth!.Value);
            Assert.That(player.CourseEnvironment, Is.EqualTo(environment));
            Assert.That(player.CourseStartHealth, Is.EqualTo(0.37));

            var health = new DrainingHealthProcessor(0);
            ReplayPlayer.ApplyCourseStartHealth(health, player.CourseStartHealth);
            Assert.That(health.Health.Value, Is.EqualTo(0.37).Within(1e-9));
        }

        [Test]
        public void MissingReplayOrEnvironmentDisablesPlayback()
        {
            var environment = new GameplayEnvironment { JudgeMode = EzEnumJudgeMode.IIDX_HD };
            var replayScore = createReplayScore();
            var emptyReplayScore = new Score { ScoreInfo = new ScoreInfo(), Replay = new Replay() };

            Assert.That(OsuGame.CanPlayCourseReplay(replayScore, null, 0.5), Is.False);
            Assert.That(OsuGame.CanPlayCourseReplay(replayScore, environment, null), Is.False);
            Assert.That(OsuGame.CanPlayCourseReplay(emptyReplayScore, environment, 0.5), Is.False);
            Assert.That(OsuGame.CanPlayCourseReplay(replayScore, environment, double.NaN), Is.False);
            Assert.That(OsuGame.CanPlayCourseReplay(replayScore, environment, 1.1), Is.False);
            Assert.Throws<System.ArgumentException>(() => OsuGame.CreateCourseReplayLoader(emptyReplayScore, environment, 0.5));
        }

        private static Score createReplayScore() => new Score
        {
            ScoreInfo = new ScoreInfo(),
            Replay = new Replay
            {
                Frames = { new ReplayFrame(0) },
            },
        };
    }
}
