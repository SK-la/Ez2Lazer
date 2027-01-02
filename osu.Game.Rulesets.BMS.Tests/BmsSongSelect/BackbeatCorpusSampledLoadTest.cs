// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    /// <summary>
    /// Opt-in real-store test for PR B: samples 50 charts from the configured Backbeat store and verifies
    /// song-select bundle caching, hash-index table matching and command query counts on real entries.
    /// </summary>
    [TestFixture]
    public class BackbeatCorpusSampledLoadTest
    {
        private string root = null!;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "ez2lazer-corpus-prb-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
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
                // Best-effort cleanup on Windows.
            }
        }

        [Test]
        public void TestRandom50ChartsLoadAndMatch()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("EZ2LAZER_BACKBEAT_CORPUS_TEST"), "1", StringComparison.Ordinal))
                Assert.Ignore("Set EZ2LAZER_BACKBEAT_CORPUS_TEST=1 to run the 50-chart Backbeat song-select test.");

            int sampleSize = int.TryParse(Environment.GetEnvironmentVariable("EZ2LAZER_BACKBEAT_SAMPLE_SIZE"), out int parsedSize) && parsedSize > 0
                ? parsedSize
                : 50;
            int seed = int.TryParse(Environment.GetEnvironmentVariable("EZ2LAZER_BACKBEAT_SAMPLE_SEED"), out int parsedSeed)
                ? parsedSeed
                : 20270102;

            string configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "backbeat", "backbeat.toml");
            Assert.That(File.Exists(configPath), Is.True);

            string? storeDir = File.ReadLines(configPath)
                                  .Select(l => l.Trim())
                                  .Where(l => l.StartsWith("path", StringComparison.OrdinalIgnoreCase))
                                  .Select(l => l.Split('=', 2)[1].Trim().Trim('\'', '"'))
                                  .FirstOrDefault();
            Assert.That(storeDir, Is.Not.Null.And.Not.Empty);
            string dbPath = Path.Combine(storeDir!, "backbeat.db");

            using BackbeatSqliteStoreReader reader = new BackbeatSqliteStoreReader(dbPath);
            IReadOnlyList<BackbeatBundleEntry> all = reader.EnumerateBmsBundles();
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(sampleSize));

            var rng = new Random(seed);
            var pool = all.ToList();

            for (int i = 0; i < sampleSize; i++)
            {
                int j = i + rng.Next(pool.Count - i);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }

            List<BackbeatBundleEntry> sampled = pool.Take(sampleSize).ToList();
            string storeIdentity = "sample-store-50";

            var indexBundles = sampled.Select(b =>
            {
                string title = string.IsNullOrWhiteSpace(b.Description) ? b.BundleId : b.Description;
                string ext = string.IsNullOrWhiteSpace(b.Extension) ? "bms" : b.Extension;
                string sha = BmsContentHash.LooksLikeSha256(b.ChartSha256) ? b.ChartSha256.ToLowerInvariant() : string.Empty;
                return new BmsBackbeatIndexedBundle(
                    b.BundleId,
                    storeIdentity,
                    title,
                    string.Empty,
                    b.Description,
                    ext,
                    7,
                    0,
                    sha,
                    string.Empty,
                    BmsBackbeatIndexedBundle.ComputeRevision(b),
                    DateTime.UtcNow.Ticks);
            }).ToList();

            var repo = new BmsBackbeatIndexRepository(Path.Combine(root, BmsStoragePaths.BACKBEAT_INDEX_DATABASE_FILE));
            repo.ReplaceStoreSnapshot(storeIdentity, indexBundles);

            var manager = new BMSBeatmapManager(Path.Combine(root, "local"));
            manager.LoadCache();

            IBackbeatContentSource contentSource = new ReaderContentAdapter(reader);
            var backbeatSource = new BmsBackbeatLibrarySource(manager, repo, contentSource, isEnabled: true);
            string filterPath = Path.Combine(root, "filter.db");
            var folderTree = BmsFolderTree.Build(manager.RootPaths);
            var context = new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = folderTree,
                SqlQuery = new BmsSqlSongQuery(filterPath, manager),
                FilterDatabasePath = filterPath,
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics.db")),
                LampStore = new BmsLampStore(),
                Realm = null!,
                BackbeatIndexRepository = repo,
                BackbeatContentSource = contentSource,
                ActiveSource = backbeatSource,
            };

            var sw = Stopwatch.StartNew();
            bool countedOk = backbeatSource.TryCountCharts(context, false, out int initialCount);

            // Sync-revision cache invalidation: replace snapshot with 51 bundles and require CountCharts to see 51,
            // proving cached bundle lists do not stay stale after the index changes.
            var extraSample = all.First(b => sampled.All(s => s.BundleId != b.BundleId));
            string extraExt = string.IsNullOrWhiteSpace(extraSample.Extension) ? "bms" : extraSample.Extension.TrimStart('.');
            string extraSha = BmsContentHash.LooksLikeSha256(extraSample.ChartSha256) ? extraSample.ChartSha256.ToLowerInvariant() : string.Empty;
            string extraTitle = string.IsNullOrWhiteSpace(extraSample.Description) ? extraSample.BundleId : extraSample.Description;
            var extraBundle = new BmsBackbeatIndexedBundle(
                extraSample.BundleId,
                storeIdentity,
                extraTitle,
                string.Empty,
                extraSample.Description,
                extraExt,
                7,
                0,
                extraSha,
                string.Empty,
                BmsBackbeatIndexedBundle.ComputeRevision(extraSample),
                DateTime.UtcNow.Ticks);

            var expanded = new List<BmsBackbeatIndexedBundle>(indexBundles) { extraBundle };
            repo.ReplaceStoreSnapshot(storeIdentity, expanded);

            int afterInsertCount = backbeatSource.CountCharts(context, false);

            // Hash-index matching on the original sampled entries: verify both presence and content hash identity.
            int resolved = 0;
            int tableLookups = 0;

            foreach (var entry in indexBundles.Where(b => b.Sha256.Length == 64))
            {
                tableLookups++;
                if (backbeatSource.TryResolveDifficultyTableEntry(new BmsTableEntry { Sha256 = entry.Sha256, Title = entry.Title }, out BmsSongBar? bar)
                    && bar != null
                    && bar.BackbeatBundleId != null
                    && bar.Summary.ContentHash == entry.Sha256)
                    resolved++;
            }

            // Command COUNT must agree with actual unpaged results of the same predicate, and 0 for false predicates.
            int cmdCount = backbeatSource.CountCommandMatches(context, "level = 0", true);
            BmsBarPage page = backbeatSource.ExecuteCommand(context, "level = 0", true, null, 150);
            int zeroCount = backbeatSource.CountCommandMatches(context, "level > 999999", true);
            sw.Stop();

            TestContext.Out.WriteLine($"PRB 50-sample results: initialCount={initialCount}, afterInsertCount={afterInsertCount}, table matched {resolved}/{tableLookups} with matching hash, cmdCount={cmdCount}, pageBars={page.Bars.Count}, zeroCount={zeroCount}, elapsed={sw.ElapsedMilliseconds} ms");

            Assert.Multiple(() =>
            {
                Assert.That(countedOk, Is.True);
                Assert.That(initialCount, Is.EqualTo(sampleSize));
                Assert.That(afterInsertCount, Is.EqualTo(sampleSize + 1), "bundle cache must invalidate on sync_revision change and reflect the added bundle");
                Assert.That(tableLookups, Is.GreaterThan(0), "expected sampled store bundles to carry sha256 hashes");
                Assert.That(resolved, Is.EqualTo(tableLookups), "every sampled sha256 must resolve to a row with the same content hash");
                Assert.That(cmdCount, Is.GreaterThan(0));
                Assert.That(cmdCount, Is.EqualTo(page.Bars.Count), "direct COUNT must match actual command query results");
                Assert.That(zeroCount, Is.EqualTo(0), "false predicate must count 0 rows");
            });
        }

        private sealed class ReaderContentAdapter : IBackbeatContentSource
        {
            private readonly BackbeatSqliteStoreReader reader;

            public ReaderContentAdapter(BackbeatSqliteStoreReader reader) => this.reader = reader;

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles() => reader.EnumerateBmsBundles();

            public BackbeatBmsChart? TryOpenChart(string bundleId) => reader.TryOpenChart(bundleId);
        }
    }
}
