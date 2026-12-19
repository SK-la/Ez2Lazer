// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Screens;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania;
using osu.Game.Scoring;
using osu.Game.Tests.Database;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseHistoryScreenTest : RealmTest
    {
        [Test]
        public void DisplaysFailedAndAbortedAttempts()
        {
            RunTestWithRealm((realm, storage) =>
            {
                Guid courseId = Guid.NewGuid();
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                var ruleset = new ManiaRuleset().RulesetInfo;
                ScoreInfo failedScore = createScore(realm, ruleset, "failed-score", "failed-md5");
                ScoreInfo abortedScore = createScore(realm, ruleset, "aborted-score", "aborted-md5");
                var definition = new CourseDefinition
                {
                    CourseId = courseId,
                    Name = "历史测试",
                    ContentHash = "history-hash",
                    Tracks =
                    {
                        new CourseTrackEntry { BeatmapMd5 = "failed-md5", Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "mania" } },
                        new CourseTrackEntry { BeatmapMd5 = "aborted-md5", Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "mania" } },
                    },
                };
                store.SaveDefinition(definition);
                store.SaveRunResult(createRun(definition, CourseRunStatus.Failed, failedScore, DateTimeOffset.FromUnixTimeMilliseconds(100)));
                store.SaveRunResult(createRun(definition, CourseRunStatus.Aborted, abortedScore, DateTimeOffset.FromUnixTimeMilliseconds(200)));

                var history = CourseHistoryScreen.LoadHistoryEntries(store, definition);

                Assert.That(history, Has.Count.EqualTo(2));
                Assert.That(history[0].Run.Status, Is.EqualTo(CourseRunStatus.Aborted));
                Assert.That(history[0].Run.TrackResults, Has.Count.EqualTo(1));
                Assert.That(history[0].Run.TrackResults[0].ScoreId, Is.EqualTo(abortedScore.ID));
                Assert.That(history[1].Run.Status, Is.EqualTo(CourseRunStatus.Failed));
                Assert.That(history[1].Run.TrackResults, Has.Count.EqualTo(1));
                Assert.That(history[1].Run.TrackResults[0].ScoreId, Is.EqualTo(failedScore.ID));
            });
        }

        [Test]
        public void InvalidRelationAppearsAsUnavailableHistoryWithDiagnostic()
        {
            RunTestWithRealm((realm, storage) =>
            {
                Guid courseId = Guid.NewGuid();
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                var ruleset = new ManiaRuleset().RulesetInfo;
                ScoreInfo score = createScore(realm, ruleset, "invalid-history-score", "invalid-history-md5");
                var definition = new CourseDefinition
                {
                    CourseId = courseId,
                    Name = "无效关系历史",
                    ContentHash = "invalid-history-hash",
                    Tracks = { new CourseTrackEntry { BeatmapMd5 = "invalid-history-md5" } },
                };
                store.SaveDefinition(definition);

                CourseRunResult source = createRun(
                    definition,
                    CourseRunStatus.Cleared,
                    score,
                    DateTimeOffset.FromUnixTimeMilliseconds(300));
                source.TrackResults.Single().ScoreHash = "mismatched-score-hash";
                store.SaveRunResult(source);

                var persistedRelation = relationStore.LoadRuns(courseId).Single();
                Assert.That(persistedRelation.Status, Is.EqualTo(DanCourseRunStatus.Invalid));
                Assert.That(persistedRelation.InvalidReason, Is.EqualTo("score_hash_mismatch"));

                var history = CourseHistoryScreen.LoadHistoryEntries(store, definition);

                Assert.That(history, Has.Count.EqualTo(1));
                CourseRunResult projected = history[0].Run;
                Assert.That(projected.RelationInvalid, Is.True);
                Assert.That(projected.InvalidReason, Is.EqualTo("score_hash_mismatch"));
                Assert.That(CourseHistoryScreen.GetRunStatusText(projected), Is.EqualTo("关系不可用"));
                Assert.That(CourseHistoryScreen.GetRunDiagnosticText(projected), Does.Contain("score_hash_mismatch"));
                Assert.That(CourseHistoryScreen.HasVerifiedStatistics(projected), Is.False);
                Assert.That(CourseHistoryScreen.GetVerifiedModsSummary(projected), Is.EqualTo("运行关系不可用"));
                Assert.That(projected.TrackResults.Select(track => track.State), Is.All.EqualTo(CourseTrackState.ImportFailed));
                Assert.That(projected.Aggregate.TotalScore, Is.Zero);
                Assert.That(projected.Aggregate.OverallAccuracy, Is.Zero);
                Assert.That(projected.Aggregate.EndHealth, Is.Zero);
            });
        }

        [Test]
        public void EmptyAndUnavailableRunsDoNotShowZeroStatistics()
        {
            var empty = new CourseRunResult { Status = CourseRunStatus.Failed };
            var unavailable = new CourseRunResult
            {
                Status = CourseRunStatus.Aborted,
                TrackResults =
                {
                    new CourseTrackResult { Order = 1, State = CourseTrackState.ImportFailed },
                    new CourseTrackResult { Order = 2, State = CourseTrackState.Pending },
                },
            };
            var verified = new CourseRunResult
            {
                Status = CourseRunStatus.Failed,
                TrackResults =
                {
                    new CourseTrackResult { Order = 1, State = CourseTrackState.Passed, ScoreId = Guid.NewGuid() },
                },
            };

            Assert.That(CourseHistoryScreen.HasVerifiedStatistics(empty), Is.False);
            Assert.That(CourseHistoryScreen.HasVerifiedStatistics(unavailable), Is.False);
            Assert.That(CourseHistoryScreen.HasVerifiedStatistics(verified), Is.True);
        }

        [Test]
        public void ModSummaryUsesVerifiedScoreSnapshotAndShowsNoMod()
        {
            var withMod = new CourseRunResult
            {
                EnvironmentSnapshotJson = "{}",
                ModsJson = """[{"acronym":"DT"}]""",
                TrackResults = { new CourseTrackResult { State = CourseTrackState.Passed, ScoreId = Guid.NewGuid() } },
            };
            var noMod = new CourseRunResult
            {
                EnvironmentSnapshotJson = "{}",
                TrackResults = { new CourseTrackResult { State = CourseTrackState.Passed, ScoreId = Guid.NewGuid() } },
            };

            Assert.That(CourseHistoryScreen.GetVerifiedModsSummary(withMod), Is.EqualTo("DT"));
            Assert.That(CourseHistoryScreen.GetVerifiedModsSummary(noMod), Is.EqualTo("NoMod"));
        }

        private static ScoreInfo createScore(RealmAccess realm, RulesetInfo ruleset, string hash, string md5)
        {
            ScoreInfo score = null!;
            realm.Run(r => r.Write(() =>
            {
                var beatmap = new BeatmapInfo(ruleset) { Hash = $"beatmap-{hash}", MD5Hash = md5 };
                r.Add(beatmap);
                score = new ScoreInfo(beatmap, ruleset)
                {
                    Hash = hash,
                    DanMode = true,
                    TotalScore = 1000,
                    Accuracy = 0.98,
                    Rank = ScoreRank.S,
                    StatisticsJson = """{"Perfect":10}""",
                    MaximumStatisticsJson = """{"Perfect":10}""",
                };
                r.Add(score);
            }));

            return score;
        }

        private static CourseRunResult createRun(CourseDefinition definition, CourseRunStatus status, ScoreInfo score, DateTimeOffset date) => new CourseRunResult
        {
            RunId = Guid.NewGuid(),
            CourseId = definition.CourseId,
            CourseName = definition.Name,
            ContentHash = definition.ContentHash,
            Status = status,
            Date = date,
            TrackResults =
            {
                new CourseTrackResult
                {
                    Order = 1,
                    BeatmapMd5 = score.BeatmapInfo!.MD5Hash,
                    ScoreId = score.ID,
                    ScoreHash = score.Hash,
                    State = CourseTrackState.Passed,
                    StartHealth = 0.5,
                    EndHealth = 0.7,
                    Date = date,
                },
            },
        };
    }
}
