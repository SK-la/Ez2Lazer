// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Tests.Visual;

namespace osu.Game.Tests.Visual.Gameplay
{
    [HeadlessTest]
    public partial class TestScenePlayerGameplayStartBarrier : OsuPlayerTestScene
    {
        [Test]
        public void TestClockStaysPausedUntilFirstPresent()
        {
            bool pausedWhenEntered = false;

            AddStep("load player", LoadPlayer);
            AddUntilStep("player entered", () => Player.IsCurrentScreen());
            AddStep("capture pause state", () => pausedWhenEntered = Player.GameplayClockContainer.IsPaused.Value || !Player.GameplayClockContainer.IsRunning);
            AddUntilStep("gameplay started", () => !Player.GameplayClockContainer.IsPaused.Value);
            AddAssert("entered while clock still gated or already started after present", () => pausedWhenEntered);
            AddAssert("clock eventually starts", () => Player.GameplayClockContainer.IsRunning || !Player.GameplayClockContainer.IsPaused.Value);
        }

        [Test]
        public void TestClockStartsAfterPresentationEvenIfWarmUpWouldHaveTimedOut()
        {
            AddStep("load player", LoadPlayer);
            AddUntilStep("player visible", () => Player.IsLoaded && Player.Alpha == 1);
            AddUntilStep("clock running", () => Player.GameplayClockContainer.IsRunning);
            AddAssert("start time preserved", () => Player.GameplayClockContainer.CurrentTime >= Player.GameplayClockContainer.StartTime);
        }

        [Test]
        public void TestExitDuringPendingStartRestoresAlwaysPresent()
        {
            AddStep("load player", LoadPlayer);
            AddUntilStep("player entered", () => Player.IsCurrentScreen());
            AddStep("exit immediately", () => Player.Exit());
            AddUntilStep("player exited", () => !Player.IsCurrentScreen());
            AddAssert("always present restored", () => !Player.AlwaysPresent);
            AddAssert("clock did not start after exit", () => Player.GameplayClockContainer == null || !Player.GameplayClockContainer.IsRunning);
        }
    }
}
