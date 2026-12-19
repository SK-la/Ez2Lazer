// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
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
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Database;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseTrackResultsScreenTest : RealmTest
    {
        [Test]
        public void UsesVerifiedRealmScore()
        {
            RunTestWithRealm((realm, storage) =>
            {
                Guid courseId = Guid.NewGuid();
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                var ruleset = new ManiaRuleset().RulesetInfo;
                var beatmap = new BeatmapInfo(ruleset)
                {
                    Hash = "beatmap-hash",
                    MD5Hash = "track-md5",
                };
                ScoreInfo score = null!;
                realm.Run(r => r.Write(() =>
                {
                    r.Add(beatmap);
                    score = new ScoreInfo(beatmap, ruleset)
                    {
                        Hash = "score-hash",
                        DanMode = true,
                        TotalScore = 12345,
                        StatisticsJson = """{"Perfect":10}""",
                        MaximumStatisticsJson = """{"Perfect":10}""",
                    };
                    r.Add(score);
                }));

                GameplayEnvironment environment = new GameplayEnvironment { JudgeMode = EzEnumJudgeMode.IIDX_HD };
                var definition = new CourseDefinition
                {
                    CourseId = courseId,
                    Name = "屏幕测试",
                    ContentHash = "definition-hash",
                    Tracks = { new CourseTrackEntry { BeatmapMd5 = "track-md5", Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "mania" } } },
                };
                store.SaveDefinition(definition);
                var track = new CourseTrackResult
                {
                    Order = 1,
                    BeatmapMd5 = "track-md5",
                    ScoreId = score.ID,
                    ScoreHash = score.Hash,
                    State = CourseTrackState.Passed,
                    StartHealth = 0.5,
                    EndHealth = 0.75,
                    Date = DateTimeOffset.UtcNow,
                };
                store.SaveRunResult(new CourseRunResult
                {
                    CourseId = courseId,
                    CourseName = definition.Name,
                    ContentHash = definition.ContentHash,
                    EnvironmentSnapshotJson = JsonConvert.SerializeObject(environment),
                    Date = DateTimeOffset.UtcNow,
                    TrackResults = { track },
                });

                Guid runId = relationStore.LoadRuns(courseId).Single().RunId;
                var projection = CourseTrackResultsScreen.CreateVerifiedProjection(store, courseId, runId, definition.ContentHash, track);

                Assert.That(projection.Score, Is.Not.Null);
                Assert.That(projection.Score!.ID, Is.EqualTo(score.ID));
                Assert.That(projection.Score.Hash, Is.EqualTo(score.Hash));
                Assert.That(projection.Score.Ruleset.OnlineID, Is.EqualTo(3));
                Assert.That(projection.Score.DanMode, Is.True);
                Assert.That(projection.Score.Statistics[HitResult.Perfect], Is.EqualTo(10));
                Assert.That(projection.Environment, Is.Not.Null);
            });
        }

        [Test]
        public void SecondInProgressScoreNotFoundIsReprojectedWhenRealmScoreBecomesReadable()
        {
            RunTestWithRealm((realm, storage) =>
            {
                Guid courseId = Guid.NewGuid();
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                var ruleset = new ManiaRuleset().RulesetInfo;
                var beatmap = new BeatmapInfo(ruleset)
                {
                    Hash = "recover-beatmap-hash",
                    MD5Hash = "recover-track-md5",
                };
                ScoreInfo score = null!;
                realm.Run(r => r.Write(() =>
                {
                    r.Add(beatmap);
                    score = new ScoreInfo(beatmap, ruleset)
                    {
                        Hash = "recover-score-hash",
                        DanMode = true,
                        TotalScore = 12345,
                    };
                    r.Add(score);
                }));

                var definition = new CourseDefinition
                {
                    CourseId = courseId,
                    Name = "临时恢复投影",
                    ContentHash = "recover-definition-hash",
                    Tracks =
                    {
                        new CourseTrackEntry { BeatmapMd5 = "first-track-md5", Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "mania" } },
                        new CourseTrackEntry { BeatmapMd5 = beatmap.MD5Hash, Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "mania" } },
                    },
                };
                var track = new CourseTrackResult
                {
                    Order = 2,
                    BeatmapMd5 = beatmap.MD5Hash,
                    ScoreId = score.ID,
                    ScoreHash = score.Hash,
                    State = CourseTrackState.Passed,
                    StartHealth = 0.5,
                    EndHealth = 0.75,
                    Date = DateTimeOffset.UtcNow,
                };
                var source = new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    CourseId = courseId,
                    CourseName = definition.Name,
                    ContentHash = definition.ContentHash,
                    Status = CourseRunStatus.InProgress,
                    Date = DateTimeOffset.UtcNow,
                    TrackResults = { track },
                };

                using (var missingRealmStore = new CourseStore(storage, database, null, relationStore))
                {
                    missingRealmStore.SaveDefinition(definition);
                    missingRealmStore.SaveRunResult(source);
                }

                Assert.That(relationStore.LoadRuns(courseId).Single().InvalidReason, Is.EqualTo("score_not_found"));

                using var readableRealmStore = new CourseStore(storage, database, null, relationStore, realm);
                var projection = CourseTrackResultsScreen.CreateVerifiedProjection(
                    readableRealmStore,
                    courseId,
                    source.RunId,
                    definition.ContentHash,
                    track);

                Assert.That(projection.Score, Is.Not.Null);
                Assert.That(projection.Score!.ID, Is.EqualTo(score.ID));
                Assert.That(projection.InvalidReason, Is.Empty);
            });
        }

        [Test]
        public void InvalidCurrentTrackShowsPersistedReasonAndDisablesScoreProjection()
        {
            RunTestWithRealm((realm, storage) =>
            {
                Guid courseId = Guid.NewGuid();
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                var ruleset = new ManiaRuleset().RulesetInfo;
                var beatmap = new BeatmapInfo(ruleset)
                {
                    Hash = "beatmap-hash",
                    MD5Hash = "track-md5",
                };
                ScoreInfo score = null!;
                realm.Run(r => r.Write(() =>
                {
                    r.Add(beatmap);
                    score = new ScoreInfo(beatmap, ruleset)
                    {
                        Hash = "score-hash",
                        DanMode = true,
                        TotalScore = 12345,
                    };
                    r.Add(score);
                }));

                const string contentHash = "definition-hash";
                var track = new CourseTrackResult
                {
                    Order = 1,
                    BeatmapMd5 = "track-md5",
                    ScoreId = score.ID,
                    ScoreHash = "wrong-score-hash",
                    State = CourseTrackState.Passed,
                    StartHealth = 0.5,
                    EndHealth = 0.75,
                };
                var source = new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    CourseId = courseId,
                    ContentHash = contentHash,
                    Status = CourseRunStatus.InProgress,
                    Date = DateTimeOffset.UtcNow,
                    TrackResults = { track },
                };
                store.SaveRunResult(source);

                var projection = CourseTrackResultsScreen.CreateVerifiedProjection(store, courseId, source.RunId, contentHash, track);

                Assert.That(projection.Score, Is.Null);
                Assert.That(projection.Environment, Is.Null);
                Assert.That(projection.InvalidReason, Is.EqualTo("score_hash_mismatch"));
                Assert.That(CourseTrackResultsScreen.GetUnavailableMessage(track, projection.InvalidReason), Does.Contain("score_hash_mismatch"));
                Assert.That(relationStore.LoadRuns(courseId).Single().Status, Is.EqualTo(DanCourseRunStatus.Invalid));
            });
        }
    }
}
