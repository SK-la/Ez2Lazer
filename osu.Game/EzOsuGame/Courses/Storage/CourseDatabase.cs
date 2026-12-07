// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using System.Threading;
using Microsoft.Data.Sqlite;

using FrameworkStorage = osu.Framework.Platform.Storage;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    /// <summary>
    /// 独立 Course 成绩数据库（<c>EzCourses/courses.sqlite</c>）的连接策略、增量 Schema 迁移与生命周期管理。
    /// </summary>
    /// <remarks>
    /// <c>course_runs</c> 与 <c>course_run_tracks</c> 属于不可再生历史数据，任何版本演进必须走增量迁移，严禁删表重建。
    /// </remarks>
    public sealed class CourseDatabase : IDisposable
    {
        public const string DATABASE_FILENAME = "courses.sqlite";
        public const int SCHEMA_VERSION = 1;

        public const string META_KEY_SCHEMA_VERSION = "schema_version";
        public const string META_KEY_LEGACY_JSON_MIGRATED = "legacy_json_migrated";

        private readonly FrameworkStorage courseRootStorage;
        private bool initialised;
        private string dbPath = string.Empty;
        private bool isDisposed;

        public CourseDatabase(FrameworkStorage storage)
        {
            ArgumentNullException.ThrowIfNull(storage);
            courseRootStorage = storage.GetStorageForDirectory(CourseStore.ROOT_DIRECTORY);
        }

        /// <summary>数据库文件完整路径（在首次初始化后可用）。</summary>
        public string DatabasePath
        {
            get
            {
                lock (Sync)
                {
                    EnsureInitialised();
                    return dbPath;
                }
            }
        }

        /// <summary>保护本库读写与初始化的共享锁。</summary>
        public Lock Sync { get; } = new Lock();

        public void EnsureInitialised()
        {
            lock (Sync)
            {
                if (initialised)
                    return;

                dbPath = courseRootStorage.GetFullPath(DATABASE_FILENAME, true);

                using var connection = Open();
                EnsureSchema(connection);
                initialised = true;
            }
        }

        public SqliteConnection Open()
        {
            var connection = new SqliteConnection($"Data Source={dbPath};Cache=Shared;Mode=ReadWriteCreate");
            connection.Open();

            using (var pragma = connection.CreateCommand())
            {
                pragma.CommandText = "PRAGMA foreign_keys=ON;";
                pragma.ExecuteNonQuery();
            }

            return connection;
        }

        /// <summary>在共享锁内以只读连接执行查询。</summary>
        public T Read<T>(Func<SqliteConnection, T> action)
        {
            ArgumentNullException.ThrowIfNull(action);

            lock (Sync)
            {
                EnsureInitialised();
                using var connection = Open();
                return action(connection);
            }
        }

        /// <summary>在共享锁内以单事务执行写入。</summary>
        public void Write(Action<SqliteConnection, SqliteTransaction> action)
        {
            ArgumentNullException.ThrowIfNull(action);

            lock (Sync)
            {
                EnsureInitialised();
                using var connection = Open();
                using var transaction = connection.BeginTransaction();
                action(connection, transaction);
                transaction.Commit();
            }
        }

        /// <summary>在共享锁内以单事务执行写入并返回结果。</summary>
        public T Write<T>(Func<SqliteConnection, SqliteTransaction, T> action)
        {
            ArgumentNullException.ThrowIfNull(action);

            lock (Sync)
            {
                EnsureInitialised();
                using var connection = Open();
                using var transaction = connection.BeginTransaction();
                T result = action(connection, transaction);
                transaction.Commit();
                return result;
            }
        }

        public void Dispose()
        {
            if (isDisposed)
                return;

            isDisposed = true;
            SqliteConnection.ClearAllPools();
        }

        internal static void EnsureSchema(SqliteConnection connection)
        {
            using (var pragma = connection.CreateCommand())
            {
                pragma.CommandText = """
                                     PRAGMA journal_mode=WAL;
                                     PRAGMA synchronous=NORMAL;
                                     PRAGMA foreign_keys=ON;
                                     """;
                pragma.ExecuteNonQuery();
            }

            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = """
                                  CREATE TABLE IF NOT EXISTS meta (
                                      key TEXT PRIMARY KEY NOT NULL,
                                      value TEXT NOT NULL
                                  );
                                  CREATE TABLE IF NOT EXISTS course_runs (
                                      run_id TEXT PRIMARY KEY NOT NULL,
                                      dan_hash TEXT NOT NULL DEFAULT '',
                                      course_id TEXT NOT NULL,
                                      course_name_snapshot TEXT NOT NULL DEFAULT '',
                                      course_content_hash TEXT NOT NULL DEFAULT '',
                                      played_at_utc TEXT NOT NULL,
                                      status TEXT NOT NULL,
                                      failed_track_index INTEGER NULL,
                                      final_health REAL NOT NULL DEFAULT 0,
                                      total_score INTEGER NOT NULL DEFAULT 0,
                                      overall_accuracy REAL NOT NULL DEFAULT 0,
                                      overall_rank TEXT NOT NULL DEFAULT 'D',
                                      aggregate_statistics_json TEXT NOT NULL DEFAULT '{}',
                                      environment_snapshot_json TEXT NOT NULL DEFAULT '',
                                      mods_json TEXT NOT NULL DEFAULT ''
                                  );
                                  CREATE TABLE IF NOT EXISTS course_run_tracks (
                                      run_id TEXT NOT NULL,
                                      track_order INTEGER NOT NULL,
                                      beatmap_md5 TEXT NOT NULL DEFAULT '',
                                      score_id TEXT NULL,
                                      score_hash TEXT NOT NULL DEFAULT '',
                                      dan_hash TEXT NOT NULL DEFAULT '',
                                      state TEXT NOT NULL,
                                      start_health REAL NOT NULL DEFAULT 1.0,
                                      end_health REAL NOT NULL DEFAULT 0,
                                      dan_health REAL NULL,
                                      snapshot_json TEXT NOT NULL DEFAULT '{}',
                                      PRIMARY KEY (run_id, track_order),
                                      FOREIGN KEY (run_id) REFERENCES course_runs(run_id) ON DELETE CASCADE
                                  );
                                  """;
                cmd.ExecuteNonQuery();
            }

            int currentVersion = ReadSchemaVersion(connection);

            if (currentVersion < 1)
            {
                migrateToV1(connection);
                SetMeta(connection, META_KEY_SCHEMA_VERSION, "1");
            }

            ensureIndexes(connection);
        }

        internal static int ReadSchemaVersion(SqliteConnection connection)
        {
            string? raw = TryGetMeta(connection, META_KEY_SCHEMA_VERSION);
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int version)
                ? version
                : 0;
        }

        internal static string? TryGetMeta(SqliteConnection connection, string key, SqliteTransaction? transaction = null)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "SELECT value FROM meta WHERE key = $key LIMIT 1;";
            cmd.Parameters.AddWithValue("$key", key);
            return cmd.ExecuteScalar() as string;
        }

        internal static void SetMeta(SqliteConnection connection, string key, string value, SqliteTransaction? transaction = null)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                              INSERT INTO meta (key, value)
                              VALUES ($key, $value)
                              ON CONFLICT(key) DO UPDATE SET value = excluded.value;
                              """;
            cmd.Parameters.AddWithValue("$key", key);
            cmd.Parameters.AddWithValue("$value", value);
            cmd.ExecuteNonQuery();
        }

        private static void migrateToV1(SqliteConnection connection)
        {
            // 增量补列：保证从早期草稿或精简表结构升级时保留全部既有历史数据，绝不 DROP TABLE。
            ensureColumn(connection, "course_runs", "dan_hash", "TEXT NOT NULL DEFAULT ''");
            ensureColumn(connection, "course_runs", "course_name_snapshot", "TEXT NOT NULL DEFAULT ''");
            ensureColumn(connection, "course_runs", "course_content_hash", "TEXT NOT NULL DEFAULT ''");
            ensureColumn(connection, "course_runs", "status", "TEXT NOT NULL DEFAULT 'Cleared'");
            ensureColumn(connection, "course_runs", "failed_track_index", "INTEGER NULL");
            ensureColumn(connection, "course_runs", "final_health", "REAL NOT NULL DEFAULT 0");
            ensureColumn(connection, "course_runs", "total_score", "INTEGER NOT NULL DEFAULT 0");
            ensureColumn(connection, "course_runs", "overall_accuracy", "REAL NOT NULL DEFAULT 0");
            ensureColumn(connection, "course_runs", "overall_rank", "TEXT NOT NULL DEFAULT 'D'");
            ensureColumn(connection, "course_runs", "aggregate_statistics_json", "TEXT NOT NULL DEFAULT '{}'");
            ensureColumn(connection, "course_runs", "environment_snapshot_json", "TEXT NOT NULL DEFAULT ''");
            ensureColumn(connection, "course_runs", "mods_json", "TEXT NOT NULL DEFAULT ''");

            ensureColumn(connection, "course_run_tracks", "beatmap_md5", "TEXT NOT NULL DEFAULT ''");
            ensureColumn(connection, "course_run_tracks", "score_id", "TEXT NULL");
            ensureColumn(connection, "course_run_tracks", "score_hash", "TEXT NOT NULL DEFAULT ''");
            ensureColumn(connection, "course_run_tracks", "dan_hash", "TEXT NOT NULL DEFAULT ''");
            ensureColumn(connection, "course_run_tracks", "state", "TEXT NOT NULL DEFAULT 'passed'");
            ensureColumn(connection, "course_run_tracks", "start_health", "REAL NOT NULL DEFAULT 1.0");
            ensureColumn(connection, "course_run_tracks", "end_health", "REAL NOT NULL DEFAULT 0");
            ensureColumn(connection, "course_run_tracks", "dan_health", "REAL NULL");
            ensureColumn(connection, "course_run_tracks", "snapshot_json", "TEXT NOT NULL DEFAULT '{}'");
        }

        private static void ensureIndexes(SqliteConnection connection)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                              CREATE INDEX IF NOT EXISTS idx_course_runs_dan_hash
                                  ON course_runs(dan_hash);
                              CREATE INDEX IF NOT EXISTS idx_course_runs_course_played
                                  ON course_runs(course_id, played_at_utc DESC);
                              CREATE UNIQUE INDEX IF NOT EXISTS idx_course_run_tracks_score_id
                                  ON course_run_tracks(score_id)
                                  WHERE score_id IS NOT NULL;
                              CREATE INDEX IF NOT EXISTS idx_course_run_tracks_score_hash
                                  ON course_run_tracks(score_hash);
                              CREATE INDEX IF NOT EXISTS idx_course_run_tracks_dan_hash
                                  ON course_run_tracks(dan_hash);
                              """;
            cmd.ExecuteNonQuery();
        }

        private static void ensureColumn(SqliteConnection connection, string table, string column, string definition)
        {
            if (hasColumn(connection, table, column))
                return;

            using var cmd = connection.CreateCommand();
            cmd.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
            cmd.ExecuteNonQuery();
        }

        private static bool hasColumn(SqliteConnection connection, string table, string column)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = $"PRAGMA table_info({table});";
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }
}
