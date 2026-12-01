// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Graphics.Carousel;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Mods;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens.Select;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.SongSelect
{
    [TestFixture]
    public partial class TestSceneBeatmapCarouselFilterSkillTags : OsuGameTestScene
    {
        private EzAnalysisCache? analysisCache;
        private EzAnalysisLiveCache? liveCache;
        private string? previousSelection;
        private Task<List<CarouselItem>>? matchingTask;
        private BeatmapInfo? expectedBeatmap;

        [Resolved]
        private Ez2ConfigManager config { get; set; } = null!;

        [Test]
        public void TestSkillTagFilterUsesOnlyTagsShownForTheActiveMods()
        {
            AddStep("prepare active-mod analysis", () =>
            {
                previousSelection = config.Get<string>(Ez2Setting.AnalysisSystemSelection);
                var mania = new ManiaRuleset().RulesetInfo;
                EzReadoutSelection.Store(mania.OnlineID, EzRulesetReadout.OFFICIAL);

                var beatmaps = TestResources.CreateTestBeatmapSetInfo(2, [mania]).Beatmaps;
                expectedBeatmap = beatmaps[0];
                Mod[] activeMods = [new ManiaModKey3()];
                liveCache = new EzAnalysisLiveCache();
                analysisCache = new EzAnalysisCache(liveCache);

                var dependencies = new DependencyContainer(Game.Dependencies);
                dependencies.Inject(analysisCache);

                int activeSignature = EzAnalysisLookupCache.ComputeModsSignature(activeMods);
                int noModSignature = EzAnalysisLookupCache.ComputeModsSignature(null);
                Assert.That(activeSignature, Is.Not.EqualTo(noModSignature));

                void seed(BeatmapInfo beatmap, int signature, double stream, double jack)
                {
                    liveCache.Set(new EzAnalysisLiveCache.AnalysisKey(beatmap.Hash, mania.OnlineID, signature), new EzAnalysisResult(
                        new KpsSummary(0, 0, Array.Empty<double>()),
                        axes: new Dictionary<EzAnalysisSystem, IReadOnlyDictionary<string, double>>
                        {
                            [EzAnalysisSystem.Mina] = new Dictionary<string, double>
                            {
                                ["stream"] = stream,
                                ["jack"] = jack,
                                ["tech"] = 7.6,
                            },
                        }));
                }

                seed(beatmaps[0], activeSignature, 9.1, 8.3);
                seed(beatmaps[1], activeSignature, 8.3, 9.1);
                seed(beatmaps[1], noModSignature, 9.1, 8.3);

                var criteria = new FilterCriteria();
                FilterQueryParser.ApplyQueries(criteria, "skill:stream");
                var matcher = new BeatmapCarouselFilterMatching(
                    () => criteria,
                    (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                    (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                    (items, token) => Task.FromResult(analysisCache.GetProminentSkillTagsForBeatmaps(items, activeMods, token)));

                matchingTask = matcher.Run(beatmaps.Select(static beatmap => new CarouselItem(beatmap)), CancellationToken.None);
            });

            AddUntilStep("wait for matching", () => matchingTask?.IsCompleted == true);
            AddAssert("only active-mod skill tags match", () =>
                    matchingTask!.GetAwaiter().GetResult().Select(static item => item.Model).ToArray(),
                () => Is.EqualTo(new object[] { expectedBeatmap! }));
        }

        [TearDown]
        public void RestoreConfigAndDisposeAnalysisCache()
        {
            if (previousSelection != null)
                config.SetValue(Ez2Setting.AnalysisSystemSelection, previousSelection);

            analysisCache?.Dispose();
            analysisCache = null;
            liveCache = null;
            matchingTask = null;
        }
    }
}
