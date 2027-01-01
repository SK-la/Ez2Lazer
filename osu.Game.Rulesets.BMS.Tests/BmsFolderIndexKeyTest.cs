// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsFolderIndexKeyTest
    {
        private string tempDir = null!;
        private string dbPath = null!;

        [SetUp]
        public void SetUp()
        {
            tempDir = Path.Combine(Path.GetTempPath(), $"bms-folder-index-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            dbPath = Path.Combine(tempDir, BmsStoragePaths.INDEX_DATABASE_FILE);
        }

        [TearDown]
        public void TearDown()
        {
            SqliteConnection.ClearAllPools();

            try
            {
                Directory.Delete(tempDir, true);
            }
            catch
            {
                // Ignore cleanup failures.
            }
        }

        [Test]
        public void TestMigrationFromLegacyIndexBackfillsFolderKeysAndHierarchy()
        {
            var repository = new BmsLibraryIndexRepository(dbPath);
            addChart(repository, @"E:\bms\Pack\SongA", "a.bms", 7);
            addChart(repository, @"E:\bms\Pack\SongA", "a2.bms", 7);
            addChart(repository, @"E:\bms\Group\Sub\SongB", "b.bms", 14);
            addSong(repository, @"E:\bms\Empty\Only");
            int songCount = repository.SongCount;

            var childrenBefore = repository.GetChildFolders(@"E:\bms", null, 50).Select(f => f.Name).ToList();
            SqliteConnection.ClearAllPools();

            // Turn the database back into a legacy index without canonical folder keys or the hierarchy table.
            execute(@"
DROP INDEX IF EXISTS idx_songs_folder_key;
DROP INDEX IF EXISTS idx_songs_parent_key;
DROP INDEX IF EXISTS idx_charts_folder_key;
DROP INDEX IF EXISTS idx_charts_parent_key;
ALTER TABLE songs DROP COLUMN folder_key;
ALTER TABLE songs DROP COLUMN parent_key;
ALTER TABLE charts DROP COLUMN folder_key;
ALTER TABLE charts DROP COLUMN parent_key;
DROP TABLE IF EXISTS folders;
UPDATE meta SET value = '4' WHERE key = 'schema_version';");
            SqliteConnection.ClearAllPools();

            var migrated = new BmsLibraryIndexRepository(dbPath);
            Assert.That(migrated.ChartCount, Is.EqualTo(3));

            Assert.Multiple(() =>
            {
                Assert.That(scalar("SELECT value FROM meta WHERE key = 'schema_version'"), Is.EqualTo("5"));
                Assert.That(migrated.ChartCount, Is.EqualTo(3));
                Assert.That(migrated.SongCount, Is.EqualTo(songCount));
                Assert.That(scalar("SELECT COUNT(*) FROM charts WHERE folder_key = ''"), Is.EqualTo(0L));
                Assert.That(scalar("SELECT COUNT(*) FROM songs WHERE folder_key = ''"), Is.EqualTo(0L));
                Assert.That(scalar("SELECT folder_key FROM charts WHERE file_name = 'b.bms'"), Is.EqualTo("e:/bms/group/sub/songb"));
                Assert.That(scalar("SELECT parent_key FROM charts WHERE file_name = 'b.bms'"), Is.EqualTo("e:/bms/group/sub"));
                Assert.That(scalar("SELECT parent_key FROM folders WHERE folder_key = 'e:/bms/group'"), Is.EqualTo("e:/bms"));
                Assert.That(scalar("SELECT COUNT(*) FROM folders WHERE folder_key = 'e:/bms/empty/only'"), Is.EqualTo(1L));
                Assert.That(migrated.GetChildFolders(@"E:\bms", null, 50).Select(f => f.Name), Is.EquivalentTo(childrenBefore));
                Assert.That(childrenBefore, Is.EquivalentTo(new[] { "Pack", "Group", "Empty" }));
                Assert.That(migrated.GetChartSummaries(new BmsChartQuery(FolderPath: "e:/BMS/group", FolderRecursive: true), null, 50).Items, Has.Count.EqualTo(1));
            });

            // Re-running the migration on an already migrated database is harmless.
            execute("UPDATE meta SET value = '4' WHERE key = 'schema_version';");
            SqliteConnection.ClearAllPools();
            var again = new BmsLibraryIndexRepository(dbPath);
            Assert.That(again.ChartCount, Is.EqualTo(3));
            Assert.That(again.GetChildFolders(@"E:\bms", null, 50).Select(f => f.Name), Is.EquivalentTo(childrenBefore));
            Assert.That(scalar("SELECT COUNT(*) FROM charts"), Is.EqualTo(3L));
        }

        [Test]
        public void TestFolderLookupsNormaliseSeparatorsAndCasing()
        {
            var repository = new BmsLibraryIndexRepository(dbPath);
            addChart(repository, @"E:\BMS\Pack\Nested", "hyper.bms", 7);
            addChart(repository, @"E:\BMS\Pack", "normal.bms", 7);
            addChart(repository, @"E:\BMS\Pack2", "other.bms", 7);
            addChart(repository, @"E:\BMS\Pack-x", "dash.bms", 7);

            Assert.Multiple(() =>
            {
                Assert.That(repository.GetChartSummaries(new BmsChartQuery(FolderPath: "e:/bms/pack/"), null, 10).Items.Select(i => i.FileName), Is.EqualTo(new[] { "normal.bms" }));
                Assert.That(repository.GetChartSummaries(new BmsChartQuery(FolderPath: @"E:\bms\PACK", FolderRecursive: true), null, 10).Items.Select(i => i.FileName),
                    Is.EquivalentTo(new[] { "normal.bms", "hyper.bms" }), "siblings sharing a name prefix must not be included");
                Assert.That(repository.GetChildFolders("e:/bms", null, 10).Select(f => f.Name), Is.EqualTo(new[] { "Pack", "Pack-x", "Pack2" }));
                // The returned path identifies the nested folder regardless of which separator style it uses.
                Assert.That(repository.GetChildFolders(@"E:\BMS\pack", null, 10).Select(f => f.FolderPath.Replace('\\', '/')), Is.EqualTo(new[] { "E:/BMS/Pack/Nested" }));
                Assert.That(repository.GetFolderSubtree(@"e:\bms\pack", null).FolderPaths, Is.EquivalentTo(new[] { "E:/BMS/Pack", "E:/BMS/Pack/Nested" }));
            });
        }

        [Test]
        public void TestChildFolderPagingUsesCanonicalOrder()
        {
            var repository = new BmsLibraryIndexRepository(dbPath);

            foreach (string name in new[] { "b", "A", "c", "D" })
                addChart(repository, $@"E:\bms\root\{name}\song", "x.bms", 7);

            var first = repository.GetChildFolders(@"E:\bms\root", null, 2);
            var second = repository.GetChildFolders(@"E:\bms\root", first[^1].FolderPath, 2);

            Assert.That(first.Select(f => f.Name), Is.EqualTo(new[] { "A", "b" }));
            Assert.That(second.Select(f => f.Name), Is.EqualTo(new[] { "c", "D" }));
        }

        [Test]
        public void TestDeletesKeepHierarchyInSync()
        {
            var repository = new BmsLibraryIndexRepository(dbPath);
            addChart(repository, @"E:\bms\keep\song", "k.bms", 7);
            addChart(repository, @"E:\bms\gone\deep\song", "g.bms", 7);
            addSong(repository, @"E:\bms\gone\empty");

            Assert.That(repository.GetChildFolders(@"E:\bms", null, 10).Select(f => f.Name), Is.EquivalentTo(new[] { "keep", "gone" }));

            string keepChart = Path.Combine(@"E:\bms\keep\song", "k.bms");
            repository.DeleteChartsNotIn(new[] { keepChart });

            Assert.Multiple(() =>
            {
                Assert.That(repository.GetChildFolders(@"E:\bms", null, 10).Select(f => f.Name), Is.EquivalentTo(new[] { "keep" }));
                Assert.That(scalar("SELECT COUNT(*) FROM folders WHERE folder_key LIKE 'e:/bms/gone%'"), Is.EqualTo(0L));
            });
        }

        [Test]
        public void TestScanCompletionRemovesDeletedFoldersFromHierarchy()
        {
            var repository = new BmsLibraryIndexRepository(dbPath);
            var kept = createChart(@"E:\bms\keep\song", "k.bms", 7);
            var removed = createChart(@"E:\bms\removed\song", "r.bms", 7);

            long generation = repository.BeginScanGeneration();

            using (var writer = repository.OpenScanWriter(generation))
            {
                writer.WriteBatch(new[] { changedItem(kept), changedItem(removed) });
            }

            repository.CompleteScanGeneration(generation, new[] { @"E:\bms" });
            Assert.That(repository.GetChildFolders(@"E:\bms", null, 10).Select(f => f.Name), Is.EquivalentTo(new[] { "keep", "removed" }));

            long next = repository.BeginScanGeneration();

            using (var writer = repository.OpenScanWriter(next))
            {
                writer.WriteBatch(new[]
                {
                    new BmsLibraryIndexRepository.ScanWriteItem(kept.FullPath, kept.FileSize, kept.LastModified.ToUniversalTime().Ticks, null, null),
                });
            }

            repository.CompleteScanGeneration(next, new[] { @"E:\bms" });

            Assert.That(repository.ChartCount, Is.EqualTo(1));
            Assert.That(repository.GetChildFolders(@"E:\bms", null, 10).Select(f => f.Name), Is.EquivalentTo(new[] { "keep" }));
        }

        [Test]
        public void TestFolderQueriesUseIndexes()
        {
            var repository = new BmsLibraryIndexRepository(dbPath);

            for (int i = 0; i < 300; i++)
                addChart(repository, $@"E:\bms\root\child{i:D3}\song", "x.bms", 7);

            var plans = repository.ExplainFolderQueryPlans(@"E:\bms\root");

            foreach (var pair in plans)
                TestContext.WriteLine($"{pair.Key}: {pair.Value}");

            Assert.Multiple(() =>
            {
                Assert.That(plans["children"], Does.Contain("idx_folders_parent_key"));
                Assert.That(plans["children"], Does.Not.Contain("SCAN"));
                Assert.That(plans["exact"], Does.Contain("idx_charts_folder_key"));
                Assert.That(plans["exact"], Does.Not.Contain("SCAN"));
                Assert.That(plans["recursive"], Does.Contain("idx_charts_folder_key"));
                Assert.That(plans["recursive"], Does.Not.Contain("SCAN"));
            });
        }

        private object? scalar(string sql)
        {
            using var connection = new SqliteConnection($"Data Source={dbPath}");
            connection.Open();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            return cmd.ExecuteScalar();
        }

        private void execute(string sql)
        {
            using var connection = new SqliteConnection($"Data Source={dbPath}");
            connection.Open();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }

        private static BMSChartCache createChart(string folder, string fileName, int keyCount)
            => new BMSChartCache
            {
                FolderPath = folder,
                FileName = fileName,
                Title = fileName,
                Artist = "Artist",
                KeyCount = keyCount,
                PlayLevel = 1,
                TotalNotes = 10,
            };

        private static BmsLibraryIndexRepository.ScanWriteItem changedItem(BMSChartCache chart)
            => new BmsLibraryIndexRepository.ScanWriteItem(
                chart.FullPath,
                chart.FileSize,
                chart.LastModified.ToUniversalTime().Ticks,
                chart,
                new BMSSongCache { FolderPath = chart.FolderPath, Title = chart.Title });

        private static void addSong(BmsLibraryIndexRepository repository, string folder)
            => repository.UpsertSong(new BMSSongCache { FolderPath = folder, Title = Path.GetFileName(folder) });

        private static void addChart(BmsLibraryIndexRepository repository, string folder, string fileName, int keyCount)
        {
            var chart = createChart(folder, fileName, keyCount);
            repository.UpsertSong(new BMSSongCache { FolderPath = folder, Title = Path.GetFileName(folder) });
            repository.UpsertChart(chart, BmsChartIdentity.CreateBeatmapId(chart.FullPath), BmsPathKeys.ComputeChartPathKey(chart.FullPath));
        }
    }
}
