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

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    /// <summary>
    /// Opt-in real-corpus test for PR D: samples 50 real Backbeat charts and verifies artwork resolution through
    /// BmsArtworkResolver + IBmsChartResourceProvider streams, plus real PreviewTime persistence into index and Realm.
    /// </summary>
    [TestFixture]
    public class BmsArtworkCorpusSampledTest
    {
        private string directory = null!;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "ez2lazer-corpus-prd-" + Guid.NewGuid().ToString("N"));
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
                // Best-effort cleanup on Windows.
            }
        }

        [Test]
        public void TestRandom50ArtworkProvidersAndPreviewTime()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("EZ2LAZER_BACKBEAT_CORPUS_TEST"), "1", StringComparison.Ordinal))
                Assert.Ignore("Set EZ2LAZER_BACKBEAT_CORPUS_TEST=1 to run the 50-chart artwork/PreviewTime test.");

            int sampleSize = int.TryParse(Environment.GetEnvironmentVariable("EZ2LAZER_BACKBEAT_SAMPLE_SIZE"), out int parsedSize) && parsedSize > 0
                ? parsedSize
                : 50;
            int seed = int.TryParse(Environment.GetEnvironmentVariable("EZ2LAZER_BACKBEAT_SAMPLE_SEED"), out int parsedSeed)
                ? parsedSeed
                : 20270102;

            using BackbeatSqliteStoreReader reader = BackbeatSqliteStoreReader.OpenFromEnvironment();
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
            int resolvedListArtwork = 0;
            int resolvedStageBackground = 0;
            int openedArtworkStreams = 0;
            var sw = Stopwatch.StartNew();

            foreach (BackbeatBundleEntry entry in sampled)
            {
                BackbeatBmsChart? chart = reader.TryOpenChart(entry.BundleId);
                Assert.That(chart, Is.Not.Null, $"bundle {entry.BundleId} must open");
                IBmsChartResourceProvider provider = chart!;

                string? listArtwork = BmsArtworkResolver.ResolveListArtwork(provider);
                string? stageBackground = BmsArtworkResolver.ResolveStageBackground(provider, null);
                if (!string.IsNullOrEmpty(listArtwork))
                    resolvedListArtwork++;
                if (!string.IsNullOrEmpty(stageBackground))
                    resolvedStageBackground++;

                foreach (string? artworkPath in new[] { listArtwork, stageBackground }.Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    using Stream? stream = provider.OpenStream(artworkPath!);
                    Assert.That(stream, Is.Not.Null, $"resolved artwork '{artworkPath}' of {entry.BundleId} must open a stream");
                    var buffer = new byte[16];
                    int read = stream!.Read(buffer, 0, buffer.Length);
                    Assert.That(read, Is.GreaterThan(0), "artwork stream must contain bytes");
                    openedArtworkStreams++;
                }
            }

            sw.Stop();
            TestContext.Out.WriteLine($"Artwork resolution over {sampleSize} real charts: listArtwork={resolvedListArtwork}, stageBackground={resolvedStageBackground}, verifiedStreams={openedArtworkStreams} in {sw.ElapsedMilliseconds} ms");
            Assert.Multiple(() =>
            {
                Assert.That(openedArtworkStreams, Is.GreaterThan(0), "expected at least some sampled charts to have resolvable artwork");
                Assert.That(resolvedListArtwork, Is.GreaterThan(0), "list artwork resolution must find covers on real BMS bundles (guards cover-only regressions)");
            });

            // PreviewTime persistence comes from the #462 baseline; verify end-to-end index/Realm/summary PreviewTime
            // consistency for the data source that PR D's preview-start wiring reads on Backbeat rows.
            var storage = new NativeStorage(directory);
            using var realm = Task.Run(() => new RealmAccess(storage, "corpus-artwork-realm", useDevelopmentVersionedFilenames: false)).GetAwaiter().GetResult();

            void write(Action<Realm> action) => Task.Run(() => realm.Write(action)).GetAwaiter().GetResult();

            write(r => r.Add(new RulesetInfo
            {
                ShortName = "bms",
                Name = "BMS",
                OnlineID = 0,
            }));

            var contentSource = new SampledContentSource(sampled, reader);
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            BackbeatSyncResult syncResult = BmsBackbeatLibrarySynchronizer.SynchronizeAsync(storage, realm, rulesetInfo, contentSource, true, CancellationToken.None)
                                                                           .GetAwaiter().GetResult();
            Assert.That(syncResult.Succeeded, Is.True, $"sync failures={syncResult.Failures}");

            var repo = new BmsBackbeatIndexRepository(BmsStoragePaths.GetBackbeatIndexDatabasePath(storage));
            Dictionary<string, BmsBackbeatIndexedBundle> indexed = repo.GetAll().ToDictionary(b => b.BundleId, StringComparer.Ordinal);
            Assert.That(indexed, Has.Count.EqualTo(sampleSize));

            int nonNegativePreviewCount = 0;
            int mismatchCount = 0;

            foreach (BackbeatBundleEntry entry in sampled)
            {
                BackbeatBmsChart chart = reader.TryOpenChart(entry.BundleId)!;
                string virtualPath = BackbeatVirtualLibrary.GetVirtualChartPath(entry.BundleId, entry.Extension);
                int expectedPreview = BmsChartFileParser.TryParseBytes(chart.ChartData.ToArray(), virtualPath)?.BeatmapInfo.Metadata.PreviewTime ?? -1;
                int actualPreview = indexed[entry.BundleId].PreviewTime;

                if (expectedPreview >= 0)
                    nonNegativePreviewCount++;
                if (actualPreview != expectedPreview)
                    mismatchCount++;

                // ToChartSummary must carry PreviewTime too.
                Assert.That(indexed[entry.BundleId].ToChartSummary().PreviewTime, Is.EqualTo(expectedPreview));
            }

            Task.Run(() => realm.Run(r =>
            {
                foreach (BackbeatBundleEntry entry in sampled)
                {
                    Guid id = BackbeatVirtualLibrary.CreateBeatmapId(entry.BundleId);
                    BeatmapInfo? beatmap = r.Find<BeatmapInfo>(id);
                    Assert.That(beatmap, Is.Not.Null, $"Realm beatmap for {entry.BundleId} must exist");
                    Assert.That(beatmap!.Metadata.PreviewTime, Is.EqualTo(indexed[entry.BundleId].PreviewTime), "Realm and index PreviewTime must match");
                }
            })).GetAwaiter().GetResult();

            TestContext.Out.WriteLine($"PreviewTime verification: nonNegativePreviewCount={nonNegativePreviewCount}/{sampleSize}, mismatches={mismatchCount}");
            Assert.That(mismatchCount, Is.Zero, "index PreviewTime must equal decoder-computed PreviewTime for every sampled chart");

        }

        private sealed class SampledContentSource : IBackbeatContentSource
        {
            private readonly IReadOnlyList<BackbeatBundleEntry> entries;
            private readonly BackbeatSqliteStoreReader reader;

            public SampledContentSource(IReadOnlyList<BackbeatBundleEntry> entries, BackbeatSqliteStoreReader reader)
            {
                this.entries = entries;
                this.reader = reader;
            }

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles() => entries;

            public BackbeatBmsChart? TryOpenChart(string bundleId) => reader.TryOpenChart(bundleId);
        }
    }
}
