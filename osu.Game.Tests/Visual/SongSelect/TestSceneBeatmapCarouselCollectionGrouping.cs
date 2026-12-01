// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Testing;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Screens.Select.Filter;

namespace osu.Game.Tests.Visual.SongSelect
{
    [TestFixture]
    public partial class TestSceneBeatmapCarouselCollectionGrouping : BeatmapCarouselTestScene
    {
        private int expectedRandomSelectionCount;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            RemoveAllBeatmaps();
            CreateCarousel();

            AddBeatmaps(10, 3);

            AddStep("set up collections", () =>
            {
                List<BeatmapCollection> collections =
                [
                    new BeatmapCollection("collection one", [
                        .. BeatmapSets[0].Beatmaps.Select(b => b.MD5Hash),
                        .. BeatmapSets[1].Beatmaps.Select(b => b.MD5Hash),
                        .. BeatmapSets[2].Beatmaps.Select(b => b.MD5Hash),
                        BeatmapSets[5].Beatmaps[1].MD5Hash,
                        BeatmapSets[8].Beatmaps[0].MD5Hash,
                    ]),
                    new BeatmapCollection("collection two", [
                        BeatmapSets[0].Beatmaps[0].MD5Hash,
                        .. BeatmapSets[1].Beatmaps.Select(b => b.MD5Hash),
                        .. BeatmapSets[2].Beatmaps.Select(b => b.MD5Hash),
                        BeatmapSets[6].Beatmaps[2].MD5Hash,
                        BeatmapSets[8].Beatmaps[2].MD5Hash,
                    ]),
                    new BeatmapCollection("collection one copy", [
                        .. BeatmapSets[0].Beatmaps.Select(b => b.MD5Hash),
                        .. BeatmapSets[1].Beatmaps.Select(b => b.MD5Hash),
                        .. BeatmapSets[2].Beatmaps.Select(b => b.MD5Hash),
                        BeatmapSets[5].Beatmaps[1].MD5Hash,
                        BeatmapSets[8].Beatmaps[0].MD5Hash,
                    ]),
                ];
                Carousel.AllCollections = () => collections;
            });

            SortAndGroupBy(SortMode.Title, GroupMode.Collections);
            WaitForDrawablePanels();
        }

        [Test]
        public void TestMultipleCopiesOfBeatmapsPresent()
        {
            CheckDisplayedGroupsCount(4); // one for each collection, plus no collections
            // all three collections have beatmaps from 5 beatmap sets
            // 7 beatmap sets have beatmaps which belong to no collection
            CheckDisplayedBeatmapSetsCount(5 + 5 + 5 + 7);
        }

        [Test]
        public void TestRandomPermutationDoesNotRepeatCollectionCopies()
        {
            AddStep("set up one collection with a duplicated beatmap row", () =>
            {
                List<string> hashes = BeatmapSets.SelectMany(beatmapSet => beatmapSet.Beatmaps)
                                                 .Select(beatmap => beatmap.MD5Hash)
                                                 .ToList();
                hashes.Add(BeatmapSets[0].Beatmaps[0].MD5Hash);
                Carousel.AllCollections = () => [new BeatmapCollection("overlapping", hashes)];
            });

            SortAndGroupBy(SortMode.Difficulty, GroupMode.Collections);
            WaitForFiltering();
            AddStep("use random permutation", () => config.SetValue(OsuSetting.RandomSelectAlgorithm, RandomSelectAlgorithm.RandomPermutation));
            AddAssert("random permutation setting active",
                () => config.GetBindable<RandomSelectAlgorithm>(OsuSetting.RandomSelectAlgorithm).Value,
                () => Is.EqualTo(RandomSelectAlgorithm.RandomPermutation));
            AddStep("clear captured random selections", () => BeatmapRequestedSelections.Clear());
            AddStep("capture unique filtered beatmap count", () =>
                expectedRandomSelectionCount = Carousel.GetFilteredBeatmaps().Select(beatmap => beatmap.ID).Distinct().Count());

            for (int i = 0; i < 30; i++)
                AddStep("select random beatmap", () =>
                {
                    if (BeatmapRequestedSelections.Count >= expectedRandomSelectionCount)
                    {
                        return;
                    }

                    Assert.That(Carousel.NextRandom(), Is.True);
                });

            AddAssert("all random selections accepted", () => BeatmapRequestedSelections.Count, () => Is.EqualTo(expectedRandomSelectionCount));
            AddAssert("random permutation does not repeat a beatmap across collection copies",
                () => BeatmapRequestedSelections.Distinct().Count(),
                () => Is.EqualTo(BeatmapRequestedSelections.Count));
        }
    }
}
