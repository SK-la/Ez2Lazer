// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using Microsoft.Data.Sqlite;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics
{
    public sealed class BmsAnalyticsRecord
    {
        public string PathKey { get; init; } = string.Empty;
        public double? Pp { get; init; }
        public double? SunnySR { get; init; }
        public double? AvgKps { get; init; }
        public double? MaxKps { get; init; }
        public double? StarRating { get; init; }
        public string? ColumnCountsJson { get; init; }
        public string? KpsListJson { get; init; }
        public long FileSize { get; init; }
        public long LastModifiedTicks { get; init; }
    }

    public sealed class BmsAnalyticsSqliteRepository
    {
        private const int schema_version = 2;
        private readonly string databasePath;
        private readonly Lock writeLock = new Lock();
        private readonly Dictionary<string, BmsAnalyticsRecord?> lookupCache = new Dictionary<string, BmsAnalyticsRecord?>(StringComparer.OrdinalIgnoreCase);
        private readonly Lock lookupCacheLock = new Lock();
        private int version;

        /// <summary>Incremented on every persisted change so consumers can tell when cached projections are stale.</summary>
        public int Version => Volatile.Read(ref version);

        public BmsAnalyticsSqliteRepository(string databasePath)
        {
            this.databasePath = databasePath;
            ensureInitialized();
        }

        public void Upsert(BmsAnalyticsRecord record)
        {
            ensureInitialized();

            lock (writeLock)
            {
                using var connection = openConnection();
                using var cmd = connection.CreateCommand();
                bool hasSunnySrColumn = columnExists(connection, "chart_analytics", "sunny_sr");
                string sunnySrInsertColumn = hasSunnySrColumn ? ", sunny_sr" : string.Empty;
                string sunnySrInsertValue = hasSunnySrColumn ? ", $sunny_sr" : string.Empty;
                string sunnySrUpdate = hasSunnySrColumn ? "sunny_sr = excluded.sunny_sr," : string.Empty;
                cmd.CommandText = $@"
INSERT INTO chart_analytics (
    path_key, pp{sunnySrInsertColumn}, avg_kps, max_kps, star_rating, column_counts_json, kps_list_json, file_size, last_modified_ticks, scanned_at
) VALUES (
    $path_key, $pp{sunnySrInsertValue}, $avg_kps, $max_kps, $star_rating, $column_counts_json, $kps_list_json, $file_size, $last_modified_ticks, $scanned_at
)
ON CONFLICT(path_key) DO UPDATE SET
    pp = excluded.pp,
    {sunnySrUpdate}
    avg_kps = excluded.avg_kps,
    max_kps = excluded.max_kps,
    star_rating = excluded.star_rating,
    column_counts_json = excluded.column_counts_json,
    kps_list_json = excluded.kps_list_json,
    file_size = excluded.file_size,
    last_modified_ticks = excluded.last_modified_ticks,
    scanned_at = excluded.scanned_at;";

                cmd.Parameters.AddWithValue("$path_key", record.PathKey);
                cmd.Parameters.AddWithValue("$pp", (object?)record.Pp ?? DBNull.Value);

                if (hasSunnySrColumn)
                    cmd.Parameters.AddWithValue("$sunny_sr", (object?)record.SunnySR ?? DBNull.Value);

                cmd.Parameters.AddWithValue("$avg_kps", (object?)record.AvgKps ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$max_kps", (object?)record.MaxKps ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$star_rating", (object?)record.StarRating ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$column_counts_json", (object?)record.ColumnCountsJson ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$kps_list_json", (object?)record.KpsListJson ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$file_size", record.FileSize);
                cmd.Parameters.AddWithValue("$last_modified_ticks", record.LastModifiedTicks);
                cmd.Parameters.AddWithValue("$scanned_at", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                cmd.ExecuteNonQuery();

                // Cache the persisted row, not the inbound argument. Legacy databases may omit
                // sunny_sr and keep exposing the mapped column, so TryGet must match storage.
                using var refreshCmd = connection.CreateCommand();
                string sunnySrExpression = getSunnySrExpression(connection);
                refreshCmd.CommandText = $@"
SELECT path_key, pp, {sunnySrExpression}, avg_kps, max_kps, star_rating, column_counts_json, kps_list_json, file_size, last_modified_ticks
FROM chart_analytics
WHERE path_key = $path_key
LIMIT 1;";
                refreshCmd.Parameters.AddWithValue("$path_key", record.PathKey);

                using var refreshReader = refreshCmd.ExecuteReader();
                BmsAnalyticsRecord? persisted = refreshReader.Read() ? readRecord(refreshReader) : null;

                lock (lookupCacheLock)
                    lookupCache[record.PathKey] = persisted;

                Interlocked.Increment(ref version);
            }
        }

        public bool TryGet(string pathKey, out BmsAnalyticsRecord record)
        {
            record = null!;

            if (string.IsNullOrEmpty(pathKey))
                return false;

            if (tryGetCached(pathKey, out var cached))
            {
                if (cached == null)
                    return false;

                record = cached;
                return true;
            }

            // Keep the database read and cache fill atomic with respect to Upsert,
            // so a cache miss cannot overwrite a newer record.
            lock (writeLock)
            {
                if (tryGetCached(pathKey, out cached))
                {
                    if (cached == null)
                        return false;

                    record = cached;
                    return true;
                }

                ensureInitialized();

                using var connection = openConnection();
                using var cmd = connection.CreateCommand();
                string sunnySrExpression = getSunnySrExpression(connection);
                cmd.CommandText = $@"
SELECT path_key, pp, {sunnySrExpression}, avg_kps, max_kps, star_rating, column_counts_json, kps_list_json, file_size, last_modified_ticks
FROM chart_analytics
WHERE path_key = $path_key
LIMIT 1;";
                cmd.Parameters.AddWithValue("$path_key", pathKey);

                using var reader = cmd.ExecuteReader();

                if (!reader.Read())
                {
                    lock (lookupCacheLock)
                        lookupCache[pathKey] = null;

                    return false;
                }

                record = readRecord(reader);

                lock (lookupCacheLock)
                    lookupCache[pathKey] = record;

                return true;
            }
        }

        private bool tryGetCached(string pathKey, out BmsAnalyticsRecord? cached)
        {
            lock (lookupCacheLock)
                return lookupCache.TryGetValue(pathKey, out cached);
        }

        public bool IsUpToDate(string pathKey, long fileSize, long lastModifiedTicks)
        {
            ensureInitialized();

            using var connection = openConnection();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
SELECT 1
FROM chart_analytics
WHERE path_key = $path_key
  AND file_size = $file_size
  AND last_modified_ticks = $last_modified_ticks
LIMIT 1;";
            cmd.Parameters.AddWithValue("$path_key", pathKey);
            cmd.Parameters.AddWithValue("$file_size", fileSize);
            cmd.Parameters.AddWithValue("$last_modified_ticks", lastModifiedTicks);
            return cmd.ExecuteScalar() != null;
        }

        public IReadOnlyDictionary<string, BmsAnalyticsRecord> LoadAll()
        {
            ensureInitialized();
            var result = new Dictionary<string, BmsAnalyticsRecord>(StringComparer.OrdinalIgnoreCase);

            using var connection = openConnection();
            using var cmd = connection.CreateCommand();
            string sunnySrExpression = getSunnySrExpression(connection);
            cmd.CommandText = $@"
SELECT path_key, pp, {sunnySrExpression}, avg_kps, max_kps, star_rating, column_counts_json, kps_list_json, file_size, last_modified_ticks
FROM chart_analytics;";

            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                var record = readRecord(reader);
                result[record.PathKey] = record;
            }

            return result;
        }

        private static BmsAnalyticsRecord readRecord(SqliteDataReader reader)
        {
            return new BmsAnalyticsRecord
            {
                PathKey = reader.GetString(0),
                Pp = reader.IsDBNull(1) ? null : reader.GetDouble(1),
                SunnySR = reader.IsDBNull(2) ? null : reader.GetDouble(2),
                AvgKps = reader.IsDBNull(3) ? null : reader.GetDouble(3),
                MaxKps = reader.IsDBNull(4) ? null : reader.GetDouble(4),
                StarRating = reader.IsDBNull(5) ? null : reader.GetDouble(5),
                ColumnCountsJson = reader.IsDBNull(6) ? null : reader.GetString(6),
                KpsListJson = reader.FieldCount > 7 && !reader.IsDBNull(7) ? reader.GetString(7) : null,
                FileSize = reader.FieldCount > 8 && !reader.IsDBNull(8) ? reader.GetInt64(8) : 0,
                LastModifiedTicks = reader.FieldCount > 9 && !reader.IsDBNull(9) ? reader.GetInt64(9) : 0,
            };
        }

        private void ensureInitialized()
        {
            using var connection = openConnection();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS chart_analytics (
    path_key TEXT PRIMARY KEY,
    pp REAL,
    sunny_sr REAL,
    avg_kps REAL,
    max_kps REAL,
    star_rating REAL,
    column_counts_json TEXT,
    file_size INTEGER NOT NULL DEFAULT 0,
    last_modified_ticks INTEGER NOT NULL DEFAULT 0,
    scanned_at INTEGER NOT NULL DEFAULT 0
);";
            cmd.ExecuteNonQuery();

            migrateSchema(connection);

            using var versionCmd = connection.CreateCommand();
            versionCmd.CommandText = "INSERT OR REPLACE INTO meta (key, value) VALUES ('schema_version', $v);";
            versionCmd.Parameters.AddWithValue("$v", schema_version.ToString());
            versionCmd.ExecuteNonQuery();
        }

        private static void migrateSchema(SqliteConnection connection)
        {
            if (!columnExists(connection, "chart_analytics", "kps_list_json"))
            {
                using var alter = connection.CreateCommand();
                alter.CommandText = "ALTER TABLE chart_analytics ADD COLUMN kps_list_json TEXT;";
                alter.ExecuteNonQuery();
            }
        }

        private static string getSunnySrExpression(SqliteConnection connection) =>
            columnExists(connection, "chart_analytics", "sunny_sr") ? "sunny_sr" : "xxy_sr";

        private static bool columnExists(SqliteConnection connection, string table, string column)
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

        private SqliteConnection openConnection()
        {
            var connection = new SqliteConnection($"Data Source={databasePath}");
            connection.Open();
            return connection;
        }
    }
}
