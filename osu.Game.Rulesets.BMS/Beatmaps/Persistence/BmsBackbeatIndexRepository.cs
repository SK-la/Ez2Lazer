// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using Microsoft.Data.Sqlite;
using osu.Game.Rulesets.BMS.Audio;

namespace osu.Game.Rulesets.BMS.Beatmaps.Persistence
{
    /// <summary>
    /// Derived SQLite index for Backbeat bundles stored under <c>EzBMS/index-Backbeat.sqlite</c>.
    /// Keeps Backbeat metadata and content hashes completely separate from the local <c>EzBMS/index.sqlite</c> index,
    /// while leaving the external <c>backbeat.db</c> strictly read-only.
    /// </summary>
    public sealed class BmsBackbeatIndexRepository
    {
        private const int schema_version = 3;
        private const string bundle_columns =
            "bundle_id, store_identity, title, artist, description, extension, key_count, play_level, sha256, md5, revision, updated_utc_ticks, "
            + "subtitle, genre, rank, bpm, duration, total_notes, end_time_object_count, background_file, feature_tags, preview_time";
        private const string table_meta = "meta";
        private const string table_bundles = "bundles";
        private const string meta_schema_version = "schema_version";
        private const string meta_store_identity = "store_identity";
        private const string meta_sync_revision = "sync_revision";
        private const string meta_last_sync_ticks = "last_sync_ticks";
        private const string meta_sync_algorithm_version = "sync_algorithm_version";

        private readonly object writeLock = new object();
        private readonly string connectionString;
        private bool initialized;

        public BmsBackbeatIndexRepository(string databasePath)
        {
            DatabasePath = databasePath ?? throw new ArgumentNullException(nameof(databasePath));

            // Pooled connections avoid paying the WAL first-query cost (~5-9ms per open) on every lookup.
            connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = DatabasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = true,
            }.ToString();
        }

        public string DatabasePath { get; }

        public int BundleCount
        {
            get
            {
                ensureInitialized();

                using var connection = openConnection();
                using var cmd = connection.CreateCommand();
                cmd.CommandText = $"SELECT COUNT(*) FROM {table_bundles};";
                return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        public long SyncRevision => readLongMeta(meta_sync_revision);

        /// <summary>
        /// Version of the synchronisation algorithm that produced the current snapshot. A mismatch forces one
        /// full synchronisation pass so existing rows can be repaired by newer logic.
        /// </summary>
        public int SyncAlgorithmVersion => (int)readLongMeta(meta_sync_algorithm_version);

        public string GetStoreIdentity() => readStringMeta(meta_store_identity);

        public IReadOnlyList<BmsBackbeatIndexedBundle> GetAll()
        {
            ensureInitialized();

            var result = new List<BmsBackbeatIndexedBundle>();

            using var connection = openConnection();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = $@"
SELECT {bundle_columns}
FROM {table_bundles}
ORDER BY title COLLATE NOCASE ASC, bundle_id ASC;";

            using var reader = cmd.ExecuteReader();

            while (reader.Read())
                result.Add(readBundle(reader));

            return result;
        }

        public IReadOnlyDictionary<string, BmsBackbeatIndexedBundle> GetByBundleIds(IReadOnlyCollection<string> bundleIds)
        {
            var result = new Dictionary<string, BmsBackbeatIndexedBundle>(StringComparer.Ordinal);

            if (bundleIds.Count == 0)
                return result;

            ensureInitialized();

            string[] distinct = bundleIds.Where(id => !string.IsNullOrWhiteSpace(id))
                                         .Distinct(StringComparer.Ordinal)
                                         .ToArray();

            if (distinct.Length == 0)
                return result;

            using var connection = openConnection();

            const int chunk_size = 500;

            for (int start = 0; start < distinct.Length; start += chunk_size)
            {
                int count = Math.Min(chunk_size, distinct.Length - start);
                using var cmd = connection.CreateCommand();
                string[] parameters = new string[count];

                for (int i = 0; i < count; i++)
                {
                    string name = $"$id{i}";
                    parameters[i] = name;
                    cmd.Parameters.AddWithValue(name, distinct[start + i]);
                }

                cmd.CommandText = $@"
SELECT {bundle_columns}
FROM {table_bundles}
WHERE bundle_id IN ({string.Join(", ", parameters)});";

                using var reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    BmsBackbeatIndexedBundle bundle = readBundle(reader);
                    result[bundle.BundleId] = bundle;
                }
            }

            return result;
        }

        public bool TryGetByBundleId(string bundleId, out BmsBackbeatIndexedBundle bundle)
        {
            bundle = null!;

            if (string.IsNullOrWhiteSpace(bundleId))
                return false;

            ensureInitialized();

            using var connection = openConnection();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = $@"
SELECT {bundle_columns}
FROM {table_bundles}
WHERE bundle_id = $bundle_id
LIMIT 1;";
            cmd.Parameters.AddWithValue("$bundle_id", bundleId);

            using var reader = cmd.ExecuteReader();

            if (!reader.Read())
                return false;

            bundle = readBundle(reader);
            return true;
        }

        public bool TryGetByContentHash(string hash, out BmsBackbeatIndexedBundle bundle)
        {
            bundle = null!;

            if (string.IsNullOrWhiteSpace(hash))
                return false;

            string? column = BmsContentHash.LooksLikeSha256(hash)
                ? "sha256"
                : BmsContentHash.LooksLikeMd5(hash)
                    ? "md5"
                    : null;

            if (column == null)
                return false;

            ensureInitialized();

            using var connection = openConnection();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = $@"
SELECT {bundle_columns}
FROM {table_bundles}
WHERE {column} = $hash
ORDER BY bundle_id ASC
LIMIT 1;";
            cmd.Parameters.AddWithValue("$hash", hash.Trim().ToLowerInvariant());

            using var reader = cmd.ExecuteReader();

            if (!reader.Read())
                return false;

            bundle = readBundle(reader);
            return true;
        }

        public (IReadOnlyList<BmsBackbeatIndexedBundle> Items, int? NextOffset) QueryPage(
            string? searchText,
            IReadOnlyCollection<int>? keyCounts,
            BmsChartSort sort,
            int offset,
            int limit)
        {
            ensureInitialized();

            int safeOffset = Math.Max(0, offset);
            int safeLimit = Math.Max(1, limit);

            using var connection = openConnection();
            using var cmd = connection.CreateCommand();
            string where = buildFilterWhere(cmd, searchText, keyCounts);
            string orderBy = sort switch
            {
                BmsChartSort.Level => "play_level ASC, title COLLATE NOCASE ASC, bundle_id ASC",
                BmsChartSort.Artist => "artist COLLATE NOCASE ASC, title COLLATE NOCASE ASC, bundle_id ASC",
                _ => "title COLLATE NOCASE ASC, bundle_id ASC",
            };

            cmd.CommandText = $@"
SELECT {bundle_columns}
FROM {table_bundles}
{where}
ORDER BY {orderBy}
LIMIT $limit OFFSET $offset;";
            cmd.Parameters.AddWithValue("$limit", safeLimit + 1);
            cmd.Parameters.AddWithValue("$offset", safeOffset);

            var items = new List<BmsBackbeatIndexedBundle>(safeLimit);
            bool hasMore = false;

            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                if (items.Count == safeLimit)
                {
                    hasMore = true;
                    break;
                }

                items.Add(readBundle(reader));
            }

            return (items, hasMore ? safeOffset + safeLimit : null);
        }

        public BmsBackbeatIndexedBundle? GetRandom(string? searchText, IReadOnlyCollection<int>? keyCounts, Random? rng = null)
        {
            ensureInitialized();

            using var connection = openConnection();
            using var countCmd = connection.CreateCommand();
            string where = buildFilterWhere(countCmd, searchText, keyCounts);
            countCmd.CommandText = $"SELECT COUNT(*) FROM {table_bundles} {where};";
            int total = Convert.ToInt32(countCmd.ExecuteScalar(), CultureInfo.InvariantCulture);

            if (total <= 0)
                return null;

            int index = (rng ?? Random.Shared).Next(total);

            using var selectCmd = connection.CreateCommand();
            string selectWhere = buildFilterWhere(selectCmd, searchText, keyCounts);
            selectCmd.CommandText = $@"
SELECT {bundle_columns}
FROM {table_bundles}
{selectWhere}
ORDER BY bundle_id ASC
LIMIT 1 OFFSET $offset;";
            selectCmd.Parameters.AddWithValue("$offset", index);

            using var reader = selectCmd.ExecuteReader();
            return reader.Read() ? readBundle(reader) : null;
        }

        /// <summary>
        /// Atomically replaces the indexed Backbeat snapshot for <paramref name="storeIdentity"/>.
        /// Deduplicates incoming entries defensively by <see cref="BmsBackbeatIndexedBundle.BundleId"/> and only
        /// rewrites rows whose stored values actually changed.
        /// </summary>
        public void ReplaceStoreSnapshot(string storeIdentity, IEnumerable<BmsBackbeatIndexedBundle> bundles, int? syncAlgorithmVersion = null)
        {
            string normalizedStore = string.IsNullOrWhiteSpace(storeIdentity) ? "default" : storeIdentity.Trim();

            var deduped = new Dictionary<string, BmsBackbeatIndexedBundle>(StringComparer.Ordinal);

            foreach (BmsBackbeatIndexedBundle bundle in bundles)
            {
                if (string.IsNullOrWhiteSpace(bundle.BundleId))
                    continue;

                deduped[bundle.BundleId] = bundle with { StoreIdentity = normalizedStore };
            }

            lock (writeLock)
            {
                ensureInitialized();

                using var connection = openConnection();
                using var tx = connection.BeginTransaction();

                string previousStore = readStringMeta(connection, tx, meta_store_identity);
                var existing = new Dictionary<string, BmsBackbeatIndexedBundle>(StringComparer.Ordinal);

                if (!string.Equals(previousStore, normalizedStore, StringComparison.OrdinalIgnoreCase))
                {
                    using var clearCmd = connection.CreateCommand();
                    clearCmd.Transaction = tx;
                    clearCmd.CommandText = $"DELETE FROM {table_bundles};";
                    clearCmd.ExecuteNonQuery();
                }
                else
                    readExistingBundles(connection, tx, existing);

                using (var upsertCmd = connection.CreateCommand())
                {
                    upsertCmd.Transaction = tx;
                    upsertCmd.CommandText = $@"
INSERT INTO {table_bundles}
({bundle_columns})
VALUES
($bundle_id, $store_identity, $title, $artist, $description, $extension, $key_count, $play_level, $sha256, $md5, $revision, $updated_utc_ticks,
 $subtitle, $genre, $rank, $bpm, $duration, $total_notes, $end_time_object_count, $background_file, $feature_tags, $preview_time)
ON CONFLICT(bundle_id) DO UPDATE SET
    store_identity = excluded.store_identity,
    title = excluded.title,
    artist = excluded.artist,
    description = excluded.description,
    extension = excluded.extension,
    key_count = excluded.key_count,
    play_level = excluded.play_level,
    sha256 = excluded.sha256,
    md5 = excluded.md5,
    revision = excluded.revision,
    updated_utc_ticks = excluded.updated_utc_ticks,
    subtitle = excluded.subtitle,
    genre = excluded.genre,
    rank = excluded.rank,
    bpm = excluded.bpm,
    duration = excluded.duration,
    total_notes = excluded.total_notes,
    end_time_object_count = excluded.end_time_object_count,
    background_file = excluded.background_file,
    feature_tags = excluded.feature_tags,
    preview_time = excluded.preview_time;";

                    SqliteParameter pBundleId = upsertCmd.Parameters.Add("$bundle_id", SqliteType.Text);
                    SqliteParameter pStoreIdentity = upsertCmd.Parameters.Add("$store_identity", SqliteType.Text);
                    SqliteParameter pTitle = upsertCmd.Parameters.Add("$title", SqliteType.Text);
                    SqliteParameter pArtist = upsertCmd.Parameters.Add("$artist", SqliteType.Text);
                    SqliteParameter pDescription = upsertCmd.Parameters.Add("$description", SqliteType.Text);
                    SqliteParameter pExtension = upsertCmd.Parameters.Add("$extension", SqliteType.Text);
                    SqliteParameter pKeyCount = upsertCmd.Parameters.Add("$key_count", SqliteType.Integer);
                    SqliteParameter pPlayLevel = upsertCmd.Parameters.Add("$play_level", SqliteType.Integer);
                    SqliteParameter pSha256 = upsertCmd.Parameters.Add("$sha256", SqliteType.Text);
                    SqliteParameter pMd5 = upsertCmd.Parameters.Add("$md5", SqliteType.Text);
                    SqliteParameter pRevision = upsertCmd.Parameters.Add("$revision", SqliteType.Text);
                    SqliteParameter pUpdated = upsertCmd.Parameters.Add("$updated_utc_ticks", SqliteType.Integer);
                    SqliteParameter pSubTitle = upsertCmd.Parameters.Add("$subtitle", SqliteType.Text);
                    SqliteParameter pGenre = upsertCmd.Parameters.Add("$genre", SqliteType.Text);
                    SqliteParameter pRank = upsertCmd.Parameters.Add("$rank", SqliteType.Integer);
                    SqliteParameter pBpm = upsertCmd.Parameters.Add("$bpm", SqliteType.Real);
                    SqliteParameter pDuration = upsertCmd.Parameters.Add("$duration", SqliteType.Real);
                    SqliteParameter pTotalNotes = upsertCmd.Parameters.Add("$total_notes", SqliteType.Integer);
                    SqliteParameter pEndTimeObjectCount = upsertCmd.Parameters.Add("$end_time_object_count", SqliteType.Integer);
                    SqliteParameter pBackgroundFile = upsertCmd.Parameters.Add("$background_file", SqliteType.Text);
                    SqliteParameter pFeatureTags = upsertCmd.Parameters.Add("$feature_tags", SqliteType.Text);
                    SqliteParameter pPreviewTime = upsertCmd.Parameters.Add("$preview_time", SqliteType.Integer);

                    foreach (BmsBackbeatIndexedBundle bundle in deduped.Values)
                    {
                        if (existing.TryGetValue(bundle.BundleId, out BmsBackbeatIndexedBundle? current) && isSameIndexedRow(current, bundle))
                            continue;

                        pBundleId.Value = bundle.BundleId;
                        pStoreIdentity.Value = bundle.StoreIdentity;
                        pTitle.Value = bundle.Title;
                        pArtist.Value = bundle.Artist;
                        pDescription.Value = bundle.Description;
                        pExtension.Value = bundle.Extension;
                        pKeyCount.Value = bundle.KeyCount;
                        pPlayLevel.Value = bundle.PlayLevel;
                        pSha256.Value = bundle.Sha256.ToLowerInvariant();
                        pMd5.Value = bundle.Md5.ToLowerInvariant();
                        pRevision.Value = bundle.Revision;
                        pUpdated.Value = bundle.UpdatedUtcTicks;
                        pSubTitle.Value = bundle.SubTitle;
                        pGenre.Value = bundle.Genre;
                        pRank.Value = bundle.Rank;
                        pBpm.Value = bundle.Bpm;
                        pDuration.Value = bundle.Duration;
                        pTotalNotes.Value = bundle.TotalNotes;
                        pEndTimeObjectCount.Value = bundle.EndTimeObjectCount;
                        pBackgroundFile.Value = bundle.BackgroundFile;
                        pFeatureTags.Value = bundle.FeatureTags;
                        pPreviewTime.Value = bundle.PreviewTime;
                        upsertCmd.ExecuteNonQuery();
                    }
                }

                using (var deleteCmd = connection.CreateCommand())
                {
                    deleteCmd.Transaction = tx;
                    deleteCmd.CommandText = $"DELETE FROM {table_bundles} WHERE bundle_id = $bundle_id;";
                    SqliteParameter pDeleteId = deleteCmd.Parameters.Add("$bundle_id", SqliteType.Text);

                    foreach (string staleId in existing.Keys)
                    {
                        if (deduped.ContainsKey(staleId))
                            continue;

                        pDeleteId.Value = staleId;
                        deleteCmd.ExecuteNonQuery();
                    }
                }

                long nextRevision = readLongMeta(connection, tx, meta_sync_revision) + 1;
                writeMeta(connection, tx, meta_store_identity, normalizedStore);
                writeMeta(connection, tx, meta_sync_revision, nextRevision.ToString(CultureInfo.InvariantCulture));
                writeMeta(connection, tx, meta_last_sync_ticks, DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));

                if (syncAlgorithmVersion.HasValue)
                    writeMeta(connection, tx, meta_sync_algorithm_version, syncAlgorithmVersion.Value.ToString(CultureInfo.InvariantCulture));

                tx.Commit();
            }
        }

        private static void readExistingBundles(SqliteConnection connection, SqliteTransaction tx, Dictionary<string, BmsBackbeatIndexedBundle> existing)
        {
            using var selectCmd = connection.CreateCommand();
            selectCmd.Transaction = tx;
            selectCmd.CommandText = $@"
SELECT {bundle_columns}
FROM {table_bundles};";

            using var reader = selectCmd.ExecuteReader();

            while (reader.Read())
            {
                BmsBackbeatIndexedBundle bundle = readBundle(reader);
                existing[bundle.BundleId] = bundle;
            }
        }

        private static bool isSameIndexedRow(BmsBackbeatIndexedBundle stored, BmsBackbeatIndexedBundle incoming)
            => string.Equals(stored.StoreIdentity, incoming.StoreIdentity, StringComparison.OrdinalIgnoreCase)
               && string.Equals(stored.Title, incoming.Title, StringComparison.Ordinal)
               && string.Equals(stored.Artist, incoming.Artist, StringComparison.Ordinal)
               && string.Equals(stored.Description, incoming.Description, StringComparison.Ordinal)
               && string.Equals(stored.Extension, incoming.Extension, StringComparison.Ordinal)
               && stored.KeyCount == incoming.KeyCount
               && stored.PlayLevel == incoming.PlayLevel
               && string.Equals(stored.Sha256, incoming.Sha256, StringComparison.OrdinalIgnoreCase)
               && string.Equals(stored.Md5, incoming.Md5, StringComparison.OrdinalIgnoreCase)
               && string.Equals(stored.Revision, incoming.Revision, StringComparison.Ordinal)
               && string.Equals(stored.SubTitle, incoming.SubTitle, StringComparison.Ordinal)
               && string.Equals(stored.Genre, incoming.Genre, StringComparison.Ordinal)
               && stored.Rank == incoming.Rank
               && stored.Bpm.Equals(incoming.Bpm)
               && stored.Duration.Equals(incoming.Duration)
               && stored.TotalNotes == incoming.TotalNotes
               && stored.EndTimeObjectCount == incoming.EndTimeObjectCount
               && string.Equals(stored.BackgroundFile, incoming.BackgroundFile, StringComparison.Ordinal)
               && string.Equals(stored.FeatureTags, incoming.FeatureTags, StringComparison.Ordinal)
               && stored.PreviewTime == incoming.PreviewTime;

        public void Clear()
        {
            lock (writeLock)
            {
                ensureInitialized();

                using var connection = openConnection();
                using var tx = connection.BeginTransaction();

                using (var clearCmd = connection.CreateCommand())
                {
                    clearCmd.Transaction = tx;
                    clearCmd.CommandText = $"DELETE FROM {table_bundles};";
                    clearCmd.ExecuteNonQuery();
                }

                writeMeta(connection, tx, meta_store_identity, string.Empty);
                writeMeta(connection, tx, meta_last_sync_ticks, DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));
                tx.Commit();
            }
        }

        private static string buildFilterWhere(SqliteCommand cmd, string? searchText, IReadOnlyCollection<int>? keyCounts)
        {
            var clauses = new List<string>();

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                clauses.Add("(title LIKE $search ESCAPE '!' OR artist LIKE $search ESCAPE '!' OR subtitle LIKE $search ESCAPE '!' OR genre LIKE $search ESCAPE '!' OR description LIKE $search ESCAPE '!' OR bundle_id LIKE $search ESCAPE '!' OR extension LIKE $search ESCAPE '!')");
                cmd.Parameters.AddWithValue("$search", $"%{escapeLike(searchText.Trim())}%");
            }

            if (keyCounts != null)
            {
                int[] distinctKeys = keyCounts.Distinct().ToArray();

                if (distinctKeys.Length == 0)
                {
                    clauses.Add("1 = 0");
                }
                else
                {
                    string[] names = new string[distinctKeys.Length];

                    for (int i = 0; i < distinctKeys.Length; i++)
                    {
                        string name = $"$k{i}";
                        names[i] = name;
                        cmd.Parameters.AddWithValue(name, distinctKeys[i]);
                    }

                    clauses.Add($"key_count IN ({string.Join(", ", names)})");
                }
            }

            return clauses.Count == 0 ? string.Empty : $"WHERE {string.Join(" AND ", clauses)}";
        }

        private static string escapeLike(string value)
            => value.Replace("!", "!!", StringComparison.Ordinal)
                    .Replace("%", "!%", StringComparison.Ordinal)
                    .Replace("_", "!_", StringComparison.Ordinal);

        private static BmsBackbeatIndexedBundle readBundle(SqliteDataReader reader) => new BmsBackbeatIndexedBundle(
            BundleId: reader.GetString(0),
            StoreIdentity: reader.GetString(1),
            Title: reader.GetString(2),
            Artist: reader.GetString(3),
            Description: reader.GetString(4),
            Extension: reader.GetString(5),
            KeyCount: reader.GetInt32(6),
            PlayLevel: reader.GetInt32(7),
            Sha256: reader.GetString(8),
            Md5: reader.GetString(9),
            Revision: reader.GetString(10),
            UpdatedUtcTicks: reader.GetInt64(11),
            SubTitle: reader.GetString(12),
            Genre: reader.GetString(13),
            Rank: reader.GetInt32(14),
            Bpm: reader.GetDouble(15),
            Duration: reader.GetDouble(16),
            TotalNotes: reader.GetInt32(17),
            EndTimeObjectCount: reader.GetInt32(18),
            BackgroundFile: reader.GetString(19),
            FeatureTags: reader.GetString(20),
            PreviewTime: reader.GetInt32(21));

        private void ensureInitialized()
        {
            if (initialized)
                return;

            lock (writeLock)
            {
                if (initialized)
                    return;

                string? directory = Path.GetDirectoryName(DatabasePath);

                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                using var connection = openConnection();

                // Fast path: a database already at the current schema needs no write transaction. Opening this
                // repository happens on every song-select build; taking a write transaction here would contend
                // with a long-running Backbeat snapshot replacement and block readers behind SQLite's busy
                // timeout instead of just reading from the WAL snapshot.
                if (isCurrentSchema(connection))
                {
                    initialized = true;
                    return;
                }

                using var pragma = connection.CreateCommand();
                pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
                pragma.ExecuteNonQuery();

                using var tx = connection.BeginTransaction();

                using (var createCmd = connection.CreateCommand())
                {
                    createCmd.Transaction = tx;
                    createCmd.CommandText = $@"
CREATE TABLE IF NOT EXISTS {table_meta} (
    key TEXT PRIMARY KEY,
    value TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS {table_bundles} (
    bundle_id TEXT PRIMARY KEY,
    store_identity TEXT NOT NULL,
    title TEXT NOT NULL,
    artist TEXT NOT NULL,
    description TEXT NOT NULL,
    extension TEXT NOT NULL,
    key_count INTEGER NOT NULL,
    play_level INTEGER NOT NULL,
    sha256 TEXT NOT NULL,
    md5 TEXT NOT NULL,
    revision TEXT NOT NULL,
    updated_utc_ticks INTEGER NOT NULL,
    subtitle TEXT NOT NULL DEFAULT '',
    genre TEXT NOT NULL DEFAULT '',
    rank INTEGER NOT NULL DEFAULT 2,
    bpm REAL NOT NULL DEFAULT 0,
    duration REAL NOT NULL DEFAULT 0,
    total_notes INTEGER NOT NULL DEFAULT 0,
    end_time_object_count INTEGER NOT NULL DEFAULT 0,
    background_file TEXT NOT NULL DEFAULT '',
    feature_tags TEXT NOT NULL DEFAULT '',
    preview_time INTEGER NOT NULL DEFAULT -1
);
CREATE INDEX IF NOT EXISTS idx_bundles_sha256 ON {table_bundles}(sha256);
CREATE INDEX IF NOT EXISTS idx_bundles_md5 ON {table_bundles}(md5);
CREATE INDEX IF NOT EXISTS idx_bundles_title ON {table_bundles}(title COLLATE NOCASE, bundle_id);";
                    createCmd.ExecuteNonQuery();
                }

                // Migrate v1 snapshots in place so existing libraries do not have to be cleared on upgrade.
                var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                using (var columnsCmd = connection.CreateCommand())
                {
                    columnsCmd.Transaction = tx;
                    columnsCmd.CommandText = $"PRAGMA table_info({table_bundles});";

                    using var columnsReader = columnsCmd.ExecuteReader();

                    while (columnsReader.Read())
                        existingColumns.Add(columnsReader.GetString(1));
                }

                foreach (string column in new[]
                         {
                             "subtitle TEXT NOT NULL DEFAULT ''",
                             "genre TEXT NOT NULL DEFAULT ''",
                             "rank INTEGER NOT NULL DEFAULT 2",
                             "bpm REAL NOT NULL DEFAULT 0",
                             "duration REAL NOT NULL DEFAULT 0",
                             "total_notes INTEGER NOT NULL DEFAULT 0",
                             "end_time_object_count INTEGER NOT NULL DEFAULT 0",
                             "background_file TEXT NOT NULL DEFAULT ''",
                             "feature_tags TEXT NOT NULL DEFAULT ''",
                             "preview_time INTEGER NOT NULL DEFAULT -1",
                         })
                {
                    string name = column.Split(' ', 2)[0];

                    if (existingColumns.Contains(name))
                        continue;

                    using var alterCmd = connection.CreateCommand();
                    alterCmd.Transaction = tx;
                    alterCmd.CommandText = $"ALTER TABLE {table_bundles} ADD COLUMN {column};";
                    alterCmd.ExecuteNonQuery();
                }

                writeMeta(connection, tx, meta_schema_version, schema_version.ToString(CultureInfo.InvariantCulture));
                tx.Commit();
                initialized = true;
            }
        }

        private static bool isCurrentSchema(SqliteConnection connection)
        {
            try
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = $@"
SELECT (SELECT value FROM {table_meta} WHERE key = $version LIMIT 1),
       EXISTS(SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $bundles),
       EXISTS(SELECT 1 FROM pragma_table_info($bundles) WHERE name = 'preview_time');";
                cmd.Parameters.AddWithValue("$version", meta_schema_version);
                cmd.Parameters.AddWithValue("$bundles", table_bundles);

                using var reader = cmd.ExecuteReader();

                if (!reader.Read() || reader.IsDBNull(0) || reader.GetInt64(1) == 0 || reader.GetInt64(2) == 0)
                    return false;

                return int.TryParse(reader.GetString(0), NumberStyles.Integer, CultureInfo.InvariantCulture, out int version)
                       && version == schema_version;
            }
            catch (SqliteException)
            {
                return false;
            }
        }

        private string readStringMeta(string key)
        {
            ensureInitialized();

            using var connection = openConnection();
            return readStringMeta(connection, null, key);
        }

        private long readLongMeta(string key)
        {
            ensureInitialized();

            using var connection = openConnection();
            return readLongMeta(connection, null, key);
        }

        private static string readStringMeta(SqliteConnection connection, SqliteTransaction? tx, string key)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $"SELECT value FROM {table_meta} WHERE key = $key LIMIT 1;";
            cmd.Parameters.AddWithValue("$key", key);
            return cmd.ExecuteScalar() as string ?? string.Empty;
        }

        private static long readLongMeta(SqliteConnection connection, SqliteTransaction? tx, string key)
        {
            string raw = readStringMeta(connection, tx, key);
            return long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : 0;
        }

        private static void writeMeta(SqliteConnection connection, SqliteTransaction tx, string key, string value)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $@"
INSERT INTO {table_meta} (key, value) VALUES ($key, $value)
ON CONFLICT(key) DO UPDATE SET value = excluded.value;";
            cmd.Parameters.AddWithValue("$key", key);
            cmd.Parameters.AddWithValue("$value", value);
            cmd.ExecuteNonQuery();
        }

        private SqliteConnection openConnection()
        {
            var connection = new SqliteConnection(connectionString);
            connection.Open();
            return connection;
        }
    }

    public sealed record BmsBackbeatIndexedBundle(
        string BundleId,
        string StoreIdentity,
        string Title,
        string Artist,
        string Description,
        string Extension,
        int KeyCount,
        int PlayLevel,
        string Sha256,
        string Md5,
        string Revision,
        long UpdatedUtcTicks,
        string SubTitle = "",
        string Genre = "",
        int Rank = 2,
        double Bpm = 0,
        double Duration = 0,
        int TotalNotes = 0,
        int EndTimeObjectCount = 0,
        string BackgroundFile = "",
        string FeatureTags = "",
        int PreviewTime = -1)
    {
        public BackbeatBundleEntry ToBundleEntry() => new BackbeatBundleEntry(BundleId, Description, Extension, Sha256);

        public BmsChartMetadata ToChartMetadata() => new(
            Title, Artist, SubTitle, Genre, PlayLevel, Rank, Bpm, Duration, KeyCount,
            TotalNotes, EndTimeObjectCount, BackgroundFile, string.Empty,
            FeatureTags.Contains("scratch", StringComparison.Ordinal),
            FeatureTags.Contains("ln", StringComparison.Ordinal),
            FeatureTags.Contains("stop", StringComparison.Ordinal),
            FeatureTags.Contains("scroll", StringComparison.Ordinal),
            FeatureTags.Contains("bga", StringComparison.Ordinal),
            PreviewTime);

        public BmsChartSummary ToChartSummary() => new BmsChartSummary(
            BackbeatVirtualLibrary.CreateBeatmapId(BundleId),
            BackbeatVirtualLibrary.CreateSetId(BundleId),
            $"backbeat:{BundleId}",
            BackbeatVirtualLibrary.GetVirtualChartPath(BundleId, Extension),
            string.Empty,
            BackbeatVirtualLibrary.GetChartFilename(BundleId, Extension),
            Title,
            Artist,
            PlayLevel,
            KeyCount,
            Bpm,
            TotalNotes,
            PreviewTime,
            !string.IsNullOrEmpty(Sha256) ? Sha256 : Md5,
            Duration);

        public static string ComputeRevision(BackbeatBundleEntry bundle)
            => string.IsNullOrEmpty(bundle.ChartSha256)
                ? $"{bundle.Description}|{bundle.Extension}"
                : $"{bundle.Description}|{bundle.Extension}|{bundle.ChartSha256.ToLowerInvariant()}";
    }
}
