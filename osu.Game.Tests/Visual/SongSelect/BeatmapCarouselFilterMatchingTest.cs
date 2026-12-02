// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.Graphics.Carousel;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Mods;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Select;
using osu.Game.Screens.Select.Filter;
using osu.Game.Tests.Database;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.SongSelect
{
    [TestFixture]
    public class BeatmapCarouselFilterMatchingTest : RealmTest
    {
        [Test]
        public async Task TestMatchingDoesNotReuseCallerOwnedList()
        {
            var inRange = createBeatmap(ssr: 1.0, starRating: 5.0);
            var outOfRange = createBeatmap(ssr: 9.0, starRating: 1.0);
            var input = new List<CarouselItem>
            {
                new CarouselItem(inRange),
                new CarouselItem(outOfRange),
            };

            var matcher = new BeatmapCarouselFilterMatching(
                () => criteriaFor(SortMode.Difficulty),
                (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()));

            var results = await matcher.Run(input, CancellationToken.None);

            Assert.That(results, Is.Not.SameAs(input));
            Assert.That(input, Has.Count.EqualTo(2));
            Assert.That(results.Select(item => item.Model), Is.EqualTo(new object[] { inRange }));
        }

        [Test]
        public async Task TestMatchingCompactsCarouselOwnedSnapshotInPlace()
        {
            var inRange = createBeatmap(ssr: 1.0, starRating: 5.0);
            var outOfRange = createBeatmap(ssr: 9.0, starRating: 1.0);
            var secondInRange = createBeatmap(ssr: 1.0, starRating: 6.0);
            var snapshot = new CarouselItemSnapshot(new[]
            {
                new CarouselItem(inRange),
                new CarouselItem(outOfRange),
                new CarouselItem(secondInRange),
            });

            var matcher = new BeatmapCarouselFilterMatching(
                () => criteriaFor(SortMode.Difficulty),
                (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()));

            var results = await matcher.Run(snapshot, CancellationToken.None);

            Assert.That(results, Is.SameAs(snapshot));
            Assert.That(results.Select(item => item.Model), Is.EqualTo(new object[] { inRange, secondInRange }));
            Assert.That(matcher.BeatmapItemsCount, Is.EqualTo(2));
        }

        [Test]
        public async Task TestUnfilteredMatchingSkipsAnalysisCallbacks()
        {
            var beatmaps = TestResources.CreateTestBeatmapSetInfo(2).Beatmaps;
            int callbackCount = 0;

            var matcher = new BeatmapCarouselFilterMatching(
                () => new FilterCriteria(),
                (_, _) =>
                {
                    callbackCount++;
                    return Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>());
                },
                (_, _) =>
                {
                    callbackCount++;
                    return Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>());
                },
                (_, _, _) =>
                {
                    callbackCount++;
                    return Task.FromResult<IReadOnlyDictionary<BeatmapInfo, string[]>>(new Dictionary<BeatmapInfo, string[]>());
                });

            var input = beatmaps.Select(beatmap => new CarouselItem(beatmap)).ToList();
            var results = await matcher.Run(input, CancellationToken.None);

            Assert.That(callbackCount, Is.Zero);
            Assert.That(results, Is.Not.SameAs(input));
            Assert.That(results, Is.EqualTo(input));
            Assert.That(matcher.BeatmapItemsCount, Is.EqualTo(beatmaps.Count));
        }

        [Test]
        public async Task TestMatchingCompactsCarouselOwnedSnapshotInPlace()
        {
            var inRange = createBeatmap(ssr: 1.0, starRating: 5.0);
            var outOfRange = createBeatmap(ssr: 9.0, starRating: 1.0);
            var secondInRange = createBeatmap(ssr: 1.0, starRating: 6.0);
            var snapshot = new CarouselItemSnapshot(new[]
            {
                new CarouselItem(inRange),
                new CarouselItem(outOfRange),
                new CarouselItem(secondInRange),
            });

            var matcher = new BeatmapCarouselFilterMatching(
                () => criteriaFor(SortMode.Difficulty),
                (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()));

            var results = await matcher.Run(snapshot, CancellationToken.None);

            Assert.That(results, Is.SameAs(snapshot));
            Assert.That(results.Select(item => item.Model), Is.EqualTo(new object[] { inRange, secondInRange }));
            Assert.That(matcher.BeatmapItemsCount, Is.EqualTo(2));
        }

        [Test]
        public async Task TestStarFilterUsesTheOfficialBaselineByDefault()
        {
            var inRange = createBeatmap(ssr: 1.0, starRating: 5.0);
            var outOfRange = createBeatmap(ssr: 9.0, starRating: 1.0);

            var results = await runMatching(
                criteriaFor(SortMode.Difficulty),
                [inRange, outOfRange]);

            Assert.That(results, Is.EquivalentTo(new[] { inRange }));
        }

        [Test]
        public async Task TestStarFilterUsesTheOperationsValueWhenProvided()
        {
            var inRange = createBeatmap(ssr: 1.0, starRating: 1.0);
            var outOfRange = createBeatmap(ssr: 9.0, starRating: 9.0);

            // A branch snapshot (or any other system-supplied set) overrides the stored baseline.
            var results = await runMatching(
                criteriaFor(SortMode.Difficulty),
                [inRange, outOfRange],
                beatmaps => beatmaps.ToDictionary(b => b, b => b.Equals(inRange) ? 5.0 : 1.0));

            Assert.That(results, Is.EquivalentTo(new[] { inRange }));
        }

        [Test]
        public async Task TestPpFilterUsesTheOperationsValueWhenProvided()
        {
            var inRange = createBeatmap(ssr: 1.0, starRating: 5.0);
            var outOfRange = createBeatmap(ssr: 1.0, starRating: 5.0);

            var criteria = new FilterCriteria
            {
                Sort = SortMode.PP,
                Pp = new FilterCriteria.OptionalRange<double> { Min = 100, Max = 200, IsLowerInclusive = true, IsUpperInclusive = true },
            };

            var matcher = new BeatmapCarouselFilterMatching(
                () => criteria,
                (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                (items, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(
                    items.ToDictionary(b => b, b => b.Equals(inRange) ? 150.0 : 50.0)));

            var results = await matcher.Run(new[] { inRange, outOfRange }.Select(b => new CarouselItem(b)), CancellationToken.None);

            Assert.That(results.Select(i => (BeatmapInfo)i.Model), Is.EquivalentTo(new[] { inRange }));
        }

        [Test]
        public async Task TestSkillTagFilterMatchesExactIdsOnly()
        {
            var jackOnly = createBeatmap(ssr: 1.0, starRating: 5.0);
            var chordjack = createBeatmap(ssr: 1.0, starRating: 5.0);
            var both = createBeatmap(ssr: 1.0, starRating: 5.0);

            var criteria = new FilterCriteria
            {
                SkillTags =
                {
                    new FilterCriteria.OptionalTextFilter { SearchTerm = "jack" },
                },
            };

            var tags = new Dictionary<BeatmapInfo, string[]>
            {
                [jackOnly] = ["jack"],
                [chordjack] = ["chordjack"],
                [both] = ["jack", "chordjack"],
            };

            var matcher = new BeatmapCarouselFilterMatching(
                () => criteria,
                (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                (items, _, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, string[]>>(
                    items.ToDictionary(b => b, b => tags.TryGetValue(b, out string[]? t) ? t : [])));

            var results = await matcher.Run(new[] { jackOnly, chordjack, both }.Select(b => new CarouselItem(b)), CancellationToken.None);

            Assert.That(results.Select(i => (BeatmapInfo)i.Model), Is.EquivalentTo(new[] { jackOnly, both }));
        }

        [Test]
        public void TestSkillTagFilterUsesRealmAxesInsteadOfLiveAnalysisOrSelectedReadout()
        {
            Ez2ConfigManager config = GlobalConfigStore.EzConfig;
            GlobalConfigStore.EzConfig = config;
            string previousSelection = config.Get<string>(Ez2Setting.AnalysisSystemSelection);

            try
            {
                var mania = new ManiaRuleset().RulesetInfo;
                EzReadoutSelection.Store(mania.OnlineID, EzRulesetReadout.OFFICIAL);
                string expectedHash = string.Empty;
                IReadOnlyList<BeatmapInfo>? matchedBeatmaps = null;

                RunTestWithRealm((realm, storage) =>
                {
                    var beatmaps = TestResources.CreateTestBeatmapSetInfo(2, [mania]).Beatmaps;
                    var realmMatch = beatmaps[0];
                    var liveOnlyMatch = beatmaps[1];
                    expectedHash = realmMatch.Hash;

                    var store = new EzChartSkillStore(realm);
                    var provider = new EzSkillProvider(store, new EzPlayerSkillStore(storage));
                    var liveCache = new EzAnalysisLiveCache();
                    var cache = new EzAnalysisCache(liveCache, provider);
                    Mod[] activeMods = [new ManiaModMirror()];
                    int activeSignature = EzAnalysisLookupCache.ComputeModsSignature(activeMods);
                    string bracketId = EzKeyPatternAxis.Bracket.ToMetaId();

                    IReadOnlyDictionary<string, double> axesWithBracket(double value)
                        => EzKeyPatternAxisExtensions.RadarAxisIds.ToDictionary(
                            axisId => axisId,
                            axisId => axisId == bracketId ? value : 0,
                            StringComparer.Ordinal);

                    store.WriteBeatmapSystemSkills(realmMatch.Hash, EzAnalysisSystem.KeyPattern, axesWithBracket(9.1), rulesetOnlineId: mania.OnlineID);
                    store.WriteBeatmapSystemSkills(liveOnlyMatch.Hash, EzAnalysisSystem.KeyPattern, axesWithBracket(0), rulesetOnlineId: mania.OnlineID);

                    foreach (var (beatmap, bracket) in new[] { (realmMatch, 0d), (liveOnlyMatch, 9.1d) })
                    {
                        liveCache.Set(new EzAnalysisLiveCache.AnalysisKey(beatmap.Hash, mania.OnlineID, activeSignature), new EzAnalysisResult(
                            new KpsSummary(0, 0, Array.Empty<double>()),
                            axes: new Dictionary<EzAnalysisSystem, IReadOnlyDictionary<string, double>>
                            {
                                [EzAnalysisSystem.KeyPattern] = axesWithBracket(bracket),
                            }));
                    }

                    try
                    {
                        var criteria = new FilterCriteria { SkillTagRadarMode = EzRadarDisplayMode.KeyPattern };
                        FilterQueryParser.ApplyQueries(criteria, "skill:bracket");
                        var storedTags = cache.GetProminentSkillTagsForBeatmaps(beatmaps, CancellationToken.None, criteria.SkillTagRadarMode);
                        var matcher = new BeatmapCarouselFilterMatching(
                            () => criteria,
                            (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                            (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                            (_, _, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, string[]>>(storedTags));

                        matchedBeatmaps = matcher.Run(beatmaps.Select(static beatmap => new CarouselItem(beatmap)), CancellationToken.None)
                                                 .GetAwaiter()
                                                 .GetResult()
                                                 .Select(static item => (BeatmapInfo)item.Model)
                                                 .ToArray();
                    }
                    finally
                    {
                        cache.Dispose();
                    }
                });

                Assert.That(matchedBeatmaps?.Select(static beatmap => beatmap.Hash), Is.EqualTo(new[] { expectedHash }));
            }
            finally
            {
                config.SetValue(Ez2Setting.AnalysisSystemSelection, previousSelection);
            }
        }

        [Test]
        public void TestSkillTagFilterResolvesChartModePerBeatmapRuleset()
        {
            var maniaRuleset = new ManiaRuleset().RulesetInfo;
            var osuRuleset = new OsuRuleset().RulesetInfo;
            var maniaBeatmap = TestResources.CreateTestBeatmapSetInfo(1, [maniaRuleset]).Beatmaps.Single();
            var osuBeatmap = TestResources.CreateTestBeatmapSetInfo(1, [osuRuleset]).Beatmaps.Single();
            const string osu_only_tag = "jump_aim";

            string expectedHash = osuBeatmap.Hash;
            IReadOnlyList<BeatmapInfo>? matchedBeatmaps = null;

            RunTestWithRealm((realm, storage) =>
            {
                var store = new EzChartSkillStore(realm);
                var provider = new EzSkillProvider(store, new EzPlayerSkillStore(storage));
                var cache = new EzAnalysisCache(new EzAnalysisLiveCache(), provider);
                var pppAxes = EzSkillTagUtil.AxisIds(EzAnalysisSystem.PPP, osuRuleset.OnlineID)
                                            .ToDictionary(axis => axis, axis => axis == osu_only_tag ? 9.1 : 0, StringComparer.Ordinal);

                store.WriteBeatmapSystemSkills(osuBeatmap.Hash, EzAnalysisSystem.PPP, pppAxes, rulesetOnlineId: osuRuleset.OnlineID);

                try
                {
                    var criteria = new FilterCriteria { SkillTagRadarMode = EzRadarDisplayMode.MSDSkillDual };
                    FilterQueryParser.ApplyQueries(criteria, $"skill:{osu_only_tag}");
                    var storedTags = cache.GetProminentSkillTagsForBeatmaps([maniaBeatmap, osuBeatmap], CancellationToken.None, criteria.SkillTagRadarMode);
                    var matcher = new BeatmapCarouselFilterMatching(
                        () => criteria,
                        (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                        (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()),
                        (_, _, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, string[]>>(storedTags));

                    matchedBeatmaps = matcher.Run([new CarouselItem(maniaBeatmap), new CarouselItem(osuBeatmap)], CancellationToken.None)
                                             .GetAwaiter()
                                             .GetResult()
                                             .Select(static item => (BeatmapInfo)item.Model)
                                             .ToArray();
                }
                finally
                {
                    cache.Dispose();
                }
            });

            Assert.That(matchedBeatmaps?.Select(static beatmap => beatmap.Hash), Is.EqualTo(new[] { expectedHash }));
        }

        [Test]
        public void TestSkillTagFilterFallsBackToSelectedReadoutForNonSkillRadarMode()
        {
            var maniaRuleset = new ManiaRuleset().RulesetInfo;
            var beatmap = TestResources.CreateTestBeatmapSetInfo(1, [maniaRuleset]).Beatmaps.Single();
            EzAnalysisSystem readoutSystem = EzRulesetReadout.Selected(maniaRuleset.OnlineID)!.Value.SkillAxisSystem;
            var axisIds = EzSkillTagUtil.AxisIds(readoutSystem, maniaRuleset.OnlineID);
            Assert.That(axisIds, Is.Not.Empty);

            string expectedTag = axisIds[0];
            IReadOnlyDictionary<BeatmapInfo, string[]>? tags = null;

            RunTestWithRealm((realm, storage) =>
            {
                var store = new EzChartSkillStore(realm);
                var provider = new EzSkillProvider(store, new EzPlayerSkillStore(storage));
                var cache = new EzAnalysisCache(new EzAnalysisLiveCache(), provider);
                var axes = axisIds.ToDictionary(axis => axis, axis => axis == expectedTag ? 9.1 : 0, StringComparer.Ordinal);
                store.WriteBeatmapSystemSkills(beatmap.Hash, readoutSystem, axes, rulesetOnlineId: maniaRuleset.OnlineID);

                try
                {
                    tags = cache.GetProminentSkillTagsForBeatmaps([beatmap], CancellationToken.None, EzRadarDisplayMode.Metadate);
                }
                finally
                {
                    cache.Dispose();
                }
            });

            Assert.That(tags, Does.ContainKey(beatmap));
            Assert.That(tags![beatmap], Does.Contain(expectedTag));
        }

        [Test]
        public void TestSkillTagExcludeRejectsExactId()
        {
            var jack = createBeatmap(ssr: 1.0, starRating: 5.0);
            var criteria = new FilterCriteria
            {
                SkillTags =
                {
                    new FilterCriteria.OptionalTextFilter { SearchTerm = "jack", ExcludeTerm = true },
                },
            };

            Assert.That(BeatmapCarouselFilterMatching.CheckCriteriaMatch(jack, criteria, starDifficultyForFilter: 5, skillTags: ["jack"]), Is.False);
            Assert.That(BeatmapCarouselFilterMatching.CheckCriteriaMatch(jack, criteria, starDifficultyForFilter: 5, skillTags: ["chordjack"]), Is.True);
        }

        private static FilterCriteria criteriaFor(SortMode sort) => new FilterCriteria
        {
            Sort = sort,
            StarDifficulty = new FilterCriteria.OptionalRange<double> { Min = 4, Max = 6, IsLowerInclusive = true, IsUpperInclusive = true },
        };

        private static BeatmapInfo createBeatmap(double ssr, double starRating)
        {
            var set = TestResources.CreateTestBeatmapSetInfo(1);
            var beatmap = set.Beatmaps[0];
            beatmap.EzRatingData.SunnySR = ssr;
            beatmap.StarRating = starRating;
            return beatmap;
        }

        private static async Task<IEnumerable<BeatmapInfo>> runMatching(
            FilterCriteria criteria,
            IReadOnlyList<BeatmapInfo> beatmaps,
            Func<IEnumerable<BeatmapInfo>, IReadOnlyDictionary<BeatmapInfo, double>>? difficultyValueProvider = null)
        {
            var matcher = new BeatmapCarouselFilterMatching(
                () => criteria,
                (items, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(difficultyValueProvider?.Invoke(items) ?? new Dictionary<BeatmapInfo, double>()),
                (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()));

            var results = await matcher.Run(beatmaps.Select(b => new CarouselItem(b)), CancellationToken.None);
            return results.Select(i => (BeatmapInfo)i.Model);
        }
    }
}
