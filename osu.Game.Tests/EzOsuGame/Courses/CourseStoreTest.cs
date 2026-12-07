// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseStoreTest
    {
        private static readonly Guid courseId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly Guid otherCourseId = Guid.Parse("55555555-5555-5555-5555-555555555555");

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
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(RunResultRoundTripAndOutdatedMarking)}");
            using var store = new CourseStore(storage);
            var run = new CourseRunResult
            {
                CourseId = courseId,
                CourseName = "存档卡组",
                ContentHash = "v1",
                Aggregate = new CourseAggregateStatistics { TotalScore = 1_234_567, OverallAccuracy = 0.98, Rank = ScoreRank.S, EndHealth = 0.6 },
                TrackResults =
                {
                    new CourseTrackResult
                    {
                        Order = 1,
                        BeatmapMd5 = "md5-1",
                        TotalScore = 1_234_567,
                        Accuracy = 0.98,
                        Rank = ScoreRank.S,
                        Statistics = { { HitResult.Perfect, 100 } },
                    },
                },
            };

            store.SaveRunResult(run);

            var sameVersion = store.LoadRunResults(courseId, "v1");
            Assert.That(sameVersion, Has.Count.EqualTo(1));
            Assert.That(sameVersion[0].Aggregate.TotalScore, Is.EqualTo(1_234_567));
            Assert.That(sameVersion[0].Aggregate.Rank, Is.EqualTo(ScoreRank.S));
            Assert.That(sameVersion[0].IsOutdatedVersion, Is.False);

            var outdated = store.LoadRunResults(courseId, "v2");
            Assert.That(outdated[0].IsOutdatedVersion, Is.True);
        }

        [Test]
        public void LoadRunResultsFiltersByCourse()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(LoadRunResultsFiltersByCourse)}");
            using var store = new CourseStore(storage);

            store.SaveRunResult(new CourseRunResult { CourseId = courseId });
            store.SaveRunResult(new CourseRunResult { CourseId = otherCourseId });

            Assert.That(store.LoadRunResults(courseId).Select(r => r.CourseId), Is.All.EqualTo(courseId));
        }

        [Test]
        public void CorruptFilesAreSkippedWithoutCrashing()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(CorruptFilesAreSkippedWithoutCrashing)}");
            using var store = new CourseStore(storage);
            store.SaveDefinition(createDefinition(courseId));
            store.SaveRunResult(new CourseRunResult { CourseId = courseId });

            // 分别向两个子目录写入垃圾内容。
            writeGarbage(storage, CourseStore.DEFINITIONS_DIRECTORY);
            writeGarbage(storage, CourseStore.RESULTS_DIRECTORY);

            Assert.That(store.LoadAllDefinitions(), Has.Count.EqualTo(1));
            Assert.That(store.LoadRunResults(courseId), Has.Count.EqualTo(1));
            Assert.That(store.LoadDefinition(courseId), Is.Not.Null);
        }

        [Test]
        public void BlankAndNullLiteralFilesAreSkipped()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(BlankAndNullLiteralFilesAreSkipped)}");
            using var store = new CourseStore(storage);
            store.SaveDefinition(createDefinition(courseId));
            store.SaveRunResult(new CourseRunResult { CourseId = courseId });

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
        }

        [Test]
        public void DefinitionsInJsonAndResultsInSqlite()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(DefinitionsInJsonAndResultsInSqlite)}");
            using var store = new CourseStore(storage);

            store.SaveDefinition(createDefinition(courseId));
            store.SaveRunResult(new CourseRunResult { CourseId = courseId });

            string root = storage.GetFullPath(CourseStore.ROOT_DIRECTORY);
            Assert.That(Directory.GetFiles(Path.Combine(root, CourseStore.DEFINITIONS_DIRECTORY)), Has.Length.EqualTo(1));
            Assert.That(File.Exists(Path.Combine(root, CourseDatabase.DATABASE_FILENAME)), Is.True);
            Assert.That(Directory.GetFiles(Path.Combine(root, CourseStore.RESULTS_DIRECTORY)), Is.Empty);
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
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(DeleteCourseRemovesDefinitionSqliteRunsLegacyJsonAndIndexEntries)}");
            using var db = new CourseDatabase(storage);
            var sqlite = new CourseSqliteStore(db);
            var index = new CourseScoreIndex(sqlite);
            var store = new CourseStore(storage, db, index);

            Guid targetScore1 = Guid.NewGuid();
            Guid targetScore2 = Guid.NewGuid();
            Guid otherScore = Guid.NewGuid();

            store.SaveDefinition(createDefinition(courseId));
            store.SaveDefinition(createDefinition(otherCourseId));

            var targetRun1 = new CourseRunResult
            {
                CourseId = courseId,
                CourseName = "目标段位",
                TrackResults = { new CourseTrackResult { Order = 1, BeatmapMd5 = "m1", ScoreId = targetScore1, ScoreHash = "h1", State = CourseTrackState.Passed } },
            };
            var targetRun2 = new CourseRunResult
            {
                CourseId = courseId,
                CourseName = "目标段位",
                TrackResults = { new CourseTrackResult { Order = 1, BeatmapMd5 = "m2", ScoreId = targetScore2, ScoreHash = "h2", State = CourseTrackState.Passed } },
            };
            var otherRun = new CourseRunResult
            {
                CourseId = otherCourseId,
                CourseName = "保留段位",
                TrackResults = { new CourseTrackResult { Order = 1, BeatmapMd5 = "m3", ScoreId = otherScore, ScoreHash = "h3", State = CourseTrackState.Passed } },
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
            Assert.That(index.IsCourseScore(targetScore1), Is.False);
            Assert.That(index.IsCourseScore(targetScore2), Is.False);
            Assert.That(index.IsCourseScore(otherScore), Is.True);
            Assert.That(indexChanges, Is.EqualTo(1));
        }

        [Test]
        public void DeleteRunRemovesSingleRunLegacyJsonAndIndexEntry()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(DeleteRunRemovesSingleRunLegacyJsonAndIndexEntry)}");
            using var db = new CourseDatabase(storage);
            var sqlite = new CourseSqliteStore(db);
            var index = new CourseScoreIndex(sqlite);
            var store = new CourseStore(storage, db, index);

            Guid score1 = Guid.NewGuid();
            Guid score2 = Guid.NewGuid();

            store.SaveDefinition(createDefinition(courseId));

            var run1 = new CourseRunResult
            {
                CourseId = courseId,
                CourseName = "存档卡组",
                TrackResults = { new CourseTrackResult { Order = 1, BeatmapMd5 = "m1", ScoreId = score1, ScoreHash = "h1", State = CourseTrackState.Passed } },
            };
            var run2 = new CourseRunResult
            {
                CourseId = courseId,
                CourseName = "存档卡组",
                TrackResults = { new CourseTrackResult { Order = 1, BeatmapMd5 = "m2", ScoreId = score2, ScoreHash = "h2", State = CourseTrackState.Passed } },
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
            Assert.That(sqlite.LoadRun(run1.RunId), Is.Null);
            Assert.That(File.Exists(run1LegacyPath), Is.False);
            Assert.That(index.IsCourseScore(score1), Is.False);
            Assert.That(index.IsCourseScore(score2), Is.True);
            Assert.That(indexChanges, Is.EqualTo(1));
        }

        [Test]
        public void DeleteNonExistentCourseAndRunAreIdempotent()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseStoreTest)}-{nameof(DeleteNonExistentCourseAndRunAreIdempotent)}");
            using var db = new CourseDatabase(storage);
            var sqlite = new CourseSqliteStore(db);
            var index = new CourseScoreIndex(sqlite);
            var store = new CourseStore(storage, db, index);

            int indexChanges = 0;
            index.IndexChanged += () => indexChanges++;

            Assert.DoesNotThrow(() => store.DeleteCourse(Guid.NewGuid()));
            Assert.DoesNotThrow(() => store.DeleteRun(Guid.NewGuid()));
            Assert.That(indexChanges, Is.EqualTo(0));
        }

        private static void writeGarbage(TemporaryNativeStorage storage, string subDirectory)
        {
            string path = Path.Combine(storage.GetFullPath(CourseStore.ROOT_DIRECTORY), subDirectory, "corrupted.json");
            File.WriteAllText(path, "{ this is not valid json !!!");
        }
    }
}
