// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Play;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class PlayerLoaderWorkingBeatmapPreserveTest
    {
        [Test]
        public void TestLibraryCacheInstanceIsRefetched()
        {
            var working = createWorking();

            Assert.That(PlayerLoader.ShouldPreserveWorkingBeatmap(working, working), Is.False);
        }

        [Test]
        public void TestCallerSuppliedWrapperIsPreserved()
        {
            var cached = createWorking();
            var wrapper = new TestWorkingBeatmap(cached.Beatmap);

            Assert.That(PlayerLoader.ShouldPreserveWorkingBeatmap(wrapper, cached), Is.True);
        }

        private static TestWorkingBeatmap createWorking()
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo = new BeatmapInfo
                {
                    Ruleset = new OsuRuleset().RulesetInfo,
                },
            };

            return new TestWorkingBeatmap(beatmap);
        }
    }
}
