// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Carousel;
using osu.Game.Overlays;
using osu.Game.Screens.Select;
using osu.Game.Screens.Select.Filter;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.SongSelect
{
    [TestFixture]
    public partial class BeatmapCarouselFilterSortingTest
    {
        [Test]
        public async Task TestSorting()
        {
            List<BeatmapSetInfo> beatmapSets = new List<BeatmapSetInfo>();

            const string zzz_lowercase = "zzzzz";
            const string zzz_uppercase = "ZZZZZ";
            const int diff_count = 5;

            for (int i = 0; i < 20; i++)
            {
                var set = TestResources.CreateTestBeatmapSetInfo(diff_count);

                if (i == 4)
                    set.Beatmaps.ForEach(b => b.Metadata.Artist = zzz_uppercase);

                if (i == 8)
                    set.Beatmaps.ForEach(b => b.Metadata.Artist = zzz_lowercase);

                if (i == 12)
                    set.Beatmaps.ForEach(b => b.Metadata.Author.Username = zzz_uppercase);

                if (i == 16)
                    set.Beatmaps.ForEach(b => b.Metadata.Author.Username = zzz_lowercase);

                beatmapSets.Add(set);
            }

            var results = await runSorting(SortMode.Author, beatmapSets);

            Assert.That(results.Last().Metadata.Author.Username, Is.EqualTo(zzz_uppercase));
            Assert.That(results.SkipLast(diff_count).Last().Metadata.Author.Username, Is.EqualTo(zzz_lowercase));

            results = await runSorting(SortMode.Artist, beatmapSets);

            Assert.That(results.Last().Metadata.Artist, Is.EqualTo(zzz_uppercase));
            Assert.That(results.SkipLast(diff_count).Last().Metadata.Artist, Is.EqualTo(zzz_lowercase));
        }

        [TestCase(SortDirection.Ascending)]
        [TestCase(SortDirection.Descending)]
        public async Task TestSortingDateAddedHonoursDirection(SortDirection direction)
        {
            var beatmapSets = new List<BeatmapSetInfo>();

            for (int i = 1; i <= 5; i++)
                addBeatmapSet(set => set.DateAdded = DateTimeOffset.FromUnixTimeSeconds(i), beatmapSets, out _);

            var results = await runSorting(SortMode.DateAdded, beatmapSets, direction: direction);
            var dates = results.Select(beatmap => beatmap.BeatmapSet!.DateAdded);

            Assert.That(dates, direction == SortDirection.Ascending ? Is.Ordered.Descending : Is.Ordered.Ascending);
        }

        [TestCase(SortDirection.Ascending)]
        [TestCase(SortDirection.Descending)]
        public async Task TestSortingPpKeepsMissingValuesAtEnd(SortDirection direction)
        {
            var beatmapSets = new List<BeatmapSetInfo>();
            addBeatmapSet(_ => { }, beatmapSets, out var low);
            addBeatmapSet(_ => { }, beatmapSets, out var high);
            addBeatmapSet(_ => { }, beatmapSets, out var missing);

            var ppValues = new Dictionary<BeatmapInfo, double>
            {
                [low.Beatmaps[0]] = 100,
                [high.Beatmaps[0]] = 900,
            };

            var results = (await runSorting(SortMode.PP, beatmapSets, ppValueProvider: _ => ppValues, direction: direction)).ToList();

            Assert.That(results[^1], Is.EqualTo(missing.Beatmaps[0]));
            Assert.That(results.Take(2), direction == SortDirection.Ascending
                ? Is.EqualTo(new[] { low.Beatmaps[0], high.Beatmaps[0] })
                : Is.EqualTo(new[] { high.Beatmaps[0], low.Beatmaps[0] }));
        }

        [Test]
        public void TestSortDirectionChangeRequiresResorting()
        {
            var ascending = new FilterCriteria { Sort = SortMode.Title, SortDirection = SortDirection.Ascending };
            var descending = new FilterCriteria { Sort = SortMode.Title, SortDirection = SortDirection.Descending };

            Assert.That(ascending.RequiresSorting(descending), Is.True);
        }

        [Test]
        public async Task TestSortingDateSubmitted()
        {
            List<BeatmapSetInfo> beatmapSets = new List<BeatmapSetInfo>();

            const string zzz_string = "zzzzz";

            for (int i = 0; i < 10; i++)
            {
                var set = TestResources.CreateTestBeatmapSetInfo(5);

                // A total of 6 sets have date submitted (4 don't)
                // A total of 5 sets have artist string (3 of which also have date submitted)

                if (i >= 2 && i < 8) // i = 2, 3, 4, 5, 6, 7 have submitted date
                    set.DateSubmitted = DateTimeOffset.Now.AddMinutes(i);
                if (i < 5) // i = 0, 1, 2, 3, 4 have matching string
                    set.Beatmaps.ForEach(b => b.Metadata.Artist = zzz_string);

                set.Beatmaps.ForEach(b => b.Metadata.Title = $"submitted: {set.DateSubmitted}");

                beatmapSets.Add(set);
            }

            var results = await runSorting(SortMode.DateSubmitted, beatmapSets);

            Assert.That(results.Count(), Is.EqualTo(50));

            Assert.That(results.Reverse().TakeWhile(b => b.BeatmapSet!.DateSubmitted == null).Count(), Is.EqualTo(20), () => "missing dates should be at the end");
            Assert.That(results.TakeWhile(b => b.BeatmapSet!.DateSubmitted != null).Count(), Is.EqualTo(30), () => "non-missing dates should be at the start");
        }

        [Test]
        public async Task TestSortByBpmUsesTitleAsTiebreaker()
        {
            List<BeatmapSetInfo> beatmapSets = [];

            // 2 sets with same BPM but different titles
            const int diff_count = 1;
            {
                var set = TestResources.CreateTestBeatmapSetInfo(diff_count);
                set.DateAdded = new DateTimeOffset(2025, 6, 11, 10, 0, 0, TimeSpan.Zero);
                set.Beatmaps.ForEach(b =>
                {
                    b.ID = Guid.Parse("00000000-0000-0000-0000-000000000000");
                    b.BPM = 175;
                    b.Metadata.Title = "ZZZ";
                });
                beatmapSets.Add(set);
            }
            {
                var set = TestResources.CreateTestBeatmapSetInfo(diff_count);
                set.DateAdded = new DateTimeOffset(2025, 6, 10, 10, 0, 0, TimeSpan.Zero);
                set.Beatmaps.ForEach(b =>
                {
                    b.ID = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
                    b.BPM = 175;
                    b.Metadata.Title = "AAA";
                });
                beatmapSets.Add(set);
            }

            var results = (await runSorting(SortMode.BPM, beatmapSets)).ToList();

            Assert.That(results[0].Metadata.Title, Is.EqualTo("AAA"));
            Assert.That(results[1].Metadata.Title, Is.EqualTo("ZZZ"));
        }

        [Test]
        public async Task TestSortByArtistUsesTitleAsTiebreaker()
        {
            List<BeatmapSetInfo> beatmapSets = new List<BeatmapSetInfo>();

            const int diff_count = 5;

            for (int i = 0; i < 20; i++)
            {
                var set = TestResources.CreateTestBeatmapSetInfo(diff_count);

                if (i == 4)
                {
                    set.Beatmaps.ForEach(b =>
                    {
                        b.Metadata.Artist = "ZZZ";
                        b.Metadata.Title = "AAA";
                    });
                }

                if (i == 8)
                {
                    set.Beatmaps.ForEach(b =>
                    {
                        b.Metadata.Artist = "ZZZ";
                        b.Metadata.Title = "ZZZ";
                    });
                }

                beatmapSets.Add(set);
            }

            var results = await runSorting(SortMode.Artist, beatmapSets);

            Assert.That(() =>
            {
                var lastItem = results.Last();
                return lastItem.Metadata.Artist == "ZZZ" && lastItem.Metadata.Title == "ZZZ";
            });

            Assert.That(() =>
            {
                var secondLastItem = results.SkipLast(diff_count).Last();
                return secondLastItem.Metadata.Artist == "ZZZ" && secondLastItem.Metadata.Title == "AAA";
            });
        }

        /// <summary>
        /// Ensures stability is maintained on different sort modes for items with equal properties.
        /// </summary>
        [Test]
        public async Task TestSortingStabilityDateAdded()
        {
            List<BeatmapSetInfo> beatmapSets = new List<BeatmapSetInfo>();

            for (int i = 0; i < 10; i++)
            {
                var set = TestResources.CreateTestBeatmapSetInfo();

                set.DateAdded = DateTimeOffset.FromUnixTimeSeconds(i);

                // only need to set the first as they are a shared reference.
                var beatmap = set.Beatmaps.First();

                beatmap.Metadata.Artist = "a";
                beatmap.Metadata.Title = "b";

                beatmapSets.Add(set);
            }

            var results = await runSorting(SortMode.Title, beatmapSets);

            Assert.That(results.Select(b => b.BeatmapSet!.DateAdded), Is.Ordered.Descending);

            results = await runSorting(SortMode.Artist, beatmapSets);

            Assert.That(results.Select(b => b.BeatmapSet!.DateAdded), Is.Ordered.Descending);
        }

        [Test]
        public async Task TestSortingPreservesInputOrderForEqualItems()
        {
            var beatmap = TestResources.CreateTestBeatmapSetInfo(1).Beatmaps.Single();
            var first = new CarouselItem(beatmap);
            var second = new CarouselItem(beatmap);
            var third = new CarouselItem(beatmap);
            var input = new List<CarouselItem> { first, second, third };
            var sorter = new BeatmapCarouselFilterSorting(
                () => new FilterCriteria { Sort = SortMode.Title },
                (_, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(new Dictionary<BeatmapInfo, double>()));

            var results = await sorter.Run(input, CancellationToken.None);

            Assert.That(results, Is.EqualTo(input));
        }

        [Test]
        public async Task TestSortByDifficultyUsesProvidedSystemValues()
        {
            var beatmapSets = new List<BeatmapSetInfo>();

            addBeatmapSet(applySunnySR(1.0, 5.0), beatmapSets, out var lowSunnySRHighSr);
            addBeatmapSet(applySunnySR(9.0, 1.0), beatmapSets, out var highSunnySRLowSr);

            var results = await runSorting(SortMode.Difficulty, beatmapSets, ssrValueProvider: beatmaps => beatmaps.ToDictionary(b => b, resolveSunnySR));

            Assert.That(results.Last(), Is.EqualTo(highSunnySRLowSr.Beatmaps[0]));
            Assert.That(results.First(), Is.EqualTo(lowSunnySRHighSr.Beatmaps[0]));
        }

        [Test]
        public async Task TestSortByDifficultyUsesTheOfficialBaselineByDefault()
        {
            var beatmapSets = new List<BeatmapSetInfo>();

            addBeatmapSet(applySunnySR(9.0, 1.0), beatmapSets, out var highSunnySRLowSr);
            addBeatmapSet(applySunnySR(1.0, 9.0), beatmapSets, out var lowSunnySRHighSr);

            var results = await runSorting(SortMode.Difficulty, beatmapSets);

            Assert.That(results.Last(), Is.EqualTo(lowSunnySRHighSr.Beatmaps[0]));
            Assert.That(results.First(), Is.EqualTo(highSunnySRLowSr.Beatmaps[0]));
        }

        [Test]
        public async Task TestTitleSortOrdersDifficultiesBySelectedReadout()
        {
            var beatmapSet = TestResources.CreateTestBeatmapSetInfo(2);
            beatmapSet.Beatmaps[0].StarRating = 9;
            beatmapSet.Beatmaps[1].StarRating = 1;

            List<BeatmapSetInfo> beatmapSets = [beatmapSet];
            var results = (await runSorting(SortMode.Title, beatmapSets)).ToList();

            Assert.That(results[0], Is.SameAs(beatmapSet.Beatmaps[1]));
            Assert.That(results[1], Is.SameAs(beatmapSet.Beatmaps[0]));
        }

        [Test]
        public async Task TestGroupedTitleSortKeepsSetAndDifficultyOrder()
        {
            var recentTitleSet = TestResources.CreateTestBeatmapSetInfo(3);
            recentTitleSet.DateAdded = new DateTimeOffset(2024, 2, 1, 0, 0, 0, TimeSpan.Zero);
            recentTitleSet.Beatmaps.ForEach(b => b.Metadata.Title = "Alpha");
            recentTitleSet.Beatmaps[0].StarRating = 5;
            recentTitleSet.Beatmaps[1].StarRating = 5;
            recentTitleSet.Beatmaps[2].StarRating = 1;

            var olderTitleSet = TestResources.CreateTestBeatmapSetInfo(2);
            olderTitleSet.DateAdded = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
            olderTitleSet.Beatmaps.ForEach(b => b.Metadata.Title = "Alpha");
            olderTitleSet.Beatmaps[0].StarRating = 4;
            olderTitleSet.Beatmaps[1].StarRating = 2;

            var laterTitleSet = TestResources.CreateTestBeatmapSetInfo(1);
            laterTitleSet.Beatmaps[0].Metadata.Title = "Beta";

            var beatmapSets = new List<BeatmapSetInfo> { olderTitleSet, laterTitleSet, recentTitleSet };
            var results = (await runSorting(SortMode.Title, beatmapSets)).ToList();

            Assert.That(results, Is.EqualTo(new[]
            {
                recentTitleSet.Beatmaps[2],
                recentTitleSet.Beatmaps[0],
                recentTitleSet.Beatmaps[1],
                olderTitleSet.Beatmaps[1],
                olderTitleSet.Beatmaps[0],
                laterTitleSet.Beatmaps[0],
            }));
        }

        [Test]
        public async Task TestSortBySkillAxisOrdersDescendingAndSinksMissing()
        {
            var beatmapSets = new List<BeatmapSetInfo>();

            addBeatmapSet(_ => { }, beatmapSets, out var low);
            addBeatmapSet(_ => { }, beatmapSets, out var high);
            addBeatmapSet(_ => { }, beatmapSets, out var missing);

            var axisValues = new Dictionary<BeatmapInfo, double>
            {
                [low.Beatmaps[0]] = 5,
                [high.Beatmaps[0]] = 12,
            };

            var results = (await runSorting(
                SortMode.SkillAxis,
                beatmapSets,
                skillAxisValueProvider: _ => axisValues,
                skillAxisSystem: osu.Game.EzOsuGame.Analysis.EzAnalysisSystem.Mina,
                skillAxisId: "stream",
                direction: SortDirection.Descending)).ToList();

            Assert.That(results[0], Is.EqualTo(high.Beatmaps[0]));
            Assert.That(results[1], Is.EqualTo(low.Beatmaps[0]));
            Assert.That(results[2], Is.EqualTo(missing.Beatmaps[0]));
        }

        private static void addBeatmapSet(Action<BeatmapSetInfo> change, List<BeatmapSetInfo> list, out BeatmapSetInfo added)
        {
            var set = TestResources.CreateTestBeatmapSetInfo(1);
            change(set);
            list.Add(set);
            added = set;
        }

        private static Action<BeatmapSetInfo> applySunnySR(double ssr, double starRating)
        {
            return s => s.Beatmaps.ForEach(b =>
            {
                b.EzRatingData.SunnySR = ssr;
                b.StarRating = starRating;
            });
        }

        private static double resolveSunnySR(BeatmapInfo beatmap) => beatmap.EzRatingData.SunnySR >= 0 ? beatmap.EzRatingData.SunnySR : beatmap.StarRating;

        private static async Task<IEnumerable<BeatmapInfo>> runSorting(SortMode sort,
                                                                       List<BeatmapSetInfo> beatmapSets,
                                                                       Func<IEnumerable<BeatmapInfo>, IReadOnlyDictionary<BeatmapInfo, double>>? ssrValueProvider = null,
                                                                       Func<IEnumerable<BeatmapInfo>, IReadOnlyDictionary<BeatmapInfo, double>>? ppValueProvider = null,
                                                                       Func<IEnumerable<BeatmapInfo>, IReadOnlyDictionary<BeatmapInfo, double>>? skillAxisValueProvider = null,
                                                                       osu.Game.EzOsuGame.Analysis.EzAnalysisSystem skillAxisSystem = default,
                                                                       string? skillAxisId = null,
                                                                       SortDirection direction = SortDirection.Ascending)
        {
            var sorter = new BeatmapCarouselFilterSorting(
                () => new FilterCriteria
                {
                    Sort = sort,
                    SortDirection = direction,
                    SkillAxisSortSystem = skillAxisSystem,
                    SkillAxisSortId = skillAxisId,
                },
                (beatmaps, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(ssrValueProvider?.Invoke(beatmaps) ?? new Dictionary<BeatmapInfo, double>()),
                (beatmaps, _) => Task.FromResult(ppValueProvider?.Invoke(beatmaps) ?? new Dictionary<BeatmapInfo, double>()),
                (beatmaps, _, _, _) => Task.FromResult(skillAxisValueProvider?.Invoke(beatmaps) ?? new Dictionary<BeatmapInfo, double>()));
            var carouselItems = await sorter.Run(beatmapSets.SelectMany(s => s.Beatmaps.Select(b => new CarouselItem(b))), CancellationToken.None);
            return carouselItems.Select(ci => ci.Model).OfType<BeatmapInfo>();
        }
    }
}
