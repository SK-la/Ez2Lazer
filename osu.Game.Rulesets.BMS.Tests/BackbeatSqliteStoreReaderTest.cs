// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BackbeatSqliteStoreReaderTest
    {
        private const string bundle_id = "b-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private string root = null!;
        private string databasePath = null!;
        private byte[] chartBytes = null!;
        private byte[] inlineAsset = null!;
        private byte[] fileAsset = null!;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "backbeat-reader-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            databasePath = Path.Combine(root, "backbeat.db");
            chartBytes = Encoding.UTF8.GetBytes("#TITLE Read-only chart\n#WAV01 inline.wav\n#WAV02 file.wav\n#00111:01\n");
            inlineAsset = new byte[] { 1, 3, 3, 7 };
            fileAsset = new byte[] { 2, 4, 6, 8, 10 };
            createFixtureDatabase();
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                Directory.Delete(root, true);
            }
            catch
            {
                // Temp fixture cleanup is best effort on Windows.
            }
        }

        [Test]
        public void TestReadsBundlesChartsAssetsAndCollectionsWithoutChangingStore()
        {
            string before = hashDatabaseAndAssets();

            using (var reader = new BackbeatSqliteStoreReader(databasePath))
            {
                IReadOnlyList<BackbeatBundleEntry> bundles = reader.EnumerateBmsBundles();
                Assert.That(bundles.Select(entry => entry.BundleId), Is.EqualTo(new[] { bundle_id }));
                Assert.That(bundles[0].ChartSha256, Is.EqualTo(sha256(chartBytes)), "enumeration must expose the stored chart content hash");

                BackbeatBmsChart chart = reader.TryOpenChart(bundle_id)!;
                Assert.That(chart.ChartData.ToArray(), Is.EqualTo(chartBytes));
                Assert.That(chart.GetAvailableResources(), Is.EquivalentTo(new[] { "file.wav", "folder/file.wav", "inline.wav" }));

                using Stream? inline = chart.OpenStream("inline.wav");
                Assert.That(readAll(inline!), Is.EqualTo(inlineAsset));

                using Stream? file = chart.OpenStream("folder/file.wav");
                Assert.That(readAll(file!), Is.EqualTo(fileAsset));

                Assert.That(reader.ListPacks(), Has.Count.EqualTo(1));
                Assert.That(reader.GetPack("https://collections.test/packs/demo")!.Entries.Select(entry => entry.BundleId), Is.EqualTo(new[] { bundle_id, bundle_id }));

                BackbeatDifficultyTable table = reader.GetDifficultyTable("https://collections.test/tables/demo")!;
                Assert.That(table.Levels.Select(level => level.Name), Is.EqualTo(new[] { "★1", "★2" }));
                Assert.That(table.Levels[0].Charts.Select(entry => entry.ChartId), Is.EqualTo(new[] { "md5/first", "sha256/second" }));
                Assert.That(table.Levels[0].Tags["color"], Is.EqualTo("#abcdef"));

                BackbeatCourse course = reader.GetCourse("https://collections.test/courses/demo")!;
                Assert.That(course.Charts.Select(entry => entry.ChartId), Is.EqualTo(new[] { "md5/first", "md5/second" }));
            }

            Assert.That(hashDatabaseAndAssets(), Is.EqualTo(before), "all reader operations must be read-only");
        }

        [Test]
        public void TestTryOpenChartReturnsNullWhenChartSha256IsNull()
        {
            using (var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadWrite"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = @"
DROP TABLE bundle;
CREATE TABLE bundle (id TEXT PRIMARY KEY NOT NULL, chart_sha256 TEXT, filename TEXT NOT NULL, extension TEXT COLLATE NOCASE, combined_assets_id TEXT NOT NULL, description TEXT NOT NULL) STRICT;
INSERT INTO bundle VALUES ($id, NULL, 'demo.bms', 'bms', 'assets-id', 'Demo');";
                command.Parameters.AddWithValue("$id", bundle_id);
                command.ExecuteNonQuery();
            }

            using var reader = new BackbeatSqliteStoreReader(databasePath);
            Assert.That(reader.TryOpenChart(bundle_id), Is.Null);
        }

        [Test]
        public void TestChartContentIsCachedBySha256WithMd5Alias()
        {
            using var reader = new BackbeatSqliteStoreReader(databasePath);

            BackbeatBmsChart first = reader.TryOpenChart(bundle_id)!;
            Assert.That(first.Sha256, Is.EqualTo(sha256(chartBytes)));
            Assert.That(first.Md5, Is.EqualTo(md5(chartBytes)));

            byte[]? bySha = reader.TryGetCachedChartData(first.Sha256, null);
            byte[]? byMd5 = reader.TryGetCachedChartData(null, first.Md5);

            Assert.That(bySha, Is.EqualTo(chartBytes));
            Assert.That(byMd5, Is.SameAs(bySha), "MD5 must alias the same cached entry as SHA-256");

            // SHA-256 wins whenever both are supplied, even if the MD5 value disagrees.
            Assert.That(reader.TryGetCachedChartData(first.Sha256, new string('0', 32)), Is.SameAs(bySha));
            Assert.That(reader.TryGetCachedChartData(null, new string('0', 32)), Is.Null);

            BackbeatBmsChart second = reader.TryOpenChart(bundle_id)!;
            Assert.That(second.Sha256, Is.EqualTo(first.Sha256));
            Assert.That(second.Md5, Is.EqualTo(first.Md5));
            Assert.That(MemoryMarshal.TryGetArray<byte>(second.ChartData, out ArraySegment<byte> cachedSegment), Is.True);
            Assert.That(cachedSegment.Array, Is.SameAs(bySha), "repeated opens must reuse the resident chart bytes");
        }

        [Test]
        public void TestChartCachesAssetPathMapAndKeepsResolutionSemantics()
        {
            using var reader = new BackbeatSqliteStoreReader(databasePath);
            BackbeatBmsChart chart = reader.TryOpenChart(bundle_id)!;

            using Stream? inline = chart.OpenStream("INLINE.WAV");
            Assert.That(readAll(inline!), Is.EqualTo(inlineAsset));

            using Stream? nested = chart.OpenStream("folder/file.wav");
            Assert.That(readAll(nested!), Is.EqualTo(fileAsset));

            using Stream? basename = chart.OpenStream("other/file.wav");
            Assert.That(readAll(basename!), Is.EqualTo(fileAsset));

            using Stream? repeated = chart.OpenStream("inline.wav");
            Assert.That(readAll(repeated!), Is.EqualTo(inlineAsset));
            Assert.That(chart.OpenStream("missing.wav"), Is.Null);
        }

        [Test]
        public void TestCaseVariantAssetPathsDoNotPreventBundleOpening()
        {
            string inlineHash = sha256(inlineAsset);
            string fileHash = sha256(fileAsset);

            using (var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadWrite"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "INSERT INTO asset_map VALUES ('assets-id', 'INLINE.WAV', $fileHash);";
                command.Parameters.AddWithValue("$fileHash", fileHash);
                command.ExecuteNonQuery();
            }

            using var reader = new BackbeatSqliteStoreReader(databasePath);
            BackbeatBmsChart chart = reader.TryOpenChart(bundle_id)!;

            using Stream? exactLower = chart.OpenStream("inline.wav");
            Assert.That(readAll(exactLower!), Is.EqualTo(inlineAsset));

            using Stream? exactUpper = chart.OpenStream("INLINE.WAV");
            Assert.That(readAll(exactUpper!), Is.EqualTo(fileAsset));

            Assert.That(chart.OpenStream("Inline.Wav"), Is.Null,
                "a non-exact lookup must not choose arbitrarily between case-colliding assets");
        }

        [Test]
        public void TestRejectsDeclaredChartSizeAboveLimitBeforeReadingChartBlob()
        {
            using (var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadWrite"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE chart_data SET uncompressed_size = $size;";
                command.Parameters.AddWithValue("$size", 64L * 1024 * 1024 + 1);
                command.ExecuteNonQuery();
            }

            Assert.That(() =>
            {
                using var reader = new BackbeatSqliteStoreReader(databasePath);
                reader.TryOpenChart(bundle_id);
            }, Throws.TypeOf<InvalidDataException>());
        }

        [Test]
        public void TestRejectsChartWhenDeclaredSizeDoesNotMatchDecompressedBytes()
        {
            using (var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadWrite"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE chart_data SET uncompressed_size = uncompressed_size + 1;";
                command.ExecuteNonQuery();
            }

            Assert.That(() =>
            {
                using var reader = new BackbeatSqliteStoreReader(databasePath);
                reader.TryOpenChart(bundle_id);
            }, Throws.TypeOf<InvalidDataException>());
        }

        [Test]
        public void TestMissingDatabaseIsNotCreated()
        {
            string missing = Path.Combine(root, "missing.db");

            Assert.That(() => new BackbeatSqliteStoreReader(missing), Throws.TypeOf<FileNotFoundException>());
            Assert.That(File.Exists(missing), Is.False);
        }

        [Test]
        public void TestInvalidBundleIdIsRejected()
        {
            Assert.That(() =>
            {
                using var reader = new BackbeatSqliteStoreReader(databasePath);
                reader.TryOpenChart("../not-a-bundle");
            }, Throws.TypeOf<ArgumentException>());
        }

        private void createFixtureDatabase()
        {
            using var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadWriteCreate");
            connection.Open();

            using (var command = connection.CreateCommand())
            {
                command.CommandText = """
                                      CREATE TABLE chart_data (sha256 TEXT PRIMARY KEY NOT NULL, gzip_data BLOB NOT NULL, uncompressed_size INTEGER NOT NULL) STRICT;
                                      CREATE TABLE bundle (id TEXT PRIMARY KEY NOT NULL, chart_sha256 TEXT NOT NULL, filename TEXT NOT NULL, extension TEXT COLLATE NOCASE, combined_assets_id TEXT NOT NULL, description TEXT NOT NULL) STRICT;
                                      CREATE TABLE asset_map (combined_assets_id TEXT NOT NULL, path TEXT NOT NULL, sha256 TEXT NOT NULL, PRIMARY KEY (combined_assets_id, path)) STRICT;
                                      CREATE TABLE downloaded_asset (sha256 TEXT PRIMARY KEY NOT NULL, size INTEGER NOT NULL, inline_data BLOB) STRICT;
                                      CREATE TABLE pack (url TEXT PRIMARY KEY NOT NULL, name TEXT NOT NULL, gamemode TEXT NOT NULL, updated TEXT NOT NULL, tags TEXT NOT NULL DEFAULT '{}') STRICT;
                                      CREATE TABLE pack_asset (url TEXT NOT NULL, path TEXT NOT NULL, sha256 TEXT NOT NULL, PRIMARY KEY (url, path)) STRICT;
                                      CREATE TABLE pack_entry (url TEXT NOT NULL, entry INTEGER NOT NULL CHECK(entry > 0), bundle_id TEXT NOT NULL, desc TEXT NOT NULL, tags TEXT NOT NULL DEFAULT '{}', PRIMARY KEY(url, entry), UNIQUE(url, entry)) STRICT;
                                      CREATE TABLE course (url TEXT PRIMARY KEY NOT NULL, name TEXT NOT NULL, gamemode TEXT NOT NULL, updated TEXT NOT NULL, tags TEXT NOT NULL DEFAULT '{}') STRICT;
                                      CREATE TABLE course_asset (url TEXT NOT NULL, path TEXT NOT NULL, sha256 TEXT NOT NULL, PRIMARY KEY(url, path)) STRICT;
                                      CREATE TABLE course_chart (url TEXT NOT NULL, entry INTEGER NOT NULL CHECK(entry > 0), id TEXT NOT NULL, desc TEXT NOT NULL, tags TEXT NOT NULL DEFAULT '{}', PRIMARY KEY(url, entry)) STRICT;
                                      CREATE TABLE difftable (url TEXT PRIMARY KEY NOT NULL, name TEXT NOT NULL, symbol TEXT NOT NULL, updated TEXT NOT NULL, gamemode TEXT NOT NULL, tags TEXT NOT NULL DEFAULT '{}') STRICT;
                                      CREATE TABLE difftable_asset (url TEXT NOT NULL, path TEXT NOT NULL, sha256 TEXT NOT NULL, PRIMARY KEY(url, path)) STRICT;
                                      CREATE TABLE difftable_level (url TEXT NOT NULL, level TEXT NOT NULL, level_order INTEGER NOT NULL CHECK(level_order > 0), tags TEXT NOT NULL DEFAULT '{}', PRIMARY KEY(url, level), UNIQUE(url, level_order)) STRICT;
                                      CREATE TABLE difftable_chart (url TEXT NOT NULL, level TEXT NOT NULL, chart_order INTEGER NOT NULL CHECK(chart_order > 0), id TEXT NOT NULL, desc TEXT NOT NULL, tags TEXT NOT NULL DEFAULT '{}', PRIMARY KEY(url, level, chart_order)) STRICT;
                                      INSERT INTO pack VALUES ('https://collections.test/packs/demo', 'Demo Pack', 'bms-7k', '2026-01-01T00:00:00Z', '{"owner":"test"}');
                                      INSERT INTO pack_entry VALUES ('https://collections.test/packs/demo', 1, 'b-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa', 'First', '{}');
                                      INSERT INTO pack_entry VALUES ('https://collections.test/packs/demo', 2, 'b-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa', 'Second', '{"entry":"2"}');
                                      INSERT INTO course VALUES ('https://collections.test/courses/demo', 'Demo Course', 'bms-7k', '2026-01-02T00:00:00Z', '{}');
                                      INSERT INTO course_chart VALUES ('https://collections.test/courses/demo', 1, 'md5/first', 'First', '{}');
                                      INSERT INTO course_chart VALUES ('https://collections.test/courses/demo', 2, 'md5/second', 'Second', '{}');
                                      INSERT INTO difftable VALUES ('https://collections.test/tables/demo', 'Demo Table', '★', '2026-01-03T00:00:00Z', 'bms-7k', '{"owner":"test"}');
                                      INSERT INTO difftable_level VALUES ('https://collections.test/tables/demo', '★1', 1, '{"color":"#abcdef"}');
                                      INSERT INTO difftable_level VALUES ('https://collections.test/tables/demo', '★2', 2, '{}');
                                      INSERT INTO difftable_chart VALUES ('https://collections.test/tables/demo', '★1', 1, 'md5/first', 'First', '{}');
                                      INSERT INTO difftable_chart VALUES ('https://collections.test/tables/demo', '★1', 2, 'sha256/second', 'Second', '{"scratch":"yes"}');
                                      """;
                command.ExecuteNonQuery();
            }

            string chartHash = sha256(chartBytes);
            byte[] gzippedChart = gzip(chartBytes);
            string inlineHash = sha256(inlineAsset);
            string fileHash = sha256(fileAsset);

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO chart_data VALUES ($hash, $gzip, $size); INSERT INTO bundle VALUES ($bundle, $hash, 'demo.bms', 'bms', 'assets-id', 'Demo');";
                command.Parameters.AddWithValue("$hash", chartHash);
                command.Parameters.AddWithValue("$gzip", gzippedChart);
                command.Parameters.AddWithValue("$size", chartBytes.Length);
                command.Parameters.AddWithValue("$bundle", bundle_id);
                command.ExecuteNonQuery();
            }

            string fanoutPath = Path.Combine(root, ".assets", fileHash[..2], fileHash.Substring(2, 2));
            Directory.CreateDirectory(fanoutPath);
            File.WriteAllBytes(Path.Combine(fanoutPath, fileHash[4..]), fileAsset);

            using (var command = connection.CreateCommand())
            {
                command.CommandText = """
                                      INSERT INTO asset_map VALUES ('assets-id', 'inline.wav', $inlineHash);
                                      INSERT INTO asset_map VALUES ('assets-id', 'folder/file.wav', $fileHash);
                                      INSERT INTO asset_map VALUES ('assets-id', 'file.wav', $fileHash);
                                      INSERT INTO downloaded_asset VALUES ($inlineHash, $inlineSize, $inlineData);
                                      INSERT INTO downloaded_asset VALUES ($fileHash, $fileSize, NULL);
                                      """;
                command.Parameters.AddWithValue("$inlineHash", inlineHash);
                command.Parameters.AddWithValue("$inlineSize", inlineAsset.Length);
                command.Parameters.AddWithValue("$inlineData", inlineAsset);
                command.Parameters.AddWithValue("$fileHash", fileHash);
                command.Parameters.AddWithValue("$fileSize", fileAsset.Length);
                command.ExecuteNonQuery();
            }
        }

        private string hashDatabaseAndAssets()
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var database = new FileStream(databasePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                hash.AppendData(SHA256.HashData(database));

            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, ".assets"), "*", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal))
            {
                hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(root, file)));
                hash.AppendData(File.ReadAllBytes(file));
            }

            return Convert.ToHexString(hash.GetHashAndReset());
        }

        private static byte[] gzip(byte[] bytes)
        {
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
                gzip.Write(bytes);
            return output.ToArray();
        }

        private static string sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        private static string md5(byte[] bytes) => Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();

        private static byte[] readAll(Stream stream)
        {
            using (stream)
            using (var output = new MemoryStream())
            {
                stream.CopyTo(output);
                return output.ToArray();
            }
        }
    }
}
