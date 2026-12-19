// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Screens;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Database;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseStoreTest : RealmTest
    {
        private static readonly Guid courseId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly Guid otherCourseId = Guid.Parse("55555555-5555-5555-5555-555555555555");

        private static GameplayEnvironment createEnvironment() => new GameplayEnvironment
        {
            JudgeMode = EzEnumJudgeMode.IIDX_HD,
            HealthMode = EzEnumHealthMode.IIDX_HD,
            JudgePrecedence = EzEnumJudgePrecedence.Combo,
            OffsetPlusMania = 0.375,
            OffsetPlusNonMania = -0.125,
            BmsPoorHitResultEnable = true,
            ApplyInputOffsetViaReplayFrameShift = true,
            DanHealthMode = true,
        };

        private static CourseDefinition createDefinition(Guid id) => new CourseDefinition
        {
            CourseId = id,
            Name = "存档卡组",
            Description = "读写往返",
            CoverBeatmapMd5 = "cover",
            ContentHash = "def-hash",
            Tracks =
            {
                new CourseTrackEntry
                {
                    BeatmapMd5 = "md5-1",
                    Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "mania", Title = "曲目一", Artist = "曲师", Author = "谱师", DifficultyName = "Insane", StarRating = 4.2, Length = 95_000, Bpm = 180 },
                },
            },
        };

        [Test]
        public void DefinitionRoundTrip()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(DefinitionRoundTrip)}");
            var store = new CourseStore(storage);
            var definition = createDefinition(courseId);

            store.SaveDefinition(definition);

            var loaded = store.LoadDefinition(courseId);
            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded!.CourseId, Is.EqualTo(courseId));
            Assert.That(loaded.Name, Is.EqualTo("存档卡组"));
            Assert.That(loaded.CoverBeatmapMd5, Is.EqualTo("cover"));
            Assert.That(loaded.Tracks, Has.Count.EqualTo(1));
            Assert.That(loaded.Tracks[0].BeatmapMd5, Is.EqualTo("md5-1"));
            Assert.That(loaded.Tracks[0].Snapshot.Title, Is.EqualTo("曲目一"));
            Assert.That(loaded.Tracks[0].Snapshot.StarRating, Is.EqualTo(4.2));
            Assert.That(store.LoadAllDefinitions(), Has.Count.EqualTo(1));
        }

        [Test]
        public void DanPresetRoundTripOmitsFollowGlobal()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(DanPresetRoundTripOmitsFollowGlobal)}");
            var store = new CourseStore(storage);
            var withPreset = createDefinition(courseId);
            withPreset.DanPreset = CourseDanPreset.IIDX;
            store.SaveDefinition(withPreset);

            Assert.That(store.LoadDefinition(courseId)!.DanPreset, Is.EqualTo(CourseDanPreset.IIDX));
            string definitionsDir = Path.Combine(storage.GetFullPath(CourseStore.ROOT_DIRECTORY), CourseStore.DEFINITIONS_DIRECTORY);
            Assert.That(File.ReadAllText(Path.Combine(definitionsDir, $"{courseId}.json")), Does.Contain("\"danPreset\": \"IIDX\""));

            store.SaveDefinition(createDefinition(courseId));
            Assert.That(File.ReadAllText(Path.Combine(definitionsDir, $"{courseId}.json")), Does.Not.Contain("danPreset"));
            Assert.That(store.LoadDefinition(courseId)!.DanPreset, Is.Null);
        }

        [Test]
        public void LegacyJsonWithoutDanPresetLoadsAsNull()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(LegacyJsonWithoutDanPresetLoadsAsNull)}");
            var store = new CourseStore(storage);
            string path = Path.Combine(storage.GetFullPath(CourseStore.ROOT_DIRECTORY), CourseStore.DEFINITIONS_DIRECTORY, $"{courseId}.json");
            File.WriteAllText(path, "{\"schemaVersion\":1,\"courseId\":\"44444444-4444-4444-4444-444444444444\",\"name\":\"旧卡组\",\"contentHash\":\"legacy\",\"tracks\":[]}");

            var loaded = store.LoadDefinition(courseId);

            Assert.That(loaded!.DanPreset, Is.Null);
            Assert.That(loaded.Name, Is.EqualTo("旧卡组"));
        }

        [Test]
        public void DanPresetDoesNotChangeContentHash()
        {
            var definition = createDefinition(courseId);
            definition.ContentHash = CourseContentHash.Compute(definition);
            definition.DanPreset = CourseDanPreset.IIDX;

            Assert.That(CourseContentHash.Compute(definition), Is.EqualTo(definition.ContentHash));
        }

        [Test]
        public void RunResultRoundTripAndOutdatedMarking()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                TestScore score = createScore(realm, "md5-1", "score-hash", totalScore: 1_234_567);
                var run = new CourseRunResult
                {
                    CourseId = courseId,
                    CourseName = "存档卡组",
                    ContentHash = "v1",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(200),
                    Aggregate = new CourseAggregateStatistics { TotalScore = 1_234_567, OverallAccuracy = 0.98, Rank = ScoreRank.S, EndHealth = 0.6 },
                    TrackResults = { createTrack(score) },
                };

                store.SaveRunResult(run);

                var sameVersion = store.LoadRunResults(courseId, "v1");
                Assert.That(sameVersion, Has.Count.EqualTo(1));
                Assert.That(sameVersion[0].Aggregate.TotalScore, Is.EqualTo(1_234_567));
                Assert.That(sameVersion[0].Aggregate.Rank, Is.EqualTo(ScoreRank.S));
                Assert.That(sameVersion[0].IsOutdatedVersion, Is.False);

                var outdated = store.LoadRunResults(courseId, "v2");
                Assert.That(outdated[0].IsOutdatedVersion, Is.True);
            });
        }

        [Test]
        public void LoadVerifiedRelationRestoresEnvironmentEvidence()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                TestScore score = createScore(realm, "md5-1", "relation-score");

                GameplayEnvironment environment = createEnvironment();
                var relationRun = new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    CourseId = courseId,
                    CourseName = "新关系记录",
                    ContentHash = "def-hash",
                    EnvironmentSnapshotJson = JsonConvert.SerializeObject(environment),
                    ModsJson = "[]",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(200),
                    TrackResults =
                    {
                        createTrack(score, startHealth: 0.42, endHealth: 0.76),
                    },
                };

                store.SaveDefinition(createDefinition(courseId));
                store.SaveRunResult(relationRun);

                var loaded = store.LoadRunResults(courseId, "def-hash");

                Assert.That(loaded, Has.Count.EqualTo(1));
                Assert.That(loaded[0].RunId, Is.EqualTo(relationRun.RunId));
                Assert.That(loaded[0].TrackResults.Single().ScoreId, Is.EqualTo(score.Id));
                Assert.That(loaded[0].TrackResults.Single().ScoreHash, Is.EqualTo(score.Hash));
                Assert.That(loaded[0].TrackResults.Single().StartHealth, Is.EqualTo(0.42).Within(1e-9));
                Assert.That(loaded[0].TrackResults.Single().EndHealth, Is.EqualTo(0.76).Within(1e-9));
                Assert.That(JsonConvert.DeserializeObject<GameplayEnvironment>(loaded[0].EnvironmentSnapshotJson), Is.EqualTo(environment));

                ScoreInfo? actual = store.LoadVerifiedScore(loaded[0], loaded[0].TrackResults.Single());
                Assert.That(actual, Is.Not.Null);
                Assert.That(actual!.ID, Is.EqualTo(score.Id));
                Assert.That(actual.Hash, Is.EqualTo(score.Hash));
                Assert.That(actual.DanMode, Is.True);
                Assert.That(actual.Ruleset.OnlineID, Is.EqualTo(3));
            });
        }

        [Test]
        public void ProjectsFailedAndAbortedRunsWithVerifiedPassedTracks()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                TestScore failedPassed = createScore(realm, "failed-pass-md5", "failed-pass-score", 111);
                TestScore abortedPassed = createScore(realm, "aborted-pass-md5", "aborted-pass-score", 222);
                store.SaveDefinition(createDefinition(courseId));

                var failed = new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    CourseId = courseId,
                    CourseName = "失败尝试",
                    ContentHash = "def-hash",
                    Status = CourseRunStatus.Failed,
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(300),
                    EnvironmentSnapshotJson = JsonConvert.SerializeObject(createEnvironment()),
                    TrackResults = { createTrack(failedPassed) },
                };
                var aborted = new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    CourseId = courseId,
                    CourseName = "中止尝试",
                    ContentHash = "def-hash",
                    Status = CourseRunStatus.Aborted,
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(400),
                    EnvironmentSnapshotJson = JsonConvert.SerializeObject(createEnvironment()),
                    TrackResults = { createTrack(abortedPassed) },
                };

                store.SaveRunResult(failed);
                store.SaveRunResult(aborted);

                var loaded = store.LoadRunResults(courseId);
                Assert.That(loaded.Select(run => run.Status), Is.EqualTo(new[] { CourseRunStatus.Aborted, CourseRunStatus.Failed }));
                Assert.That(loaded.Select(run => run.TrackResults.Single().ScoreId), Is.EqualTo(new[] { abortedPassed.Id, failedPassed.Id }));
                Assert.That(loaded.Select(run => run.Aggregate.TotalScore), Is.EqualTo(new long[] { 222, 111 }));
            });
        }

        [Test]
        public void LoadRunResultsUsesVerifiedScoreModsWhenRunSnapshotHasNone()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                TestScore modScore = createScore(realm, "mods-md5", "mods-score", modsJson: """[{"acronym":"DT"}]""");
                TestScore noModScore = createScore(realm, "nomod-md5", "nomod-score");
                store.SaveDefinition(createDefinition(courseId));

                var environment = JsonConvert.SerializeObject(createEnvironment());
                var modRun = new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    CourseId = courseId,
                    CourseName = "有 Mod",
                    ContentHash = "def-hash",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(600),
                    EnvironmentSnapshotJson = environment,
                    TrackResults = { createTrack(modScore) },
                };
                var noModRun = new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    CourseId = courseId,
                    CourseName = "无 Mod",
                    ContentHash = "def-hash",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(700),
                    EnvironmentSnapshotJson = environment,
                    TrackResults = { createTrack(noModScore) },
                };
                store.SaveRunResult(modRun);
                store.SaveRunResult(noModRun);

                var loaded = store.LoadRunResults(courseId).ToDictionary(run => run.RunId);

                Assert.That(CourseHistoryScreen.GetVerifiedModsSummary(loaded[modRun.RunId]), Is.EqualTo("DT"));
                Assert.That(CourseHistoryScreen.GetVerifiedModsSummary(loaded[noModRun.RunId]), Is.EqualTo("NoMod"));
            });
        }

        [Test]
        public void MissingOrMismatchedRealmScoresBecomeUnavailableTracks()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                TestScore changedScore = createScore(realm, "changed-md5", "before-change");
                TestScore deletedScore = createScore(realm, "deleted-md5", "deleted-score");
                store.SaveDefinition(createDefinition(courseId));

                var run = new CourseRunResult
                {
                    CourseId = courseId,
                    CourseName = "降级尝试",
                    ContentHash = "def-hash",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(500),
                    EnvironmentSnapshotJson = JsonConvert.SerializeObject(createEnvironment()),
                    TrackResults =
                    {
                        createTrack(changedScore, 1),
                        createTrack(deletedScore, 2),
                    },
                };
                store.SaveRunResult(run);

                realm.Run(r => r.Write(() =>
                {
                    r.Find<ScoreInfo>(changedScore.Id)!.Hash = "after-change";
                    r.Find<ScoreInfo>(deletedScore.Id)!.DeletePending = true;
                }));

                var loaded = store.LoadRunResults(courseId).Single();

                Assert.That(loaded.TrackResults.Select(track => track.State), Is.All.EqualTo(CourseTrackState.ImportFailed));
                Assert.That(loaded.TrackResults.Select(track => track.Statistics.Count), Is.All.EqualTo(0));
                Assert.That(loaded.TrackResults.All(track => store.LoadVerifiedScore(loaded, track) == null), Is.True);
                Assert.That(loaded.Aggregate.TotalScore, Is.EqualTo(0));
            });
        }

        [Test]
        public void RenamedDefinitionProjectsCurrentNameWithoutChangingContentHashOrOutdatedFlag()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                TestScore score = createScore(realm, "md5-1", "rename-score", totalScore: 555_555);

                var definition = createDefinition(courseId);
                definition.Name = "原始卡组名";
                string originalHash = CourseContentHash.Compute(definition);
                definition.ContentHash = originalHash;
                store.SaveDefinition(definition);

                var sourceRun = new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    CourseId = courseId,
                    CourseName = "原始卡组名",
                    ContentHash = originalHash,
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(900),
                    EnvironmentSnapshotJson = JsonConvert.SerializeObject(createEnvironment()),
                    ModsJson = "[]",
                    TrackResults = { createTrack(score) },
                };
                store.SaveRunResult(sourceRun);

                var originalHistory = CourseHistoryScreen.LoadHistoryEntries(store, definition);
                Assert.That(originalHistory.Single().Run.CourseName, Is.EqualTo("原始卡组名"));
                Assert.That(originalHistory.Single().Run.IsOutdatedVersion, Is.False);

                var staleDefinitionSnapshot = new CourseDefinition
                {
                    CourseId = definition.CourseId,
                    Name = definition.Name,
                    ContentHash = definition.ContentHash,
                };

                definition.Name = "改名后卡组";
                string renamedHash = CourseContentHash.Compute(definition);
                Assert.That(renamedHash, Is.EqualTo(originalHash));
                definition.ContentHash = renamedHash;
                store.SaveDefinition(definition);

                var persistedRelation = relationStore.LoadRuns(courseId).Single();
                Assert.That(persistedRelation.CourseContentHash, Is.EqualTo(originalHash));
                Assert.That(persistedRelation.Status, Is.EqualTo(DanCourseRunStatus.Cleared));

                var projected = store.LoadRunResults(courseId, renamedHash).Single();
                Assert.That(projected.CourseName, Is.EqualTo("改名后卡组"));
                Assert.That(projected.ContentHash, Is.EqualTo(originalHash));
                Assert.That(projected.IsOutdatedVersion, Is.False);
                Assert.That(projected.RelationInvalid, Is.False);
                Assert.That(store.LoadVerifiedScore(projected, projected.TrackResults.Single())?.ID, Is.EqualTo(score.Id));

                var historyEntry = CourseHistoryScreen.LoadHistoryEntries(store, staleDefinitionSnapshot).Single();
                Assert.That(historyEntry.Run.CourseName, Is.EqualTo("改名后卡组"));
                Assert.That(historyEntry.Run.IsOutdatedVersion, Is.False);

                var resultsProjection = CourseResultsScreen.CreateVerifiedProjection(store, sourceRun, renamedHash);
                Assert.That(resultsProjection.Run.CourseName, Is.EqualTo("改名后卡组"));
                Assert.That(resultsProjection.Run.IsOutdatedVersion, Is.False);
                Assert.That(resultsProjection.Scores.ContainsKey(score.Id), Is.True);
            });
        }

        [Test]
        public void InvalidRelationRemainsDiagnosableWithoutScoresOrGhostEligibility()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                var index = new CourseScoreIndex(relationStore);
                using var store = new CourseStore(storage, database, index, relationStore, realm);
                TestScore firstScore = createScore(realm, "md5-1", "score-hash-1", totalScore: 111);
                TestScore mismatchedScore = createScore(realm, "md5-2", "score-hash-2", totalScore: 222);
                CourseDefinition definition = createDefinition(courseId);
                definition.Tracks.Add(new CourseTrackEntry
                {
                    BeatmapMd5 = "md5-2",
                    Snapshot = new CourseBeatmapSnapshot { RulesetShortName = "mania", Title = "曲目二" },
                });
                store.SaveDefinition(definition);

                CourseTrackResult secondTrack = createTrack(mismatchedScore, order: 2);
                secondTrack.ScoreHash = "wrong-score-hash";

                var source = new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    CourseId = courseId,
                    CourseName = definition.Name,
                    ContentHash = definition.ContentHash,
                    Status = CourseRunStatus.Cleared,
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(800),
                    EnvironmentSnapshotJson = JsonConvert.SerializeObject(createEnvironment()),
                    TrackResults =
                    {
                        createTrack(firstScore, order: 1),
                        secondTrack,
                    },
                };

                store.SaveRunResult(source);

                var persistedRelation = relationStore.LoadRuns(courseId).Single();
                Assert.That(persistedRelation.Status, Is.EqualTo(DanCourseRunStatus.Invalid));
                Assert.That(persistedRelation.InvalidReason, Is.EqualTo("score_hash_mismatch"));
                Assert.That(persistedRelation.Tracks.Select(track => track.Status), Is.All.EqualTo(DanCourseTrackStatus.Invalid));
                Assert.That(persistedRelation.Tracks.Select(track => track.InvalidReason), Is.All.EqualTo("score_hash_mismatch"));
                Assert.That(index.IsCourseScore(firstScore.Id), Is.False);
                Assert.That(index.IsCourseScore(mismatchedScore.Id), Is.False);

                CourseRunResult projected = store.LoadRunResults(courseId).Single();
                Assert.That(projected.RelationInvalid, Is.True);
                Assert.That(projected.InvalidReason, Is.EqualTo("score_hash_mismatch"));
                Assert.That(projected.TrackResults.Select(track => track.State), Is.All.EqualTo(CourseTrackState.ImportFailed));
                Assert.That(projected.TrackResults.Select(track => track.InvalidReason), Is.All.EqualTo("score_hash_mismatch"));
                Assert.That(projected.Aggregate.TotalScore, Is.Zero);
                Assert.That(projected.Aggregate.OverallAccuracy, Is.Zero);
                Assert.That(projected.Aggregate.EndHealth, Is.Zero);
                Assert.That(projected.Aggregate.Statistics, Is.Empty);
                Assert.That(projected.TrackResults.All(track => store.LoadVerifiedScore(projected, track) == null), Is.True);
                Assert.That(CourseSelectScreen.CountClearedRuns(new[] { projected }), Is.Zero);

                var invalidPanel = new CourseScorePanelContainer(projected.TrackResults);
                Assert.That(projected.TrackResults.Select(track => track.Order), Is.EqualTo(new[] { 1, 2 }));
                Assert.That(invalidPanel.VerifiedScoresInTrackOrder, Is.EqualTo(new ScoreInfo?[] { null, null }));
                Assert.That(CourseScorePanelContainer.GetTrackHealthText(projected.TrackResults[0], hasVerifiedScore: false), Is.EqualTo("不可用"));

                var resultProjection = CourseResultsScreen.CreateVerifiedProjection(store, source, definition.ContentHash);
                Assert.That(resultProjection.Run.RelationInvalid, Is.True);
                Assert.That(resultProjection.Run.InvalidReason, Is.EqualTo("score_hash_mismatch"));
                Assert.That(resultProjection.Scores, Is.Empty);
                Assert.That(resultProjection.Environment, Is.Null);
                Assert.That(CourseResultsScreen.GetRunStatusText(resultProjection.Run), Is.EqualTo("关系不可用"));
                Assert.That(CourseResultsScreen.GetRunDiagnosticText(resultProjection.Run), Does.Contain("score_hash_mismatch"));

                var history = CourseHistoryScreen.LoadHistoryEntries(store, definition);
                Assert.That(history, Has.Count.EqualTo(1));
                Assert.That(history[0].Run.RelationInvalid, Is.True);
                Assert.That(CourseHistoryScreen.HasVerifiedStatistics(history[0].Run), Is.False);
                Assert.That(CourseHistoryScreen.GetRunStatusText(history[0].Run), Is.EqualTo("关系不可用"));
                Assert.That(CourseHistoryScreen.GetRunDiagnosticText(history[0].Run), Does.Contain("score_hash_mismatch"));
                Assert.That(CourseScorePanelContainer.GetUnavailableMessage(projected.TrackResults[0]), Does.Contain("score_hash_mismatch"));
            });
        }

        [Test]
        public void PersistsInProgressScoreNotFoundAsTerminalDiagnosticHistory()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                TestScore score = createScore(realm, "recover-md5", "recover-score");
                var run = new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    CourseId = courseId,
                    CourseName = "恢复关系",
                    ContentHash = "def-hash",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(200),
                    Status = CourseRunStatus.InProgress,
                    TrackResults = { createTrack(score) },
                };

                using (var missingRealmStore = new CourseStore(storage, database, null, relationStore))
                    missingRealmStore.SaveRunResult(run);

                var invalid = relationStore.LoadRuns(courseId).Single();
                Assert.That(invalid.Status, Is.EqualTo(DanCourseRunStatus.Invalid));
                Assert.That(invalid.CompletedAtMs, Is.Null);
                Assert.That(invalid.InvalidReason, Is.EqualTo("score_not_found"));

                run.Status = CourseRunStatus.Aborted;
                run.Date = DateTimeOffset.FromUnixTimeMilliseconds(300);
                using var recoveredStore = new CourseStore(storage, database, null, relationStore, realm);
                recoveredStore.SaveRunResult(run);

                var history = recoveredStore.LoadRunResults(courseId, "def-hash");
                Assert.That(history, Has.Count.EqualTo(1));
                Assert.That(history[0].RunId, Is.EqualTo(run.RunId));
                Assert.That(history[0].Status, Is.EqualTo(CourseRunStatus.Aborted));
                Assert.That(history[0].RelationInvalid, Is.False);
                Assert.That(history[0].TrackResults.Single().ScoreId, Is.EqualTo(score.Id));
            });
        }

        [Test]
        public void LoadRunResultsFiltersByCourse()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                TestScore score1 = createScore(realm, "md5-1", "score-hash-1");
                TestScore score2 = createScore(realm, "md5-2", "score-hash-2");

                store.SaveRunResult(new CourseRunResult
                {
                    CourseId = courseId,
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(200),
                    TrackResults = { createTrack(score1) },
                });
                store.SaveRunResult(new CourseRunResult
                {
                    CourseId = otherCourseId,
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(300),
                    TrackResults = { createTrack(score2) },
                });

                Assert.That(store.LoadRunResults(courseId), Has.Count.EqualTo(1));
                Assert.That(store.LoadRunResults(courseId).Select(r => r.CourseId), Is.All.EqualTo(courseId));
            });
        }

        [Test]
        public void CorruptFilesAreSkippedWithoutCrashing()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                store.SaveDefinition(createDefinition(courseId));
                TestScore score = createScore(realm, "md5-1", "score-hash");
                store.SaveRunResult(new CourseRunResult
                {
                    CourseId = courseId,
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(200),
                    TrackResults = { createTrack(score) },
                });

                // 分别向两个子目录写入垃圾内容。
                writeGarbage(storage, CourseStore.DEFINITIONS_DIRECTORY);
                writeGarbage(storage, CourseStore.RESULTS_DIRECTORY);

                Assert.That(store.LoadAllDefinitions(), Has.Count.EqualTo(1));
                Assert.That(store.LoadRunResults(courseId), Has.Count.EqualTo(1));
                Assert.That(store.LoadDefinition(courseId), Is.Not.Null);
            });
        }

        [Test]
        public void BlankAndNullLiteralFilesAreSkipped()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                store.SaveDefinition(createDefinition(courseId));
                TestScore score = createScore(realm, "md5-1", "score-hash");
                store.SaveRunResult(new CourseRunResult
                {
                    CourseId = courseId,
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(200),
                    TrackResults = { createTrack(score) },
                });

                // 0 字节空文件与字面量 "null" 文件均按损坏处理跳过，不产生随机 Guid 的幽灵对象。
                string root = storage.GetFullPath(CourseStore.ROOT_DIRECTORY);
                File.WriteAllText(Path.Combine(root, CourseStore.DEFINITIONS_DIRECTORY, "blank.json"), string.Empty);
                File.WriteAllText(Path.Combine(root, CourseStore.DEFINITIONS_DIRECTORY, "null-literal.json"), "null");
                File.WriteAllText(Path.Combine(root, CourseStore.RESULTS_DIRECTORY, "blank.json"), string.Empty);
                File.WriteAllText(Path.Combine(root, CourseStore.RESULTS_DIRECTORY, "null-literal.json"), "null");

                Assert.That(store.LoadAllDefinitions(), Has.Count.EqualTo(1));
                Assert.That(store.LoadAllDefinitions().Single().CourseId, Is.EqualTo(courseId));
                Assert.That(store.LoadRunResults(courseId), Has.Count.EqualTo(1));
                Assert.That(store.LoadDefinition(courseId), Is.Not.Null);
            });
        }

        [Test]
        public void DefinitionsRemainInJsonAndNewRunsUseLocalProfileRelations()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var store = new CourseStore(storage, database, null, relationStore, realm);
                store.SaveDefinition(createDefinition(courseId));
                TestScore score = createScore(realm, "md5-1", "score-hash");
                var run = new CourseRunResult
                {
                    CourseId = courseId,
                    CourseName = "存档卡组",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(200),
                    TrackResults = { createTrack(score) },
                };

                store.SaveRunResult(run);

                string root = storage.GetFullPath(CourseStore.ROOT_DIRECTORY);
                Assert.That(Directory.GetFiles(Path.Combine(root, CourseStore.DEFINITIONS_DIRECTORY)), Has.Length.EqualTo(1));
                Assert.That(File.Exists(Path.Combine(root, CourseDatabase.DATABASE_FILENAME)), Is.False);
                Assert.That(Directory.GetFiles(Path.Combine(root, CourseStore.RESULTS_DIRECTORY)), Is.Empty);
                Assert.That(relationStore.LoadRuns(courseId).Select(r => r.RunId), Is.EqualTo(new[] { run.RunId }));
                Assert.That(store.SqliteStore.LoadRun(run.RunId), Is.Null);
            });
        }

        [Test]
        public void LegacyResultsJsonMigratedIdempotently()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(LegacyResultsJsonMigratedIdempotently)}");
            string root = storage.GetFullPath(CourseStore.ROOT_DIRECTORY, true);
            string resultsDir = Path.Combine(root, CourseStore.RESULTS_DIRECTORY);
            Directory.CreateDirectory(resultsDir);

            Guid legacyRunId = Guid.Parse("77777777-7777-7777-7777-777777777777");
            string legacyJson = """
                                {
                                  "schemaVersion": 1,
                                  "runId": "77777777-7777-7777-7777-777777777777",
                                  "courseId": "44444444-4444-4444-4444-444444444444",
                                  "courseName": "旧版段位",
                                  "contentHash": "legacy-hash",
                                  "date": "2026-01-02T03:04:05+00:00",
                                  "aggregate": {
                                    "totalScore": 987654,
                                    "overallAccuracy": 0.96,
                                    "rank": "S",
                                    "endHealth": 0.72
                                  },
                                  "trackResults": [
                                    {
                                      "order": 1,
                                      "beatmapMd5": "legacy-md5-1",
                                      "totalScore": 987654,
                                      "accuracy": 0.96,
                                      "rank": "S",
                                      "endHealth": 0.72
                                    }
                                  ]
                                }
                                """;
            File.WriteAllText(Path.Combine(resultsDir, $"{legacyRunId}.json"), legacyJson);
            File.WriteAllText(Path.Combine(resultsDir, "corrupted.json"), "{ invalid");

            using var db = new CourseDatabase(storage);
            var store = new CourseStore(storage, db);

            var firstLoad = store.LoadRunResults(courseId, "legacy-hash");
            Assert.That(firstLoad, Has.Count.EqualTo(1));
            Assert.That(firstLoad[0].RunId, Is.EqualTo(legacyRunId));
            Assert.That(firstLoad[0].CourseName, Is.EqualTo("旧版段位"));
            Assert.That(firstLoad[0].Status, Is.EqualTo(CourseRunStatus.Cleared));
            Assert.That(firstLoad[0].DanHash, Is.Not.Empty);
            Assert.That(firstLoad[0].IsOutdatedVersion, Is.False);
            Assert.That(firstLoad[0].TrackResults, Has.Count.EqualTo(1));
            Assert.That(firstLoad[0].TrackResults[0].State, Is.EqualTo(CourseTrackState.Passed));

            // 第二次打开相同目录，幂等迁移不会重复导入。
            var secondStore = new CourseStore(storage, db);
            Assert.That(secondStore.SqliteStore.MigrateLegacyResultsIfNeeded(storage.GetStorageForDirectory(CourseStore.ROOT_DIRECTORY).GetStorageForDirectory(CourseStore.RESULTS_DIRECTORY)), Is.EqualTo(0));
            Assert.That(secondStore.LoadRunResults(courseId), Has.Count.EqualTo(1));
        }

        [Test]
        public void DeleteCourseRemovesDefinitionSqliteRunsLegacyJsonAndIndexEntries()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                var index = new CourseScoreIndex(relationStore);
                using var store = new CourseStore(storage, database, index, relationStore, realm);

                TestScore targetScore1 = createScore(realm, "m1", "h1");
                TestScore targetScore2 = createScore(realm, "m2", "h2");
                TestScore otherScore = createScore(realm, "m3", "h3");

                store.SaveDefinition(createDefinition(courseId));
                store.SaveDefinition(createDefinition(otherCourseId));

                var targetRun1 = new CourseRunResult
                {
                    CourseId = courseId,
                    CourseName = "目标段位",
                    ContentHash = "def-hash",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(200),
                    TrackResults = { createTrack(targetScore1) },
                };
                var targetRun2 = new CourseRunResult
                {
                    CourseId = courseId,
                    CourseName = "目标段位",
                    ContentHash = "def-hash",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(300),
                    TrackResults = { createTrack(targetScore2) },
                };
                var otherRun = new CourseRunResult
                {
                    CourseId = otherCourseId,
                    CourseName = "保留段位",
                    ContentHash = "def-hash",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(400),
                    TrackResults = { createTrack(otherScore) },
                };

                store.SaveRunResult(targetRun1);
                store.SaveRunResult(targetRun2);
                store.SaveRunResult(otherRun);

                string resultsDir = Path.Combine(storage.GetFullPath(CourseStore.ROOT_DIRECTORY, true), CourseStore.RESULTS_DIRECTORY);
                Directory.CreateDirectory(resultsDir);
                string targetLegacyPath = Path.Combine(resultsDir, $"{targetRun1.RunId}.json");
                string otherLegacyPath = Path.Combine(resultsDir, $"{otherRun.RunId}.json");
                File.WriteAllText(targetLegacyPath, CourseJson.Serialize(targetRun1));
                File.WriteAllText(otherLegacyPath, CourseJson.Serialize(otherRun));

                int indexChanges = 0;
                index.IndexChanged += () => indexChanges++;

                store.DeleteCourse(courseId);

                Assert.That(store.LoadDefinition(courseId), Is.Null);
                Assert.That(store.LoadAllDefinitions().Select(d => d.CourseId), Is.EqualTo(new[] { otherCourseId }));
                Assert.That(store.LoadRunResults(courseId), Is.Empty);
                Assert.That(store.LoadRunResults(otherCourseId), Has.Count.EqualTo(1));
                Assert.That(File.Exists(targetLegacyPath), Is.False);
                Assert.That(File.Exists(otherLegacyPath), Is.True);
                Assert.That(index.IsCourseScore(targetScore1.Id), Is.False);
                Assert.That(index.IsCourseScore(targetScore2.Id), Is.False);
                Assert.That(index.IsCourseScore(otherScore.Id), Is.True);
                Assert.That(indexChanges, Is.EqualTo(1));
            });
        }

        [Test]
        public void DeleteRunRemovesSingleRunLegacyJsonAndIndexEntry()
        {
            RunTestWithRealm((realm, storage) =>
            {
                using var database = new CourseDatabase(storage);
                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                var index = new CourseScoreIndex(relationStore);
                using var store = new CourseStore(storage, database, index, relationStore, realm);

                TestScore score1 = createScore(realm, "m1", "h1");
                TestScore score2 = createScore(realm, "m2", "h2");

                store.SaveDefinition(createDefinition(courseId));

                var run1 = new CourseRunResult
                {
                    CourseId = courseId,
                    CourseName = "存档卡组",
                    ContentHash = "def-hash",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(200),
                    TrackResults = { createTrack(score1) },
                };
                var run2 = new CourseRunResult
                {
                    CourseId = courseId,
                    CourseName = "存档卡组",
                    ContentHash = "def-hash",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(300),
                    TrackResults = { createTrack(score2) },
                };

                store.SaveRunResult(run1);
                store.SaveRunResult(run2);

                string resultsDir = Path.Combine(storage.GetFullPath(CourseStore.ROOT_DIRECTORY, true), CourseStore.RESULTS_DIRECTORY);
                Directory.CreateDirectory(resultsDir);
                string run1LegacyPath = Path.Combine(resultsDir, $"{run1.RunId}.json");
                File.WriteAllText(run1LegacyPath, CourseJson.Serialize(run1));

                int indexChanges = 0;
                index.IndexChanged += () => indexChanges++;

                store.DeleteRun(run1.RunId);

                Assert.That(store.LoadDefinition(courseId), Is.Not.Null);
                Assert.That(store.LoadRunResults(courseId).Select(r => r.RunId), Is.EqualTo(new[] { run2.RunId }));
                Assert.That(relationStore.LoadTracks(run1.RunId), Is.Empty);
                Assert.That(File.Exists(run1LegacyPath), Is.False);
                Assert.That(index.IsCourseScore(score1.Id), Is.False);
                Assert.That(index.IsCourseScore(score2.Id), Is.True);
                Assert.That(indexChanges, Is.EqualTo(1));
            });
        }

        [Test]
        public void DeleteNonExistentCourseAndRunAreIdempotent()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(DeleteNonExistentCourseAndRunAreIdempotent)}");
            using var db = new CourseDatabase(storage);
            var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            var index = new CourseScoreIndex(relationStore);
            var store = new CourseStore(storage, db, index, relationStore);

            int indexChanges = 0;
            index.IndexChanged += () => indexChanges++;

            Assert.DoesNotThrow(() => store.DeleteCourse(Guid.NewGuid()));
            Assert.DoesNotThrow(() => store.DeleteRun(Guid.NewGuid()));
            Assert.That(indexChanges, Is.EqualTo(0));
        }

        private static TestScore createScore(RealmAccess realm, string beatmapMd5, string scoreHash, long totalScore = 1000, string modsJson = "")
        {
            Guid scoreId = Guid.Empty;

            realm.Run(r =>
            {
                r.Write(() =>
                {
                    var ruleset = r.All<RulesetInfo>().FirstOrDefault(existing => existing.OnlineID == 3);
                    if (ruleset == null)
                    {
                        ruleset = new ManiaRuleset().RulesetInfo;
                        r.Add(ruleset);
                    }

                    var beatmap = new BeatmapInfo(ruleset)
                    {
                        Hash = $"beatmap-{scoreHash}",
                        MD5Hash = beatmapMd5,
                    };
                    r.Add(beatmap);

                    var score = new ScoreInfo(beatmap, ruleset)
                    {
                        Hash = scoreHash,
                        DanMode = true,
                        TotalScore = totalScore,
                        Accuracy = 0.98,
                        Rank = ScoreRank.S,
                        ModsJson = modsJson,
                        StatisticsJson = """{"Good":1,"Perfect":99}""",
                        MaximumStatisticsJson = """{"Perfect":100}""",
                    };
                    r.Add(score);
                    scoreId = score.ID;
                });
            });

            return new TestScore(scoreId, scoreHash, beatmapMd5);
        }

        private static CourseTrackResult createTrack(TestScore score, int order = 1, double startHealth = 1, double endHealth = 0.6)
            => new CourseTrackResult
            {
                Order = order,
                BeatmapMd5 = score.BeatmapMd5,
                ScoreId = score.Id,
                ScoreHash = score.Hash,
                State = CourseTrackState.Passed,
                Date = DateTimeOffset.FromUnixTimeMilliseconds(150 + order),
                StartHealth = startHealth,
                EndHealth = endHealth,
            };

        private readonly record struct TestScore(Guid Id, string Hash, string BeatmapMd5);

        private static void writeGarbage(Storage storage, string subDirectory)
        {
            string path = Path.Combine(storage.GetFullPath(CourseStore.ROOT_DIRECTORY), subDirectory, "corrupted.json");
            File.WriteAllText(path, "{ this is not valid json !!!");
        }
    }
}
