// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Play.HUD;

namespace osu.Game.Tests.Visual.Gameplay
{
    public partial class TestSceneHealthDisplayInitialFill : OsuTestScene
    {
        [Cached(typeof(HealthProcessor))]
        private HealthProcessor healthProcessor = new DrainingHealthProcessor(0);

        private TestHealthDisplay healthDisplay = null!;

        [Test]
        public void TestFullHealthPlaysInitialFillAnimation()
        {
            createDisplay(1);

            AddUntilStep("initial fill animation started", () => healthDisplay.InitialFillAnimationPlaying);
            AddAssert("current is still filling from zero", () => healthDisplay.Current.Value < 1);
        }

        [Test]
        public void TestResidualHealthAlignsCurrentImmediately()
        {
            createDisplay(0.6);

            AddAssert("initial fill animation skipped", () => !healthDisplay.InitialFillAnimationPlaying);
            AddAssert("current aligned to current health", () => healthDisplay.Current.Value == 0.6);
        }

        private void createDisplay(double health)
        {
            AddStep($"set initial health to {health} and create display", () =>
            {
                healthProcessor.Health.Value = health;
                healthDisplay = new TestHealthDisplay();
                Children = new Drawable[] { healthDisplay };
            });
            AddUntilStep("display loaded", () => healthDisplay.IsLoaded);
        }

        private partial class TestHealthDisplay : HealthDisplay
        {
            public bool InitialFillAnimationPlaying => InitialAnimationPlaying;
        }
    }
}
