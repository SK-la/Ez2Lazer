// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    public partial class BmsLibrarySourceSeparationTest
    {
        [Test]
        public void TestMultiSourcePrefersLocalPerChartWhileBackbeatFolderShowsAll()
        {
            BMSBeatmapManager manager = createLocalLibrary(("shared.bms", "Shared Anthem", shared_chart));
            BmsBackbeatIndexRepository backbeatIndex = createBackbeatIndex(
                (shared_bundle_id, "Shared Anthem", shared_chart, 7),
                (bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart, 7));
            var backbeatContent = new CountingBackbeatSource(
                (shared_bundle_id, "Shared Anthem", shared_chart),
                (bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart));

            BmsBarContext context = createMultiSourceContext(manager, backbeatIndex, backbeatContent);
            var multiSource = (BmsMultiSourceLibrarySource)context.ActiveSource;

            Assert.Multiple(() =>
            {
                Assert.That(multiSource.Kind, Is.EqualTo(BmsLibrarySource.MultiSource));

                // Difficulty table entries use multi-source fallback: local first, Backbeat second.
                Assert.That(multiSource.TryResolveDifficultyTableEntry(tableEntry(shared_chart), out BmsSongBar? sharedBar), Is.True);
                Assert.That(sharedBar!.BackbeatBundleId, Is.Null);

                Assert.That(multiSource.TryResolveDifficultyTableEntry(tableEntry(backbeat_only_chart), out BmsSongBar? bbOnlyBar), Is.True);
                Assert.That(bbOnlyBar!.BackbeatBundleId, Is.EqualTo(bb_only_bundle_id));

                // Root shows local plain BMS folders plus a standalone Backbeat folder listing ALL Backbeat songs (no dedup).
                IReadOnlyList<BmsBar> rootBars = multiSource.BuildRootSourceBars(context);
                Assert.That(rootBars.OfType<BmsFolderBar>(), Is.Not.Empty);
                Assert.That(rootBars.OfType<BmsFolderBar>().All(folder => folder.FullPath == Path.Combine(root, "library")), Is.True);
                Assert.That(rootBars.OfType<BmsBackbeatFolderBar>().Count(), Is.EqualTo(1));

                var bbBar = rootBars.OfType<BmsBackbeatFolderBar>().Single();
                var bbRows = bbBar.GetChildren(context).Cast<BmsSongBar>().ToList();
                Assert.That(bbRows.Select(row => row.BackbeatBundleId).OrderBy(x => x),
                    Is.EqualTo(new[] { bb_only_bundle_id, shared_bundle_id }.OrderBy(x => x)));
                Assert.That(bbBar.CountMatches(context), Is.EqualTo(2));

                // Search uses per-chart fallback: the local copy wins for the shared song (no duplicate row).
                BmsBarPage search = multiSource.Search(context, "Shared Anthem", null, 50);
                Assert.That(search.Bars.Count, Is.EqualTo(1));
                Assert.That(((BmsSongBar)search.Bars[0]).BackbeatBundleId, Is.Null);

                // Filter / favourite commands use per-chart fallback: shared comes from local, Backbeat-exclusive from Backbeat.
                string expectedSharedSha = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(shared_chart)).Sha256;
                BmsBarPage commandPage = multiSource.ExecuteCommand(context, "1=1", true, null, 50);
                Assert.That(commandPage.Bars.Count, Is.EqualTo(2));
                var localRow = commandPage.Bars.Cast<BmsSongBar>().SingleOrDefault(b => b.BackbeatBundleId == null);
                Assert.That(localRow, Is.Not.Null);
                Assert.That(localRow!.Summary.ContentHash, Is.EqualTo(expectedSharedSha));
                Assert.That(commandPage.Bars.Cast<BmsSongBar>().Count(b => b.BackbeatBundleId == bb_only_bundle_id), Is.EqualTo(1));
                Assert.That(multiSource.CountCommandMatches(context, "1=1", true), Is.EqualTo(2));
            });
        }

        [Test]
        public void TestMultiSourceAutomaticallyUsesLocalAfterLaterImportAndSharesScoreHash()
        {
            // Initially only Backbeat has the chart.
            BMSBeatmapManager manager = createLocalLibrary();
            BmsBackbeatIndexRepository backbeatIndex = createBackbeatIndex(
                (shared_bundle_id, "Shared Anthem", shared_chart, 7),
                (bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart, 7));
            var backbeatContent = new CountingBackbeatSource(
                (shared_bundle_id, "Shared Anthem", shared_chart),
                (bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart));

            BmsBarContext before = createMultiSourceContext(manager, backbeatIndex, backbeatContent);
            var sourceBefore = (BmsMultiSourceLibrarySource)before.ActiveSource;

            Assert.That(sourceBefore.TryResolveDifficultyTableEntry(tableEntry(shared_chart), out BmsSongBar? fromBackbeat), Is.True);
            Assert.That(fromBackbeat!.BackbeatBundleId, Is.EqualTo(shared_bundle_id));
            string backbeatContentHash = fromBackbeat.Summary.ContentHash;

            // Later the user downloads the same plain BMS and syncs the local library.
            string libraryPath = Path.Combine(root, "library");
            string localFile = Path.Combine(libraryPath, "shared-downloaded.bms");
            Directory.CreateDirectory(libraryPath);
            File.WriteAllBytes(localFile, Encoding.UTF8.GetBytes(shared_chart));
            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(shared_chart));

            var index = new BmsLibraryIndexRepository(Path.Combine(root, BmsStoragePaths.INDEX_DATABASE_FILE));
            index.UpsertChart(new BMSChartCache
            {
                FolderPath = libraryPath,
                FileName = "shared-downloaded.bms",
                Title = "Shared Anthem",
                Artist = "Shared Artist",
                ContentMd5 = hashes.Md5,
                ContentSha256 = hashes.Sha256,
                KeyCount = 7,
                PlayLevel = 5,
                TotalNotes = 10,
            }, System.Guid.NewGuid(), BmsPathKeys.ComputeChartPathKey(localFile));
            manager.LoadCache();

            // Rebuilding the source (as a song-select refresh does) now resolves to local.
            BmsBarContext after = createMultiSourceContext(manager, backbeatIndex, backbeatContent);
            var sourceAfter = (BmsMultiSourceLibrarySource)after.ActiveSource;

            Assert.That(sourceAfter.TryResolveDifficultyTableEntry(tableEntry(shared_chart), out BmsSongBar? nowLocal), Is.True);
            Assert.That(nowLocal!.BackbeatBundleId, Is.Null, "the shared song switches to the local plain BMS entry");
            Assert.That(nowLocal.Summary.ContentHash, Is.EqualTo(backbeatContentHash), "both sides share the same content hash used for scores and lamps");

            var bbFolder = sourceAfter.BuildRootSourceBars(after).OfType<BmsBackbeatFolderBar>().Single();
            Assert.That(bbFolder.CountMatches(after), Is.EqualTo(2), "Backbeat folder lists the full Backbeat source without local dedup");

            // Even a stale Backbeat row explicitly resolves playback to the local file.
            Assert.That(sourceAfter.TryResolvePlayback(fromBackbeat, null!, null!, out _, out string chartPath, out BMSChartCache? cache, out var provider), Is.True);
            Assert.That(chartPath, Is.EqualTo(localFile));
            Assert.That(cache, Is.Not.Null);
            Assert.That(provider, Is.Null, "local playback uses filesystem resources instead of Backbeat");
        }

        [Test]
        public void TestMultiSourceWorksWithoutBackbeatEnabled()
        {
            BMSBeatmapManager manager = createLocalLibrary(("local.bms", "Local Exclusive", local_only_chart));
            BmsBackbeatIndexRepository backbeatIndex = createBackbeatIndex(
                (bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart, 7));
            var backbeatContent = new CountingBackbeatSource((bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart));

            var folderTree = BmsFolderTree.Build(manager.RootPaths);
            string filterPath = Path.Combine(root, "filter-multisource-off.db");
            var localSource = new BmsLocalLibrarySource(manager, folderTree, new BmsSqlSongQuery(filterPath, manager));
            var backbeatSource = new BmsBackbeatLibrarySource(manager, backbeatIndex, backbeatContent, isEnabled: false);
            var multiSource = new BmsMultiSourceLibrarySource(localSource, backbeatSource);

            var context = new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = folderTree,
                SqlQuery = new BmsSqlSongQuery(filterPath, manager),
                FilterDatabasePath = filterPath,
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics-multisource-off.db")),
                LampStore = new BmsLampStore(),
                Realm = null!,
                ActiveSource = multiSource,
            };

            Assert.Multiple(() =>
            {
                Assert.That(multiSource.HasBackbeat, Is.False);
                Assert.That(multiSource.TryResolveDifficultyTableEntry(tableEntry(local_only_chart), out BmsSongBar? localBar), Is.True);
                Assert.That(localBar!.BackbeatBundleId, Is.Null);
                Assert.That(multiSource.TryResolveDifficultyTableEntry(tableEntry(backbeat_only_chart), out _), Is.False);
                Assert.That(multiSource.BuildRootSourceBars(context).OfType<BmsBackbeatFolderBar>(), Is.Empty);
            });
        }

        private static void seedLocalFilterDatabase(string filterPath, BMSBeatmapManager manager)
        {
            if (File.Exists(filterPath))
                File.Delete(filterPath);

            using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={filterPath}");
            connection.Open();
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = BmsFilterSchema.CREATE_SONG + BmsFilterSchema.CREATE_SCORE + BmsFilterSchema.CREATE_SCORELOG + BmsFilterSchema.CREATE_INFORMATION;
                cmd.ExecuteNonQuery();
            }

            foreach (BmsChartSummary summary in manager.GetChartSummaryPage(new BmsChartQuery(), null, 200).Items)
            {
                using var insert = connection.CreateCommand();
                insert.CommandText = "INSERT OR REPLACE INTO song (sha256, title, artist, level, mode, notes) VALUES ($sha, $title, $artist, $level, $mode, $notes);";
                insert.Parameters.AddWithValue("$sha", summary.ContentHash);
                insert.Parameters.AddWithValue("$title", summary.Title);
                insert.Parameters.AddWithValue("$artist", summary.Artist);
                insert.Parameters.AddWithValue("$level", summary.PlayLevel);
                insert.Parameters.AddWithValue("$mode", summary.KeyCount);
                insert.Parameters.AddWithValue("$notes", summary.TotalNotes);
                insert.ExecuteNonQuery();
            }
        }

        private BmsBarContext createMultiSourceContext(
            BMSBeatmapManager manager,
            BmsBackbeatIndexRepository backbeatIndex,
            IBackbeatContentSource backbeatContent)
        {
            var folderTree = BmsFolderTree.Build(manager.RootPaths);
            string filterPath = Path.Combine(root, "filter-multisource-" + System.Guid.NewGuid().ToString("N") + ".db");
            seedLocalFilterDatabase(filterPath, manager);
            var sqlQuery = new BmsSqlSongQuery(filterPath, manager);
            var backbeatSource = new BmsBackbeatLibrarySource(manager, backbeatIndex, backbeatContent, isEnabled: true);
            var multiSource = new BmsMultiSourceLibrarySource(new BmsLocalLibrarySource(manager, folderTree, sqlQuery), backbeatSource);

            return new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = folderTree,
                SqlQuery = sqlQuery,
                FilterDatabasePath = filterPath,
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics-multisource.db")),
                LampStore = new BmsLampStore(),
                Realm = null!,
                BackbeatIndexRepository = backbeatSource.IsAvailable ? backbeatIndex : null,
                BackbeatContentSource = backbeatSource.IsAvailable ? backbeatContent : null,
                ActiveSource = multiSource,
            };
        }
    }
}
