// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.Graphics.Carousel;
using osu.Game.Rulesets.Mania;
using osu.Game.Screens.Select;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.SongSelect
{
    [TestFixture]
    public partial class TestSceneBeatmapCarouselFilterSkillTags : OsuGameTestScene
    {
        private Task<List<CarouselItem>>? matchingTask;
        private BeatmapInfo? expectedBeatmap;

        [Test]
        public void TestSkillAxisAvailabilityMatchesRadarModeAndRuleset()
        {
            AddStep("check skill-axis availability", () =>
            {
                int osu = EzLocalProfileConstants.OSU_RULESET_ID;
                int catchRuleset = EzLocalProfileConstants.CATCH_RULESET_ID;
                int mania = EzLocalProfileConstants.MANIA_RULESET_ID;

                Assert.That(FilterControl.HasSkillAxisItems(mania, EzRadarDisplayMode.KeyPattern), Is.True);
                Assert.That(FilterControl.HasSkillAxisItems(osu, EzRadarDisplayMode.KeyPattern), Is.False);
                Assert.That(FilterControl.HasSkillAxisItems(mania, EzRadarDisplayMode.MSDSkillDual), Is.True);
                Assert.That(FilterControl.HasSkillAxisItems(osu, EzRadarDisplayMode.MSDSkillDual), Is.True);
                Assert.That(FilterControl.HasSkillAxisItems(catchRuleset, EzRadarDisplayMode.PPPSkillChart), Is.True);
                Assert.That(FilterControl.HasSkillAxisItems(mania, EzRadarDisplayMode.Metadate), Is.False);
                Assert.That(FilterControl.HasSkillAxisItems(-1, EzRadarDisplayMode.PPPSkillDual), Is.False);
            });
        }

        [Test]
        public void TestSkillTagFilterPassesCriteriaRadarModeToResolver()
        {
            EzRadarDisplayMode? resolvedRadarMode = null;

            AddStep("prepare skill-tag matching", () =>
            {
                var mania = new ManiaRuleset().RulesetInfo;
                var beatmaps = TestResources.CreateTestBeatmapSetInfo(2, [mania]).Beatmaps;
                expectedBeatmap = beatmaps[0];
                var criteria = new FilterCriteria { SkillTagRadarMode = EzRadarDisplayMode.KeyPattern };
                FilterQueryParser.ApplyQueries(criteria, "skill:stream");

                var matcher = new BeatmapCarouselFilterMatching(
                    () => criteria,
                    (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                    (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                    (items, filterCriteria, token) =>
                    {
                        resolvedRadarMode = filterCriteria.SkillTagRadarMode;
                        token.ThrowIfCancellationRequested();

                        IReadOnlyDictionary<BeatmapInfo, string[]> tags = items.ToDictionary(
                            beatmap => beatmap,
                            beatmap => beatmap.Equals(expectedBeatmap) ? new[] { "stream" } : new[] { "jack" });

                        return Task.FromResult(tags);
                    });

                matchingTask = matcher.Run(beatmaps.Select(static beatmap => new CarouselItem(beatmap)), CancellationToken.None);
            });

            AddUntilStep("wait for matching", () => matchingTask?.IsCompleted == true);
            AddAssert("criteria radar mode reaches the tag resolver", () => resolvedRadarMode == EzRadarDisplayMode.KeyPattern);
            AddAssert("only exact matching skill tags pass", () =>
                    matchingTask!.GetAwaiter().GetResult().Select(static item => item.Model).ToArray(),
                () => Is.EqualTo(new object[] { expectedBeatmap! }));
        }
    }
}
