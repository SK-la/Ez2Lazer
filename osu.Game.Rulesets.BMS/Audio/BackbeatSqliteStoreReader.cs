// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Audio
{
    /// <summary>
    /// C# read-only implementation over the Backbeat store specification. This reader never creates,
    /// migrates, or writes the user's Backbeat database or asset store.
    /// </summary>
    public sealed class BackbeatSqliteStoreReader : IBackbeatStoreReader
    {
        private const long max_chart_bytes = BackbeatLimits.MAX_CHART_BYTES;
        private const long max_asset_bytes = BackbeatLimits.MAX_ASSET_BYTES;

        private static readonly string[] required_tables =
        {
            "bundle", "chart_data", "asset_map", "downloaded_asset", "pack", "pack_asset", "pack_entry", "course", "course_asset", "course_chart", "difftable", "difftable_asset", "difftable_level",
            "difftable_chart"
        };

        private readonly string assetDirectory;
        private readonly string connectionString;
        private volatile bool disposed;

        public BackbeatSqliteStoreReader(string databasePath)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
            DatabasePath = Path.GetFullPath(databasePath);

            if (!File.Exists(DatabasePath))
                throw new FileNotFoundException("The configured Backbeat database does not exist; refusing to create a store.", DatabasePath);

            assetDirectory = Path.Combine(Path.GetDirectoryName(DatabasePath)!, ".assets");
            connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = DatabasePath,
                Mode = SqliteOpenMode.ReadOnly,
                Cache = SqliteCacheMode.Shared,
                Pooling = false,
            }.ToString();

            validateSchema();
        }

        public string DatabasePath { get; }

        public static BackbeatSqliteStoreReader OpenFromEnvironment()
        {
            string configDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "backbeat");
            string configPath = Path.Combine(configDirectory, "backbeat.toml");

            if (!File.Exists(configPath))
                throw new FileNotFoundException("Backbeat configuration was not found.", configPath);

            string storePath = parseStorePath(File.ReadAllText(configPath));
            if (!Path.IsPathRooted(storePath))
                throw new InvalidDataException("Backbeat store.path must be an absolute path.");

            string fullStorePath = Path.GetFullPath(storePath);
            return new BackbeatSqliteStoreReader(Path.Combine(fullStorePath, "backbeat.db"));
        }

        public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles()
        {
            var result = new List<BackbeatBundleEntry>();
            using SqliteConnection connection = openConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                                  SELECT id, description, extension
                                  FROM bundle
                                  WHERE lower(extension) IN ('bms', 'bme', 'bml', 'pms')
                                  ORDER BY COALESCE(description, ''), id;
                                  """;
            using SqliteDataReader reader = command.ExecuteReader();

            while (reader.Read())
                result.Add(new BackbeatBundleEntry(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? string.Empty : reader.GetString(2)));

            return result;
        }

        public BackbeatBmsChart? TryOpenChart(string bundleId)
        {
            validateBundleId(bundleId);

            using SqliteConnection connection = openConnection();
            string extension;
            string description;
            byte[] compressed;
            long expectedSize;
            string hash;
            string combinedAssetsId;

            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = """
                                      SELECT b.filename, b.extension, b.description,
                                             c.gzip_data, c.uncompressed_size, c.sha256, b.combined_assets_id,
                                             length(c.gzip_data)
                                      FROM bundle b
                                      JOIN chart_data c ON c.sha256 = b.chart_sha256
                                      WHERE b.id = $bundleId;
                                      """;
                command.Parameters.AddWithValue("$bundleId", bundleId);

                using SqliteDataReader reader = command.ExecuteReader();

                if (!reader.Read())
                    return null;

                string filename = reader.GetString(0);
                extension = reader.IsDBNull(1) ? Path.GetExtension(filename).TrimStart('.') : reader.GetString(1);
                description = reader.GetString(2);
                expectedSize = reader.GetInt64(4);
                if (expectedSize < 0 || expectedSize > max_chart_bytes)
                    throw new InvalidDataException("Backbeat chart size is outside the supported limit.");

                long compressedSize = reader.GetInt64(7);
                if (compressedSize > BackbeatLimits.MAX_COMPRESSED_CHART_BYTES)
                    throw new InvalidDataException("Backbeat compressed chart exceeds the supported limit.");

                compressed = (byte[])reader[3];
                hash = reader.GetString(5);
                combinedAssetsId = reader.GetString(6);
            }

            byte[] chartData = decompressChart(compressed, expectedSize, hash);
            AssetHashMap assetHashes = loadAssetHashes(connection, combinedAssetsId);

            return new BackbeatBmsChart(bundleId, description, extension, chartData,
                path => openAsset(assetHashes, path), assetHashes.Paths);
        }

        /// <summary>
        /// Reads only chart bytes plus asset path names for metadata/encoding purposes.
        /// Does not decompress asset payloads or build the hit object graph.
        /// </summary>
        public IReadOnlyDictionary<string, BmsChartMetadata> ReadChartMetadata(IReadOnlyCollection<string> bundleIds)
        {
            var result = new Dictionary<string, BmsChartMetadata>(StringComparer.Ordinal);

            if (bundleIds.Count == 0)
                return result;

            const int chunk_size = 400;
            using SqliteConnection connection = openConnection();
            string[] ids = bundleIds.Distinct(StringComparer.Ordinal).ToArray();

            for (int offset = 0; offset < ids.Length; offset += chunk_size)
            {
                int count = Math.Min(chunk_size, ids.Length - offset);
                var rows = new List<(string BundleId, byte[] Compressed, long ExpectedSize, string Sha256, string CombinedAssetsId)>(count);

                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT b.id, c.gzip_data, c.uncompressed_size, c.sha256, b.combined_assets_id FROM bundle b JOIN chart_data c ON c.sha256 = b.chart_sha256 WHERE b.id IN (";

                    for (int i = 0; i < count; i++)
                    {
                        if (i > 0)
                            command.CommandText += ",";

                        string parameter = $"$id{i}";
                        command.CommandText += parameter;
                        command.Parameters.AddWithValue(parameter, ids[offset + i]);
                    }

                    command.CommandText += ");";

                    using SqliteDataReader reader = command.ExecuteReader();

                    while (reader.Read())
                    {
                        if (reader.IsDBNull(1))
                            continue;

                        rows.Add((
                            reader.GetString(0),
                            (byte[])reader[1],
                            reader.GetInt64(2),
                            reader.GetString(3),
                            reader.GetString(4)));
                    }
                }

                foreach (var row in rows)
                {
                    try
                    {
                        if (row.ExpectedSize < 0 || row.ExpectedSize > max_chart_bytes)
                            continue;

                        if (row.Compressed.LongLength > BackbeatLimits.MAX_COMPRESSED_CHART_BYTES)
                            continue;

                        byte[] chartData = decompressChart(row.Compressed, row.ExpectedSize, row.Sha256);
                        string[]? assetPaths = BmsChartTextEncoding.RequiresAssetReferenceScoring(chartData)
                            ? loadAssetPaths(connection, row.CombinedAssetsId)
                            : null;
                        BmsChartMetadata? metadata = BmsChartMetadataParser.TryParse(chartData, assetPaths);

                        if (metadata != null)
                            result[row.BundleId] = metadata;
                    }
                    catch
                    {
                        // A broken bundle only loses its metadata; other rows remain usable.
                    }
                }
            }

            return result;
        }

        public IReadOnlyList<BackbeatCollectionSummary> ListPacks(IReadOnlyDictionary<string, string>? filters = null)
            => listCollections("pack", filters);

        public IReadOnlyList<BackbeatCollectionSummary> ListCourses(IReadOnlyDictionary<string, string>? filters = null)
            => listCollections("course", filters);

        public IReadOnlyList<BackbeatCollectionSummary> ListDifficultyTables(IReadOnlyDictionary<string, string>? filters = null)
            => listCollections("difftable", filters);

        public BackbeatPack? GetPack(string url)
        {
            using SqliteConnection connection = openConnection();
            BackbeatCollectionSummary? summary = getCollectionSummary(connection, "pack", url, includeSymbol: false, out _);

            if (summary == null)
                return null;

            IReadOnlyList<BackbeatCollectionAsset> assets = readAssets(connection, "pack_asset", url);
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT entry, bundle_id, desc, tags FROM pack_entry WHERE url = $url ORDER BY entry;";
            command.Parameters.AddWithValue("$url", url);
            using SqliteDataReader reader = command.ExecuteReader();
            var entries = new List<BackbeatPackEntry>();

            while (reader.Read())
                entries.Add(new BackbeatPackEntry(reader.GetInt32(0), reader.GetString(1), reader.GetString(2), parseTags(reader.GetString(3))));

            return new BackbeatPack(summary, assets, entries);
        }

        public BackbeatCourse? GetCourse(string url)
        {
            using SqliteConnection connection = openConnection();
            BackbeatCollectionSummary? summary = getCollectionSummary(connection, "course", url, includeSymbol: false, out _);

            if (summary == null)
                return null;

            IReadOnlyList<BackbeatCollectionAsset> assets = readAssets(connection, "course_asset", url);
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT entry, id, desc, tags FROM course_chart WHERE url = $url ORDER BY entry;";
            command.Parameters.AddWithValue("$url", url);
            using SqliteDataReader reader = command.ExecuteReader();
            var charts = new List<BackbeatChartEntry>();

            while (reader.Read())
                charts.Add(new BackbeatChartEntry(reader.GetInt32(0), reader.GetString(1), reader.GetString(2), parseTags(reader.GetString(3))));

            return new BackbeatCourse(summary, assets, charts);
        }

        public BackbeatDifficultyTable? GetDifficultyTable(string url)
        {
            using SqliteConnection connection = openConnection();
            BackbeatCollectionSummary? summary = getCollectionSummary(connection, "difftable", url, includeSymbol: true, out string symbol);

            if (summary == null)
                return null;

            IReadOnlyList<BackbeatCollectionAsset> assets = readAssets(connection, "difftable_asset", url);
            IReadOnlyList<BackbeatTableLevel> levels = readTableLevels(connection, url);
            return new BackbeatDifficultyTable(summary, assets, symbol, levels);
        }

        public void Dispose() => disposed = true;

        private List<BackbeatTableLevel> readTableLevels(SqliteConnection connection, string url)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                                  SELECT l.level, l.level_order, l.tags,
                                         c.chart_order, c.id, c.desc, c.tags
                                  FROM difftable_level l
                                  LEFT JOIN difftable_chart c ON c.url = l.url AND c.level = l.level
                                  WHERE l.url = $url
                                  ORDER BY l.level_order, c.chart_order;
                                  """;
            command.Parameters.AddWithValue("$url", url);
            using SqliteDataReader reader = command.ExecuteReader();
            var byLevel = new Dictionary<string, (int Order, IReadOnlyDictionary<string, string> Tags, List<BackbeatChartEntry> Charts)>(StringComparer.Ordinal);
            var ordered = new List<string>();

            while (reader.Read())
            {
                string level = reader.GetString(0);

                if (!byLevel.TryGetValue(level, out var state))
                {
                    state = (reader.GetInt32(1), parseTags(reader.GetString(2)), new List<BackbeatChartEntry>());
                    byLevel.Add(level, state);
                    ordered.Add(level);
                }

                if (!reader.IsDBNull(3))
                    state.Charts.Add(new BackbeatChartEntry(reader.GetInt32(3), reader.GetString(4), reader.GetString(5), parseTags(reader.GetString(6))));
            }

            return ordered.Select(level => new BackbeatTableLevel(level, byLevel[level].Order, byLevel[level].Tags, byLevel[level].Charts)).ToList();
        }

        private IReadOnlyList<BackbeatCollectionSummary> listCollections(string table, IReadOnlyDictionary<string, string>? filters)
        {
            string filterClause = filters == null || filters.Count == 0
                ? string.Empty
                : string.Concat(Enumerable.Range(0, filters.Count).Select(index =>
                    $" AND EXISTS (SELECT 1 FROM json_each(t.tags) tag{index} WHERE tag{index}.key = $filterKey{index} AND tag{index}.value = $filterValue{index})"));
            using SqliteConnection connection = openConnection();
            using SqliteCommand command = connection.CreateCommand();

            // Table names are a fixed internal enum, not caller-provided SQL.
            command.CommandText = table switch
            {
                "pack" => $"SELECT t.url, t.name, t.gamemode, t.updated, t.tags FROM pack t WHERE 1 = 1{filterClause} ORDER BY t.name, t.url;",
                "course" => $"SELECT t.url, t.name, t.gamemode, t.updated, t.tags FROM course t WHERE 1 = 1{filterClause} ORDER BY t.name, t.url;",
                "difftable" => $"SELECT t.url, t.name, t.gamemode, t.updated, t.tags FROM difftable t WHERE 1 = 1{filterClause} ORDER BY t.name, t.url;",
                _ => throw new ArgumentOutOfRangeException(nameof(table)),
            };

            if (filters != null)
            {
                int index = 0;

                foreach (KeyValuePair<string, string> pair in filters)
                {
                    command.Parameters.AddWithValue($"$filterKey{index}", pair.Key);
                    command.Parameters.AddWithValue($"$filterValue{index}", pair.Value);
                    index++;
                }
            }

            using SqliteDataReader reader = command.ExecuteReader();
            var results = new List<BackbeatCollectionSummary>();

            while (reader.Read())
                results.Add(new BackbeatCollectionSummary(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), parseTags(reader.GetString(4))));

            return results;
        }

        private static BackbeatCollectionSummary? getCollectionSummary(SqliteConnection connection, string table, string url, bool includeSymbol, out string symbol)
        {
            symbol = string.Empty;
            string select = includeSymbol ? "url, name, gamemode, updated, tags, symbol" : "url, name, gamemode, updated, tags";
            string sqlTable = table switch
            {
                "pack" => "pack",
                "course" => "course",
                "difftable" => "difftable",
                _ => throw new ArgumentOutOfRangeException(nameof(table)),
            };

            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = $"SELECT {select} FROM {sqlTable} WHERE url = $url;";
            command.Parameters.AddWithValue("$url", url);
            using SqliteDataReader reader = command.ExecuteReader();

            if (!reader.Read())
                return null;

            if (includeSymbol)
                symbol = reader.GetString(5);

            return new BackbeatCollectionSummary(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), parseTags(reader.GetString(4)));
        }

        private static IReadOnlyList<BackbeatCollectionAsset> readAssets(SqliteConnection connection, string table, string url)
        {
            string sqlTable = table switch
            {
                "pack_asset" => "pack_asset",
                "course_asset" => "course_asset",
                "difftable_asset" => "difftable_asset",
                _ => throw new ArgumentOutOfRangeException(nameof(table)),
            };

            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = $"SELECT path, sha256 FROM {sqlTable} WHERE url = $url ORDER BY path;";
            command.Parameters.AddWithValue("$url", url);
            using SqliteDataReader reader = command.ExecuteReader();
            var results = new List<BackbeatCollectionAsset>();

            while (reader.Read())
                results.Add(new BackbeatCollectionAsset(reader.GetString(0), reader.GetString(1)));

            return results;
        }

        private Stream? openAsset(AssetHashMap assetHashes, string requestedPath)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            string normalized = normalizeAssetPath(requestedPath);
            string? hash = findAssetHash(assetHashes, normalized);

            if (hash == null)
            {
                string basename = Path.GetFileName(normalized);
                if (!string.Equals(basename, normalized, StringComparison.Ordinal))
                    hash = findAssetHash(assetHashes, basename);
            }

            if (hash == null)
                return null;

            return openStoredAsset(hash);
        }

        private AssetHashMap loadAssetHashes(SqliteConnection connection, string combinedAssetsId)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT path, sha256 FROM asset_map WHERE combined_assets_id = $id ORDER BY path;";
            command.Parameters.AddWithValue("$id", combinedAssetsId);
            using SqliteDataReader reader = command.ExecuteReader();
            var exactPaths = new Dictionary<string, string>(StringComparer.Ordinal);

            while (reader.Read())
                exactPaths.Add(reader.GetString(0), reader.GetString(1));

            return new AssetHashMap(exactPaths);
        }

        private static string[] loadAssetPaths(SqliteConnection connection, string combinedAssetsId)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT path FROM asset_map WHERE combined_assets_id = $id ORDER BY path;";
            command.Parameters.AddWithValue("$id", combinedAssetsId);
            using SqliteDataReader reader = command.ExecuteReader();
            var paths = new List<string>();

            while (reader.Read())
                paths.Add(reader.GetString(0));

            return paths.ToArray();
        }

        private static string? findAssetHash(AssetHashMap assetHashes, string path)
            => assetHashes.TryGetValue(path, out string? hash) ? hash : null;

        private sealed class AssetHashMap
        {
            private readonly IReadOnlyDictionary<string, string> exactPaths;
            private readonly IReadOnlyDictionary<string, string?> caseInsensitivePaths;
            private readonly IReadOnlyDictionary<string, string?> byFileName;

            public AssetHashMap(IReadOnlyDictionary<string, string> exactPaths)
            {
                this.exactPaths = exactPaths;
                Paths = exactPaths.Keys.ToArray();
                var caseInsensitive = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                var fileNames = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

                foreach ((string path, string hash) in exactPaths)
                {
                    if (!caseInsensitive.TryAdd(path, hash))
                        caseInsensitive[path] = null;

                    string normalized = path.Replace('\\', '/');
                    int separator = normalized.LastIndexOf('/');
                    string fileName = separator < 0 ? normalized : normalized.Substring(separator + 1);

                    if (!fileNames.TryAdd(fileName, hash))
                        fileNames[fileName] = null;
                }

                caseInsensitivePaths = caseInsensitive;
                byFileName = fileNames;
            }

            public IReadOnlyCollection<string> Paths { get; }

            public bool TryGetValue(string path, out string? hash)
            {
                if (exactPaths.TryGetValue(path, out hash))
                    return true;

                if (caseInsensitivePaths.TryGetValue(path, out string? fallback))
                {
                    hash = fallback;
                    return fallback != null;
                }

                // Let a bare filename resolve a uniquely-named nested asset, matching the local
                // folder index's basename aliases while still rejecting ambiguous case collisions.
                if (byFileName.TryGetValue(path, out string? byName) && byName != null)
                {
                    hash = byName;
                    return true;
                }

                hash = null;
                return false;
            }
        }

        private Stream? openStoredAsset(string hash)
        {
            validateSha256(hash);
            byte[]? inlineBytes;
            long? size;

            using (SqliteConnection connection = openConnection())
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = "SELECT size, inline_data FROM downloaded_asset WHERE sha256 = $hash;";
                command.Parameters.AddWithValue("$hash", hash);
                using SqliteDataReader reader = command.ExecuteReader();

                if (!reader.Read())
                    return null;

                size = reader.GetInt64(0);
                inlineBytes = reader.IsDBNull(1) ? null : (byte[])reader[1];
            }

            if (size is < 0 or > max_asset_bytes)
                throw new InvalidDataException("Backbeat asset size is outside the supported limit.");

            if (inlineBytes != null)
                return verifiedMemoryStream(inlineBytes, hash, size.Value);

            string path = getFannedAssetPath(assetDirectory, hash);
            if (!File.Exists(path))
                return null;

            var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            if (file.Length != size)
            {
                file.Dispose();
                throw new InvalidDataException("Backbeat asset size does not match its database record.");
            }

            return new VerifiedAssetStream(file, hash, size.Value);
        }

        private static Stream verifiedMemoryStream(byte[] bytes, string expectedHash, long expectedSize)
        {
            if (bytes.LongLength != expectedSize || !matchesSha256(bytes, expectedHash))
                throw new InvalidDataException("Inline Backbeat asset does not match its size/hash metadata.");

            return new MemoryStream(bytes, writable: false);
        }

        private static byte[] decompressChart(byte[] compressed, long expectedSize, string expectedHash)
        {
            if (compressed.LongLength > BackbeatLimits.MAX_COMPRESSED_CHART_BYTES)
                throw new InvalidDataException("Backbeat compressed chart exceeds the supported limit.");

            if (expectedSize < 0 || expectedSize > max_chart_bytes)
                throw new InvalidDataException("Backbeat chart size is outside the supported limit.");

            using var input = new MemoryStream(compressed, writable: false);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            byte[] chart = new byte[(int)expectedSize];
            int offset = 0;

            while (offset < chart.Length)
            {
                int read = gzip.Read(chart, offset, chart.Length - offset);
                if (read == 0)
                    break;

                offset += read;
            }

            if (offset != chart.Length || gzip.ReadByte() != -1 || !matchesSha256(chart, expectedHash))
                throw new InvalidDataException("Backbeat chart does not match its size/hash metadata.");

            return chart;
        }

        private SqliteConnection openConnection()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var connection = new SqliteConnection(connectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA query_only = ON;";
            command.ExecuteNonQuery();
            return connection;
        }

        private void validateSchema()
        {
            using SqliteConnection connection = openConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                                  SELECT name FROM sqlite_master
                                  WHERE type = 'table' AND name IN ('bundle', 'chart_data', 'asset_map', 'downloaded_asset', 'pack', 'pack_asset', 'pack_entry', 'course', 'course_asset', 'course_chart', 'difftable', 'difftable_asset', 'difftable_level', 'difftable_chart')
                                  ORDER BY name;
                                  """;
            using SqliteDataReader reader = command.ExecuteReader();
            var tables = new HashSet<string>(StringComparer.Ordinal);
            while (reader.Read())
                tables.Add(reader.GetString(0));

            string[] missing = required_tables.Where(name => !tables.Contains(name)).ToArray();
            if (missing.Length > 0)
                throw new InvalidDataException($"Backbeat database schema is missing required tables: {string.Join(", ", missing)}.");

            validateColumns(connection, "bundle", "id", "chart_sha256", "filename", "extension", "combined_assets_id", "description");
            validateColumns(connection, "chart_data", "sha256", "gzip_data", "uncompressed_size");
            validateColumns(connection, "asset_map", "combined_assets_id", "path", "sha256");
            validateColumns(connection, "downloaded_asset", "sha256", "size", "inline_data");
            validateColumns(connection, "pack_asset", "url", "path", "sha256");
            validateColumns(connection, "pack_entry", "url", "entry", "bundle_id", "desc", "tags");
            validateColumns(connection, "course", "url", "name", "gamemode", "updated", "tags");
            validateColumns(connection, "course_asset", "url", "path", "sha256");
            validateColumns(connection, "course_chart", "url", "entry", "id", "desc", "tags");
            validateColumns(connection, "difftable", "url", "name", "symbol", "gamemode", "updated", "tags");
            validateColumns(connection, "difftable_asset", "url", "path", "sha256");
            validateColumns(connection, "difftable_level", "url", "level", "level_order", "tags");
            validateColumns(connection, "difftable_chart", "url", "level", "chart_order", "id", "desc", "tags");
        }

        private static void validateColumns(SqliteConnection connection, string table, params string[] requiredColumns)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = $"PRAGMA table_info(\"{table}\");";
            using SqliteDataReader reader = command.ExecuteReader();
            var columns = new HashSet<string>(StringComparer.Ordinal);
            while (reader.Read())
                columns.Add(reader.GetString(1));

            string[] missing = requiredColumns.Where(name => !columns.Contains(name)).ToArray();
            if (missing.Length > 0)
                throw new InvalidDataException($"Backbeat database table '{table}' is missing columns: {string.Join(", ", missing)}.");
        }

        private static IReadOnlyDictionary<string, string> parseTags(string json)
        {
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Backbeat tags field must be a JSON object.");

            var result = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String || !result.TryAdd(property.Name, property.Value.GetString()!))
                    throw new InvalidDataException("Backbeat tags must contain unique string values.");
            }

            return result;
        }

        private static string parseStorePath(string toml)
        {
            bool inStoreSection = false;

            foreach (string rawLine in toml.Split('\n'))
            {
                string line = rawLine.Split('#', 2)[0].Trim();
                if (line.Length == 0)
                    continue;

                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    inStoreSection = string.Equals(line, "[store]", StringComparison.Ordinal);
                    continue;
                }

                if (!inStoreSection || !line.StartsWith("path", StringComparison.Ordinal))
                    continue;

                int equals = line.IndexOf('=');
                if (equals < 0)
                    continue;

                string value = line[(equals + 1)..].Trim();
                if (value.Length >= 2 && (value[0] == '\'' && value[^1] == '\'' || value[0] == '"' && value[^1] == '"'))
                    return value[1..^1];
            }

            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "backbeat");
        }

        private static string normalizeAssetPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Asset path is empty.", nameof(path));

            string normalized = path.Replace('\\', '/').TrimStart('/');
            if (normalized.Split('/').Any(segment => segment is ".." or "."))
                throw new InvalidDataException("Backbeat asset path contains traversal segments.");

            return normalized;
        }

        private static string getFannedAssetPath(string assetRoot, string hash)
            => Path.Combine(assetRoot, hash[..2], hash.Substring(2, 2), hash[4..]);

        private static void validateBundleId(string bundleId)
        {
            if (bundleId == null || bundleId.Length != 66 || !bundleId.StartsWith("b-", StringComparison.Ordinal) || bundleId.AsSpan(2).IndexOfAnyExcept("0123456789abcdef".AsSpan()) >= 0)
                throw new ArgumentException("Invalid Backbeat bundle ID.", nameof(bundleId));
        }

        private static void validateSha256(string hash)
        {
            if (hash == null || hash.Length != 64 || hash.AsSpan().IndexOfAnyExcept("0123456789abcdef".AsSpan()) >= 0)
                throw new InvalidDataException("Invalid Backbeat SHA-256.");
        }

        private static bool matchesSha256(ReadOnlySpan<byte> data, string expectedHash)
            => CryptographicOperations.FixedTimeEquals(SHA256.HashData(data), Convert.FromHexString(expectedHash));

        private sealed class VerifiedAssetStream : Stream
        {
            private readonly Stream inner;
            private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            private readonly string expectedHash;
            private long bytesRead;
            private bool verified;

            public VerifiedAssetStream(Stream inner, string expectedHash, long expectedSize)
            {
                this.inner = inner;
                this.expectedHash = expectedHash;
                Length = expectedSize;
            }

            public override bool CanRead => inner.CanRead;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length { get; }

            public override long Position { get => bytesRead; set => throw new NotSupportedException(); }
            public override void Flush() => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override int Read(byte[] buffer, int offset, int count)
            {
                int read = inner.Read(buffer, offset, count);

                if (read > 0)
                {
                    hash.AppendData(buffer, offset, read);
                    bytesRead += read;
                }
                else
                    verify();

                return read;
            }

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                int read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

                if (read > 0)
                {
                    hash.AppendData(buffer.Span[..read]);
                    bytesRead += read;
                }
                else
                    verify();

                return read;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    inner.Dispose();
                    hash.Dispose();
                }

                base.Dispose(disposing);
            }

            private void verify()
            {
                if (verified)
                    return;

                verified = true;
                byte[] actual = hash.GetHashAndReset();
                if (bytesRead != Length || !CryptographicOperations.FixedTimeEquals(actual, Convert.FromHexString(expectedHash)))
                    throw new InvalidDataException("Backbeat asset does not match its size/hash metadata.");
            }
        }
    }
}
