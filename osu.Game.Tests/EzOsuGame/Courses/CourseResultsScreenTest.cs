// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Screens;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania;
using osu.Game.Scoring;
using osu.Game.Tests.Database;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseResultsScreenTest : RealmTest
    {
        [Test]
        public void DisplaysVerifiedScoresAndRunStatus()
        {
            RunTestWithRealm((realm, storage) =>
            {
                Guid courseId = Guid.NewGuid();
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                var ruleset = new ManiaRuleset().RulesetInfo;
                var firstBeatmap = new BeatmapInfo(ruleset) { Hash = "beatmap-1", MD5Hash = "md5-1" };
                var secondBeatmap = new BeatmapInfo(ruleset) { Hash = "beatmap-2", MD5Hash = "md5-2" };
                ScoreInfo first = null!;
                ScoreInfo second = null!;
                realm.Run(r => r.Write(() =>
                {
                    r.Add(firstBeatmap);
                    r.Add(secondBeatmap);
                    first = createScore(firstBeatmap, ruleset, "first-score", 1000);
                    second = createScore(secondBeatmap, ruleset, "second-score", 2000);
                    r.Add(first);
                    r.Add(second);
                }));

                var definition = new CourseDefinition
                {
                    CourseId = courseId,
                    Name = "结果视图",
                    ContentHash = "definition-hash",
                    Tracks =
                    {
                        new CourseTrackEntry { BeatmapMd5 = "md5-1", Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "mania" } },
                        new CourseTrackEntry { BeatmapMd5 = "md5-2", Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "mania" } },
                    },
                };
                store.SaveDefinition(definition);
                GameplayEnvironment environment = new GameplayEnvironment { JudgeMode = EzEnumJudgeMode.IIDX_HD, DanHealthMode = true };
                var passedTrack = createTrack(first, 1, "md5-1");
                var failedTrack = new CourseTrackResult
                {
                    Order = 2,
                    BeatmapMd5 = "md5-2",
                    State = CourseTrackState.Failed,
                    StartHealth = 0.75,
                    EndHealth = 0,
                    Date = DateTimeOffset.UtcNow,
                };
                var source = new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    CourseId = courseId,
                    CourseName = definition.Name,
                    ContentHash = definition.ContentHash,
                    Status = CourseRunStatus.Failed,
                    Date = DateTimeOffset.UtcNow,
                    EnvironmentSnapshotJson = JsonConvert.SerializeObject(environment),
                    TrackResults = { passedTrack, failedTrack },
                };
                store.SaveRunResult(source);

                var projection = CourseResultsScreen.CreateVerifiedProjection(store, source, definition.ContentHash);

                Assert.That(projection.Run.Status, Is.EqualTo(CourseRunStatus.Failed));
                Assert.That(projection.Run.TrackResults.Select(track => track.State), Is.EqualTo(new[] { CourseTrackState.Passed }));
                Assert.That(projection.Scores.Keys, Is.EquivalentTo(new[] { first.ID }));
                Assert.That(projection.Scores[first.ID].Hash, Is.EqualTo(first.Hash));
                Assert.That(projection.Scores[first.ID].Ruleset.OnlineID, Is.EqualTo(3));
                Assert.That(projection.Environment, Is.EqualTo(environment));
            });
        }

        [Test]
        public void InvalidRelationShowsUnavailableStatusAndDiagnostic()
        {
            RunTestWithRealm((realm, storage) =>
            {
                Guid courseId = Guid.NewGuid();
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                var ruleset = new ManiaRuleset().RulesetInfo;
                var beatmap = new BeatmapInfo(ruleset) { Hash = "invalid-beatmap", MD5Hash = "invalid-md5" };
                ScoreInfo score = null!;
                realm.Run(r => r.Write(() =>
                {
                    r.Add(beatmap);
                    score = createScore(beatmap, ruleset, "invalid-score", 4321);
                    r.Add(score);
                }));

                var definition = new CourseDefinition
                {
                    CourseId = courseId,
                    Name = "无效关系结果",
                    ContentHash = "invalid-relation-hash",
                    Tracks = { new CourseTrackEntry { BeatmapMd5 = "invalid-md5" } },
                };
                store.SaveDefinition(definition);

                CourseTrackResult track = createTrack(score, 1, "invalid-md5");
                track.ScoreHash = "mismatched-score-hash";
                var source = new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    CourseId = courseId,
                    CourseName = definition.Name,
                    ContentHash = definition.ContentHash,
                    Status = CourseRunStatus.Cleared,
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(900),
                    EnvironmentSnapshotJson = JsonConvert.SerializeObject(new GameplayEnvironment { JudgeMode = EzEnumJudgeMode.IIDX_HD }),
                    TrackResults = { track },
                };

                store.SaveRunResult(source);

                var persistedRelation = relationStore.LoadRuns(courseId).Single();
                Assert.That(persistedRelation.Status, Is.EqualTo(DanCourseRunStatus.Invalid));
                Assert.That(persistedRelation.InvalidReason, Is.EqualTo("score_hash_mismatch"));

                var projection = CourseResultsScreen.CreateVerifiedProjection(store, source, definition.ContentHash);

                Assert.That(projection.Run.RelationInvalid, Is.True);
                Assert.That(projection.Run.InvalidReason, Is.EqualTo("score_hash_mismatch"));
                Assert.That(CourseResultsScreen.GetRunStatusText(projection.Run), Is.EqualTo("关系不可用"));
                Assert.That(CourseResultsScreen.GetRunDiagnosticText(projection.Run), Does.Contain("score_hash_mismatch"));
                Assert.That(projection.Run.TrackResults.Select(result => result.State), Is.All.EqualTo(CourseTrackState.ImportFailed));
                Assert.That(projection.Run.Aggregate.TotalScore, Is.Zero);
                Assert.That(projection.Run.Aggregate.OverallAccuracy, Is.Zero);
                Assert.That(projection.Run.Aggregate.EndHealth, Is.Zero);
                Assert.That(projection.Scores, Is.Empty);
                Assert.That(projection.Environment, Is.Null);
            });
        }

        [Test]
        public void CompleteClearedRunProvidesReplay()
        {
            var score = new ScoreInfo { ID = Guid.NewGuid() };
            var run = new CourseRunResult
            {
                Status = CourseRunStatus.Cleared,
                TrackResults =
                {
                    new CourseTrackResult
                    {
                        State = CourseTrackState.Passed,
                        ScoreId = score.ID,
                    },
                },
            };

            Assert.That(
                CourseResultsScreen.CanProvideReplay(
                    run,
                    new GameplayEnvironment(),
                    new Dictionary<Guid, ScoreInfo> { [score.ID] = score }),
                Is.True);
        }

        [TestCase(CourseRunStatus.Failed)]
        [TestCase(CourseRunStatus.Aborted)]
        public void NonClearedRunDoesNotProvideReplay(CourseRunStatus status)
        {
            var score = new ScoreInfo { ID = Guid.NewGuid() };
            var run = new CourseRunResult
            {
                Status = status,
                TrackResults =
                {
                    new CourseTrackResult
                    {
                        State = CourseTrackState.Passed,
                        ScoreId = score.ID,
                    },
                },
            };

            Assert.That(
                CourseResultsScreen.CanProvideReplay(
                    run,
                    new GameplayEnvironment(),
                    new Dictionary<Guid, ScoreInfo> { [score.ID] = score }),
                Is.False);
        }

        [Test]
        public void IncompleteClearedRunDoesNotProvideReplay()
        {
            var run = new CourseRunResult
            {
                Status = CourseRunStatus.Cleared,
                TrackResults =
                {
                    new CourseTrackResult { State = CourseTrackState.Passed, ScoreId = Guid.NewGuid() },
                    new CourseTrackResult { State = CourseTrackState.Failed },
                },
            };

            Assert.That(
                CourseResultsScreen.CanProvideReplay(
                    run,
                    new GameplayEnvironment(),
                    new Dictionary<Guid, ScoreInfo>()),
                Is.False);
        }

        private static ScoreInfo createScore(BeatmapInfo beatmap, RulesetInfo ruleset, string hash, long totalScore) => new ScoreInfo(beatmap, ruleset)
        {
            Hash = hash,
            DanMode = true,
            TotalScore = totalScore,
            Accuracy = 0.98,
            Rank = ScoreRank.S,
            StatisticsJson = """{"Perfect":10}""",
            MaximumStatisticsJson = """{"Perfect":10}""",
        };

        private static CourseTrackResult createTrack(ScoreInfo score, int order, string md5) => new CourseTrackResult
        {
            Order = order,
            BeatmapMd5 = md5,
            ScoreId = score.ID,
            ScoreHash = score.Hash,
            State = CourseTrackState.Passed,
            StartHealth = 1,
            EndHealth = 0.75,
            Date = DateTimeOffset.UtcNow,
        };
    }
}
