// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.Rulesets.Mania.EzMania.Mods.CommunityMod;
using osu.Game.Rulesets.Mania.Mods;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseModValidatorTest
    {
        [Test]
        public void NoFailIsDisabled()
        {
            var mod = new ManiaModNoFail();

            Assert.That(CourseModValidator.IsDisabled(mod), Is.True);
            Assert.That(CourseModValidator.FindDisabled(new[] { mod }), Is.EqualTo(mod));
        }

        [Test]
        public void EasyWithExtraLivesIsDisabled()
        {
            // Mania 的 EZ 即 ModEasyWithExtraLives 实现。
            var mod = new ManiaModEasy();

            Assert.That(CourseModValidator.IsDisabled(mod), Is.True);
        }

        [Test]
        public void AutoplayIsDisabled()
        {
            Assert.That(CourseModValidator.IsDisabled(new ManiaModAutoplay()), Is.True);
        }

        [Test]
        public void CinemaIsDisabled()
        {
            // ModCinema 的基类即 ModAutoplay，经基类判定覆盖。
            Assert.That(CourseModValidator.IsDisabled(new ManiaModCinema()), Is.True);
        }

        [Test]
        public void RelaxIsDisabled()
        {
            // Mania 无 RX 实例，用 std 的具体子类直接验证判定分支。
            var mod = new OsuModRelax();

            Assert.That(CourseModValidator.IsDisabled(mod), Is.True);
        }

        [Test]
        public void ManiaO2HealthIsDisabledByTypeName()
        {
#pragma warning disable CS0618
            var mod = new ManiaModO2Health();
#pragma warning restore CS0618

            Assert.That(CourseModValidator.IsDisabled(mod), Is.True);
        }

        [Test]
        public void RegularModsAreAllowed()
        {
            var mods = new Mod[] { new ManiaModDoubleTime(), new ManiaModHardRock() };

            Assert.That(CourseModValidator.FindDisabled(mods), Is.Null);
        }

        [Test]
        public void FindDisabledReturnsFirstOffender()
        {
            var allowed = new ManiaModDoubleTime();
            var offending = new ManiaModNoFail();

            Assert.That(CourseModValidator.FindDisabled(new Mod[] { allowed, offending }), Is.EqualTo(offending));
        }
    }
}
