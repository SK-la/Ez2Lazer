// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Screens.Select;
using osu.Game.Screens.Select.Filter;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsFilterCriteriaTest
    {
        [Test]
        public void Matches_uses_circle_size_as_key_count_not_mania_heuristic()
        {
            var filter = new BmsFilterCriteria();
            var criteria = new FilterCriteria();

            filter.TryParseCustomKeywordCriteria("keys", Operator.Equal, "14");

            var beatmap = new BeatmapInfo(new BMSRuleset().RulesetInfo, new BeatmapDifficulty { CircleSize = 14 }, new BeatmapMetadata())
            {
                TotalObjectCount = 100,
                EndTimeObjectCount = 10,
            };

            Assert.That(filter.Matches(beatmap, criteria), Is.True);

            beatmap.Difficulty.CircleSize = 7;
            Assert.That(filter.Matches(beatmap, criteria), Is.False);
        }

        [Test]
        public void BackbeatChartIsHiddenWhenItsContentHashMatchesLocalChart()
        {
            const string hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
            var filter = new BmsFilterCriteria();
            filter.SetLocalChartHashes(new[] { hash });
            var criteria = new FilterCriteria();
            var beatmap = new BeatmapInfo(new BMSRuleset().RulesetInfo, new BeatmapDifficulty(), new BeatmapMetadata
            {
                Source = "Backbeat",
                Tags = BackbeatVirtualLibrary.CreateTag("b-0000000000000000000000000000000000000000000000000000000000000001", 7, null),
            })
            {
                Hash = hash,
            };

            Assert.That(filter.Matches(beatmap, criteria), Is.False);
        }

        [Test]
        public void BackbeatChartWithoutMatchingLocalHashRemainsVisible()
        {
            const string hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
            var filter = new BmsFilterCriteria();
            filter.SetLocalChartHashes(Array.Empty<string>());
            var criteria = new FilterCriteria();
            var beatmap = new BeatmapInfo(new BMSRuleset().RulesetInfo, new BeatmapDifficulty(), new BeatmapMetadata
            {
                Source = "Backbeat",
                Tags = BackbeatVirtualLibrary.CreateTag("b-0000000000000000000000000000000000000000000000000000000000000001", 7, null),
            })
            {
                Hash = hash,
            };

            Assert.That(filter.Matches(beatmap, criteria), Is.True);
        }

        [Test]
        public void RestrictToSongSelectModes_matches_indexed_lane_counts()
        {
            var filter = new BmsFilterCriteria();
            var criteria = new FilterCriteria();

            filter.RestrictToSongSelectModes(new[] { "7k", "14k" });

            var sevenKey = new BeatmapInfo(new BMSRuleset().RulesetInfo, new BeatmapDifficulty { CircleSize = 8 }, new BeatmapMetadata())
            {
                TotalObjectCount = 100,
                EndTimeObjectCount = 10,
            };
            var fourteenKey = new BeatmapInfo(new BMSRuleset().RulesetInfo, new BeatmapDifficulty { CircleSize = 16 }, new BeatmapMetadata())
            {
                TotalObjectCount = 100,
                EndTimeObjectCount = 10,
            };
            var fiveKey = new BeatmapInfo(new BMSRuleset().RulesetInfo, new BeatmapDifficulty { CircleSize = 6 }, new BeatmapMetadata())
            {
                TotalObjectCount = 100,
                EndTimeObjectCount = 10,
            };

            Assert.That(filter.Matches(sevenKey, criteria), Is.True);
            Assert.That(filter.Matches(fourteenKey, criteria), Is.True);
            Assert.That(filter.Matches(fiveKey, criteria), Is.False);
        }
    }
}
