// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Screens.Play;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzPlayerLoaderStartGateReleaseTest
    {
        [Test]
        public void TestNormalFinishStillWaitsForReadySkin()
        {
            Assert.That(EzPlayerLoaderStartGate.CanStartAfterWarmUp(true, false, false), Is.False);
            Assert.That(EzPlayerLoaderStartGate.CanStartAfterWarmUp(true, false, true), Is.True);
        }

        [Test]
        public void TestAnyEarlyReleaseUnblocksEvenIfSkinIsNotReady()
        {
            Assert.That(EzPlayerLoaderStartGate.CanStartAfterWarmUp(true, true, false), Is.True);
        }

        [Test]
        public void TestUnfinishedWarmUpNeverStarts()
        {
            Assert.That(EzPlayerLoaderStartGate.CanStartAfterWarmUp(false, true, true), Is.False);
        }

        [Test]
        public void TestCannotStartBeforeDependenciesAreLoaded()
        {
            using var gate = new EzPlayerLoaderStartGate();

            Assert.That(gate.CanStartPlayer, Is.False);
        }
    }
}
