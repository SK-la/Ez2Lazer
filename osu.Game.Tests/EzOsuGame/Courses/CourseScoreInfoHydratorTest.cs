// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.Online.API;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseScoreInfoHydratorTest
    {
        private static readonly DateTimeOffset date = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.FromHours(8));

        private static CourseTrackResult createTrack(int order = 1) => new CourseTrackResult
        {
            Order = order,
            BeatmapMd5 = "track-md5",
            Snapshot = new CourseBeatmapSnapshot
            {
                RulesetShortName = "mania",
                Artist = "测试曲师",
                Title = "测试曲目",
                Author = "测试谱师",
                DifficultyName = "Another",
                StarRating = 4.5,
                Length = 120_000,
                Bpm = 200,
            },
            TotalScore = 987_654,
            Accuracy = 0.978,
            Rank = ScoreRank.S,
            MaxCombo = 1234,
            Date = date,
            EndHealth = 0.75,
            Statistics = { { HitResult.Perfect, 900 }, { HitResult.Great, 50 } },
            MaximumStatistics = { { HitResult.Perfect, 950 } },
            ModsJson = JsonConvert.SerializeObject(new[] { new APIMod { Acronym = "DT" } }),
        };

        [Test]
        public void BindsLocalBeatmapWhenResolverProvides()
        {
            var local = new BeatmapInfo { MD5Hash = "track-md5", Hash = "local-hash" };
            var score = CourseScoreInfoHydrator.Hydrate(createTrack(), _ => local);

            Assert.That(score.BeatmapInfo, Is.SameAs(local));
            Assert.That(score.BeatmapHash, Is.EqualTo("local-hash"));
        }

        [Test]
        public void OfflineSubstituteIsSafeForScorePanel()
        {
            var score = CourseScoreInfoHydrator.Hydrate(createTrack());

            Assert.That(score.BeatmapInfo, Is.Not.Null);
            Assert.That(score.BeatmapInfo!.Metadata, Is.Not.Null);
            Assert.That(score.BeatmapInfo.Metadata.Author, Is.Not.Null);
            Assert.That(score.BeatmapInfo.Metadata.Author.Username, Is.EqualTo("测试谱师"));
            Assert.That(score.BeatmapInfo.Metadata.Title, Is.EqualTo("测试曲目"));
            Assert.That(score.BeatmapInfo.Metadata.Artist, Is.EqualTo("测试曲师"));
            Assert.That(score.BeatmapInfo.DifficultyName, Is.EqualTo("Another"));
            Assert.That(score.BeatmapInfo.MD5Hash, Is.EqualTo("track-md5"));
            Assert.That(score.Ruleset, Is.Not.Null);
            Assert.That(score.Ruleset.ShortName, Is.EqualTo("mania"));
            Assert.That(score.User, Is.Not.Null);
            Assert.That(score.User.Username, Is.Not.Empty);
            Assert.That(score.Statistics, Is.Not.Empty);
            Assert.That(score.MaximumStatistics, Is.Not.Empty);
            Assert.That(score.PP, Is.EqualTo(0));
            Assert.That(score.Position, Is.EqualTo(1));
            Assert.That(score.TotalScore, Is.EqualTo(987_654));
            Assert.That(score.Rank, Is.EqualTo(ScoreRank.S));
        }

        [Test]
        public void ModsSnapshotRoundTripsThroughScoreInfo()
        {
            var score = CourseScoreInfoHydrator.Hydrate(createTrack());

            Assert.That(score.APIMods.Select(m => m.Acronym), Is.EqualTo(new[] { "DT" }));
            Assert.That(score.Mods, Has.Length.EqualTo(1));
        }

        [Test]
        public void AggregateHydrationMatchesAggregateStatistics()
        {
            var definition = new CourseDefinition { Name = "聚合卡组", ContentHash = "v1" };
            var trackOne = createTrack(1);
            var trackTwo = createTrack(2);
            trackTwo.TotalScore = 500_000;
            trackTwo.Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "mania", Title = "曲目二" };

            var run = CourseResultAggregator.Aggregate(definition, new[] { trackOne, trackTwo }, date);
            var score = CourseScoreInfoHydrator.HydrateAggregate(run);

            Assert.That(score.TotalScore, Is.EqualTo(run.Aggregate.TotalScore));
            Assert.That(score.Accuracy, Is.EqualTo(run.Aggregate.OverallAccuracy));
            Assert.That(score.Rank, Is.EqualTo(run.Aggregate.Rank));
            Assert.That(score.PP, Is.EqualTo(0));
            Assert.That(score.Statistics, Is.EquivalentTo(run.Aggregate.Statistics));
            Assert.That(score.User, Is.Not.Null);
            // 聚合态用首曲快照作谱面替身。
            Assert.That(score.BeatmapInfo!.Metadata.Title, Is.EqualTo("测试曲目"));
        }

        [Test]
        public void EmptyRunHydratesSafely()
        {
            var run = new CourseRunResult { CourseName = "空卡组", Date = date };

            var score = CourseScoreInfoHydrator.HydrateAggregate(run);

            Assert.That(score.BeatmapInfo, Is.Not.Null);
            Assert.That(score.BeatmapInfo!.Metadata.Author, Is.Not.Null);
            Assert.That(score.Ruleset, Is.Not.Null);
            Assert.That(score.User, Is.Not.Null);
            Assert.That(score.Statistics, Is.Empty);
            Assert.That(score.PP, Is.EqualTo(0));
        }
    }
}
