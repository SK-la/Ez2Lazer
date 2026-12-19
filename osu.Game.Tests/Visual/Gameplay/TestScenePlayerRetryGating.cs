// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Play;

namespace osu.Game.Tests.Visual.Gameplay
{
    public partial class TestScenePlayerRetryGating : PlayerTestScene
    {
        protected override bool HasCustomSteps => true;

        protected override Ruleset CreatePlayerRuleset() => new OsuRuleset();

        private bool disableRestart;

        protected override TestPlayer CreatePlayer(Ruleset ruleset) => new GatingTestPlayer(!disableRestart);

        private GatingTestPlayer gatingPlayer => (GatingTestPlayer)Player;

        [Test]
        public void TestRetryBoundWhenAllowRestartEnabled()
        {
            disableRestart = false;
            CreateTest();

            AddAssert("pause overlay binds retry", () => gatingPlayer.PauseOverlayExposed.OnRetry != null);
            AddAssert("fail overlay binds retry", () => gatingPlayer.FailOverlayExposed.OnRetry != null);
            AddAssert("pause overlay shows retry button", () => gatingPlayer.PauseOverlayExposed.Buttons.Count == 3);
            AddAssert("fail overlay shows retry button", () => gatingPlayer.FailOverlayExposed.Buttons.Count == 2);
        }

        [Test]
        public void TestRetryGatedWhenAllowRestartDisabled()
        {
            disableRestart = true;
            CreateTest();

            AddAssert("pause overlay unbinds retry", () => gatingPlayer.PauseOverlayExposed.OnRetry == null);
            AddAssert("fail overlay unbinds retry", () => gatingPlayer.FailOverlayExposed.OnRetry == null);
            AddAssert("pause overlay hides retry button", () => gatingPlayer.PauseOverlayExposed.Buttons.Count == 2);
            AddAssert("fail overlay hides retry button", () => gatingPlayer.FailOverlayExposed.Buttons.Count == 1);
        }

        private partial class GatingTestPlayer : TestPlayer
        {
            // 仅供测试把 Player 的 protected 覆盖层公开出来；与基类成员不同名，无需 new。
            public PauseOverlay PauseOverlayExposed => base.PauseOverlay;

            public FailOverlay FailOverlayExposed => base.FailOverlay;

            public GatingTestPlayer(bool allowRestart)
                : base(false, false)
            {
                if (!allowRestart)
                    Configuration.AllowRestart = false;
            }
        }
    }
}
