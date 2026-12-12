// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;

namespace osu.Game.Rulesets.BMS.Tests.Backbeat
{
    [TestFixture]
    public class BmsBackbeatStoreRepositoryTest
    {
        [Test]
        public void TestReadOnlyStoreReadChartBundlesAndRevisionInWalMode()
        {
            string storeDirectory = createStore(out string databasePath);

            try
            {
                using var writer = new SqliteConnection($"Data Source={databasePath};Mode=ReadWrite;Cache=Private");
                writer.Open();

                using (var pragma = writer.CreateCommand())
                {
                    pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0;";
                    pragma.ExecuteNonQuery();
                }

                insertChart(writer, "bundle-bms", "ab" + new string('1', 62), "set-a", "song/chart.bms", "bms", "Bundle description", "TITLE=Chart");
                insertChart(writer, "bundle-osu", "cd" + new string('2', 62), "set-b", "song/chart.osu", "osu", "Not BMS", "osu data");

                using (var command = writer.CreateCommand())
                {
                    command.CommandText = "INSERT INTO refresh (id, revision) VALUES (1, 42);";
                    command.ExecuteNonQuery();
                }

                using var repository = new BmsBackbeatStoreRepository(storeDirectory);
                IReadOnlyList<BmsBackbeatBundle> bundles = repository.GetInstalledBmsBundles();
                BmsBackbeatBundle bundle = bundles.Single();

                using Stream chartStream = repository.OpenChart(bundle.Id);
                using var chartReader = new StreamReader(chartStream, Encoding.UTF8);
                string chartData = chartReader.ReadToEnd();

                Assert.Multiple(() =>
                {
                    Assert.That(repository.Revision, Is.EqualTo(42));
                    Assert.That(bundle.Id, Is.EqualTo("bundle-bms"));
                    Assert.That(bundle.ChartSha256, Is.EqualTo("ab" + new string('1', 62)));
                    Assert.That(bundle.CombinedAssetsId, Is.EqualTo("set-a"));
                    Assert.That(bundle.FileName, Is.EqualTo("song/chart.bms"));
                    Assert.That(bundle.Extension, Is.EqualTo("bms"));
                    Assert.That(bundle.Description, Is.EqualTo("Bundle description"));
                    Assert.That(chartData, Is.EqualTo("TITLE=Chart"));
                    Assert.That(repository.CachedChartCount, Is.EqualTo(1));
                    Assert.That(repository.CachedChartBytes, Is.EqualTo(Encoding.UTF8.GetByteCount("TITLE=Chart")));
                });

                var readOnlyBuilder = new SqliteConnectionStringBuilder
                {
                    DataSource = databasePath,
                    Mode = SqliteOpenMode.ReadOnly,
                    Cache = SqliteCacheMode.Private,
                    Pooling = false,
                };

                using var readOnlyConnection = new SqliteConnection(readOnlyBuilder.ToString());
                readOnlyConnection.Open();

                using var writeAttempt = readOnlyConnection.CreateCommand();
                writeAttempt.CommandText = "UPDATE refresh SET revision = 43 WHERE id = 1;";
                Assert.Throws<SqliteException>(() => writeAttempt.ExecuteNonQuery());
            }
            finally
            {
                cleanup(storeDirectory);
            }
        }

        [Test]
        public void TestBackbeatWorkingBeatmapDecodesCachedStreamLikeFileSource()
        {
            const string chartText = """
                                     #TITLE Stream Song
                                     #ARTIST Test Artist
                                     #BPM 150
                                     #WAV01 kick.wav
                                     #00111:0100
                                     #00109:0100
                                     """;

            string storeDirectory = createStore(out string databasePath);
            string chartPath = Path.Combine(Path.GetTempPath(), $"bms-backbeat-stream-{Guid.NewGuid():N}.bms");
            File.WriteAllText(chartPath, chartText, Encoding.UTF8);

            try
            {
                using (var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadWrite"))
                {
                    connection.Open();
                    insertChart(connection, "bundle-stream", hash(chartText), "assets", "chart.bms", "bms", "Stream Song", chartText);
                }

                using var repository = new BmsBackbeatStoreRepository(storeDirectory);
                var source = BmsChartSourceReference.ForBackbeatBundle("bundle-stream", hash(chartText), "chart.bms");
                var backbeatWorking = new BMSWorkingBeatmap(source, repository, null!);
                var fileWorking = new BMSWorkingBeatmap(chartPath, null!);
                BMSBeatmap backbeatBeatmap = (BMSBeatmap)backbeatWorking.Beatmap;
                BMSBeatmap fileBeatmap = (BMSBeatmap)fileWorking.Beatmap;

                Assert.Multiple(() =>
                {
                    Assert.That(backbeatBeatmap.BeatmapInfo.Metadata.Title, Is.EqualTo(fileBeatmap.BeatmapInfo.Metadata.Title));
                    Assert.That(backbeatBeatmap.BeatmapInfo.Metadata.Artist, Is.EqualTo(fileBeatmap.BeatmapInfo.Metadata.Artist));
                    Assert.That(backbeatBeatmap.HitObjects.Select(hitObject => hitObject.StartTime),
                        Is.EqualTo(fileBeatmap.HitObjects.Select(hitObject => hitObject.StartTime)));
                    Assert.That(backbeatBeatmap.HitObjects, Is.Not.Empty);
                    Assert.That(source.BeatmapId, Is.EqualTo(BmsChartSourceReference.CreateBackbeatBeatmapId("bundle-stream")));
                });
            }
            finally
            {
                File.Delete(chartPath);
                cleanup(storeDirectory);
            }
        }

        [Test]
        public void TestOpenAssetFromFanoutFileInlineDataAndMissingPath()
        {
            string storeDirectory = createStore(out string databasePath);
            const string external_asset = "large audio payload";
            const string inline_asset = "small image payload";
            string externalHash = hash(external_asset);
            string inlineHash = hash(inline_asset);
            string assetFilePath = getAssetPath(storeDirectory, externalHash);
            Directory.CreateDirectory(Path.GetDirectoryName(assetFilePath)!);
            File.WriteAllText(assetFilePath, external_asset, Encoding.UTF8);

            try
            {
                using (var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadWrite"))
                {
                    connection.Open();

                    insertBundle(connection, "bundle-assets", "ef" + new string('3', 62), "assets-set", "chart.bms", "bms", "Assets");

                    using var command = connection.CreateCommand();
                    command.CommandText = @"
INSERT INTO asset_map (combined_assets_id, path, sha256) VALUES
    ('assets-set', 'audio/kick.wav', $external_hash),
    ('assets-set', 'stage.png', $inline_hash);
INSERT INTO downloaded_asset (sha256, inline_data) VALUES ($inline_hash, $inline_data);";
                    command.Parameters.AddWithValue("$external_hash", externalHash);
                    command.Parameters.AddWithValue("$inline_hash", inlineHash);
                    command.Parameters.AddWithValue("$inline_data", Encoding.UTF8.GetBytes(inline_asset));
                    command.ExecuteNonQuery();
                }

                using var repository = new BmsBackbeatStoreRepository(storeDirectory);
                using Stream? large = repository.TryOpenAsset("bundle-assets", @"audio\kick.wav");
                using Stream? small = repository.TryOpenAsset("bundle-assets", "stage.png");
                var resourceStore = new BmsBackbeatResourceStore(repository, "bundle-assets");
                using Stream? resolvedThroughResourceStore = resourceStore.GetStream("kick.wav");

                Assert.That(large, Is.Not.Null);
                Assert.That(small, Is.Not.Null);
                Assert.That(resolvedThroughResourceStore, Is.Not.Null);
                Assert.That(readAll(large!), Is.EqualTo(external_asset));
                Assert.That(readAll(small!), Is.EqualTo(inline_asset));
                Assert.That(readAll(resolvedThroughResourceStore!), Is.EqualTo(external_asset));
                Assert.That(repository.TryOpenAsset("bundle-assets", "missing.wav"), Is.Null);
            }
            finally
            {
                cleanup(storeDirectory);
            }
        }

        [Test]
        public void TestChartCacheIsBoundedAndEvictsLeastRecentlyUsed()
        {
            string storeDirectory = createStore(out string databasePath);
            const string chart_a = "first";
            const string chart_b = "second";
            string shaA = "01" + new string('4', 62);
            string shaB = "02" + new string('5', 62);

            try
            {
                using (var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadWrite"))
                {
                    connection.Open();
                    insertChart(connection, "bundle-a", shaA, "set-a", "a.bms", "bms", "A", chart_a);
                    insertChart(connection, "bundle-b", shaB, "set-b", "b.bms", "bms", "B", chart_b);
                }

                using var repository = new BmsBackbeatStoreRepository(storeDirectory, chartCacheCapacity: 8);

                using (repository.OpenChart("bundle-a"))
                {
                }

                using (repository.OpenChart("bundle-b"))
                {
                }

                Assert.That(repository.CachedChartCount, Is.EqualTo(1));
                Assert.That(repository.CachedChartBytes, Is.EqualTo(Encoding.UTF8.GetByteCount(chart_b)));

                using Stream firstAgain = repository.OpenChart("bundle-a");
                Assert.That(readAll(firstAgain), Is.EqualTo(chart_a));
                Assert.That(repository.CachedChartBytes, Is.LessThanOrEqualTo(8));
            }
            finally
            {
                cleanup(storeDirectory);
            }
        }

        [Test]
        public void TestRejectsOversizedOrMismatchedChartPayloads()
        {
            string storeDirectory = createStore(out string databasePath);
            const string chart_text = "chart-payload";
            string mismatchSha = "31" + new string('6', 62);
            string oversizedSha = "32" + new string('7', 62);

            try
            {
                using (var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadWrite"))
                {
                    connection.Open();
                    insertChart(connection, "bundle-mismatch", mismatchSha, "set-a", "mismatch.bms", "bms", "Mismatch", chart_text);
                    insertChart(connection, "bundle-oversized", oversizedSha, "set-b", "oversized.bms", "bms", "Oversized", chart_text);

                    using var command = connection.CreateCommand();
                    command.CommandText = @"
UPDATE chart_data
SET uncompressed_size = CASE
    WHEN sha256 = $mismatch_sha THEN $mismatch_size
    ELSE $oversized_size
END
WHERE sha256 IN ($mismatch_sha, $oversized_sha);";
                    command.Parameters.AddWithValue("$mismatch_sha", mismatchSha);
                    command.Parameters.AddWithValue("$oversized_sha", oversizedSha);
                    command.Parameters.AddWithValue("$mismatch_size", Encoding.UTF8.GetByteCount(chart_text) - 1);
                    command.Parameters.AddWithValue("$oversized_size", BmsBackbeatStoreRepository.MAX_CHART_UNCOMPRESSED_SIZE + 1);
                    command.ExecuteNonQuery();
                }

                using var repository = new BmsBackbeatStoreRepository(storeDirectory);

                Assert.Throws<InvalidDataException>(() => repository.OpenChart("bundle-mismatch"));
                Assert.Throws<InvalidDataException>(() => repository.OpenChart("bundle-oversized"));
                Assert.That(repository.CachedChartCount, Is.Zero);
            }
            finally
            {
                cleanup(storeDirectory);
            }
        }

        [Test]
        public void TestSharedRepositoryReusesOnlyMostRecentStore()
        {
            string firstStore = createStore(out _);
            string secondStore = createStore(out _);
            BmsBackbeatStoreRepository? first = null;
            BmsBackbeatStoreRepository? second = null;
            BmsBackbeatStoreRepository? firstAgain = null;

            try
            {
                first = BmsBackbeatStoreRepository.GetShared(firstStore);
                BmsBackbeatStoreRepository sameFirst = BmsBackbeatStoreRepository.GetShared(firstStore);
                second = BmsBackbeatStoreRepository.GetShared(secondStore);
                firstAgain = BmsBackbeatStoreRepository.GetShared(firstStore);

                Assert.Multiple(() =>
                {
                    Assert.That(sameFirst, Is.SameAs(first));
                    Assert.That(second, Is.Not.SameAs(first));
                    Assert.That(firstAgain, Is.Not.SameAs(first));
                });
            }
            finally
            {
                first?.Dispose();
                second?.Dispose();
                firstAgain?.Dispose();
                cleanup(firstStore);
                cleanup(secondStore);
            }
        }

        [Test]
        public void TestBundleIdentitySeparatesSameContentFromDifferentAssetBundles()
        {
            const string chartSha256 = "12" + "345678901234567890123456789012345678901234567890123456789012";

            BmsChartSourceReference first = BmsChartSourceReference.ForBackbeatBundle("bundle-one", chartSha256, "chart.bms");
            BmsChartSourceReference second = BmsChartSourceReference.ForBackbeatBundle("bundle-two", chartSha256, "chart.bms");
            BmsChartSourceReference firstAgain = BmsChartSourceReference.ForBackbeatBundle("bundle-one", chartSha256, "renamed.bms");

            Assert.Multiple(() =>
            {
                Assert.That(first.BeatmapId, Is.EqualTo(firstAgain.BeatmapId));
                Assert.That(first.ScoreHash, Is.EqualTo(firstAgain.ScoreHash));
                Assert.That(first.BeatmapId, Is.Not.EqualTo(second.BeatmapId));
                Assert.That(first.ScoreHash, Is.Not.EqualTo(second.ScoreHash));
                Assert.That(first.ChartSha256, Is.EqualTo(second.ChartSha256));
            });
        }

        [Test]
        public void TestDifficultyTablePackAndCourseResolveInstalledBundles()
        {
            string chartSha256 = "23" + new string('4', 62);
            const string chartMd5 = "0123456789abcdef0123456789abcdef";
            string storeDirectory = createStore(out string databasePath);

            try
            {
                using (var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadWrite"))
                {
                    connection.Open();
                    insertBundle(connection, "bundle-a", chartSha256, "assets-a", "a.bms", "bms", "Chart A");
                    insertBundle(connection, "bundle-b", chartSha256, "assets-b", "b.bms", "bms", "Chart B");

                    using var command = connection.CreateCommand();
                    command.CommandText = @"
INSERT INTO chart_id (id, chart_sha256) VALUES ($md5_id, $sha);
INSERT INTO difftable (url, name) VALUES ('table-url', 'Table');
INSERT INTO difftable_level (url, level, level_order) VALUES ('table-url', 'Insane', 0);
INSERT INTO difftable_chart (url, level, chart_order, id, desc) VALUES ('table-url', 'Insane', 0, $sha_id, 'Table entry');
INSERT INTO pack (url, name) VALUES ('pack-url', 'Pack');
INSERT INTO pack_entry (url, entry, bundle_id, desc) VALUES ('pack-url', 0, 'bundle-b', 'Pack entry');
INSERT INTO course (url, name) VALUES ('course-url', 'Course');
INSERT INTO course_chart (url, entry, id, desc) VALUES ('course-url', 0, $md5_id, 'Course entry');";
                    command.Parameters.AddWithValue("$md5_id", $"md5/{chartMd5}");
                    command.Parameters.AddWithValue("$sha_id", $"sha256/{chartSha256}");
                    command.Parameters.AddWithValue("$sha", chartSha256);
                    command.ExecuteNonQuery();
                }

                using var repository = new BmsBackbeatStoreRepository(storeDirectory);
                BmsBackbeatDifficultyTable table = repository.GetDifficultyTable("table-url")!;
                BmsBackbeatCollection pack = repository.GetPack("pack-url")!;
                BmsBackbeatCollection course = repository.GetCourse("course-url")!;

                Assert.Multiple(() =>
                {
                    Assert.That(repository.GetDifficultyTables(), Is.EqualTo(new[] { "table-url" }));
                    Assert.That(table.Name, Is.EqualTo("Table"));
                    Assert.That(table.Levels.Single().Name, Is.EqualTo("Insane"));
                    Assert.That(table.Levels.Single().Charts.Single().Description, Is.EqualTo("Table entry"));
                    Assert.That(table.Levels.Single().Charts.Single().Bundle.Id, Is.EqualTo("bundle-a"));
                    Assert.That(pack.Entries.Single().Bundle.Id, Is.EqualTo("bundle-b"));
                    Assert.That(pack.Entries.Single().Description, Is.EqualTo("Pack entry"));
                    Assert.That(course.Entries.Single().Bundle.Id, Is.EqualTo("bundle-a"));
                    Assert.That(course.Entries.Single().Description, Is.EqualTo("Course entry"));
                });
            }
            finally
            {
                cleanup(storeDirectory);
            }
        }

        [Test]
        public void TestMissingAndUnsupportedStoresFailClearly()
        {
            string root = Path.Combine(Path.GetTempPath(), $"bms-backbeat-store-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);

            try
            {
                Assert.Throws<DirectoryNotFoundException>(() => new BmsBackbeatStoreRepository(Path.Combine(root, "missing")));
                Assert.Throws<FileNotFoundException>(() => new BmsBackbeatStoreRepository(root));

                string databasePath = Path.Combine(root, "backbeat.db");

                using (var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadWriteCreate"))
                {
                    connection.Open();
                    using var command = connection.CreateCommand();
                    command.CommandText = "CREATE TABLE unrelated (id INTEGER PRIMARY KEY);";
                    command.ExecuteNonQuery();
                }

                Assert.Throws<InvalidDataException>(() => new BmsBackbeatStoreRepository(root));
            }
            finally
            {
                cleanup(root);
            }
        }

        private static string createStore(out string databasePath)
        {
            string directory = Path.Combine(Path.GetTempPath(), $"bms-backbeat-store-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            databasePath = Path.Combine(directory, "backbeat.db");

            using var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadWriteCreate");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
CREATE TABLE bundle (
    id TEXT PRIMARY KEY,
    chart_sha256 TEXT NOT NULL,
    combined_assets_id TEXT,
    filename TEXT NOT NULL,
    extension TEXT NOT NULL,
    description TEXT NOT NULL
);
CREATE TABLE chart_data (
    sha256 TEXT PRIMARY KEY,
    gzip_data BLOB NOT NULL,
    uncompressed_size INTEGER NOT NULL
);
CREATE TABLE asset_map (
    combined_assets_id TEXT NOT NULL,
    path TEXT NOT NULL,
    sha256 TEXT NOT NULL
);
CREATE TABLE downloaded_asset (
    sha256 TEXT PRIMARY KEY,
    inline_data BLOB
);
CREATE TABLE chart_id (
    id TEXT PRIMARY KEY,
    chart_sha256 TEXT NOT NULL
);
CREATE TABLE difftable (
    url TEXT PRIMARY KEY,
    name TEXT NOT NULL
);
CREATE TABLE difftable_level (
    url TEXT NOT NULL,
    level TEXT NOT NULL,
    level_order INTEGER NOT NULL
);
CREATE TABLE difftable_chart (
    url TEXT NOT NULL,
    level TEXT NOT NULL,
    chart_order INTEGER NOT NULL,
    id TEXT NOT NULL,
    desc TEXT NOT NULL
);
CREATE TABLE pack (
    url TEXT PRIMARY KEY,
    name TEXT NOT NULL
);
CREATE TABLE pack_entry (
    url TEXT NOT NULL,
    entry INTEGER NOT NULL,
    bundle_id TEXT NOT NULL,
    desc TEXT NOT NULL
);
CREATE TABLE course (
    url TEXT PRIMARY KEY,
    name TEXT NOT NULL
);
CREATE TABLE course_chart (
    url TEXT NOT NULL,
    entry INTEGER NOT NULL,
    id TEXT NOT NULL,
    desc TEXT NOT NULL
);
CREATE TABLE refresh (
    id INTEGER PRIMARY KEY,
    revision INTEGER NOT NULL
);";
            command.ExecuteNonQuery();

            return directory;
        }

        private static void insertChart(SqliteConnection connection, string bundleId, string sha256, string assetsId, string filename, string extension, string description, string chartText)
        {
            insertBundle(connection, bundleId, sha256, assetsId, filename, extension, description);

            using var command = connection.CreateCommand();
            command.CommandText = @"
INSERT INTO chart_data (sha256, gzip_data, uncompressed_size)
VALUES ($sha256, $gzip_data, $uncompressed_size);";
            command.Parameters.AddWithValue("$sha256", sha256);
            command.Parameters.AddWithValue("$gzip_data", gzip(Encoding.UTF8.GetBytes(chartText)));
            command.Parameters.AddWithValue("$uncompressed_size", Encoding.UTF8.GetByteCount(chartText));
            command.ExecuteNonQuery();
        }

        private static void insertBundle(SqliteConnection connection, string bundleId, string sha256, string assetsId, string filename, string extension, string description)
        {
            using var command = connection.CreateCommand();
            command.CommandText = @"
INSERT INTO bundle (id, chart_sha256, combined_assets_id, filename, extension, description)
VALUES ($id, $sha256, $assets_id, $filename, $extension, $description);";
            command.Parameters.AddWithValue("$id", bundleId);
            command.Parameters.AddWithValue("$sha256", sha256);
            command.Parameters.AddWithValue("$assets_id", assetsId);
            command.Parameters.AddWithValue("$filename", filename);
            command.Parameters.AddWithValue("$extension", extension);
            command.Parameters.AddWithValue("$description", description);
            command.ExecuteNonQuery();
        }

        private static byte[] gzip(byte[] data)
        {
            using var output = new MemoryStream();

            using (var gzipStream = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
                gzipStream.Write(data);

            return output.ToArray();
        }

        private static string readAll(Stream stream)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
            return reader.ReadToEnd();
        }

        private static string hash(string data)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data))).ToLowerInvariant();

        private static string getAssetPath(string storeDirectory, string sha256)
            => Path.Combine(storeDirectory, ".assets", sha256[..2], sha256.Substring(2, 2), sha256[4..]);

        private static void cleanup(string directory)
        {
            SqliteConnection.ClearAllPools();

            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }
}
