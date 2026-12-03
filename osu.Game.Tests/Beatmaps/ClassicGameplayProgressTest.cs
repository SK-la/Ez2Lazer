// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Screens.Play.HUD;

namespace osu.Game.Tests.Beatmaps
{
    [TestFixture]
    public class ClassicGameplayProgressTest
    {
        [Test]
        public void TestOverflowingObjectRangeClampsToEmptyProgress()
        {
            double progress = SongProgress.CalculateClassicGameplayProgress(
                currentTime: -167714,
                firstHitTime: -2147481848,
                lastHitTime: 2147483647,
                gameplayStartTime: -167714);

            Assert.That(progress, Is.EqualTo(-2));
        }

        [Test]
        public void TestRegularObjectRangeProgress()
        {
            double progress = SongProgress.CalculateClassicGameplayProgress(
                currentTime: 1600,
                firstHitTime: 100,
                lastHitTime: 2350,
                gameplayStartTime: 0);

            Assert.That(progress, Is.EqualTo(1500f / 2250).Within(0.0001));
        }

        [Test]
        public void TestProgressIsBoundedAfterTheLastObject()
        {
            double progress = SongProgress.CalculateClassicGameplayProgress(
                currentTime: 3000,
                firstHitTime: 100,
                lastHitTime: 2000,
                gameplayStartTime: 0);

            Assert.That(progress, Is.EqualTo(1));
        }
    }
}
