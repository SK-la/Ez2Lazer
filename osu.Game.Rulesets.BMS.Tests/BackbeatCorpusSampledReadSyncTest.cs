// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using Realms;

namespace osu.Game.Rulesets.BMS.Tests
{
    /// <summary>
    /// Opt-in real-store test: samples 50 charts from the configured Backbeat SQLite store and exercises
    /// PRA's single-statement enumeration, content-hash caching, incremental index writes and steady-state sync short-circuit.
    /// </summary>
    [TestFixture]
    public class BackbeatCorpusSampledReadSyncTest
    {
        private string directory = null!;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "ez2lazer-corpus-pra-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch
            {
                // Best-effort cleanup of temporary Realm/SQLite files on Windows.
            }
        }

        [Test]
        public void TestRandom50ChartsReadAndSyncFromRealStore()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("EZ2LAZER_BACKBEAT_CORPUS_TEST"), "1", StringComparison.Ordinal))
                Assert.Ignore("Set EZ2LAZER_BACKBEAT_CORPUS_TEST=1 to run the real Backbeat 50-chart sample test.");

            int sampleSize = int.TryParse(Environment.GetEnvironmentVariable("EZ2LAZER_BACKBEAT_SAMPLE_SIZE"), out int parsedSize) && parsedSize > 0
                ? parsedSize
                : 50;
            int seed = int.TryParse(Environment.GetEnvironmentVariable("EZ2LAZER_BACKBEAT_SAMPLE_SEED"), out int parsedSeed)
                ? parsedSeed
                : 20270102;

            using BackbeatSqliteStoreReader reader = BackbeatSqliteStoreReader.OpenFromEnvironment();
            var sw = Stopwatch.StartNew();
            IReadOnlyList<BackbeatBundleEntry> all = reader.EnumerateBmsBundles();
            TestContext.Out.WriteLine($"EnumerateBmsBundles (all): {all.Count} bundles in {sw.ElapsedMilliseconds} ms");
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(sampleSize));

            var rng = new Random(seed);
            var pool = all.ToList();

            for (int i = 0; i < sampleSize; i++)
            {
                int j = i + rng.Next(pool.Count - i);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }

            List<BackbeatBundleEntry> sampled = pool.Take(sampleSize).ToList();
            Assert.That(sampled.Select(b => b.BundleId).Distinct().Count(), Is.EqualTo(sampleSize), "sampling without replacement must yield distinct bundles");

            sw.Restart();
            var opened = new Dictionary<string, BackbeatBmsChart>(StringComparer.Ordinal);
            int totalResources = 0;

            foreach (BackbeatBundleEntry entry in sampled)
            {
                BackbeatBmsChart? chart = reader.TryOpenChart(entry.BundleId);
                Assert.That(chart, Is.Not.Null, $"bundle {entry.BundleId} must be readable");
                Assert.That(chart!.ChartData.Length, Is.GreaterThan(0), $"bundle {entry.BundleId} chart must be non-empty");
                if (!string.IsNullOrEmpty(entry.ChartSha256) && !string.IsNullOrEmpty(chart.Sha256))
                    Assert.That(entry.ChartSha256, Is.EqualTo(chart.Sha256), "enumerated chart_sha256 must match TryOpenChart content hash");
                opened[entry.BundleId] = chart;
                totalResources += chart.GetAvailableResources().Count;
            }

            sw.Stop();
            TestContext.Out.WriteLine($"TryOpenChart for {sampleSize} sampled charts: {sw.ElapsedMilliseconds} ms, total resource refs {totalResources}");

            // Re-opening a subset must return identical bytes and hashes (cache/alias consistency).
            foreach (BackbeatBundleEntry entry in sampled.Take(20))
            {
                BackbeatBmsChart again = reader.TryOpenChart(entry.BundleId)!;
                Assert.That(again.Sha256, Is.EqualTo(opened[entry.BundleId].Sha256));
                Assert.That(again.ChartData.ToArray(), Is.EqualTo(opened[entry.BundleId].ChartData.ToArray()));
            }

            var storage = new NativeStorage(directory);
            using var realm = Task.Run(() => new RealmAccess(storage, "corpus-sample-realm", useDevelopmentVersionedFilenames: false)).GetAwaiter().GetResult();

            void write(Action<Realm> action) => Task.Run(() => realm.Write(action)).GetAwaiter().GetResult();

            write(r => r.Add(new RulesetInfo
            {
                ShortName = "bms",
                Name = "BMS",
                OnlineID = 0,
            }));

            var source = new SampledContentSource(sampled, (id) => opened.TryGetValue(id, out BackbeatBmsChart? cached) ? cloneChart(cached, id) : reader.TryOpenChart(id));
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };

            sw.Restart();
            BackbeatSyncResult first = BmsBackbeatLibrarySynchronizer.SynchronizeAsync(storage, realm, rulesetInfo, source, true, CancellationToken.None)
                                                                      .GetAwaiter().GetResult();
            sw.Stop();
            TestContext.Out.WriteLine($"First sync ({sampleSize} real charts): {sw.ElapsedMilliseconds} ms, Total={first.Total}, Failures={first.Failures}");

            Assert.Multiple(() =>
            {
                Assert.That(first.Succeeded, Is.True);
                Assert.That(first.Total, Is.EqualTo(sampleSize));
            });

            var indexRepo = new BmsBackbeatIndexRepository(BmsStoragePaths.GetBackbeatIndexDatabasePath(storage));
            IReadOnlyList<BmsBackbeatIndexedBundle> indexed = indexRepo.GetAll();
            Assert.That(indexed, Has.Count.EqualTo(sampleSize));
            Assert.That(indexed.Count(b => b.Sha256.Length > 0 || b.Md5.Length > 0), Is.EqualTo(sampleSize));

            int opensAfterFirst = source.OpenCount;
            sw.Restart();
            BackbeatSyncResult second = BmsBackbeatLibrarySynchronizer.SynchronizeAsync(storage, realm, rulesetInfo, source, true, CancellationToken.None)
                                                                      .GetAwaiter().GetResult();
            sw.Stop();
            TestContext.Out.WriteLine($"Second unchanged sync (steady-state): {sw.ElapsedMilliseconds} ms, Changed={second.Changed}, OpenCount delta={source.OpenCount - opensAfterFirst}");

            Assert.Multiple(() =>
            {
                Assert.That(second.Changed, Is.False, "unchanged store snapshot should short-circuit");
                Assert.That(source.OpenCount, Is.EqualTo(opensAfterFirst), "steady-state short-circuit must not reopen charts");
            });

            // Incremental pass: add one more real bundle while simulating an already-computed background statistic
            // on an unchanged row. Incremental index write and sync must not wipe unchanged rows or their statistics.
            Guid firstBeatmapId = BackbeatVirtualLibrary.CreateBeatmapId(sampled[0].BundleId);
            write(r =>
            {
                BeatmapInfo bm = r.Find<BeatmapInfo>(firstBeatmapId)!;
                bm.TotalObjectCount = 4321;
            });

            var previewBefore = indexed.ToDictionary(b => b.BundleId, b => b.PreviewTime, StringComparer.Ordinal);
            var extraEntry = all.First(b => !sampled.Any(s => s.BundleId == b.BundleId));
            BackbeatBmsChart extraChart = reader.TryOpenChart(extraEntry.BundleId)!;
            var extendedEntries = new List<BackbeatBundleEntry>(sampled) { extraEntry };
            var extendedSource = new SampledContentSource(extendedEntries, (id) =>
                id == extraEntry.BundleId ? extraChart : (opened.TryGetValue(id, out BackbeatBmsChart? cached) ? cloneChart(cached, id) : reader.TryOpenChart(id)));

            BackbeatSyncResult third = BmsBackbeatLibrarySynchronizer.SynchronizeAsync(storage, realm, rulesetInfo, extendedSource, true, CancellationToken.None)
                                                                        .GetAwaiter().GetResult();
            IReadOnlyList<BmsBackbeatIndexedBundle> indexedAfter = indexRepo.GetAll();

            Assert.Multiple(() =>
            {
                Assert.That(third.Succeeded, Is.True, $"incremental sync failures={third.Failures}");
                Assert.That(indexedAfter, Has.Count.EqualTo(sampleSize + 1), "incremental snapshot should contain the added bundle");
                Assert.That(indexedAfter.Count(b => b.BundleId == extraEntry.BundleId), Is.EqualTo(1));
                Assert.That(indexedAfter.All(b => b.PreviewTime == previewBefore.GetValueOrDefault(b.BundleId, b.PreviewTime)),
                    Is.True, "unchanged bundles must keep their persisted PreviewTime on incremental sync");
            });

            int preservedCount = Task.Run(() => realm.Run(r => r.Find<BeatmapInfo>(firstBeatmapId)!.TotalObjectCount)).GetAwaiter().GetResult();
            Assert.That(preservedCount, Is.EqualTo(4321), "unchanged bundle must keep background-computed statistics (not reset to -1 or overwritten)");
        }

        private static BackbeatBmsChart cloneChart(BackbeatBmsChart chart, string bundleId)
        {
            // Reuse the inner chart's live reader delegate for asset streams; chart byte buffer is immutable after decompression.
            return new BackbeatBmsChart(bundleId, chart.Description, chart.Extension, chart.ChartData.ToArray(), path => chart.OpenStream(path), chart.GetAvailableResources()) { Sha256 = chart.Sha256, Md5 = chart.Md5 };
        }

        private sealed class SampledContentSource : IBackbeatContentSource
        {
            private readonly IReadOnlyList<BackbeatBundleEntry> entries;
            private readonly Func<string, BackbeatBmsChart?> openChart;

            public SampledContentSource(IReadOnlyList<BackbeatBundleEntry> entries, Func<string, BackbeatBmsChart?> openChart)
            {
                this.entries = entries;
                this.openChart = openChart;
            }

            public int OpenCount { get; private set; }

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles() => entries;

            public BackbeatBmsChart? TryOpenChart(string bundleId)
            {
                OpenCount++;
                return openChart(bundleId);
            }
        }
    }
}
