// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace osu.Game.Rulesets.BMS.Beatmaps.Persistence
{
    internal sealed record BmsBackbeatBundle(
        string Id,
        string ChartSha256,
        string CombinedAssetsId,
        string FileName,
        string Extension,
        string Description);

    internal sealed record BmsBackbeatDifficultyChart(BmsBackbeatBundle Bundle, string Description);

    internal sealed record BmsBackbeatDifficultyLevel(string Name, IReadOnlyList<BmsBackbeatDifficultyChart> Charts);

    internal sealed record BmsBackbeatDifficultyTableHeader(string Name, string Url);

    internal sealed record BmsBackbeatDifficultyTable(string Name, string Url, IReadOnlyList<BmsBackbeatDifficultyLevel> Levels);

    internal sealed record BmsBackbeatCollectionEntry(BmsBackbeatBundle Bundle, string Description);

    internal sealed record BmsBackbeatCollectionHeader(string Name, string Url);

    internal sealed record BmsBackbeatCollection(string Kind, string Name, string Url, IReadOnlyList<BmsBackbeatCollectionEntry> Entries);

    internal sealed record BmsBackbeatBundlePage(IReadOnlyList<BmsBackbeatBundle> Bundles, int? NextOffset);

    /// <summary>
    /// Read-only view of an installed Backbeat store. The database is an advertised read-only API;
    /// asset files are content-addressed separately under the selected store directory.
    /// </summary>
    internal sealed class BmsBackbeatStoreRepository : IDisposable
    {
        public const long DEFAULT_CHART_CACHE_CAPACITY = 64 * 1024 * 1024;
        public const long MAX_CHART_UNCOMPRESSED_SIZE = 64 * 1024 * 1024;

        private static readonly object sharedRepositoryLock = new object();
        private static string? sharedRepositoryPath;
        private static WeakReference<BmsBackbeatStoreRepository>? sharedRepository;

        private const string database_file_name = "backbeat.db";
        private const string assets_directory_name = ".assets";

        private static readonly HashSet<string> supported_extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bms",
            "bme",
            "bml",
            "pms",
        };

        private readonly string storeDirectory;
        private readonly string databasePath;
        private readonly string connectionString;
        private readonly long chartCacheCapacity;

        private readonly object cacheLock = new object();
        private readonly Dictionary<string, LinkedListNode<(string Sha256, byte[] Data)>> chartCache = new Dictionary<string, LinkedListNode<(string Sha256, byte[] Data)>>(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<(string Sha256, byte[] Data)> chartCacheLru = new LinkedList<(string Sha256, byte[] Data)>();
        private long chartCacheBytes;
        private volatile bool disposed;

        public BmsBackbeatStoreRepository(string storeDirectory, long chartCacheCapacity = DEFAULT_CHART_CACHE_CAPACITY)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(storeDirectory);
            ArgumentOutOfRangeException.ThrowIfNegative(chartCacheCapacity);

            this.storeDirectory = Path.GetFullPath(storeDirectory);
            databasePath = Path.Combine(this.storeDirectory, database_file_name);
            this.chartCacheCapacity = chartCacheCapacity;

            if (!Directory.Exists(this.storeDirectory))
                throw new DirectoryNotFoundException($"Backbeat store directory was not found: {this.storeDirectory}");

            if (!File.Exists(databasePath))
                throw new FileNotFoundException("Backbeat database was not found in the selected store directory.", databasePath);

            var builder = new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadOnly,
                Cache = SqliteCacheMode.Private,
                Pooling = false,
                DefaultTimeout = 5,
            };

            connectionString = builder.ToString();
            validateSchema();
        }

        public static BmsBackbeatStoreRepository GetShared(string storeDirectory)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(storeDirectory);
            string fullPath = Path.GetFullPath(storeDirectory);

            lock (sharedRepositoryLock)
            {
                if (string.Equals(sharedRepositoryPath, fullPath, StringComparison.OrdinalIgnoreCase)
                    && sharedRepository?.TryGetTarget(out BmsBackbeatStoreRepository? existing) == true
                    && existing != null
                    && !existing.disposed)
                {
                    return existing;
                }

                var repository = new BmsBackbeatStoreRepository(fullPath);
                sharedRepositoryPath = fullPath;
                sharedRepository = new WeakReference<BmsBackbeatStoreRepository>(repository);
                return repository;
            }
        }

        public string StoreDirectory => storeDirectory;

        public int CachedChartCount
        {
            get
            {
                lock (cacheLock)
                    return chartCache.Count;
            }
        }

        public long CachedChartBytes
        {
            get
            {
                lock (cacheLock)
                    return chartCacheBytes;
            }
        }

        public long Revision
        {
            get
            {
                using SqliteConnection connection = openConnection();
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "SELECT revision FROM refresh WHERE id = 1 LIMIT 1;";

                object? value = command.ExecuteScalar();

                if (value == null || value is DBNull)
                    throw new InvalidDataException("Backbeat refresh revision row is missing.");

                return Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        public IReadOnlyList<BmsBackbeatBundle> GetInstalledBmsBundles()
        {
            ensureNotDisposed();
            var bundles = new List<BmsBackbeatBundle>();

            using SqliteConnection connection = openConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = @"
SELECT id, chart_sha256, combined_assets_id, filename, extension, description
FROM bundle
ORDER BY filename COLLATE NOCASE, id;";

            using SqliteDataReader reader = command.ExecuteReader();

            while (reader.Read())
            {
                string extension = reader.GetString(4).TrimStart('.');

                if (!supported_extensions.Contains(extension))
                    continue;

                bundles.Add(new BmsBackbeatBundle(
                    reader.GetString(0),
                    normaliseSha256(reader.GetString(1)),
                    reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                    reader.GetString(3),
                    extension,
                    reader.IsDBNull(5) ? string.Empty : reader.GetString(5)));
            }

            return bundles;
        }

        public BmsBackbeatBundlePage GetInstalledBmsBundlePage(int offset, int limit, string? searchText = null)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
            ensureNotDisposed();

            using SqliteConnection connection = openConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = @"
SELECT id, chart_sha256, combined_assets_id, filename, extension, description
FROM bundle
WHERE lower(ltrim(extension, '.')) IN ('bms', 'bme', 'bml', 'pms')
  AND ($search IS NULL OR filename LIKE $search COLLATE NOCASE OR description LIKE $search COLLATE NOCASE)
ORDER BY filename COLLATE NOCASE, id
LIMIT $take OFFSET $offset;";
            command.Parameters.AddWithValue("$search", string.IsNullOrWhiteSpace(searchText) ? DBNull.Value : $"%{searchText.Trim()}%");
            command.Parameters.AddWithValue("$take", limit + 1);
            command.Parameters.AddWithValue("$offset", offset);

            using SqliteDataReader reader = command.ExecuteReader();
            var bundles = new List<BmsBackbeatBundle>(limit + 1);

            while (reader.Read())
            {
                string extension = reader.GetString(4).TrimStart('.');

                if (!supported_extensions.Contains(extension))
                    continue;

                bundles.Add(new BmsBackbeatBundle(
                    reader.GetString(0),
                    normaliseSha256(reader.GetString(1)),
                    reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                    reader.GetString(3),
                    extension,
                    reader.IsDBNull(5) ? string.Empty : reader.GetString(5)));
            }

            int? nextOffset = bundles.Count > limit ? offset + limit : null;

            if (bundles.Count > limit)
                bundles.RemoveAt(bundles.Count - 1);

            return new BmsBackbeatBundlePage(bundles, nextOffset);
        }

        public bool TryGetBundle(string bundleId, out BmsBackbeatBundle bundle)
        {
            ensureNotDisposed();

            using SqliteConnection connection = openConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = @"
SELECT id, chart_sha256, combined_assets_id, filename, extension, description
FROM bundle
WHERE id = $id
LIMIT 1;";
            command.Parameters.AddWithValue("$id", bundleId);

            using SqliteDataReader reader = command.ExecuteReader();

            if (!reader.Read())
            {
                bundle = null!;
                return false;
            }

            string extension = reader.GetString(4).TrimStart('.');

            if (!supported_extensions.Contains(extension))
            {
                bundle = null!;
                return false;
            }

            bundle = new BmsBackbeatBundle(
                reader.GetString(0),
                normaliseSha256(reader.GetString(1)),
                reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                reader.GetString(3),
                extension,
                reader.IsDBNull(5) ? string.Empty : reader.GetString(5));

            return true;
        }

        public bool TryGetBundleForChartId(string chartId, out BmsBackbeatBundle bundle)
        {
            ensureNotDisposed();
            ArgumentException.ThrowIfNullOrWhiteSpace(chartId);

            using SqliteConnection connection = openConnection();
            string? sha256 = null;

            if (chartId.StartsWith("sha256/", StringComparison.OrdinalIgnoreCase))
            {
                sha256 = normaliseSha256(chartId["sha256/".Length..]);
            }
            else
            {
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = @"
SELECT chart_sha256
FROM chart_id
WHERE id = $id
LIMIT 1;";
                command.Parameters.AddWithValue("$id", chartId);
                object? value = command.ExecuteScalar();

                if (value is string chartHash)
                    sha256 = normaliseSha256(chartHash);
            }

            if (sha256 == null)
            {
                bundle = null!;
                return false;
            }

            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT id, chart_sha256, combined_assets_id, filename, extension, description
FROM bundle
WHERE chart_sha256 = $chart_sha256
ORDER BY id COLLATE NOCASE
LIMIT 1;";
                command.Parameters.AddWithValue("$chart_sha256", sha256);
                using SqliteDataReader reader = command.ExecuteReader();

                if (!reader.Read())
                {
                    bundle = null!;
                    return false;
                }

                string extension = reader.GetString(4).TrimStart('.');

                if (!supported_extensions.Contains(extension))
                {
                    bundle = null!;
                    return false;
                }

                bundle = new BmsBackbeatBundle(
                    reader.GetString(0),
                    normaliseSha256(reader.GetString(1)),
                    reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                    reader.GetString(3),
                    extension,
                    reader.IsDBNull(5) ? string.Empty : reader.GetString(5));

                return true;
            }
        }

        public IReadOnlyList<string> GetDifficultyTables()
        {
            ensureNotDisposed();

            using SqliteConnection connection = openConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT url FROM difftable ORDER BY name COLLATE NOCASE, url;";
            using SqliteDataReader reader = command.ExecuteReader();
            var result = new List<string>();

            while (reader.Read())
                result.Add(reader.GetString(0));

            return result;
        }

        public IReadOnlyList<BmsBackbeatDifficultyTableHeader> GetDifficultyTableHeaders()
        {
            ensureNotDisposed();

            using SqliteConnection connection = openConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT name, url FROM difftable ORDER BY name COLLATE NOCASE, url;";
            using SqliteDataReader reader = command.ExecuteReader();
            var result = new List<BmsBackbeatDifficultyTableHeader>();

            while (reader.Read())
                result.Add(new BmsBackbeatDifficultyTableHeader(reader.GetString(0), reader.GetString(1)));

            return result;
        }

        public BmsBackbeatDifficultyTable? GetDifficultyTable(string url)
        {
            ensureNotDisposed();

            using SqliteConnection connection = openConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = @"
SELECT table_row.name,
       level_row.level,
       bundle.id,
       bundle.chart_sha256,
       bundle.combined_assets_id,
       bundle.filename,
       bundle.extension,
       bundle.description,
       chart_row.desc
FROM difftable AS table_row
LEFT JOIN difftable_level AS level_row ON level_row.url = table_row.url
LEFT JOIN difftable_chart AS chart_row ON chart_row.url = level_row.url AND chart_row.level = level_row.level
LEFT JOIN chart_id ON chart_id.id = chart_row.id
LEFT JOIN bundle ON bundle.id = (
    SELECT candidate.id
    FROM bundle AS candidate
    WHERE candidate.chart_sha256 = CASE
        WHEN substr(chart_row.id, 1, 7) = 'sha256/' THEN substr(chart_row.id, 8)
        ELSE chart_id.chart_sha256
    END
      AND lower(ltrim(candidate.extension, '.')) IN ('bms', 'bme', 'bml', 'pms')
    ORDER BY candidate.id COLLATE NOCASE
    LIMIT 1
)
WHERE table_row.url = $url
ORDER BY level_row.level_order, chart_row.chart_order;";
            command.Parameters.AddWithValue("$url", url);
            using SqliteDataReader reader = command.ExecuteReader();
            string? name = null;
            var levels = new List<BmsBackbeatDifficultyLevel>();
            string? currentLevel = null;
            List<BmsBackbeatDifficultyChart>? currentCharts = null;

            while (reader.Read())
            {
                name ??= reader.GetString(0);
                string? level = reader.IsDBNull(1) ? null : reader.GetString(1);

                if (level != null && !string.Equals(level, currentLevel, StringComparison.Ordinal))
                {
                    if (currentLevel != null && currentCharts != null)
                        levels.Add(new BmsBackbeatDifficultyLevel(currentLevel, currentCharts));

                    currentLevel = level;
                    currentCharts = new List<BmsBackbeatDifficultyChart>();
                }

                if (level == null || reader.IsDBNull(2) || currentCharts == null)
                    continue;

                string extension = reader.GetString(6).TrimStart('.');

                if (!supported_extensions.Contains(extension))
                    continue;

                var bundle = new BmsBackbeatBundle(
                    reader.GetString(2),
                    normaliseSha256(reader.GetString(3)),
                    reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                    reader.GetString(5),
                    extension,
                    reader.IsDBNull(7) ? string.Empty : reader.GetString(7));
                currentCharts.Add(new BmsBackbeatDifficultyChart(bundle, reader.IsDBNull(8) ? string.Empty : reader.GetString(8)));
            }

            if (currentLevel != null && currentCharts != null)
                levels.Add(new BmsBackbeatDifficultyLevel(currentLevel, currentCharts));

            return name == null ? null : new BmsBackbeatDifficultyTable(name, url, levels);
        }

        public IReadOnlyList<string> GetPackUrls()
        {
            ensureNotDisposed();
            return getCollectionUrls("pack");
        }

        public BmsBackbeatCollection? GetPack(string url)
        {
            ensureNotDisposed();
            return getBundleCollection("pack", "pack_entry", url, "bundle_id", chartIds: false);
        }

        public IReadOnlyList<string> GetCourseUrls()
        {
            ensureNotDisposed();
            return getCollectionUrls("course");
        }

        public IReadOnlyList<BmsBackbeatCollectionHeader> GetPackHeaders()
        {
            ensureNotDisposed();
            return getCollectionHeaders("pack");
        }

        public IReadOnlyList<BmsBackbeatCollectionHeader> GetCourseHeaders()
        {
            ensureNotDisposed();
            return getCollectionHeaders("course");
        }

        public BmsBackbeatCollection? GetCourse(string url)
        {
            ensureNotDisposed();
            return getBundleCollection("course", "course_chart", url, "id", chartIds: true);
        }

        public Stream OpenChart(string bundleId)
        {
            ensureNotDisposed();

            if (!TryGetBundle(bundleId, out BmsBackbeatBundle bundle))
                throw new FileNotFoundException($"Backbeat bundle '{bundleId}' is not installed.");

            byte[] data = getChartData(bundle.ChartSha256);
            return new MemoryStream(data, 0, data.Length, writable: false, publiclyVisible: false);
        }

        public string GetChartMd5(string bundleId)
        {
            ensureNotDisposed();

            if (!TryGetBundle(bundleId, out BmsBackbeatBundle bundle))
                throw new FileNotFoundException($"Backbeat bundle '{bundleId}' is not installed.");

            return Convert.ToHexString(MD5.HashData(getChartData(bundle.ChartSha256))).ToLowerInvariant();
        }

        public IReadOnlyList<string> GetAssetPaths(string bundleId)
        {
            ensureNotDisposed();

            if (!TryGetBundle(bundleId, out BmsBackbeatBundle bundle) || string.IsNullOrEmpty(bundle.CombinedAssetsId))
                return Array.Empty<string>();

            using SqliteConnection connection = openConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = @"
SELECT path
FROM asset_map
WHERE combined_assets_id = $combined_assets_id
ORDER BY path COLLATE NOCASE;";
            command.Parameters.AddWithValue("$combined_assets_id", bundle.CombinedAssetsId);

            using SqliteDataReader reader = command.ExecuteReader();
            var result = new List<string>();

            while (reader.Read())
                result.Add(reader.GetString(0));

            return result;
        }

        public Stream? TryOpenAsset(string bundleId, string relativePath)
        {
            ensureNotDisposed();
            ArgumentNullException.ThrowIfNull(relativePath);

            if (!TryGetBundle(bundleId, out BmsBackbeatBundle bundle) || string.IsNullOrEmpty(bundle.CombinedAssetsId))
                return null;

            string normalisedPath = normaliseAssetPath(relativePath);

            using SqliteConnection connection = openConnection();
            string? assetSha256;

            using (SqliteCommand lookup = connection.CreateCommand())
            {
                lookup.CommandText = @"
SELECT sha256
FROM asset_map
WHERE combined_assets_id = $combined_assets_id
  AND path = $path COLLATE NOCASE
LIMIT 1;";
                lookup.Parameters.AddWithValue("$combined_assets_id", bundle.CombinedAssetsId);
                lookup.Parameters.AddWithValue("$path", normalisedPath);
                assetSha256 = lookup.ExecuteScalar() as string;
            }

            if (assetSha256 == null)
                return null;

            assetSha256 = normaliseSha256(assetSha256);
            string assetPath = getAssetPath(assetSha256);

            try
            {
                if (File.Exists(assetPath))
                    return new FileStream(assetPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            catch (FileNotFoundException)
            {
                // Backbeat may prune the asset between the existence check and open.
            }
            catch (DirectoryNotFoundException)
            {
                // Treat a disappearing asset directory the same as a missing asset.
            }

            using SqliteCommand inline = connection.CreateCommand();
            inline.CommandText = @"
SELECT inline_data
FROM downloaded_asset
WHERE sha256 = $sha256
  AND inline_data IS NOT NULL
LIMIT 1;";
            inline.Parameters.AddWithValue("$sha256", assetSha256);

            object? data = inline.ExecuteScalar();

            return data is byte[] bytes
                ? new MemoryStream(bytes, 0, bytes.Length, writable: false, publiclyVisible: false)
                : null;
        }

        public void Dispose()
        {
            lock (cacheLock)
            {
                if (disposed)
                    return;

                disposed = true;
                chartCache.Clear();
                chartCacheLru.Clear();
                chartCacheBytes = 0;
            }
        }

        private byte[] getChartData(string sha256)
        {
            lock (cacheLock)
            {
                ensureNotDisposed();

                if (chartCache.TryGetValue(sha256, out LinkedListNode<(string Sha256, byte[] Data)>? cached))
                {
                    chartCacheLru.Remove(cached);
                    chartCacheLru.AddFirst(cached);
                    return cached.Value.Data;
                }
            }

            byte[] compressedData;
            long declaredSize;

            using (SqliteConnection connection = openConnection())
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT gzip_data, uncompressed_size
FROM chart_data
WHERE sha256 = $sha256
LIMIT 1;";
                command.Parameters.AddWithValue("$sha256", sha256);

                using SqliteDataReader reader = command.ExecuteReader();

                if (!reader.Read())
                    throw new FileNotFoundException($"Backbeat chart data '{sha256}' is not installed.");

                compressedData = reader.GetFieldValue<byte[]>(0);
                declaredSize = reader.GetInt64(1);
            }

            byte[] data = decompressChart(compressedData, declaredSize);

            if (data.LongLength > chartCacheCapacity)
                return data;

            lock (cacheLock)
            {
                ensureNotDisposed();

                if (chartCache.TryGetValue(sha256, out LinkedListNode<(string Sha256, byte[] Data)>? existing))
                {
                    chartCacheLru.Remove(existing);
                    chartCacheLru.AddFirst(existing);
                    return existing.Value.Data;
                }

                LinkedListNode<(string Sha256, byte[] Data)> node = chartCacheLru.AddFirst((sha256, data));
                chartCache.Add(sha256, node);
                chartCacheBytes += data.LongLength;
                trimChartCache();
            }

            return data;
        }

        private void trimChartCache()
        {
            while (chartCacheBytes > chartCacheCapacity && chartCacheLru.Last is { } last)
            {
                chartCacheLru.RemoveLast();
                chartCache.Remove(last.Value.Sha256);
                chartCacheBytes -= last.Value.Data.LongLength;
            }
        }

        private void validateSchema()
        {
            using SqliteConnection connection = openConnection();
            var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table';";
                using SqliteDataReader reader = command.ExecuteReader();

                while (reader.Read())
                    tables.Add(reader.GetString(0));
            }

            var required = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["bundle"] = new[] { "id", "chart_sha256", "combined_assets_id", "filename", "extension", "description" },
                ["chart_data"] = new[] { "sha256", "gzip_data", "uncompressed_size" },
                ["asset_map"] = new[] { "combined_assets_id", "path", "sha256" },
                ["downloaded_asset"] = new[] { "sha256", "inline_data" },
                ["refresh"] = new[] { "id", "revision" },
            };

            foreach ((string table, string[] columns) in required)
            {
                if (!tables.Contains(table))
                    throw new InvalidDataException($"Backbeat database is missing required table '{table}'.");

                var availableColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = $"PRAGMA table_info({table});";
                using SqliteDataReader reader = command.ExecuteReader();

                while (reader.Read())
                    availableColumns.Add(reader.GetString(1));

                string? missing = columns.FirstOrDefault(column => !availableColumns.Contains(column));

                if (missing != null)
                    throw new InvalidDataException($"Backbeat table '{table}' is missing required column '{missing}'.");
            }
        }

        private SqliteConnection openConnection()
        {
            ensureNotDisposed();
            var connection = new SqliteConnection(connectionString);
            connection.Open();
            return connection;
        }

        private void ensureNotDisposed()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
        }

        private string getAssetPath(string sha256)
        {
            string assetRoot = Path.Combine(storeDirectory, assets_directory_name);
            return Path.Combine(assetRoot, sha256[..2], sha256.Substring(2, 2), sha256[4..]);
        }

        private static byte[] decompressChart(byte[] compressedData, long declaredSize)
        {
            if (declaredSize < 0 || declaredSize > MAX_CHART_UNCOMPRESSED_SIZE)
                throw new InvalidDataException($"Backbeat chart payload size {declaredSize} is outside the supported range.");

            using var source = new MemoryStream(compressedData, writable: false);
            using var gzip = new GZipStream(source, CompressionMode.Decompress);
            using var destination = new MemoryStream((int)declaredSize);
            byte[] buffer = new byte[81920];
            int bytesRead;

            while ((bytesRead = gzip.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (destination.Length + bytesRead > declaredSize)
                    throw new InvalidDataException($"Backbeat chart payload exceeded its declared size of {declaredSize} bytes.");

                destination.Write(buffer, 0, bytesRead);
            }

            if (destination.Length != declaredSize)
                throw new InvalidDataException($"Backbeat chart payload size mismatch. Expected {declaredSize} bytes but read {destination.Length}.");

            return destination.GetBuffer();
        }

        private static string normaliseSha256(string sha256)
        {
            string normalised = sha256.Trim().ToLowerInvariant();

            if (normalised.Length != 64 || normalised.Any(static c => !Uri.IsHexDigit(c)))
                throw new InvalidDataException($"Backbeat contains an invalid SHA-256 value: '{sha256}'.");

            return normalised;
        }

        private static string normaliseAssetPath(string relativePath)
        {
            string normalised = relativePath.Trim().Replace('\\', '/');

            while (normalised.StartsWith("./", StringComparison.Ordinal))
                normalised = normalised[2..];

            return normalised;
        }

        private IReadOnlyList<string> getCollectionUrls(string table)
        {
            if (table is not ("pack" or "course"))
                throw new ArgumentOutOfRangeException(nameof(table));

            using SqliteConnection connection = openConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = $"SELECT url FROM {table} ORDER BY name COLLATE NOCASE, url;";
            using SqliteDataReader reader = command.ExecuteReader();
            var result = new List<string>();

            while (reader.Read())
                result.Add(reader.GetString(0));

            return result;
        }

        private IReadOnlyList<BmsBackbeatCollectionHeader> getCollectionHeaders(string table)
        {
            if (table is not ("pack" or "course"))
                throw new ArgumentOutOfRangeException(nameof(table));

            using SqliteConnection connection = openConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = $"SELECT name, url FROM {table} ORDER BY name COLLATE NOCASE, url;";
            using SqliteDataReader reader = command.ExecuteReader();
            var result = new List<BmsBackbeatCollectionHeader>();

            while (reader.Read())
                result.Add(new BmsBackbeatCollectionHeader(reader.GetString(0), reader.GetString(1)));

            return result;
        }

        private BmsBackbeatCollection? getBundleCollection(string collectionTable, string entryTable, string url, string bundleIdColumn, bool chartIds)
        {
            if (collectionTable is not ("pack" or "course"))
                throw new ArgumentOutOfRangeException(nameof(collectionTable));

            using SqliteConnection connection = openConnection();
            string? name;

            using (SqliteCommand header = connection.CreateCommand())
            {
                header.CommandText = $"SELECT name FROM {collectionTable} WHERE url = $url LIMIT 1;";
                header.Parameters.AddWithValue("$url", url);
                name = header.ExecuteScalar() as string;
            }

            if (name == null)
                return null;

            var rowEntries = new List<(long Order, string Id, string Description)>();

            using (SqliteCommand entries = connection.CreateCommand())
            {
                entries.CommandText = $@"
SELECT entry, {bundleIdColumn}, desc
FROM {entryTable}
WHERE url = $url
ORDER BY entry;";
                entries.Parameters.AddWithValue("$url", url);
                using SqliteDataReader reader = entries.ExecuteReader();

                while (reader.Read())
                    rowEntries.Add((reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? string.Empty : reader.GetString(2)));
            }

            var resolved = new List<BmsBackbeatCollectionEntry>();

            foreach ((long _, string id, string description) in rowEntries)
            {
                BmsBackbeatBundle? bundle = null;

                if (chartIds)
                {
                    if (TryGetBundleForChartId(id, out BmsBackbeatBundle byChartId))
                        bundle = byChartId;
                }
                else if (TryGetBundle(id, out BmsBackbeatBundle byBundleId))
                {
                    bundle = byBundleId;
                }

                if (bundle != null)
                    resolved.Add(new BmsBackbeatCollectionEntry(bundle, description));
            }

            return new BmsBackbeatCollection(collectionTable, name, url, resolved);
        }
    }
}
