// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Game.EzOsuGame.HUD;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Tests.Gameplay;

namespace osu.Game.Tests.Visual.EzOsuGame
{
    public partial class TestSceneEzHUDScoreRaceLeaderboard : OsuTestScene
    {
        [Cached]
        private readonly GameplayState gameplayState = TestGameplayState.Create(new OsuRuleset());

        [Cached(typeof(IGameplayClock))]
        [Cached(typeof(GameplayClockContainer))]
        private readonly GameplayClockContainer gameplayClock = new GameplayClockContainer(new osu.Framework.Audio.Track.TrackVirtual(60000), false, false);

        [Cached(typeof(IGameplayLeaderboardProvider))]
        private readonly EmptyGameplayLeaderboardProvider leaderboardProvider = new EmptyGameplayLeaderboardProvider();

        private EzHUDScoreRaceLeaderboard leaderboard = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            // HUD 直接挂在测试场景下（不在 GameplayClockContainer 子树内），模拟 Ez 布局层挂载方式，
            // 验证时钟通过 DI 解析而不是仅依赖父链查找。
            Child = leaderboard = new EzHUDScoreRaceLeaderboard
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            };
        }

        [Test]
        public void TestClockResolvedFromDependencies()
        {
            AddUntilStep("leaderboard loaded", () => leaderboard.IsLoaded);
            AddUntilStep("clock resolved", () => leaderboard.GameplayClockContainer == gameplayClock);
        }
    }
}
