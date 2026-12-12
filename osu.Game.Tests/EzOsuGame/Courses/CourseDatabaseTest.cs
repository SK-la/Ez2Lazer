// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.Scoring;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseDatabaseTest
    {
        [Test]
        public void InitializesWalModeAndSchemaVersion()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseDatabaseTest)}-{nameof(InitializesWalModeAndSchemaVersion)}");
            using var db = new CourseDatabase(storage);

            string journalMode = db.Read(conn =>
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "PRAGMA journal_mode;";
                return (cmd.ExecuteScalar() as string ?? string.Empty).ToLowerInvariant();
            });

            int schemaVersion = db.Read(CourseDatabase.ReadSchemaVersion);

            Assert.That(File.Exists(db.DatabasePath), Is.True);
            Assert.That(journalMode, Is.EqualTo("wal"));
            Assert.That(schemaVersion, Is.EqualTo(CourseDatabase.SCHEMA_VERSION));
        }

        [Test]
        public void IncrementalMigrationPreservesExistingRowsWithoutDrop()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseDatabaseTest)}-{nameof(IncrementalMigrationPreservesExistingRowsWithoutDrop)}");
            string root = storage.GetStorageForDirectory(CourseStore.ROOT_DIRECTORY).GetFullPath(string.Empty, true);
            Directory.CreateDirectory(root);
            string dbPath = Path.Combine(root, CourseDatabase.DATABASE_FILENAME);
            Guid existingRunId = Guid.Parse("11111111-2222-3333-4444-555555555555");
            Guid existingCourseId = Guid.Parse("66666666-7777-8888-9999-aaaaaaaaaaaa");

            // 构造缺少新增列的早期精简表结构（schema_version = 0），并预置历史记录。
            using (var rawConn = new SqliteConnection($"Data Source={dbPath};Cache=Shared;Mode=ReadWriteCreate"))
            {
                rawConn.Open();
                using var cmd = rawConn.CreateCommand();
                cmd.CommandText = """
                                  CREATE TABLE meta (key TEXT PRIMARY KEY NOT NULL, value TEXT NOT NULL);
                                  INSERT INTO meta (key, value) VALUES ('schema_version', '0');
                                  CREATE TABLE course_runs (
                                      run_id TEXT PRIMARY KEY NOT NULL,
                                      course_id TEXT NOT NULL,
                                      played_at_utc TEXT NOT NULL
                                  );
                                  CREATE TABLE course_run_tracks (
                                      run_id TEXT NOT NULL,
                                      track_order INTEGER NOT NULL,
                                      PRIMARY KEY (run_id, track_order)
                                  );
                                  INSERT INTO course_runs (run_id, course_id, played_at_utc)
                                  VALUES ($run_id, $course_id, '2026-01-01T00:00:00.0000000+00:00');
                                  INSERT INTO course_run_tracks (run_id, track_order)
                                  VALUES ($run_id, 1);
                                  """;
                cmd.Parameters.AddWithValue("$run_id", existingRunId.ToString("N"));
                cmd.Parameters.AddWithValue("$course_id", existingCourseId.ToString("N"));
                cmd.ExecuteNonQuery();
            }

            using var db = new CourseDatabase(storage);
            var store = new CourseSqliteStore(db);

            var migrated = store.LoadRun(existingRunId);
            Assert.That(migrated, Is.Not.Null);
            Assert.That(migrated!.CourseId, Is.EqualTo(existingCourseId));
            Assert.That(migrated.TrackResults, Has.Count.EqualTo(1));
            Assert.That(migrated.TrackResults[0].Order, Is.EqualTo(1));
            Assert.That(db.Read(CourseDatabase.ReadSchemaVersion), Is.EqualTo(CourseDatabase.SCHEMA_VERSION));
        }

        [Test]
        public void TwoPhasePendingToPassedTransactionUpdatesDanHashAtomically()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseDatabaseTest)}-{nameof(TwoPhasePendingToPassedTransactionUpdatesDanHashAtomically)}");
            using var db = new CourseDatabase(storage);
            var store = new CourseSqliteStore(db);

            Guid runId = Guid.NewGuid();
            Guid courseId = Guid.NewGuid();
            Guid scoreId1 = Guid.NewGuid();
            Guid scoreId2 = Guid.NewGuid();

            store.BeginRun(new CourseRunResult
            {
                RunId = runId,
                CourseId = courseId,
                CourseName = "十段",
                ContentHash = "course-content-v1",
                Date = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero),
                EnvironmentSnapshotJson = "{\"dan\":true}",
                ModsJson = "[]",
            });

            store.RecordPendingTrack(runId, new CourseTrackResult
            {
                Order = 1,
                BeatmapMd5 = "md5-track-1",
                ScoreId = scoreId1,
                StartHealth = 1.0,
                EndHealth = 0.85,
            });

            var duringPending = store.LoadRun(runId);
            Assert.That(duringPending, Is.Not.Null);
            Assert.That(duringPending!.Status, Is.EqualTo(CourseRunStatus.InProgress));
            Assert.That(duringPending.TrackResults, Has.Count.EqualTo(1));
            Assert.That(duringPending.TrackResults[0].State, Is.EqualTo(CourseTrackState.Pending));

            string danHashAfterTrack1 = store.CompleteTrack(
                runId,
                trackOrder: 1,
                scoreId: scoreId1,
                scoreHash: "realm-hash-1",
                targetState: CourseTrackState.Passed,
                endHealth: 0.85,
                danHealth: 0.85);

            Assert.That(danHashAfterTrack1, Is.Not.Empty);

            store.RecordPendingTrack(runId, new CourseTrackResult
            {
                Order = 2,
                BeatmapMd5 = "md5-track-2",
                ScoreId = scoreId2,
                StartHealth = 0.85,
                EndHealth = 0.62,
            });

            string danHashAfterTrack2 = store.CompleteTrack(
                runId,
                trackOrder: 2,
                scoreId: scoreId2,
                scoreHash: "realm-hash-2",
                targetState: CourseTrackState.Passed,
                endHealth: 0.62,
                danHealth: 0.62);

            Assert.That(danHashAfterTrack2, Is.Not.EqualTo(danHashAfterTrack1));

            string finalDanHash = store.FinalizeRun(
                runId,
                CourseRunStatus.Cleared,
                failedTrackIndex: null,
                new CourseAggregateStatistics
                {
                    TotalScore = 1_800_000,
                    OverallAccuracy = 0.965,
                    Rank = ScoreRank.S,
                    EndHealth = 0.62,
                });

            Assert.That(finalDanHash, Is.EqualTo(danHashAfterTrack2));

            var loaded = store.LoadRunByDanHash(finalDanHash);
            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded!.Status, Is.EqualTo(CourseRunStatus.Cleared));
            Assert.That(loaded.DanHash, Is.EqualTo(finalDanHash));
            Assert.That(loaded.TrackResults, Has.Count.EqualTo(2));
            Assert.That(loaded.TrackResults[0].DanHash, Is.EqualTo(finalDanHash));
            Assert.That(loaded.TrackResults[1].DanHash, Is.EqualTo(finalDanHash));
            Assert.That(loaded.TrackResults[1].DanHealth, Is.EqualTo(0.62));
            Assert.That(CourseDanHash.VerifyScore(loaded, scoreId1, "realm-hash-1"), Is.True);
            Assert.That(CourseDanHash.VerifyScore(loaded, scoreId2, "realm-hash-2"), Is.True);

            var byScore = store.LoadTrackByScoreId(scoreId2);
            Assert.That(byScore, Is.Not.Null);
            Assert.That(byScore!.Value.Track.Order, Is.EqualTo(2));
        }

        [Test]
        public void DeleteRunsByCourseRemovesOnlyTargetCourseRows()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseDatabaseTest)}-{nameof(DeleteRunsByCourseRemovesOnlyTargetCourseRows)}");
            using var db = new CourseDatabase(storage);
            var store = new CourseSqliteStore(db);

            Guid targetCourse = Guid.NewGuid();
            Guid keepCourse = Guid.NewGuid();

            var targetRun = new CourseRunResult
            {
                CourseId = targetCourse,
                CourseName = "待删段位",
                TrackResults =
                {
                    new CourseTrackResult { Order = 1, BeatmapMd5 = "t1", ScoreId = Guid.NewGuid(), State = CourseTrackState.Passed },
                    new CourseTrackResult { Order = 2, BeatmapMd5 = "t2", ScoreId = Guid.NewGuid(), State = CourseTrackState.Passed },
                },
            };
            var keepRun = new CourseRunResult
            {
                CourseId = keepCourse,
                CourseName = "保留段位",
                TrackResults =
                {
                    new CourseTrackResult { Order = 1, BeatmapMd5 = "k1", ScoreId = Guid.NewGuid(), State = CourseTrackState.Passed },
                },
            };

            store.SaveRunResult(targetRun);
            store.SaveRunResult(keepRun);

            var deleted = store.DeleteRunsByCourse(targetCourse);
            Assert.That(deleted, Is.EqualTo(new[] { targetRun.RunId }));
            Assert.That(store.LoadRun(targetRun.RunId), Is.Null);
            Assert.That(store.LoadRun(keepRun.RunId), Is.Not.Null);

            long remainingTracks = db.Read(conn =>
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM course_run_tracks;";
                return Convert.ToInt64(cmd.ExecuteScalar());
            });
            Assert.That(remainingTracks, Is.EqualTo(1));

            // 对不存在的卡组重复删除保持幂等。
            Assert.That(store.DeleteRunsByCourse(targetCourse), Is.Empty);
        }
    }
}
