// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.Osu.Mods;

namespace osu.Game.Rulesets.Osu.Tests
{
    [TestFixture]
    public class AspireGameplayProgressTest
    {
        [Test]
        public void TestOverflowingObjectRangeClampsToEmptyProgress()
        {
            float progress = AspireGameplayProgress.Calculate(
                currentTime: -167714,
                firstHitTime: -2147481848,
                lastHitTime: 2147483647,
                gameplayStartTime: -167714);

            Assert.That(progress, Is.EqualTo(-2));
        }

        [Test]
        public void TestRegularObjectRangeProgress()
        {
            float progress = AspireGameplayProgress.Calculate(
                currentTime: 1600,
                firstHitTime: 100,
                lastHitTime: 2350,
                gameplayStartTime: 0);

            Assert.That(progress, Is.EqualTo(1500f / 2250).Within(0.0001));
        }

        [Test]
        public void TestProgressIsBoundedAfterTheLastObject()
        {
            float progress = AspireGameplayProgress.Calculate(
                currentTime: 3000,
                firstHitTime: 100,
                lastHitTime: 2000,
                gameplayStartTime: 0);

            Assert.That(progress, Is.EqualTo(1));
        }

        [TestCase(-100, 5000, 0)]
        [TestCase(2500, 5000, 2500)]
        [TestCase(6000, 5000, 5000)]
        public void TestSeekTimeStaysInsideTheAudioTrack(double requestedTime, double trackLength, double expected)
        {
            Assert.That(AspireGameplayProgress.ClampSeekTime(requestedTime, trackLength), Is.EqualTo(expected));
        }
    }
}
