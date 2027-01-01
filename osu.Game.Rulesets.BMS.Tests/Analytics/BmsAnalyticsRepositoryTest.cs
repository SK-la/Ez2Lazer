// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;

namespace osu.Game.Rulesets.BMS.Tests.Analytics
{
    [TestFixture]
    public class BmsAnalyticsRepositoryTest
    {
        [Test]
        public void TestUpsertAndLoad()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"bms-analytics-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                string dbPath = Path.Combine(tempDir, BmsStoragePaths.ANALYTICS_DATABASE_FILE);
                var repository = new BmsAnalyticsSqliteRepository(dbPath);

                const string path_key = "abc123";
                repository.Upsert(new BmsAnalyticsRecord
                {
                    PathKey = path_key,
                    Pp = 123.4,
                    SunnySR = 5.67,
                    AvgKps = 8.1,
                    MaxKps = 12.3,
                    StarRating = 4.5,
                    ColumnCountsJson = "{\"0\":10}",
                    FileSize = 42,
                    LastModifiedTicks = 100,
                });

                Assert.That(repository.TryGet(path_key, out var record), Is.True);
                Assert.That(record.Pp, Is.EqualTo(123.4).Within(0.01));
                Assert.That(record.SunnySR, Is.EqualTo(5.67).Within(0.01));
                Assert.That(record.AvgKps, Is.EqualTo(8.1).Within(0.01));
                Assert.That(record.FileSize, Is.EqualTo(42));
                Assert.That(record.LastModifiedTicks, Is.EqualTo(100));
                Assert.That(repository.IsUpToDate(path_key, 42, 100), Is.True);
                Assert.That(repository.IsUpToDate(path_key, 43, 100), Is.False);

                var all = repository.LoadAll();
                Assert.That(all.ContainsKey(path_key), Is.True);
            }
            finally
            {
                try { Directory.Delete(tempDir, true); }
                catch
                {
                    /* ignore */
                }
            }
        }

        [Test]
        public void TestExistingDatabaseWithoutSunnySrColumn()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"bms-analytics-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                string dbPath = Path.Combine(tempDir, BmsStoragePaths.ANALYTICS_DATABASE_FILE);

                using (var connection = new SqliteConnection($"Data Source={dbPath}"))
                {
                    connection.Open();

                    using var command = connection.CreateCommand();
                    command.CommandText = @"
CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
INSERT INTO meta (key, value) VALUES ('schema_version', '2');
CREATE TABLE chart_analytics (
    path_key TEXT PRIMARY KEY,
    pp REAL,
    xxy_sr REAL,
    avg_kps REAL,
    max_kps REAL,
    star_rating REAL,
    column_counts_json TEXT,
    kps_list_json TEXT,
    file_size INTEGER NOT NULL DEFAULT 0,
    last_modified_ticks INTEGER NOT NULL DEFAULT 0,
    scanned_at INTEGER NOT NULL DEFAULT 0
);
INSERT INTO chart_analytics (path_key, xxy_sr, file_size, last_modified_ticks)
VALUES ('legacy-chart', 5.67, 42, 100);";
                    command.ExecuteNonQuery();
                }

                var repository = new BmsAnalyticsSqliteRepository(dbPath);

                Assert.That(repository.TryGet("legacy-chart", out var existing), Is.True);
                Assert.That(existing.SunnySR, Is.EqualTo(5.67).Within(0.01));

                repository.Upsert(new BmsAnalyticsRecord
                {
                    PathKey = "legacy-chart",
                    SunnySR = 6.78,
                    FileSize = 43,
                    LastModifiedTicks = 101,
                });

                Assert.That(repository.TryGet("legacy-chart", out var updated), Is.True);
                Assert.That(updated.SunnySR, Is.EqualTo(5.67).Within(0.01));
                Assert.That(repository.LoadAll()["legacy-chart"].SunnySR, Is.EqualTo(5.67).Within(0.01));

                using var verifyConnection = new SqliteConnection($"Data Source={dbPath}");
                verifyConnection.Open();

                using var verifyCommand = verifyConnection.CreateCommand();
                verifyCommand.CommandText = "PRAGMA table_info(chart_analytics);";

                using var reader = verifyCommand.ExecuteReader();
                bool hasSunnySrColumn = false;

                while (reader.Read())
                    hasSunnySrColumn |= string.Equals(reader.GetString(1), "sunny_sr", StringComparison.OrdinalIgnoreCase);

                Assert.That(hasSunnySrColumn, Is.False);
            }
            finally
            {
                try { Directory.Delete(tempDir, true); }
                catch
                {
                    /* ignore */
                }
            }
        }

        [Test]
        public void TestLookupCachesFoundAndMissingRecords()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"bms-analytics-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                string dbPath = Path.Combine(tempDir, BmsStoragePaths.ANALYTICS_DATABASE_FILE);
                var writer = new BmsAnalyticsSqliteRepository(dbPath);
                writer.Upsert(new BmsAnalyticsRecord { PathKey = "existing", SunnySR = 3 });

                var reader = new BmsAnalyticsSqliteRepository(dbPath);

                Assert.That(reader.TryGet("existing", out var existing), Is.True);
                Assert.That(existing.SunnySR, Is.EqualTo(3));
                Assert.That(reader.TryGet("missing", out _), Is.False);

                writer.Upsert(new BmsAnalyticsRecord { PathKey = "existing", SunnySR = 4 });
                writer.Upsert(new BmsAnalyticsRecord { PathKey = "missing", SunnySR = 5 });

                Assert.That(reader.TryGet("existing", out var cached), Is.True);
                Assert.That(cached.SunnySR, Is.EqualTo(3));
                Assert.That(reader.TryGet("missing", out _), Is.False);

                reader.Upsert(new BmsAnalyticsRecord { PathKey = "missing", SunnySR = 6 });

                Assert.That(reader.TryGet("MISSING", out var updated), Is.True);
                Assert.That(updated.SunnySR, Is.EqualTo(6));
            }
            finally
            {
                try { Directory.Delete(tempDir, true); }
                catch
                {
                    /* ignore */
                }
            }
        }

        [Test]
        public void TestConcurrentLookupsAndUpsertsRetainLatestRecords()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"bms-analytics-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                const int count = 30;
                string dbPath = Path.Combine(tempDir, BmsStoragePaths.ANALYTICS_DATABASE_FILE);
                var seed = new BmsAnalyticsSqliteRepository(dbPath);

                for (int i = 0; i < count; i += 2)
                    seed.Upsert(new BmsAnalyticsRecord { PathKey = $"chart-{i}", SunnySR = 1 });

                var repository = new BmsAnalyticsSqliteRepository(dbPath);
                var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

                var readers = Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
                {
                    await start.Task.ConfigureAwait(false);

                    for (int i = 0; i < count; i++)
                        repository.TryGet($"chart-{i}", out BmsAnalyticsRecord? _);
                })).ToArray();

                var writer = Task.Run(async () =>
                {
                    await start.Task.ConfigureAwait(false);

                    for (int i = 0; i < count; i++)
                        repository.Upsert(new BmsAnalyticsRecord { PathKey = $"chart-{i}", SunnySR = 10 + i });
                });

                start.SetResult();
                Assert.That(Task.WaitAll(readers.Append(writer).ToArray(), TimeSpan.FromSeconds(60)), Is.True);

                for (int i = 0; i < count; i++)
                {
                    Assert.That(repository.TryGet($"chart-{i}", out var record), Is.True);
                    Assert.That(record.SunnySR, Is.EqualTo(10 + i));
                }
            }
            finally
            {
                try { Directory.Delete(tempDir, true); }
                catch
                {
                    /* ignore */
                }
            }
        }
    }
}
