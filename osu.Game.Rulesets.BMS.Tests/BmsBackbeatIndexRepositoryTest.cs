// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Platform;
using osu.Game.Database;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsBackbeatIndexRepositoryTest
    {
        private const string bundle_a = "b-0000000000000000000000000000000000000000000000000000000000000001";
        private const string bundle_b = "b-0000000000000000000000000000000000000000000000000000000000000002";
        private const string bundle_c = "b-0000000000000000000000000000000000000000000000000000000000000003";

        private const string chart_seven_v1 = "#TITLE Alpha Song Lv.10\n#WAV01 hit.wav\n#00111:01\n#00116:01\n#00119:01\n";
        private const string chart_seven_v2 = "#TITLE Alpha Song Lv.10\n#WAV01 hit.wav\n#00111:01\n#00116:01\n#00119:01\n#00211:01\n";
        private const string chart_five = "#TITLE Beta Song Lv.5\n#WAV01 hit.wav\n#00111:01\n#00115:01\n";

        private string root = null!;
        private NativeStorage storage = null!;
        private RealmAccess realm = null!;
        private RulesetInfo bmsRulesetInfo = null!;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-bb-index-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            storage = new NativeStorage(root);
            realm = Task.Run(() => new RealmAccess(storage, "backbeat-index-test", useDevelopmentVersionedFilenames: false)).GetAwaiter().GetResult();
            bmsRulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS", OnlineID = 0 };
            Task.Run(() => realm.Write(r => r.Add(new RulesetInfo { ShortName = "bms", Name = "BMS", OnlineID = 0 }, update: true))).GetAwaiter().GetResult();
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            realm.Dispose();

            try
            {
                Directory.Delete(root, true);
            }
            catch
            {
                // Temp directory cleanup is best-effort on Windows.
            }
        }

        [SetUp]
        public void SetUp()
        {
            BmsBackbeatLibrarySynchronizer.RemoveAllAsync(storage, realm).GetAwaiter().GetResult();
        }

        [Test]
        public void TestSchemaAndSnapshotUpsertAndContentHashLookup()
        {
            string dbPath = BmsStoragePaths.GetBackbeatIndexDatabasePath(storage);
            Assert.That(Path.GetFileName(dbPath), Is.EqualTo(BmsStoragePaths.BACKBEAT_INDEX_DATABASE_FILE));

            var repo = new BmsBackbeatIndexRepository(dbPath);
            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_seven_v1));

            repo.ReplaceStoreSnapshot("store-1", new[]
            {
                new BmsBackbeatIndexedBundle(bundle_a, "store-1", "Alpha Song Lv.10", "Backbeat", "Alpha Song Lv.10", "bms", 8, 10, hashes.Sha256, hashes.Md5, "Alpha Song Lv.10|bms",
                    DateTime.UtcNow.Ticks),
            });

            Assert.Multiple(() =>
            {
                Assert.That(repo.BundleCount, Is.EqualTo(1));
                Assert.That(repo.GetStoreIdentity(), Is.EqualTo("store-1"));
                Assert.That(repo.TryGetByBundleId(bundle_a, out BmsBackbeatIndexedBundle byId), Is.True);
                Assert.That(byId.Title, Is.EqualTo("Alpha Song Lv.10"));
                Assert.That(repo.TryGetByContentHash(hashes.Sha256.ToUpperInvariant(), out BmsBackbeatIndexedBundle bySha), Is.True);
                Assert.That(bySha.BundleId, Is.EqualTo(bundle_a));
                Assert.That(repo.TryGetByContentHash(hashes.Md5.ToUpperInvariant(), out BmsBackbeatIndexedBundle byMd5), Is.True);
                Assert.That(byMd5.BundleId, Is.EqualTo(bundle_a));
            });
        }

        [Test]
        public void TestMigratesOlderSchemaAndPersistsDecodedMetadata()
        {
            string dbPath = Path.Combine(root, $"backbeat-index-v1-{Guid.NewGuid():N}.sqlite");

            using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath};Pooling=False"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = @"
CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
CREATE TABLE bundles (
    bundle_id TEXT PRIMARY KEY,
    store_identity TEXT NOT NULL,
    title TEXT NOT NULL,
    artist TEXT NOT NULL,
    description TEXT NOT NULL,
    extension TEXT NOT NULL,
    key_count INTEGER NOT NULL,
    play_level INTEGER NOT NULL,
    sha256 TEXT NOT NULL,
    md5 TEXT NOT NULL,
    revision TEXT NOT NULL,
    updated_utc_ticks INTEGER NOT NULL
);
INSERT INTO meta VALUES ('schema_version', '1'), ('store_identity', 'store-A');
INSERT INTO bundles VALUES ('b-0000000000000000000000000000000000000000000000000000000000000001', 'store-A', 'Old', 'Old Artist', 'Old description', 'bms', 7, 3, '', '', 'Old|bms', 1);";
                command.ExecuteNonQuery();
            }

            var repository = new BmsBackbeatIndexRepository(dbPath);
            Assert.That(repository.TryGetByBundleId(bundle_a, out BmsBackbeatIndexedBundle oldRow), Is.True);
            Assert.That(oldRow.FeatureTags, Is.Empty);

            repository.ReplaceStoreSnapshot("store-A", new[]
            {
                oldRow with
                {
                    Title = "Dance with me",
                    Artist = "SOMON",
                    SubTitle = "[DP 202THER]",
                    Genre = "TRANCE",
                    Rank = 3,
                    Bpm = 145,
                    Duration = 120000,
                    TotalNotes = 3,
                    EndTimeObjectCount = 1,
                    BackgroundFile = "title.bmp",
                    FeatureTags = "bms key7 ln",
                    PreviewTime = 4500,
                },
            });

            Assert.That(repository.TryGetByBundleId(bundle_a, out BmsBackbeatIndexedBundle indexed), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(indexed.Title, Is.EqualTo("Dance with me"));
                Assert.That(indexed.Artist, Is.EqualTo("SOMON"));
                Assert.That(indexed.SubTitle, Is.EqualTo("[DP 202THER]"));
                Assert.That(indexed.Genre, Is.EqualTo("TRANCE"));
                Assert.That(indexed.Rank, Is.EqualTo(3));
                Assert.That(indexed.Bpm, Is.EqualTo(145));
                Assert.That(indexed.Duration, Is.EqualTo(120000));
                Assert.That(indexed.TotalNotes, Is.EqualTo(3));
                Assert.That(indexed.EndTimeObjectCount, Is.EqualTo(1));
                Assert.That(indexed.BackgroundFile, Is.EqualTo("title.bmp"));
                Assert.That(indexed.FeatureTags, Is.EqualTo("bms key7 ln"));
                Assert.That(indexed.PreviewTime, Is.EqualTo(4500));
            });

            Assert.That(repository.QueryPage("SOMON", null, BmsChartSort.Title, 0, 10).Items, Has.Count.EqualTo(1));
        }

        [Test]
        public void TestDefensiveBundleIdDeduplicationKeepsLastValidAndSkipsMalformed()
        {
            var repo = new BmsBackbeatIndexRepository(BmsStoragePaths.GetBackbeatIndexDatabasePath(storage));
            BmsContentHashes h1 = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_seven_v1));
            BmsContentHashes h2 = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_seven_v2));

            repo.ReplaceStoreSnapshot("store-1", new[]
            {
                new BmsBackbeatIndexedBundle("   ", "store-1", "Bad", "Backbeat", "Bad", "bms", 7, 1, h1.Sha256, h1.Md5, "Bad|bms", 1),
                new BmsBackbeatIndexedBundle(bundle_a, "store-1", "First Title", "Backbeat", "First Title", "bms", 7, 1, h1.Sha256, h1.Md5, "First Title|bms", 1),
                new BmsBackbeatIndexedBundle(bundle_a, "store-1", "Second Title", "Backbeat", "Second Title", "bme", 8, 12, h2.Sha256, h2.Md5, "Second Title|bme", 2),
            });

            Assert.Multiple(() =>
            {
                Assert.That(repo.BundleCount, Is.EqualTo(1));
                Assert.That(repo.TryGetByBundleId(bundle_a, out BmsBackbeatIndexedBundle item), Is.True);
                Assert.That(item.Title, Is.EqualTo("Second Title"));
                Assert.That(item.Sha256, Is.EqualTo(h2.Sha256));
                Assert.That(item.KeyCount, Is.EqualTo(8));
            });
        }

        [Test]
        public void TestQueryPageSearchKeyCountFilterSortAndRandom()
        {
            var repo = new BmsBackbeatIndexRepository(BmsStoragePaths.GetBackbeatIndexDatabasePath(storage));
            BmsContentHashes hA = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_seven_v1));
            BmsContentHashes hB = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_five));

            repo.ReplaceStoreSnapshot("store-1", new[]
            {
                new BmsBackbeatIndexedBundle(bundle_a, "store-1", "Alpha Lv.10", "Backbeat", "Alpha Lv.10", "bms", 8, 10, hA.Sha256, hA.Md5, "Alpha Lv.10|bms", 1),
                new BmsBackbeatIndexedBundle(bundle_b, "store-1", "Beta Lv.5", "Backbeat", "Beta Lv.5", "bms", 5, 5, hB.Sha256, hB.Md5, "Beta Lv.5|bms", 1),
                new BmsBackbeatIndexedBundle(bundle_c, "store-1", "Gamma Lv.12", "Backbeat", "Gamma Lv.12", "bme", 8, 12, hA.Sha256, hA.Md5, "Gamma Lv.12|bme", 1),
            });

            var (page1, next1) = repo.QueryPage(null, new[] { 8 }, BmsChartSort.Level, 0, 1);
            var (page2, next2) = repo.QueryPage(null, new[] { 8 }, BmsChartSort.Level, next1!.Value, 1);
            var (searchPage, _) = repo.QueryPage("beta", null, BmsChartSort.Title, 0, 10);
            BmsBackbeatIndexedBundle? randomFiveKey = repo.GetRandom(null, new[] { 5 }, new Random(42));

            Assert.Multiple(() =>
            {
                Assert.That(page1.Select(b => b.BundleId), Is.EqualTo(new[] { bundle_a }));
                Assert.That(next1, Is.EqualTo(1));
                Assert.That(page2.Select(b => b.BundleId), Is.EqualTo(new[] { bundle_c }));
                Assert.That(next2, Is.Null);
                Assert.That(searchPage.Select(b => b.BundleId), Is.EqualTo(new[] { bundle_b }));
                Assert.That(randomFiveKey?.BundleId, Is.EqualTo(bundle_b));
            });
        }

        [Test]
        public void TestSynchronizerPopulatesBackbeatIndexAndReusesCachedHashesWhenUnchanged()
        {
            var source = new FakeBackbeatSource(
                new BackbeatBundleEntry(bundle_a, "Alpha Song Lv.10", "bms"),
                new BackbeatBundleEntry(bundle_b, "Beta Song Lv.5", "bms"))
            {
                Charts =
                {
                    [bundle_a] = chart_seven_v1,
                    [bundle_b] = chart_five,
                },
            };

            BackbeatSyncResult first = BmsBackbeatLibrarySynchronizer
                                       .SynchronizeAsync(storage, realm, bmsRulesetInfo, source, "store-A", force: true, CancellationToken.None)
                                       .GetAwaiter().GetResult();

            Assert.That(first.Succeeded, Is.True);
            Assert.That(source.OpenCount, Is.EqualTo(2));

            var repo = new BmsBackbeatIndexRepository(BmsStoragePaths.GetBackbeatIndexDatabasePath(storage));
            Assert.That(repo.BundleCount, Is.EqualTo(2));
            Assert.That(repo.GetStoreIdentity(), Is.EqualTo("store-A"));

            // Second forced sync with the same store identity and unchanged bundles reuses cached hashes without reopening charts.
            BackbeatSyncResult second = BmsBackbeatLibrarySynchronizer
                                        .SynchronizeAsync(storage, realm, bmsRulesetInfo, source, "store-A", force: true, CancellationToken.None)
                                        .GetAwaiter().GetResult();

            Assert.That(second.Succeeded, Is.True);
            Assert.That(source.OpenCount, Is.EqualTo(2), "unchanged bundles must reuse cached hashes from index-Backbeat.sqlite");
        }

        [Test]
        public void TestSynchronizerRebuildsCleanlyWhenStoreIdentityChanges()
        {
            var source = new FakeBackbeatSource(new BackbeatBundleEntry(bundle_a, "Alpha Song Lv.10", "bms"))
            {
                Charts = { [bundle_a] = chart_seven_v1 },
            };

            BmsBackbeatLibrarySynchronizer
                .SynchronizeAsync(storage, realm, bmsRulesetInfo, source, "store-A", force: true, CancellationToken.None)
                .GetAwaiter().GetResult();

            var repo = new BmsBackbeatIndexRepository(BmsStoragePaths.GetBackbeatIndexDatabasePath(storage));
            BmsContentHashes v1Hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_seven_v1));
            Assert.That(repo.TryGetByBundleId(bundle_a, out BmsBackbeatIndexedBundle firstIndexed), Is.True);
            Assert.That(firstIndexed.Sha256, Is.EqualTo(v1Hashes.Sha256));

            // Pointing to a different store with updated content under the same bundle_id must rebuild hashes cleanly.
            source.Charts[bundle_a] = chart_seven_v2;
            BmsBackbeatLibrarySynchronizer
                .SynchronizeAsync(storage, realm, bmsRulesetInfo, source, "store-B", force: true, CancellationToken.None)
                .GetAwaiter().GetResult();

            BmsContentHashes v2Hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_seven_v2));
            Assert.Multiple(() =>
            {
                Assert.That(repo.GetStoreIdentity(), Is.EqualTo("store-B"));
                Assert.That(source.OpenCount, Is.EqualTo(2), "store identity switch must re-read bundles");
                Assert.That(repo.TryGetByBundleId(bundle_a, out BmsBackbeatIndexedBundle rebuilt), Is.True);
                Assert.That(rebuilt.Sha256, Is.EqualTo(v2Hashes.Sha256));
            });
        }

        [Test]
        public void TestSynchronizerRetainsPreviousIndexOnTransientEnumerationFailure()
        {
            var source = new FakeBackbeatSource(new BackbeatBundleEntry(bundle_a, "Alpha Song Lv.10", "bms"))
            {
                Charts = { [bundle_a] = chart_seven_v1 },
            };

            BmsBackbeatLibrarySynchronizer
                .SynchronizeAsync(storage, realm, bmsRulesetInfo, source, "store-A", force: true, CancellationToken.None)
                .GetAwaiter().GetResult();

            var repo = new BmsBackbeatIndexRepository(BmsStoragePaths.GetBackbeatIndexDatabasePath(storage));
            Assert.That(repo.BundleCount, Is.EqualTo(1));

            source.ThrowOnEnumerate = true;

            Assert.Throws<InvalidOperationException>(() =>
                BmsBackbeatLibrarySynchronizer
                    .SynchronizeAsync(storage, realm, bmsRulesetInfo, source, "store-A", force: true, CancellationToken.None)
                    .GetAwaiter().GetResult());

            Assert.That(repo.BundleCount, Is.EqualTo(1), "transient enumeration failure must not wipe existing index rows");
        }

        [Test]
        public void TestSynchronizerHandlesMalformedAndUnreadableBundlesWithoutCrashing()
        {
            var source = new FakeBackbeatSource(
                new BackbeatBundleEntry("   ", "Malformed", "bms"),
                new BackbeatBundleEntry(bundle_a, "Duplicate Old", "bms"),
                new BackbeatBundleEntry(bundle_a, "Duplicate New", "bms"),
                new BackbeatBundleEntry(bundle_b, "Unreadable", "bms"))
            {
                Charts = { [bundle_a] = chart_seven_v1 },
            };

            BackbeatSyncResult result = BmsBackbeatLibrarySynchronizer
                                        .SynchronizeAsync(storage, realm, bmsRulesetInfo, source, "store-A", force: true, CancellationToken.None)
                                        .GetAwaiter().GetResult();

            var repo = new BmsBackbeatIndexRepository(BmsStoragePaths.GetBackbeatIndexDatabasePath(storage));

            Assert.Multiple(() =>
            {
                Assert.That(result.Total, Is.EqualTo(2));
                Assert.That(result.Failures, Is.EqualTo(1));
                Assert.That(repo.BundleCount, Is.EqualTo(2));
                Assert.That(repo.TryGetByBundleId(bundle_a, out BmsBackbeatIndexedBundle deduped), Is.True);
                Assert.That(deduped.Title, Is.EqualTo("Alpha Song Lv.10"));
                Assert.That(deduped.Description, Is.EqualTo("Duplicate New"));
                Assert.That(repo.TryGetByBundleId(bundle_b, out BmsBackbeatIndexedBundle unreadable), Is.True);
                Assert.That(unreadable.Sha256, Is.Empty);
            });
        }

        [Test]
        public void TestReplaceStoreSnapshotOnlyRewritesChangedRowsAndRecordsSyncVersion()
        {
            var repo = new BmsBackbeatIndexRepository(BmsStoragePaths.GetBackbeatIndexDatabasePath(storage));
            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_seven_v1));
            var first = new BmsBackbeatIndexedBundle(bundle_a, "store-1", "Alpha", "Backbeat", "Alpha", "bms", 8, 10, hashes.Sha256, hashes.Md5, "Alpha|bms", 111);
            var second = new BmsBackbeatIndexedBundle(bundle_b, "store-1", "Beta", "Backbeat", "Beta", "bms", 5, 5, hashes.Sha256, hashes.Md5, "Beta|bms", 222);

            repo.ReplaceStoreSnapshot("store-1", new[] { first }, syncAlgorithmVersion: 3);

            // Re-sending unchanged rows with a newer tick must not rewrite them; only the added row is written.
            repo.ReplaceStoreSnapshot("store-1", new[] { first with { UpdatedUtcTicks = 999 }, second with { UpdatedUtcTicks = 333 } }, syncAlgorithmVersion: 3);

            Assert.Multiple(() =>
            {
                Assert.That(repo.SyncAlgorithmVersion, Is.EqualTo(3));
                Assert.That(repo.BundleCount, Is.EqualTo(2));
                Assert.That(repo.TryGetByBundleId(bundle_a, out BmsBackbeatIndexedBundle existing), Is.True);
                Assert.That(existing.UpdatedUtcTicks, Is.EqualTo(111), "unchanged rows must keep their original timestamp");
                Assert.That(repo.TryGetByBundleId(bundle_b, out BmsBackbeatIndexedBundle added), Is.True);
                Assert.That(added.UpdatedUtcTicks, Is.EqualTo(333));
            });
        }

        private sealed class FakeBackbeatSource : IBackbeatContentSource
        {
            private readonly List<BackbeatBundleEntry> entries;

            public FakeBackbeatSource(params BackbeatBundleEntry[] entries)
            {
                this.entries = entries.ToList();
            }

            public Dictionary<string, string> Charts { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
            public bool ThrowOnEnumerate { get; set; }
            public int OpenCount { get; private set; }

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles()
            {
                if (ThrowOnEnumerate)
                    throw new InvalidOperationException("transient read failure");

                return entries;
            }

            public BackbeatBmsChart? TryOpenChart(string bundleId)
            {
                OpenCount++;

                if (!Charts.TryGetValue(bundleId, out string? content))
                    return null;

                return new BackbeatBmsChart(bundleId, bundleId, "bms", Encoding.UTF8.GetBytes(content), _ => null);
            }
        }
    }
}
