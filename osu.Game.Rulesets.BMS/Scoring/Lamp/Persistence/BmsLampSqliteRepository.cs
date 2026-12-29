// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using Microsoft.Data.Sqlite;
using osu.Framework.Logging;
using osu.Game.Rulesets.BMS.Configuration;

namespace osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence
{
    /// <summary>
    /// SQLite-backed implementation of <see cref="IBmsLampRepository"/>.
    /// </summary>
    public sealed class BmsLampSqliteRepository : IBmsLampRepository
    {
        private const int schema_version = 3;

        private const string table_lamp = "bms_lamp";
        private const string table_meta = "meta";

        private const string col_play_mode = "play_mode";
        private const string col_beatmap_id = "beatmap_id";
        private const string col_lamp = "lamp";
        private const string col_miss = "miss";
        private const string col_great = "great";
        private const string col_good = "good";
        private const string col_bad = "bad";
        private const string col_pgreat = "pgreat";
        private const string col_total = "total";
        private const string col_updated_at = "updated_at";
        private const string col_gauge_type = "gauge_type";
        private const string col_best_ex_score = "best_ex_score";
        private const string col_min_bp = "min_bp";
        private const string col_final_gauge = "final_gauge";
        private const string col_content_hash = "content_hash";

        private readonly string databasePath;
        private bool initialized;
        private bool disposed;

        public BmsLampSqliteRepository(string databasePath)
        {
            this.databasePath = databasePath ?? throw new ArgumentNullException(nameof(databasePath));

            try
            {
                ensureInitialized();
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Lamp store init failed: {ex.Message}", LoggingTarget.Database, LogLevel.Important);
            }
        }

        public IReadOnlyCollection<BmsLampRecord> LoadAll()
        {
            if (disposed)
                return Array.Empty<BmsLampRecord>();

            var rows = new List<BmsLampRecord>();

            try
            {
                ensureInitialized();

                using var connection = openConnection();
                using var cmd = connection.CreateCommand();
                cmd.CommandText = $@"
SELECT {col_play_mode}, {col_beatmap_id}, {col_lamp}, {col_miss}, {col_great}, {col_good}, {col_bad}, {col_pgreat}, {col_total}, {col_updated_at},
       {col_gauge_type}, {col_best_ex_score}, {col_min_bp}, {col_final_gauge}, {col_content_hash}
FROM {table_lamp};";

                using var reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    if (!Guid.TryParse(reader.GetString(1), out var id))
                        continue;

                    BmsPlayMode playMode = Enum.IsDefined(typeof(BmsPlayMode), reader.GetInt32(0))
                        ? (BmsPlayMode)reader.GetInt32(0)
                        : BmsPlayMode.LR2;
                    var lamp = (BmsClearLamp)reader.GetInt32(2);
                    var gauge = Enum.IsDefined(typeof(BmsGaugeType), reader.GetInt32(10))
                        ? (BmsGaugeType)reader.GetInt32(10)
                        : BmsGaugeType.Normal;

                    rows.Add(new BmsLampRecord(
                        BeatmapId: id,
                        Lamp: lamp,
                        MissCount: reader.GetInt32(3),
                        GreatCount: reader.GetInt32(4),
                        GoodCount: reader.GetInt32(5),
                        BadCount: reader.GetInt32(6),
                        PerfectGreatCount: reader.GetInt32(7),
                        TotalNotes: reader.GetInt32(8),
                        UpdatedAtUnixMs: reader.GetInt64(9),
                        GaugeType: gauge,
                        BestExScore: reader.GetInt32(11),
                        MinBp: reader.GetInt32(12),
                        FinalGauge: reader.GetDouble(13),
                        ContentHash: reader.IsDBNull(14) ? string.Empty : reader.GetString(14),
                        PlayMode: playMode));
                }
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Lamp store LoadAll failed: {ex.Message}", LoggingTarget.Database, LogLevel.Important);
            }

            return rows;
        }

        public void Upsert(BmsLampRecord record)
        {
            if (disposed)
                return;

            try
            {
                ensureInitialized();

                using var connection = openConnection();
                using var cmd = connection.CreateCommand();
                cmd.CommandText = $@"
INSERT INTO {table_lamp} (
    {col_play_mode}, {col_beatmap_id}, {col_lamp}, {col_miss}, {col_great}, {col_good}, {col_bad}, {col_pgreat}, {col_total}, {col_updated_at},
    {col_gauge_type}, {col_best_ex_score}, {col_min_bp}, {col_final_gauge}, {col_content_hash}
)
VALUES (
    $play_mode, $id, $lamp, $miss, $great, $good, $bad, $pgreat, $total, $updated_at,
    $gauge_type, $best_ex_score, $min_bp, $final_gauge, $content_hash
)
ON CONFLICT({col_play_mode}, {col_beatmap_id}) DO UPDATE SET
    {col_lamp}          = MAX({table_lamp}.{col_lamp}, excluded.{col_lamp}),
    {col_miss}          = CASE WHEN excluded.{col_lamp} >= {table_lamp}.{col_lamp} THEN excluded.{col_miss} ELSE {table_lamp}.{col_miss} END,
    {col_great}         = CASE WHEN excluded.{col_lamp} >= {table_lamp}.{col_lamp} THEN excluded.{col_great} ELSE {table_lamp}.{col_great} END,
    {col_good}          = CASE WHEN excluded.{col_lamp} >= {table_lamp}.{col_lamp} THEN excluded.{col_good} ELSE {table_lamp}.{col_good} END,
    {col_bad}           = CASE WHEN excluded.{col_lamp} >= {table_lamp}.{col_lamp} THEN excluded.{col_bad} ELSE {table_lamp}.{col_bad} END,
    {col_pgreat}        = CASE WHEN excluded.{col_lamp} >= {table_lamp}.{col_lamp} THEN excluded.{col_pgreat} ELSE {table_lamp}.{col_pgreat} END,
    {col_total}         = CASE WHEN excluded.{col_lamp} >= {table_lamp}.{col_lamp} THEN excluded.{col_total} ELSE {table_lamp}.{col_total} END,
    {col_updated_at}    = MAX({table_lamp}.{col_updated_at}, excluded.{col_updated_at}),
    {col_gauge_type}    = CASE WHEN excluded.{col_lamp} >= {table_lamp}.{col_lamp} THEN excluded.{col_gauge_type} ELSE {table_lamp}.{col_gauge_type} END,
    {col_best_ex_score} = MAX({table_lamp}.{col_best_ex_score}, excluded.{col_best_ex_score}),
    {col_min_bp}        = CASE WHEN {table_lamp}.{col_min_bp} < 0 THEN excluded.{col_min_bp} WHEN excluded.{col_min_bp} < 0 THEN {table_lamp}.{col_min_bp} ELSE MIN({table_lamp}.{col_min_bp}, excluded.{col_min_bp}) END,
    {col_final_gauge}   = CASE WHEN excluded.{col_lamp} >= {table_lamp}.{col_lamp} THEN excluded.{col_final_gauge} ELSE {table_lamp}.{col_final_gauge} END,
    {col_content_hash}  = CASE WHEN excluded.{col_content_hash} != '' THEN excluded.{col_content_hash} ELSE {table_lamp}.{col_content_hash} END;";

                cmd.Parameters.AddWithValue("$play_mode", (int)record.PlayMode);
                cmd.Parameters.AddWithValue("$id", record.BeatmapId.ToString("D", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("$lamp", (int)record.Lamp);
                cmd.Parameters.AddWithValue("$miss", record.MissCount);
                cmd.Parameters.AddWithValue("$great", record.GreatCount);
                cmd.Parameters.AddWithValue("$good", record.GoodCount);
                cmd.Parameters.AddWithValue("$bad", record.BadCount);
                cmd.Parameters.AddWithValue("$pgreat", record.PerfectGreatCount);
                cmd.Parameters.AddWithValue("$total", record.TotalNotes);
                cmd.Parameters.AddWithValue("$updated_at", record.UpdatedAtUnixMs);
                cmd.Parameters.AddWithValue("$gauge_type", (int)record.GaugeType);
                cmd.Parameters.AddWithValue("$best_ex_score", record.BestExScore);
                cmd.Parameters.AddWithValue("$min_bp", record.MinBp);
                cmd.Parameters.AddWithValue("$final_gauge", record.FinalGauge);
                cmd.Parameters.AddWithValue("$content_hash", record.ContentHash ?? string.Empty);

                cmd.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Lamp store Upsert failed for {record.BeatmapId}: {ex.Message}", LoggingTarget.Database, LogLevel.Important);
            }
        }

        public void Delete(Guid beatmapId)
        {
            if (disposed)
                return;

            try
            {
                ensureInitialized();

                using var connection = openConnection();
                using var cmd = connection.CreateCommand();
                cmd.CommandText = $"DELETE FROM {table_lamp} WHERE {col_beatmap_id} = $id;";
                cmd.Parameters.AddWithValue("$id", beatmapId.ToString("D", CultureInfo.InvariantCulture));
                cmd.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Lamp store Delete failed for {beatmapId}: {ex.Message}", LoggingTarget.Database, LogLevel.Important);
            }
        }

        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;

            try
            {
                SqliteConnection.ClearAllPools();
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Lamp store dispose ClearAllPools failed: {ex.Message}", LoggingTarget.Database, LogLevel.Debug);
            }
        }

        private void ensureInitialized()
        {
            if (initialized)
                return;

            string? directory = Path.GetDirectoryName(databasePath);

            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            using var connection = openConnection();

            using (var pragma = connection.CreateCommand())
            {
                pragma.CommandText = @"
PRAGMA journal_mode=WAL;
PRAGMA synchronous=NORMAL;
PRAGMA temp_store=MEMORY;";
                pragma.ExecuteNonQuery();
            }

            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = $@"
CREATE TABLE IF NOT EXISTS {table_meta} (
    key TEXT PRIMARY KEY,
    value TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS {table_lamp} (
    {col_play_mode}     INTEGER NOT NULL DEFAULT {(int)BmsPlayMode.LR2},
    {col_beatmap_id}    TEXT NOT NULL,
    {col_lamp}          INTEGER NOT NULL,
    {col_miss}          INTEGER NOT NULL DEFAULT 0,
    {col_great}         INTEGER NOT NULL DEFAULT 0,
    {col_good}          INTEGER NOT NULL DEFAULT 0,
    {col_bad}           INTEGER NOT NULL DEFAULT 0,
    {col_pgreat}        INTEGER NOT NULL DEFAULT 0,
    {col_total}         INTEGER NOT NULL DEFAULT 0,
    {col_updated_at}    INTEGER NOT NULL DEFAULT 0,
    {col_gauge_type}    INTEGER NOT NULL DEFAULT {(int)BmsGaugeType.Normal},
    {col_best_ex_score} INTEGER NOT NULL DEFAULT 0,
    {col_min_bp}        INTEGER NOT NULL DEFAULT -1,
    {col_final_gauge}   REAL NOT NULL DEFAULT 0,
    {col_content_hash}  TEXT NOT NULL DEFAULT '',
    PRIMARY KEY ({col_play_mode}, {col_beatmap_id})
);";
                cmd.ExecuteNonQuery();
            }

            int existingVersion = readSchemaVersion(connection);

            if (existingVersion == 1)
            {
                migrateV1ToV2(connection);
                Logger.Log("[BMS] Lamp store schema migrated in-place from v1 to v2.", LoggingTarget.Database, LogLevel.Important);
            }

            if (existingVersion == 0 && !hasColumn(connection, col_play_mode) && !hasColumn(connection, col_gauge_type))
                migrateV1ToV2(connection);

            if (existingVersion is 1 or 2 || existingVersion == 0 && !hasColumn(connection, col_play_mode))
            {
                migrateV2ToV3(connection);
                Logger.Log("[BMS] Lamp store schema migrated in-place to v3 with separate LR2/IIDX rows.", LoggingTarget.Database, LogLevel.Important);
            }
            else if (existingVersion != 0 && existingVersion != schema_version)
            {
                using var drop = connection.CreateCommand();
                drop.CommandText = $@"
DROP TABLE IF EXISTS {table_lamp};

CREATE TABLE {table_lamp} (
    {col_play_mode}     INTEGER NOT NULL DEFAULT {(int)BmsPlayMode.LR2},
    {col_beatmap_id}    TEXT NOT NULL,
    {col_lamp}          INTEGER NOT NULL,
    {col_miss}          INTEGER NOT NULL DEFAULT 0,
    {col_great}         INTEGER NOT NULL DEFAULT 0,
    {col_good}          INTEGER NOT NULL DEFAULT 0,
    {col_bad}           INTEGER NOT NULL DEFAULT 0,
    {col_pgreat}        INTEGER NOT NULL DEFAULT 0,
    {col_total}         INTEGER NOT NULL DEFAULT 0,
    {col_updated_at}    INTEGER NOT NULL DEFAULT 0,
    {col_gauge_type}    INTEGER NOT NULL DEFAULT {(int)BmsGaugeType.Normal},
    {col_best_ex_score} INTEGER NOT NULL DEFAULT 0,
    {col_min_bp}        INTEGER NOT NULL DEFAULT -1,
    {col_final_gauge}   REAL NOT NULL DEFAULT 0,
    {col_content_hash}  TEXT NOT NULL DEFAULT '',
    PRIMARY KEY ({col_play_mode}, {col_beatmap_id})
);";
                drop.ExecuteNonQuery();
                Logger.Log($"[BMS] Lamp store schema migrated from v{existingVersion} to v{schema_version} (rebuilt).", LoggingTarget.Database, LogLevel.Important);
            }

            writeSchemaVersion(connection, schema_version);

            initialized = true;
        }

        private static void migrateV1ToV2(SqliteConnection connection)
        {
            var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            using (var info = connection.CreateCommand())
            {
                info.CommandText = $"PRAGMA table_info({table_lamp});";
                using var reader = info.ExecuteReader();
                while (reader.Read())
                    columns.Add(reader.GetString(1));
            }

            addColumnIfMissing(connection, columns, col_gauge_type, $"INTEGER NOT NULL DEFAULT {(int)BmsGaugeType.Normal}");
            addColumnIfMissing(connection, columns, col_best_ex_score, "INTEGER NOT NULL DEFAULT 0");
            addColumnIfMissing(connection, columns, col_min_bp, "INTEGER NOT NULL DEFAULT -1");
            addColumnIfMissing(connection, columns, col_final_gauge, "REAL NOT NULL DEFAULT 0");
            addColumnIfMissing(connection, columns, col_content_hash, "TEXT NOT NULL DEFAULT ''");

            using var update = connection.CreateCommand();
            update.CommandText = $"UPDATE {table_lamp} SET {col_best_ex_score} = {col_pgreat} * 2 + {col_great} WHERE {col_best_ex_score} = 0;";
            update.ExecuteNonQuery();
        }

        private static void migrateV2ToV3(SqliteConnection connection)
        {
            using var transaction = connection.BeginTransaction();

            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $@"
ALTER TABLE {table_lamp} RENAME TO {table_lamp}_v2;
CREATE TABLE {table_lamp} (
    {col_play_mode}     INTEGER NOT NULL DEFAULT {(int)BmsPlayMode.LR2},
    {col_beatmap_id}    TEXT NOT NULL,
    {col_lamp}          INTEGER NOT NULL,
    {col_miss}          INTEGER NOT NULL DEFAULT 0,
    {col_great}         INTEGER NOT NULL DEFAULT 0,
    {col_good}          INTEGER NOT NULL DEFAULT 0,
    {col_bad}           INTEGER NOT NULL DEFAULT 0,
    {col_pgreat}        INTEGER NOT NULL DEFAULT 0,
    {col_total}         INTEGER NOT NULL DEFAULT 0,
    {col_updated_at}    INTEGER NOT NULL DEFAULT 0,
    {col_gauge_type}    INTEGER NOT NULL DEFAULT {(int)BmsGaugeType.Normal},
    {col_best_ex_score} INTEGER NOT NULL DEFAULT 0,
    {col_min_bp}        INTEGER NOT NULL DEFAULT -1,
    {col_final_gauge}   REAL NOT NULL DEFAULT 0,
    {col_content_hash}  TEXT NOT NULL DEFAULT '',
    PRIMARY KEY ({col_play_mode}, {col_beatmap_id})
);
INSERT INTO {table_lamp} (
    {col_play_mode}, {col_beatmap_id}, {col_lamp}, {col_miss}, {col_great}, {col_good}, {col_bad}, {col_pgreat},
    {col_total}, {col_updated_at}, {col_gauge_type}, {col_best_ex_score}, {col_min_bp}, {col_final_gauge}, {col_content_hash}
)
SELECT {(int)BmsPlayMode.LR2}, {col_beatmap_id}, {col_lamp}, {col_miss}, {col_great}, {col_good}, {col_bad}, {col_pgreat},
       {col_total}, {col_updated_at}, {col_gauge_type}, CASE WHEN {col_best_ex_score} > 0 THEN {col_best_ex_score} ELSE {col_pgreat} * 2 + {col_great} END,
       {col_min_bp}, {col_final_gauge}, {col_content_hash}
FROM {table_lamp}_v2;
DROP TABLE {table_lamp}_v2;";
            command.ExecuteNonQuery();
            transaction.Commit();
        }

        private static bool hasColumn(SqliteConnection connection, string columnName)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA table_info({table_lamp});";
            using var reader = command.ExecuteReader();

            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static void addColumnIfMissing(SqliteConnection connection, HashSet<string> existing, string colName, string colDef)
        {
            if (existing.Contains(colName))
                return;

            using var alter = connection.CreateCommand();
            alter.CommandText = $"ALTER TABLE {table_lamp} ADD COLUMN {colName} {colDef};";
            alter.ExecuteNonQuery();
        }

        private SqliteConnection openConnection()
        {
            var connection = new SqliteConnection($"Data Source={databasePath};Cache=Shared;Mode=ReadWriteCreate");
            connection.Open();
            return connection;
        }

        private static int readSchemaVersion(SqliteConnection connection)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = $"SELECT value FROM {table_meta} WHERE key = 'schema_version';";
            object? raw = cmd.ExecuteScalar();

            return raw is string s && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
                ? v
                : 0;
        }

        private static void writeSchemaVersion(SqliteConnection connection, int version)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = $@"
INSERT INTO {table_meta} (key, value) VALUES ('schema_version', $version)
ON CONFLICT(key) DO UPDATE SET value = excluded.value;";
            cmd.Parameters.AddWithValue("$version", version.ToString(CultureInfo.InvariantCulture));
            cmd.ExecuteNonQuery();
        }
    }
}
