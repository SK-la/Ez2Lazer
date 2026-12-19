// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.Scoring;

using FrameworkStorage = osu.Framework.Platform.Storage;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    /// <summary>
    /// 供 <see cref="CourseScoreIndex"/> 内存建索引使用的轻量单曲行投影。
    /// </summary>
    public readonly record struct CourseIndexTrackRow(
        Guid RunId,
        string DanHash,
        string CourseName,
        CourseRunStatus RunStatus,
        int TrackOrder,
        Guid? ScoreId,
        string ScoreHash,
        CourseTrackState State);

    /// <summary>
    /// 基于 <see cref="CourseDatabase"/> 的 Course 成绩仓储：承担整局读写、两阶段 <c>pending → passed</c> 事务、
    /// 双 Hash 同步更新以及历史 <c>EzCourses/Results/*.json</c> 幂等迁移。
    /// </summary>
    public sealed class CourseSqliteStore
    {
        private readonly CourseDatabase database;

        public CourseSqliteStore(CourseDatabase database)
        {
            ArgumentNullException.ThrowIfNull(database);
            this.database = database;
        }

        /// <summary>
        /// 整局写入或更新（幂等 Upsert）；若 <see cref="CourseRunResult.DanHash"/> 为空则自动计算并同步至每条单曲记录。
        /// </summary>
        public void SaveRunResult(CourseRunResult run)
        {
            ArgumentNullException.ThrowIfNull(run);

            string danHash = string.IsNullOrWhiteSpace(run.DanHash)
                ? CourseDanHash.Compute(run)
                : run.DanHash.Trim();

            run.DanHash = danHash;

            foreach (var track in run.TrackResults)
                track.DanHash = danHash;

            database.Write((connection, transaction) =>
            {
                upsertRunRow(connection, transaction, run);

                using (var deleteTracks = connection.CreateCommand())
                {
                    deleteTracks.Transaction = transaction;
                    deleteTracks.CommandText = "DELETE FROM course_run_tracks WHERE run_id = $run_id;";
                    deleteTracks.Parameters.AddWithValue("$run_id", formatGuid(run.RunId));
                    deleteTracks.ExecuteNonQuery();
                }

                foreach (var track in run.TrackResults.OrderBy(t => t.Order))
                    upsertTrackRow(connection, transaction, run.RunId, track);
            });
        }

        /// <summary>
        /// 两阶段事务入口：开启一次 <see cref="CourseRunStatus.InProgress"/> 连打记录。
        /// </summary>
        public void BeginRun(CourseRunResult run)
        {
            ArgumentNullException.ThrowIfNull(run);
            run.Status = CourseRunStatus.InProgress;

            database.Write((connection, transaction) =>
            {
                upsertRunRow(connection, transaction, run);
            });
        }

        /// <summary>
        /// 两阶段事务第 1 阶段：在导入单曲成绩至 Realm 前预先写入 <c>pending</c> 轨道行。
        /// </summary>
        public void RecordPendingTrack(Guid runId, CourseTrackResult track)
        {
            ArgumentNullException.ThrowIfNull(track);
            track.State = CourseTrackState.Pending;

            database.Write((connection, transaction) =>
            {
                upsertTrackRow(connection, transaction, runId, track);
            });
        }

        /// <summary>
        /// 两阶段事务第 2 阶段：在单事务内推进单曲状态（<c>passed</c>/<c>failed</c>/<c>import_failed</c>）；
        /// 当转入 <see cref="CourseTrackState.Passed"/> 时，同步重算并更新该局 <c>course_runs.dan_hash</c>
        /// 与全部 <c>course_run_tracks.dan_hash</c>。
        /// </summary>
        public string CompleteTrack(
            Guid runId,
            int trackOrder,
            Guid? scoreId,
            string scoreHash,
            CourseTrackState targetState,
            double endHealth,
            double? danHealth = null,
            CourseTrackResult? updatedSnapshot = null)
        {
            return database.Write((connection, transaction) =>
            {
                string runIdText = formatGuid(runId);

                if (updatedSnapshot != null)
                {
                    updatedSnapshot.Order = trackOrder;
                    updatedSnapshot.ScoreId = scoreId;
                    updatedSnapshot.ScoreHash = scoreHash ?? string.Empty;
                    updatedSnapshot.State = targetState;
                    updatedSnapshot.EndHealth = endHealth;
                    updatedSnapshot.DanHealth = danHealth;
                    upsertTrackRow(connection, transaction, runId, updatedSnapshot);
                }
                else
                {
                    using var cmd = connection.CreateCommand();
                    cmd.Transaction = transaction;
                    cmd.CommandText = """
                                      UPDATE course_run_tracks
                                      SET score_id = $score_id,
                                          score_hash = $score_hash,
                                          state = $state,
                                          end_health = $end_health,
                                          dan_health = $dan_health
                                      WHERE run_id = $run_id AND track_order = $track_order;
                                      """;
                    cmd.Parameters.AddWithValue("$score_id", scoreId.HasValue ? formatGuid(scoreId.Value) : DBNull.Value);
                    cmd.Parameters.AddWithValue("$score_hash", scoreHash ?? string.Empty);
                    cmd.Parameters.AddWithValue("$state", targetState.ToDbValue());
                    cmd.Parameters.AddWithValue("$end_health", endHealth);
                    cmd.Parameters.AddWithValue("$dan_health", danHealth.HasValue ? danHealth.Value : DBNull.Value);
                    cmd.Parameters.AddWithValue("$run_id", runIdText);
                    cmd.Parameters.AddWithValue("$track_order", trackOrder);
                    cmd.ExecuteNonQuery();
                }

                if (targetState == CourseTrackState.Passed)
                    return recomputeAndStampDanHash(connection, transaction, runId);

                return readRunDanHash(connection, transaction, runIdText);
            });
        }

        /// <summary>
        /// 整局结案：在单事务内更新状态、聚合统计并同步重算刷新 <c>course_runs.dan_hash</c> 与全部轨道的 <c>dan_hash</c>。
        /// </summary>
        public string FinalizeRun(Guid runId, CourseRunStatus status, int? failedTrackIndex, CourseAggregateStatistics aggregate)
        {
            ArgumentNullException.ThrowIfNull(aggregate);

            return database.Write((connection, transaction) =>
            {
                string runIdText = formatGuid(runId);

                using (var cmd = connection.CreateCommand())
                {
                    cmd.Transaction = transaction;
                    cmd.CommandText = """
                                      UPDATE course_runs
                                      SET status = $status,
                                          failed_track_index = $failed_track_index,
                                          final_health = $final_health,
                                          total_score = $total_score,
                                          overall_accuracy = $overall_accuracy,
                                          overall_rank = $overall_rank,
                                          aggregate_statistics_json = $aggregate_statistics_json
                                      WHERE run_id = $run_id;
                                      """;
                    cmd.Parameters.AddWithValue("$status", status.ToString());
                    cmd.Parameters.AddWithValue("$failed_track_index", failedTrackIndex.HasValue ? failedTrackIndex.Value : DBNull.Value);
                    cmd.Parameters.AddWithValue("$final_health", aggregate.EndHealth);
                    cmd.Parameters.AddWithValue("$total_score", aggregate.TotalScore);
                    cmd.Parameters.AddWithValue("$overall_accuracy", aggregate.OverallAccuracy);
                    cmd.Parameters.AddWithValue("$overall_rank", aggregate.Rank.ToString());
                    cmd.Parameters.AddWithValue("$aggregate_statistics_json", CourseJson.Serialize(aggregate));
                    cmd.Parameters.AddWithValue("$run_id", runIdText);
                    cmd.ExecuteNonQuery();
                }

                return recomputeAndStampDanHash(connection, transaction, runId);
            });
        }

        /// <summary>读取某卡组的全部历史成绩（按时间倒序）。</summary>
        public List<CourseRunResult> LoadRunResults(Guid courseId, string? currentContentHash = null)
        {
            return database.Read(connection =>
            {
                var runs = new List<CourseRunResult>();

                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = """
                                      SELECT run_id, dan_hash, course_id, course_name_snapshot, course_content_hash,
                                             played_at_utc, status, failed_track_index, final_health, total_score,
                                             overall_accuracy, overall_rank, aggregate_statistics_json,
                                             environment_snapshot_json, mods_json
                                      FROM course_runs
                                      WHERE course_id = $course_id
                                      ORDER BY played_at_utc DESC;
                                      """;
                    cmd.Parameters.AddWithValue("$course_id", formatGuid(courseId));

                    using var reader = cmd.ExecuteReader();

                    while (reader.Read())
                        runs.Add(readRunRow(reader));
                }

                foreach (var run in runs)
                {
                    run.TrackResults = loadTracksForRun(connection, null, run.RunId);

                    if (!string.IsNullOrEmpty(currentContentHash))
                        run.IsOutdatedVersion = !string.Equals(run.ContentHash, currentContentHash, StringComparison.Ordinal);
                }

                return runs.OrderByDescending(r => r.Date).ToList();
            });
        }

        public CourseRunResult? LoadRun(Guid runId)
        {
            return database.Read(connection => loadRunInternal(connection, null, runId));
        }

        public CourseRunResult? LoadRunByDanHash(string danHash)
        {
            if (string.IsNullOrWhiteSpace(danHash))
                return null;

            return database.Read(connection =>
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = """
                                  SELECT run_id
                                  FROM course_runs
                                  WHERE dan_hash = $dan_hash
                                  LIMIT 1;
                                  """;
                cmd.Parameters.AddWithValue("$dan_hash", danHash.Trim());

                if (cmd.ExecuteScalar() is not string runIdText || !Guid.TryParseExact(runIdText, "N", out Guid runId))
                    return null;

                return loadRunInternal(connection, null, runId);
            });
        }

        public (CourseRunResult Run, CourseTrackResult Track)? LoadTrackByScoreId(Guid scoreId)
        {
            return database.Read<(CourseRunResult, CourseTrackResult)?>(connection =>
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = """
                                  SELECT run_id, track_order
                                  FROM course_run_tracks
                                  WHERE score_id = $score_id
                                  LIMIT 1;
                                  """;
                cmd.Parameters.AddWithValue("$score_id", formatGuid(scoreId));

                using var reader = cmd.ExecuteReader();

                if (!reader.Read())
                    return null;

                if (!Guid.TryParseExact(reader.GetString(0), "N", out Guid runId))
                    return null;

                int trackOrder = reader.GetInt32(1);
                reader.Close();

                var run = loadRunInternal(connection, null, runId);
                var track = run?.TrackResults.FirstOrDefault(t => t.Order == trackOrder);
                return run != null && track != null ? (run, track) : null;
            });
        }

        /// <summary>读取全部轨道的轻量投影行，供 <see cref="CourseScoreIndex"/> 启动建索引使用。</summary>
        public List<CourseIndexTrackRow> LoadIndexTrackRows()
        {
            return database.Read(connection =>
            {
                var rows = new List<CourseIndexTrackRow>();

                using var cmd = connection.CreateCommand();
                cmd.CommandText = """
                                  SELECT r.run_id, r.dan_hash, r.course_name_snapshot, r.status,
                                         t.track_order, t.score_id, t.score_hash, t.state
                                  FROM course_run_tracks t
                                  INNER JOIN course_runs r ON r.run_id = t.run_id
                                  ORDER BY r.run_id, t.track_order ASC;
                                  """;

                using var reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    if (!Guid.TryParseExact(reader.GetString(0), "N", out Guid runId))
                        continue;

                    Guid? scoreId = null;

                    if (!reader.IsDBNull(5) && Guid.TryParseExact(reader.GetString(5), "N", out Guid parsedScoreId))
                        scoreId = parsedScoreId;

                    rows.Add(new CourseIndexTrackRow(
                        runId,
                        reader.GetString(1),
                        reader.GetString(2),
                        parseRunStatus(reader.GetString(3)),
                        reader.GetInt32(4),
                        scoreId,
                        reader.GetString(6),
                        CourseTrackStateExtensions.ParseDbValue(reader.GetString(7))));
                }

                return rows;
            });
        }

        /// <summary>删除指定连打记录（连带级联清理其轨道行）。</summary>
        public void DeleteRun(Guid runId)
        {
            database.Write((connection, transaction) =>
            {
                string runIdText = formatGuid(runId);

                using (var delTracks = connection.CreateCommand())
                {
                    delTracks.Transaction = transaction;
                    delTracks.CommandText = "DELETE FROM course_run_tracks WHERE run_id = $run_id;";
                    delTracks.Parameters.AddWithValue("$run_id", runIdText);
                    delTracks.ExecuteNonQuery();
                }

                using (var delRun = connection.CreateCommand())
                {
                    delRun.Transaction = transaction;
                    delRun.CommandText = "DELETE FROM course_runs WHERE run_id = $run_id;";
                    delRun.Parameters.AddWithValue("$run_id", runIdText);
                    delRun.ExecuteNonQuery();
                }
            });
        }

        /// <summary>
        /// 在单事务内按 <c>course_id</c> 删除指定卡组的全部历史连打记录及轨道行，
        /// 返回被删除的 <c>run_id</c> 列表以便同步清理 <see cref="CourseScoreIndex"/>。
        /// </summary>
        public List<Guid> DeleteRunsByCourse(Guid courseId)
        {
            return database.Write((connection, transaction) =>
            {
                string courseIdText = formatGuid(courseId);
                var deletedRunIds = new List<Guid>();

                using (var selectRuns = connection.CreateCommand())
                {
                    selectRuns.Transaction = transaction;
                    selectRuns.CommandText = "SELECT run_id FROM course_runs WHERE course_id = $course_id;";
                    selectRuns.Parameters.AddWithValue("$course_id", courseIdText);

                    using var reader = selectRuns.ExecuteReader();

                    while (reader.Read())
                    {
                        if (Guid.TryParseExact(reader.GetString(0), "N", out Guid runId))
                            deletedRunIds.Add(runId);
                    }
                }

                using (var delTracks = connection.CreateCommand())
                {
                    delTracks.Transaction = transaction;
                    delTracks.CommandText = """
                                            DELETE FROM course_run_tracks
                                            WHERE run_id IN (SELECT run_id FROM course_runs WHERE course_id = $course_id);
                                            """;
                    delTracks.Parameters.AddWithValue("$course_id", courseIdText);
                    delTracks.ExecuteNonQuery();
                }

                using (var delRuns = connection.CreateCommand())
                {
                    delRuns.Transaction = transaction;
                    delRuns.CommandText = "DELETE FROM course_runs WHERE course_id = $course_id;";
                    delRuns.Parameters.AddWithValue("$course_id", courseIdText);
                    delRuns.ExecuteNonQuery();
                }

                return deletedRunIds;
            });
        }

        /// <summary>
        /// 首次建库时幂等迁移既有 <c>EzCourses/Results/*.json</c> 历史成绩至 SQLite；
        /// 损坏/空白文件跳过记日志，已存在的 <c>run_id</c> 忽略不覆写，不删除源 JSON 文件。
        /// </summary>
        public int MigrateLegacyResultsIfNeeded(FrameworkStorage legacyResultsStorage)
        {
            ArgumentNullException.ThrowIfNull(legacyResultsStorage);

            bool alreadyMigrated = database.Read(connection =>
                string.Equals(CourseDatabase.TryGetMeta(connection, CourseDatabase.META_KEY_LEGACY_JSON_MIGRATED), "1", StringComparison.Ordinal));

            if (alreadyMigrated)
                return 0;

            var parsedRuns = new List<CourseRunResult>();

            foreach (string file in legacyResultsStorage.GetFiles(string.Empty, "*.json"))
            {
                try
                {
                    using var stream = legacyResultsStorage.GetStream(file);

                    if (stream == null)
                        continue;

                    using var reader = new StreamReader(stream);
                    var run = CourseJson.Parse<CourseRunResult>(reader.ReadToEnd());

                    if (string.IsNullOrWhiteSpace(run.DanHash))
                        run.DanHash = CourseDanHash.Compute(run);

                    foreach (var track in run.TrackResults)
                    {
                        if (string.IsNullOrWhiteSpace(track.DanHash))
                            track.DanHash = run.DanHash;
                    }

                    parsedRuns.Add(run);
                }
                catch (Exception e)
                {
                    Logger.Log($"[Ez] Course 历史成绩 {file} 迁移读取失败，已跳过：{e.Message}", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                }
            }

            return database.Write((connection, transaction) =>
            {
                if (string.Equals(CourseDatabase.TryGetMeta(connection, CourseDatabase.META_KEY_LEGACY_JSON_MIGRATED, transaction), "1", StringComparison.Ordinal))
                    return 0;

                int imported = 0;

                foreach (var run in parsedRuns)
                {
                    if (insertRunIfAbsent(connection, transaction, run))
                    {
                        foreach (var track in run.TrackResults.OrderBy(t => t.Order))
                            insertTrackIfAbsent(connection, transaction, run.RunId, track);

                        imported++;
                    }
                }

                CourseDatabase.SetMeta(connection, CourseDatabase.META_KEY_LEGACY_JSON_MIGRATED, "1", transaction);
                return imported;
            });
        }

        private static string recomputeAndStampDanHash(SqliteConnection connection, SqliteTransaction transaction, Guid runId)
        {
            var run = loadRunInternal(connection, transaction, runId);

            if (run == null)
                return string.Empty;

            string danHash = CourseDanHash.Compute(run);
            string runIdText = formatGuid(runId);

            using (var updateRun = connection.CreateCommand())
            {
                updateRun.Transaction = transaction;
                updateRun.CommandText = "UPDATE course_runs SET dan_hash = $dan_hash WHERE run_id = $run_id;";
                updateRun.Parameters.AddWithValue("$dan_hash", danHash);
                updateRun.Parameters.AddWithValue("$run_id", runIdText);
                updateRun.ExecuteNonQuery();
            }

            using (var updateTracks = connection.CreateCommand())
            {
                updateTracks.Transaction = transaction;
                updateTracks.CommandText = "UPDATE course_run_tracks SET dan_hash = $dan_hash WHERE run_id = $run_id;";
                updateTracks.Parameters.AddWithValue("$dan_hash", danHash);
                updateTracks.Parameters.AddWithValue("$run_id", runIdText);
                updateTracks.ExecuteNonQuery();
            }

            return danHash;
        }

        private static string readRunDanHash(SqliteConnection connection, SqliteTransaction transaction, string runIdText)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "SELECT dan_hash FROM course_runs WHERE run_id = $run_id LIMIT 1;";
            cmd.Parameters.AddWithValue("$run_id", runIdText);
            return cmd.ExecuteScalar() as string ?? string.Empty;
        }

        private static CourseRunResult? loadRunInternal(SqliteConnection connection, SqliteTransaction? transaction, Guid runId)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                              SELECT run_id, dan_hash, course_id, course_name_snapshot, course_content_hash,
                                     played_at_utc, status, failed_track_index, final_health, total_score,
                                     overall_accuracy, overall_rank, aggregate_statistics_json,
                                     environment_snapshot_json, mods_json
                              FROM course_runs
                              WHERE run_id = $run_id
                              LIMIT 1;
                              """;
            cmd.Parameters.AddWithValue("$run_id", formatGuid(runId));

            using var reader = cmd.ExecuteReader();

            if (!reader.Read())
                return null;

            var run = readRunRow(reader);
            reader.Close();

            run.TrackResults = loadTracksForRun(connection, transaction, run.RunId);
            return run;
        }

        private static List<CourseTrackResult> loadTracksForRun(SqliteConnection connection, SqliteTransaction? transaction, Guid runId)
        {
            var tracks = new List<CourseTrackResult>();

            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                              SELECT track_order, beatmap_md5, score_id, score_hash, dan_hash,
                                     state, start_health, end_health, dan_health, snapshot_json
                              FROM course_run_tracks
                              WHERE run_id = $run_id
                              ORDER BY track_order ASC;
                              """;
            cmd.Parameters.AddWithValue("$run_id", formatGuid(runId));

            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                CourseTrackResult track;
                string snapshotJson = reader.GetString(9);

                try
                {
                    track = !string.IsNullOrWhiteSpace(snapshotJson)
                        ? CourseJson.Parse<CourseTrackResult>(snapshotJson)
                        : new CourseTrackResult();
                }
                catch
                {
                    track = new CourseTrackResult();
                }

                track.Order = reader.GetInt32(0);
                track.BeatmapMd5 = reader.GetString(1);
                track.ScoreId = !reader.IsDBNull(2) && Guid.TryParseExact(reader.GetString(2), "N", out Guid scoreId) ? scoreId : null;
                track.ScoreHash = reader.GetString(3);
                track.DanHash = reader.GetString(4);
                track.State = CourseTrackStateExtensions.ParseDbValue(reader.GetString(5));
                track.StartHealth = reader.GetDouble(6);
                track.EndHealth = reader.GetDouble(7);
                track.DanHealth = reader.IsDBNull(8) ? null : reader.GetDouble(8);

                tracks.Add(track);
            }

            return tracks;
        }

        private static CourseRunResult readRunRow(SqliteDataReader reader)
        {
            CourseAggregateStatistics aggregate;
            string aggregateJson = reader.GetString(12);

            try
            {
                aggregate = !string.IsNullOrWhiteSpace(aggregateJson)
                    ? CourseJson.Parse<CourseAggregateStatistics>(aggregateJson)
                    : new CourseAggregateStatistics();
            }
            catch
            {
                aggregate = new CourseAggregateStatistics();
            }

            aggregate.EndHealth = reader.GetDouble(8);
            aggregate.TotalScore = reader.GetInt64(9);
            aggregate.OverallAccuracy = reader.GetDouble(10);
            aggregate.Rank = parseScoreRank(reader.GetString(11));

            DateTimeOffset playedAt = DateTimeOffset.TryParse(reader.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedDate)
                ? parsedDate
                : DateTimeOffset.MinValue;

            return new CourseRunResult
            {
                RunId = Guid.ParseExact(reader.GetString(0), "N"),
                DanHash = reader.GetString(1),
                CourseId = Guid.ParseExact(reader.GetString(2), "N"),
                CourseName = reader.GetString(3),
                ContentHash = reader.GetString(4),
                Date = playedAt,
                Status = parseRunStatus(reader.GetString(6)),
                FailedTrackIndex = reader.IsDBNull(7) ? null : reader.GetInt32(7),
                Aggregate = aggregate,
                EnvironmentSnapshotJson = reader.GetString(13),
                ModsJson = reader.GetString(14),
            };
        }

        private static void upsertRunRow(SqliteConnection connection, SqliteTransaction transaction, CourseRunResult run)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                              INSERT INTO course_runs (
                                  run_id, dan_hash, course_id, course_name_snapshot, course_content_hash,
                                  played_at_utc, status, failed_track_index, final_health, total_score,
                                  overall_accuracy, overall_rank, aggregate_statistics_json,
                                  environment_snapshot_json, mods_json
                              )
                              VALUES (
                                  $run_id, $dan_hash, $course_id, $course_name_snapshot, $course_content_hash,
                                  $played_at_utc, $status, $failed_track_index, $final_health, $total_score,
                                  $overall_accuracy, $overall_rank, $aggregate_statistics_json,
                                  $environment_snapshot_json, $mods_json
                              )
                              ON CONFLICT(run_id) DO UPDATE SET
                                  dan_hash = excluded.dan_hash,
                                  course_id = excluded.course_id,
                                  course_name_snapshot = excluded.course_name_snapshot,
                                  course_content_hash = excluded.course_content_hash,
                                  played_at_utc = excluded.played_at_utc,
                                  status = excluded.status,
                                  failed_track_index = excluded.failed_track_index,
                                  final_health = excluded.final_health,
                                  total_score = excluded.total_score,
                                  overall_accuracy = excluded.overall_accuracy,
                                  overall_rank = excluded.overall_rank,
                                  aggregate_statistics_json = excluded.aggregate_statistics_json,
                                  environment_snapshot_json = excluded.environment_snapshot_json,
                                  mods_json = excluded.mods_json;
                              """;
            bindRunParameters(cmd, run);
            cmd.ExecuteNonQuery();
        }

        private static bool insertRunIfAbsent(SqliteConnection connection, SqliteTransaction transaction, CourseRunResult run)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                              INSERT OR IGNORE INTO course_runs (
                                  run_id, dan_hash, course_id, course_name_snapshot, course_content_hash,
                                  played_at_utc, status, failed_track_index, final_health, total_score,
                                  overall_accuracy, overall_rank, aggregate_statistics_json,
                                  environment_snapshot_json, mods_json
                              )
                              VALUES (
                                  $run_id, $dan_hash, $course_id, $course_name_snapshot, $course_content_hash,
                                  $played_at_utc, $status, $failed_track_index, $final_health, $total_score,
                                  $overall_accuracy, $overall_rank, $aggregate_statistics_json,
                                  $environment_snapshot_json, $mods_json
                              );
                              """;
            bindRunParameters(cmd, run);
            return cmd.ExecuteNonQuery() > 0;
        }

        private static void upsertTrackRow(SqliteConnection connection, SqliteTransaction transaction, Guid runId, CourseTrackResult track)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                              INSERT INTO course_run_tracks (
                                  run_id, track_order, beatmap_md5, score_id, score_hash, dan_hash,
                                  state, start_health, end_health, dan_health, snapshot_json
                              )
                              VALUES (
                                  $run_id, $track_order, $beatmap_md5, $score_id, $score_hash, $dan_hash,
                                  $state, $start_health, $end_health, $dan_health, $snapshot_json
                              )
                              ON CONFLICT(run_id, track_order) DO UPDATE SET
                                  beatmap_md5 = excluded.beatmap_md5,
                                  score_id = excluded.score_id,
                                  score_hash = excluded.score_hash,
                                  dan_hash = excluded.dan_hash,
                                  state = excluded.state,
                                  start_health = excluded.start_health,
                                  end_health = excluded.end_health,
                                  dan_health = excluded.dan_health,
                                  snapshot_json = excluded.snapshot_json;
                              """;
            bindTrackParameters(cmd, runId, track);
            cmd.ExecuteNonQuery();
        }

        private static void insertTrackIfAbsent(SqliteConnection connection, SqliteTransaction transaction, Guid runId, CourseTrackResult track)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                              INSERT OR IGNORE INTO course_run_tracks (
                                  run_id, track_order, beatmap_md5, score_id, score_hash, dan_hash,
                                  state, start_health, end_health, dan_health, snapshot_json
                              )
                              VALUES (
                                  $run_id, $track_order, $beatmap_md5, $score_id, $score_hash, $dan_hash,
                                  $state, $start_health, $end_health, $dan_health, $snapshot_json
                              );
                              """;
            bindTrackParameters(cmd, runId, track);
            cmd.ExecuteNonQuery();
        }

        private static void bindRunParameters(SqliteCommand cmd, CourseRunResult run)
        {
            var aggregate = run.Aggregate ?? new CourseAggregateStatistics();

            cmd.Parameters.AddWithValue("$run_id", formatGuid(run.RunId));
            cmd.Parameters.AddWithValue("$dan_hash", run.DanHash ?? string.Empty);
            cmd.Parameters.AddWithValue("$course_id", formatGuid(run.CourseId));
            cmd.Parameters.AddWithValue("$course_name_snapshot", run.CourseName ?? string.Empty);
            cmd.Parameters.AddWithValue("$course_content_hash", run.ContentHash ?? string.Empty);
            cmd.Parameters.AddWithValue("$played_at_utc", run.Date.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$status", run.Status.ToString());
            cmd.Parameters.AddWithValue("$failed_track_index", run.FailedTrackIndex.HasValue ? run.FailedTrackIndex.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("$final_health", aggregate.EndHealth);
            cmd.Parameters.AddWithValue("$total_score", aggregate.TotalScore);
            cmd.Parameters.AddWithValue("$overall_accuracy", aggregate.OverallAccuracy);
            cmd.Parameters.AddWithValue("$overall_rank", aggregate.Rank.ToString());
            cmd.Parameters.AddWithValue("$aggregate_statistics_json", CourseJson.Serialize(aggregate));
            cmd.Parameters.AddWithValue("$environment_snapshot_json", run.EnvironmentSnapshotJson ?? string.Empty);
            cmd.Parameters.AddWithValue("$mods_json", run.ModsJson ?? string.Empty);
        }

        private static void bindTrackParameters(SqliteCommand cmd, Guid runId, CourseTrackResult track)
        {
            cmd.Parameters.AddWithValue("$run_id", formatGuid(runId));
            cmd.Parameters.AddWithValue("$track_order", track.Order);
            cmd.Parameters.AddWithValue("$beatmap_md5", track.BeatmapMd5 ?? string.Empty);
            cmd.Parameters.AddWithValue("$score_id", track.ScoreId.HasValue ? formatGuid(track.ScoreId.Value) : DBNull.Value);
            cmd.Parameters.AddWithValue("$score_hash", track.ScoreHash ?? string.Empty);
            cmd.Parameters.AddWithValue("$dan_hash", track.DanHash ?? string.Empty);
            cmd.Parameters.AddWithValue("$state", track.State.ToDbValue());
            cmd.Parameters.AddWithValue("$start_health", track.StartHealth);
            cmd.Parameters.AddWithValue("$end_health", track.EndHealth);
            cmd.Parameters.AddWithValue("$dan_health", track.DanHealth.HasValue ? track.DanHealth.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("$snapshot_json", CourseJson.Serialize(track));
        }

        private static string formatGuid(Guid id) => id.ToString("N");

        private static CourseRunStatus parseRunStatus(string? value) =>
            Enum.TryParse<CourseRunStatus>(value, true, out var status) ? status : CourseRunStatus.Cleared;

        private static ScoreRank parseScoreRank(string? value) =>
            Enum.TryParse<ScoreRank>(value, true, out var rank) ? rank : ScoreRank.D;
    }
}
