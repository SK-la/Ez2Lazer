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
        public void TestMergedSourcePrefersLocalCopyAndHidesDuplicateBackbeatEntry()
        {
            BMSBeatmapManager manager = createLocalLibrary(("shared.bms", "Shared Anthem", shared_chart));
            BmsBackbeatIndexRepository backbeatIndex = createBackbeatIndex(
                (shared_bundle_id, "Shared Anthem", shared_chart, 7),
                (bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart, 7));
            var backbeatContent = new CountingBackbeatSource(
                (shared_bundle_id, "Shared Anthem", shared_chart),
                (bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart));

            BmsBarContext context = createMergedContext(manager, backbeatIndex, backbeatContent);
            var merged = (BmsMergedLibrarySource)context.ActiveSource;

            Assert.Multiple(() =>
            {
                Assert.That(merged.Kind, Is.EqualTo(BmsLibrarySource.Merged));

                // Table matching resolves the shared entry to local plain BMS, the other to Backbeat.
                Assert.That(merged.TryResolveDifficultyTableEntry(tableEntry(shared_chart), out BmsSongBar? sharedBar), Is.True);
                Assert.That(sharedBar!.BackbeatBundleId, Is.Null);

                Assert.That(merged.TryResolveDifficultyTableEntry(tableEntry(backbeat_only_chart), out BmsSongBar? bbOnlyBar), Is.True);
                Assert.That(bbOnlyBar!.BackbeatBundleId, Is.EqualTo(bb_only_bundle_id));

                // Root shows the local folder plus one Backbeat folder containing only non-local copies.
                IReadOnlyList<BmsBar> rootBars = merged.BuildRootSourceBars(context);
                Assert.That(rootBars.OfType<BmsFolderBar>().All(folder => folder.FullPath == Path.Combine(root, "library")), Is.True);
                Assert.That(rootBars.OfType<BmsMergedBackbeatOnlyBar>().Count(), Is.EqualTo(1));

                var bbBar = rootBars.OfType<BmsMergedBackbeatOnlyBar>().Single();
                var bbRows = bbBar.GetChildren(context).Cast<BmsSongBar>().ToList();
                Assert.That(bbRows.Select(row => row.BackbeatBundleId), Is.EqualTo(new[] { bb_only_bundle_id }));

                // Search merges both sides without the duplicate local chart appearing twice.
                BmsBarPage search = merged.Search(context, "Shared Anthem", null, 50);
                Assert.That(search.Bars, Has.Count.EqualTo(1));
            });
        }

        [Test]
        public void TestMergedSourceAutomaticallyUsesLocalAfterLaterImportAndSharesScoreHash()
        {
            // Initially only Backbeat has the chart.
            BMSBeatmapManager manager = createLocalLibrary();
            BmsBackbeatIndexRepository backbeatIndex = createBackbeatIndex(
                (shared_bundle_id, "Shared Anthem", shared_chart, 7),
                (bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart, 7));
            var backbeatContent = new CountingBackbeatSource(
                (shared_bundle_id, "Shared Anthem", shared_chart),
                (bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart));

            BmsBarContext before = createMergedContext(manager, backbeatIndex, backbeatContent);
            var mergedBefore = (BmsMergedLibrarySource)before.ActiveSource;

            Assert.That(mergedBefore.TryResolveDifficultyTableEntry(tableEntry(shared_chart), out BmsSongBar? fromBackbeat), Is.True);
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
            BmsBarContext after = createMergedContext(manager, backbeatIndex, backbeatContent);
            var mergedAfter = (BmsMergedLibrarySource)after.ActiveSource;

            Assert.That(mergedAfter.TryResolveDifficultyTableEntry(tableEntry(shared_chart), out BmsSongBar? nowLocal), Is.True);
            Assert.That(nowLocal!.BackbeatBundleId, Is.Null, "the shared song switches to the local plain BMS entry");
            Assert.That(nowLocal.Summary.ContentHash, Is.EqualTo(backbeatContentHash), "both sides share the same content hash used for scores and lamps");
            Assert.That(mergedAfter.BuildRootSourceBars(after).OfType<BmsMergedBackbeatOnlyBar>().Count(), Is.EqualTo(1), "only the Backbeat-exclusive song stays in the Backbeat folder");

            // Even a stale Backbeat row explicitly resolves playback to the local file.
            Assert.That(mergedAfter.TryResolvePlayback(fromBackbeat, null!, null!, out _, out string chartPath, out BMSChartCache? cache, out var provider), Is.True);
            Assert.That(chartPath, Is.EqualTo(localFile));
            Assert.That(cache, Is.Not.Null);
            Assert.That(provider, Is.Null, "local playback uses filesystem resources instead of Backbeat");
        }

        [Test]
        public void TestMergedSourceWorksWithoutBackbeatEnabled()
        {
            BMSBeatmapManager manager = createLocalLibrary(("local.bms", "Local Exclusive", local_only_chart));
            BmsBackbeatIndexRepository backbeatIndex = createBackbeatIndex(
                (bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart, 7));
            var backbeatContent = new CountingBackbeatSource((bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart));

            var folderTree = BmsFolderTree.Build(manager.RootPaths);
            string filterPath = Path.Combine(root, "filter-merged-off.db");
            var localSource = new BmsLocalLibrarySource(manager, folderTree, new BmsSqlSongQuery(filterPath, manager));
            var backbeatSource = new BmsBackbeatLibrarySource(manager, backbeatIndex, backbeatContent, isEnabled: false);
            var merged = new BmsMergedLibrarySource(localSource, backbeatSource);

            var context = new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = folderTree,
                SqlQuery = new BmsSqlSongQuery(filterPath, manager),
                FilterDatabasePath = filterPath,
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics-merged-off.db")),
                LampStore = new BmsLampStore(),
                Realm = null!,
                ActiveSource = merged,
            };

            Assert.Multiple(() =>
            {
                Assert.That(merged.HasBackbeat, Is.False);
                Assert.That(merged.TryResolveDifficultyTableEntry(tableEntry(local_only_chart), out BmsSongBar? localBar), Is.True);
                Assert.That(localBar!.BackbeatBundleId, Is.Null);
                Assert.That(merged.TryResolveDifficultyTableEntry(tableEntry(backbeat_only_chart), out _), Is.False);
                Assert.That(merged.BuildRootSourceBars(context).OfType<BmsMergedBackbeatOnlyBar>(), Is.Empty);
            });
        }


        private BmsBarContext createMergedContext(
            BMSBeatmapManager manager,
            BmsBackbeatIndexRepository backbeatIndex,
            IBackbeatContentSource backbeatContent)
        {
            var folderTree = BmsFolderTree.Build(manager.RootPaths);
            string filterPath = Path.Combine(root, "filter-merged.db");
            var sqlQuery = new BmsSqlSongQuery(filterPath, manager);
            var backbeatSource = new BmsBackbeatLibrarySource(manager, backbeatIndex, backbeatContent, isEnabled: true);
            var mergedSource = new BmsMergedLibrarySource(new BmsLocalLibrarySource(manager, folderTree, sqlQuery), backbeatSource);

            return new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = folderTree,
                SqlQuery = sqlQuery,
                FilterDatabasePath = filterPath,
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics-merged.db")),
                LampStore = new BmsLampStore(),
                Realm = null!,
                BackbeatIndexRepository = backbeatSource.IsAvailable ? backbeatIndex : null,
                BackbeatContentSource = backbeatSource.IsAvailable ? backbeatContent : null,
                ActiveSource = mergedSource,
            };
        }
    }
}
