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
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Models;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Scoring;
using Realms;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsBackbeatLibrarySynchronizerTest
    {
        private const string bundle_a = "b-0000000000000000000000000000000000000000000000000000000000000001";
        private const string bundle_b = "b-0000000000000000000000000000000000000000000000000000000000000002";

        /// <summary>
        /// A DP chart that only writes a subset of its 16 lanes. jbms-parser still reports BEAT_14K
        /// (16 lanes) because 2P channels and 7th-key channels are present.
        /// </summary>
        private const string dp_subset_chart = """
                                               #PLAYER 2
                                               #TITLE DP subset
                                               #WAV01 hit.wav
                                               #00111:01
                                               #00112:01
                                               #00118:01
                                               #00116:01
                                               #00121:01
                                               #00126:01
                                               """;

        private const string sp_7k_chart = """
                                           #TITLE SP 7K
                                           #WAV01 hit.wav
                                           #00111:01
                                           #00112:01
                                           #00113:01
                                           #00114:01
                                           #00115:01
                                           #00118:01
                                           #00119:01
                                           """;

        private string directory = null!;
        private NativeStorage storage = null!;
        private RealmAccess realm = null!;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "ez2lazer-backbeat-sync-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);

            storage = new NativeStorage(directory);
            // The constructor opens a Realm as well, so it also runs off the test thread (see read/write below).
            realm = Task.Run(() => new RealmAccess(storage, "backbeat-sync-test", useDevelopmentVersionedFilenames: false)).GetAwaiter().GetResult();

            write(r => r.Add(new RulesetInfo
            {
                ShortName = "bms",
                Name = "BMS",
                OnlineID = 0,
            }));
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            realm.Dispose();

            try
            {
                Directory.Delete(directory, true);
            }
            catch
            {
                // Realm may still hold a lock briefly on Windows; the temp folder is not important.
            }
        }

        [SetUp]
        public void SetUp()
        {
            BmsBackbeatLibrarySynchronizer.RemoveAllAsync(storage, realm).GetAwaiter().GetResult();
            write(r =>
            {
                foreach (ScoreInfo score in r.All<ScoreInfo>().ToArray())
                    r.Remove(score);
            });
            Assert.That(countBackbeatBeatmaps(), Is.Zero, "each test must start from an empty Backbeat projection");
        }

        [Test]
        public void TestPreferredScoreHashUsesSha256AndFallsBackToMd5()
        {
            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.ASCII.GetBytes("abc"));

            Assert.That(hashes.Md5, Is.EqualTo("900150983cd24fb0d6963f7d28e17f72"));
            Assert.That(hashes.Sha256, Is.EqualTo("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"));
            Assert.That(hashes.PreferredScoreHash, Is.EqualTo(hashes.Sha256));
            Assert.That(new BmsContentHashes(hashes.Md5, string.Empty).PreferredScoreHash, Is.EqualTo(hashes.Md5));
        }

        [Test]
        public void TestLocalScoresFromMatchingChartHashIncludeBothSources()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            byte[] chartBytes = Encoding.UTF8.GetBytes(sp_7k_chart);
            const string path_key = "ordinary-bms-path-key";
            string chartHash = BmsContentHash.ComputeBytes(chartBytes).PreferredScoreHash;
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Same content", "bms"))
            {
                Charts = { [bundle_a] = sp_7k_chart },
            };
            synchronize(rulesetInfo, source);

            Guid ordinaryScoreId = Guid.NewGuid();
            Guid backbeatScoreId = Guid.NewGuid();
            write(r =>
            {
                RulesetInfo managedRuleset = r.All<RulesetInfo>().First(info => info.ShortName == "bms");
                var ordinaryBeatmap = new BeatmapInfo(managedRuleset, new BeatmapDifficulty(), new BeatmapMetadata())
                {
                    ID = Guid.NewGuid(),
                    Hash = chartHash,
                    MD5Hash = path_key,
                };
                r.Add(ordinaryBeatmap);
                r.Add(new ScoreInfo(ordinaryBeatmap, managedRuleset) { ID = ordinaryScoreId, BeatmapHash = chartHash, TotalScore = 100 });

                BeatmapInfo backbeatBeatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a))!;
                r.Add(new ScoreInfo(backbeatBeatmap, managedRuleset) { ID = backbeatScoreId, BeatmapHash = chartHash, TotalScore = 200 });
            });

            List<ScoreInfo> scores = Task.Run(() => BmsLocalScoreQueries.GetTopLocalScores(realm, path_key)).GetAwaiter().GetResult();
            ScoreInfo? bestByContent = Task.Run(() => BmsLocalScoreQueries.GetBestLocalScoreByContentHash(realm, chartHash)).GetAwaiter().GetResult();
            int countByContent = Task.Run(() => BmsLocalScoreQueries.CountLocalScoresByContentHash(realm, chartHash)).GetAwaiter().GetResult();

            Assert.That(scores.Select(score => score.ID), Is.EquivalentTo(new[] { ordinaryScoreId, backbeatScoreId }));
            Assert.That(bestByContent?.ID, Is.EqualTo(backbeatScoreId));
            Assert.That(countByContent, Is.EqualTo(2));
            Assert.That(BmsLocalScoreQueries.GetContentHashForBeatmapId(realm, BackbeatVirtualLibrary.CreateBeatmapId(bundle_a)), Is.EqualTo(chartHash));
        }

        [Test]
        public void TestBackbeatHashUsesChartBytesAndPreservesBundleLookup()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Same content", "bms"))
            {
                Charts = { [bundle_a] = sp_7k_chart },
            };

            synchronize(rulesetInfo, source);

            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(sp_7k_chart));
            read(r =>
            {
                BeatmapInfo beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a))!;
                Assert.That(beatmap.Hash, Is.EqualTo(hashes.PreferredScoreHash));
                Assert.That(beatmap.MD5Hash, Is.EqualTo(hashes.Md5), "the projection stores the MD5 fallback alongside its SHA-256 score identity");
                Assert.That(BackbeatVirtualLibrary.TryGetBundleId(beatmap, out string id), Is.True);
                Assert.That(id, Is.EqualTo(bundle_a));
            });
        }

        [Test]
        public void TestSynchronizeAddsStandaloneRowsAndRemovesOnlyBackbeatRows()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(
                new BackbeatBundleEntry(bundle_a, "Artist - First [ANOTHER]", "bms"),
                new BackbeatBundleEntry(bundle_b, "Artist - Second [HYPER]", "bme"));

            // This row is deliberately setless and must survive Backbeat cleanup.
            Guid unrelatedId = Guid.NewGuid();
            var unrelated = new BeatmapInfo(new BMSRuleset().RulesetInfo, new BeatmapDifficulty(), new BeatmapMetadata())
            {
                ID = unrelatedId,
                Hash = "unrelated-chart-hash",
                MD5Hash = "unrelated-chart-md5",
                BeatmapSet = null,
                Metadata =
                {
                    Source = "Local",
                },
            };
            write(r => r.Add(unrelated, update: true));

            var first = synchronize(rulesetInfo, source);

            Assert.That(first.Total, Is.EqualTo(2));
            Assert.That(countBackbeatBeatmaps(), Is.EqualTo(2));

            read(r =>
            {
                BeatmapInfo? beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a));
                Assert.That(beatmap, Is.Not.Null);
                Assert.That(beatmap!.BeatmapSet, Is.Null);
                Assert.That(beatmap.File, Is.Null);
                Assert.That(beatmap.Ruleset.ShortName, Is.EqualTo("bms"));
                Assert.That(beatmap.Hash, Is.EqualTo(bundle_a));
                Assert.That(beatmap.MD5Hash, Is.Empty, "bundle identity is not an MD5 chart hash");
                Assert.That(beatmap.Metadata.Title, Is.EqualTo("Artist - First [ANOTHER]"));
                Assert.That(beatmap.Metadata.Source, Is.EqualTo("BMS"));
                Assert.That(beatmap.Metadata.AudioFile, Is.Empty);

                // No chart content in this fake source: jbms-parser's default mode is BEAT_5K (6 lanes).
                Assert.That(beatmap.Difficulty.CircleSize, Is.EqualTo(6));
                Assert.That(beatmap.Metadata.Tags, Does.Contain("kcv2"));
                Assert.That(BackbeatVirtualLibrary.TryGetBundleId(beatmap, out string id), Is.True);
                Assert.That(id, Is.EqualTo(bundle_a));

                Assert.That(r.Find<BeatmapSetInfo>(BackbeatVirtualLibrary.CreateSetId(bundle_a)), Is.Null);
                Assert.That(r.Find<BeatmapInfo>(unrelatedId), Is.Not.Null);
            });

            var second = synchronize(
                rulesetInfo,
                new FakeSource(new BackbeatBundleEntry(bundle_a, "Artist - First [ANOTHER]", "bms")));

            Assert.That(second.Total, Is.EqualTo(1));
            Assert.That(second.Removed, Is.EqualTo(1));
            Assert.That(countBackbeatBeatmaps(), Is.EqualTo(1));
            Assert.That(read(r => r.Find<BeatmapInfo>(unrelatedId)), Is.Not.Null);

            BmsBackbeatLibrarySynchronizer.RemoveAllAsync(storage, realm).GetAwaiter().GetResult();
            Assert.That(countBackbeatBeatmaps(), Is.Zero);
            Assert.That(read(r => r.Find<BeatmapInfo>(unrelatedId)), Is.Not.Null);
        }

        [Test]
        public void TestSynchronizeProjectsModeKeyCountAndSkipsAlreadyProjectedRows()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "DP subset", "bme"))
            {
                Charts = { [bundle_a] = dp_subset_chart },
            };

            synchronize(rulesetInfo, source);

            Assert.That(getCircleSize(bundle_a), Is.EqualTo(16),
                "a DP chart must report 16 lanes even when only a subset of lanes carries notes");
            Assert.That(source.OpenCount, Is.EqualTo(1));

            // Second sync: the row carries the projection marker, so the chart is not reopened.
            synchronize(rulesetInfo, source);

            Assert.That(source.OpenCount, Is.EqualTo(1), "already projected charts must not be rescanned");

            // A library update is a new content-addressed bundle id; the new row is scanned while the
            // stale one is removed.
            var updated = new FakeSource(new BackbeatBundleEntry(bundle_b, "SP 7K", "bme"))
            {
                Charts = { [bundle_b] = sp_7k_chart },
            };

            var result = synchronize(rulesetInfo, updated);

            Assert.That(result.Removed, Is.EqualTo(1));
            Assert.That(updated.OpenCount, Is.EqualTo(1));
            Assert.That(getCircleSize(bundle_b), Is.EqualTo(8));
            Assert.That(read(r => r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a))), Is.Null);
        }

        [Test]
        public void TestSynchronizeMigratesLegacyExternalSetAndRemovesItsSyntheticFileRow()
        {
            string root = BackbeatVirtualLibrary.GetContentRoot(storage, bundle_a);
            Guid beatmapId = BackbeatVirtualLibrary.CreateBeatmapId(bundle_a);
            Guid scoreId = Guid.NewGuid();
            string legacyHash = new string('a', 64);
            Guid unexpectedBeatmapId = Guid.NewGuid();
            write(r =>
            {
                RulesetInfo managedRuleset = r.All<RulesetInfo>().First(info => info.ShortName == "bms");
                var legacyBeatmap = new BeatmapInfo(managedRuleset, new BeatmapDifficulty(), new BeatmapMetadata())
                {
                    ID = beatmapId,
                    Hash = legacyHash,
                    MD5Hash = string.Empty,
                    Metadata =
                    {
                        Source = "Backbeat",
                        Tags = "backbeat key6",
                    },
                };

                var file = new RealmFile { Hash = new string('b', 64) };
                r.Add(file);

                var set = new BeatmapSetInfo
                {
                    ID = BackbeatVirtualLibrary.CreateSetId(bundle_a),
                    ExternalContentRoot = root,
                    Hash = root,
                    HostingKind = BeatmapSetHostingKind.External,
                };
                set.Beatmaps.Add(legacyBeatmap);
                set.Beatmaps.Add(new BeatmapInfo(managedRuleset, new BeatmapDifficulty(), new BeatmapMetadata())
                {
                    ID = unexpectedBeatmapId,
                    Hash = "legacy-unexpected",
                });
                set.Files.Add(new RealmNamedFileUsage(file, BackbeatVirtualLibrary.GetChartFilename(bundle_a, "bms")));
                r.Add(set);

                var score = new ScoreInfo(r.Find<BeatmapInfo>(beatmapId), managedRuleset) { ID = scoreId, BeatmapHash = legacyHash };
                r.Add(score);
            });

            synchronize(new RulesetInfo { ShortName = "bms", Name = "BMS" },
                new FakeSource(new BackbeatBundleEntry(bundle_a, "Migrated", "bms")));

            read(r =>
            {
                BeatmapInfo? migrated = r.Find<BeatmapInfo>(beatmapId);
                Assert.That(migrated, Is.Not.Null);
                Assert.That(migrated!.BeatmapSet, Is.Null);
                Assert.That(migrated.Hash, Is.EqualTo(legacyHash));
                Assert.That(r.Find<BeatmapInfo>(unexpectedBeatmapId), Is.Null,
                    "non-deterministic children from a Backbeat-owned set must not become untagged setless rows");
                ScoreInfo? linkedScore = r.Find<ScoreInfo>(scoreId);
                Assert.That(linkedScore, Is.Not.Null);
                Assert.That(linkedScore!.BeatmapInfo?.ID, Is.EqualTo(migrated.ID), "migration must retain the original BeatmapInfo link");
                Assert.That(linkedScore.BeatmapHash, Is.EqualTo(migrated.Hash));
                Assert.That(r.Find<BeatmapSetInfo>(BackbeatVirtualLibrary.CreateSetId(bundle_a)), Is.Null);
                Assert.That(r.Find<RealmFile>(new string('b', 64)), Is.Null,
                    "the legacy synthetic external-file row must be removed after its set usage is detached");
            });
        }

        [Test]
        public void TestLocalReimportDoesNotRekeyAnotherBeatmapsLinkedScoreWithSharedContentHash()
        {
            Guid targetBeatmapId = Guid.NewGuid();
            Guid otherBeatmapId = Guid.NewGuid();
            Guid targetScoreId = Guid.NewGuid();
            Guid otherScoreId = Guid.NewGuid();
            const string shared_old_hash = "shared-old-hash";
            const string new_hash = "new-content-hash";

            write(r =>
            {
                RulesetInfo ruleset = r.All<RulesetInfo>().First(info => info.ShortName == "bms");
                var target = new BeatmapInfo(ruleset, new BeatmapDifficulty(), new BeatmapMetadata()) { ID = targetBeatmapId, Hash = shared_old_hash };
                var other = new BeatmapInfo(ruleset, new BeatmapDifficulty(), new BeatmapMetadata()) { ID = otherBeatmapId, Hash = shared_old_hash };
                r.Add(target, update: true);
                r.Add(other, update: true);
                r.Add(new ScoreInfo(target, ruleset) { ID = targetScoreId, BeatmapHash = shared_old_hash });
                r.Add(new ScoreInfo(other, ruleset) { ID = otherScoreId, BeatmapHash = shared_old_hash });

                BMSOsuLibrarySynchronizer.UpdateBeatmapScoreHash(r, target, new_hash);
            });

            read(r =>
            {
                ScoreInfo targetScore = r.Find<ScoreInfo>(targetScoreId)!;
                ScoreInfo otherScore = r.Find<ScoreInfo>(otherScoreId)!;
                Assert.That(targetScore.BeatmapHash, Is.EqualTo(new_hash));
                Assert.That(targetScore.BeatmapInfo?.ID, Is.EqualTo(targetBeatmapId));
                Assert.That(otherScore.BeatmapHash, Is.EqualTo(shared_old_hash));
                Assert.That(otherScore.BeatmapInfo?.ID, Is.EqualTo(otherBeatmapId));
            });
        }

        [Test]
        public void TestRecreatedRowMigratesLegacyBundleScoreHashToContentHash()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Legacy score", "bms"))
            {
                Charts = { [bundle_a] = sp_7k_chart },
            };
            synchronize(rulesetInfo, source);

            Guid scoreId = Guid.NewGuid();
            write(r =>
            {
                BeatmapInfo beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a))!;
                RulesetInfo managedRuleset = r.All<RulesetInfo>().First(info => info.ShortName == "bms");
                r.Add(new ScoreInfo(beatmap, managedRuleset) { ID = scoreId, BeatmapHash = bundle_a });
            });

            BmsBackbeatLibrarySynchronizer.RemoveAllAsync(storage, realm).GetAwaiter().GetResult();
            synchronize(rulesetInfo, source);

            string expectedHash = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(sp_7k_chart)).PreferredScoreHash;
            read(r =>
            {
                ScoreInfo score = r.Find<ScoreInfo>(scoreId)!;
                BeatmapInfo beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a))!;
                Assert.That(score.BeatmapInfo?.ID, Is.EqualTo(beatmap.ID));
                Assert.That(score.BeatmapHash, Is.EqualTo(expectedHash));
                Assert.That(beatmap.Hash, Is.EqualTo(expectedHash));
            });
        }

        [Test]
        public void TestSynchronizeDoesNotRekeyAnotherBeatmapsLinkedScoreWithSharedContentHash()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Shared", "bms"))
            {
                Charts = { [bundle_a] = sp_7k_chart },
            };
            synchronize(rulesetInfo, source);

            Guid otherBeatmapId = Guid.NewGuid();
            Guid otherScoreId = Guid.NewGuid();
            write(r =>
            {
                RulesetInfo managedRuleset = r.All<RulesetInfo>().First(info => info.ShortName == "bms");
                BeatmapInfo target = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a))!;
                var otherBeatmap = new BeatmapInfo(managedRuleset, new BeatmapDifficulty(), new BeatmapMetadata())
                {
                    ID = otherBeatmapId,
                    Hash = bundle_a,
                };
                r.Add(otherBeatmap, update: true);
                r.Add(new ScoreInfo(otherBeatmap, managedRuleset) { ID = otherScoreId, BeatmapHash = bundle_a });

                // Move the target projection to a synthetic prior key without changing the other score relation.
                target.Hash = "legacy-target-hash";
            });

            synchronize(rulesetInfo, source);

            read(r =>
            {
                ScoreInfo otherScore = r.Find<ScoreInfo>(otherScoreId)!;
                Assert.That(otherScore.BeatmapInfo?.ID, Is.EqualTo(otherBeatmapId));
                Assert.That(otherScore.BeatmapHash, Is.EqualTo(bundle_a));
            });
        }

        [Test]
        public void TestRecreatedRowTakesBackScoresDetachedByRemoval()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Scores survive disable", "bms"));

            synchronize(rulesetInfo, source);
            Guid scoreId = addScore(bundle_a);

            // Disabling the library removes the row. The score is kept, only detached.
            BmsBackbeatLibrarySynchronizer.RemoveAllAsync(storage, realm).GetAwaiter().GetResult();

            Assert.That(isScoreDetached(scoreId), Is.True);

            // Re-enabling re-creates the row for the same bundle and must take the score back.
            synchronize(rulesetInfo, source);

            assertScoreIsAttachedTo(scoreId, bundle_a);
        }

        [Test]
        public void TestReturningBundleTakesBackScoresDetachedByStaleRemoval()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var fullSource = new FakeSource(
                new BackbeatBundleEntry(bundle_a, "Stays", "bms"),
                new BackbeatBundleEntry(bundle_b, "Leaves and returns", "bms"));

            synchronize(rulesetInfo, fullSource);
            Guid scoreId = addScore(bundle_b);

            // The bundle leaves the store: its row is removed as stale and the score is detached.
            var reduced = synchronize(rulesetInfo, new FakeSource(new BackbeatBundleEntry(bundle_a, "Stays", "bms")));

            Assert.That(reduced.Removed, Is.EqualTo(1));
            Assert.That(isScoreDetached(scoreId), Is.True);

            // The bundle is installed again: the new row must take the score back.
            synchronize(rulesetInfo, fullSource);

            assertScoreIsAttachedTo(scoreId, bundle_b);
        }

        [Test]
        public void TestRecreatedRowDoesNotTakeScoresOfOtherBundles()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };

            synchronize(rulesetInfo, new FakeSource(
                new BackbeatBundleEntry(bundle_a, "Re-created", "bms"),
                new BackbeatBundleEntry(bundle_b, "Gone", "bms")));
            Guid foreignScoreId = addScore(bundle_b);

            // Both rows are removed, then only the first bundle comes back.
            BmsBackbeatLibrarySynchronizer.RemoveAllAsync(storage, realm).GetAwaiter().GetResult();
            synchronize(rulesetInfo, new FakeSource(new BackbeatBundleEntry(bundle_a, "Re-created", "bms")));

            Assert.That(isScoreDetached(foreignScoreId), Is.True, "a score only belongs to its own bundle");

            read(r =>
            {
                BeatmapInfo beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a))!;
                Assert.That(beatmap.Scores.Count(), Is.Zero);
            });
        }

        [Test]
        public async Task TestAutomaticSyncCallsShareInFlightOperation()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Concurrent", "bms"))
            {
                Charts = { [bundle_a] = sp_7k_chart },
                OpenStarted = new ManualResetEventSlim(),
                OpenRelease = new ManualResetEventSlim(),
            };

            Task<BackbeatSyncResult> first = synchronizeAsync(rulesetInfo, source, force: false);
            Assert.That(source.OpenStarted!.Wait(TimeSpan.FromSeconds(5)), Is.True, "the first automatic sync did not start");

            Task<BackbeatSyncResult> second = synchronizeAsync(rulesetInfo, source, force: false);
            Assert.That(second.IsCompleted, Is.False, "a concurrent automatic sync must wait for the in-flight operation");

            source.OpenRelease!.Set();
            BackbeatSyncResult[] results = await Task.WhenAll(first, second).ConfigureAwait(false);

            Assert.That(results.Select(result => result.Succeeded), Is.All.True);
            Assert.That(source.OpenCount, Is.EqualTo(1), "concurrent automatic calls must share one source scan");
            Assert.That((await synchronizeAsync(rulesetInfo, source, force: false).ConfigureAwait(false)).Succeeded, Is.True);
            Assert.That(source.OpenCount, Is.EqualTo(1), "a completed automatic sync must not rescan");
        }

        [Test]
        public async Task TestForcedSyncCancellationWhileWaitingDoesNotCancelAutomaticSync()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Cancel forced wait", "bms"))
            {
                Charts = { [bundle_a] = sp_7k_chart },
                OpenStarted = new ManualResetEventSlim(),
                OpenRelease = new ManualResetEventSlim(),
            };

            Task<BackbeatSyncResult> automatic = synchronizeAsync(rulesetInfo, source, force: false);
            Assert.That(source.OpenStarted!.Wait(TimeSpan.FromSeconds(5)), Is.True, "the automatic sync did not start");

            using var cancellation = new CancellationTokenSource();
            Task<BackbeatSyncResult> forced = BmsBackbeatLibrarySynchronizer.SynchronizeAsync(
                storage,
                realm,
                rulesetInfo,
                source,
                force: true,
                cancellation.Token);

            await cancellation.CancelAsync().ConfigureAwait(false);
            await Assert.ThrowsAsync<TaskCanceledException>(() => forced).ConfigureAwait(false);
            source.OpenRelease!.Set();
            await automatic.ConfigureAwait(false);

            Assert.That(source.EnumerateCount, Is.EqualTo(1), "a cancelled waiting force request must not start another scan");
        }

        [Test]
        public async Task TestForcedSyncWaitsForAutomaticSyncThenStartsItsOwnScan()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Forced refresh", "bms"))
            {
                Charts = { [bundle_a] = sp_7k_chart },
                OpenStarted = new ManualResetEventSlim(),
                OpenRelease = new ManualResetEventSlim(),
            };
            int forcedProgressCalls = 0;

            Task<BackbeatSyncResult> automatic = synchronizeAsync(rulesetInfo, source, force: false);
            Assert.That(source.OpenStarted!.Wait(TimeSpan.FromSeconds(5)), Is.True, "the automatic sync did not start");

            Task<BackbeatSyncResult> forced = synchronizeAsync(
                rulesetInfo,
                source,
                force: true,
                progress: _ => Interlocked.Increment(ref forcedProgressCalls));
            Assert.That(forced.IsCompleted, Is.False, "a forced refresh must wait for the automatic sync");

            source.OpenRelease!.Set();
            await automatic.ConfigureAwait(false);
            BackbeatSyncResult forcedResult = await forced.ConfigureAwait(false);

            Assert.That(forcedResult.Succeeded, Is.True);
            Assert.That(source.EnumerateCount, Is.EqualTo(2), "the forced refresh must start a fresh scan");
            Assert.That(forcedProgressCalls, Is.GreaterThan(0), "the forced refresh must receive its own progress callback");
        }

        [Test]
        public async Task TestAutomaticSyncRetriesAfterJoinedForcedSyncPartiallyFails()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Forced retry", "bms"))
            {
                Charts = { [bundle_a] = sp_7k_chart },
                OpenStarted = new ManualResetEventSlim(),
                OpenRelease = new ManualResetEventSlim(),
                FailNextOpenAfterRelease = true,
            };

            Task<BackbeatSyncResult> forced = synchronizeAsync(rulesetInfo, source, force: true);
            Assert.That(source.OpenStarted!.Wait(TimeSpan.FromSeconds(5)), Is.True, "the forced sync did not start");

            Task<BackbeatSyncResult> automatic = synchronizeAsync(rulesetInfo, source, force: false);
            Assert.That(automatic.IsCompleted, Is.False, "an automatic sync must wait for the forced sync");

            source.OpenRelease!.Set();
            BackbeatSyncResult forcedResult = await forced.ConfigureAwait(false);
            BackbeatSyncResult automaticResult = await automatic.ConfigureAwait(false);

            Assert.That(forcedResult.Succeeded, Is.False);
            Assert.That(automaticResult.Succeeded, Is.True, "automatic callers must retry after a joined force failure");
            Assert.That(source.OpenCount, Is.EqualTo(2));
        }

        [Test]
        public async Task TestAutomaticSyncRetriesAfterException()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Retry exception", "bms"))
            {
                ThrowOnEnumerate = true,
            };

            await Assert.ThrowsAsync<InvalidOperationException>(() => synchronizeAsync(rulesetInfo, source, force: false)).ConfigureAwait(false);
            source.ThrowOnEnumerate = false;

            BackbeatSyncResult result = await synchronizeAsync(rulesetInfo, source, force: false).ConfigureAwait(false);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(source.EnumerateCount, Is.EqualTo(2));
        }

        [Test]
        public void TestAutomaticSyncRetriesAfterPartialFailure()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Retry automatic", "bms"))
            {
                NullCharts = { bundle_a },
            };

            BackbeatSyncResult first = synchronizeAsync(rulesetInfo, source, force: false).GetAwaiter().GetResult();
            Assert.That(first.Succeeded, Is.False);
            Assert.That(source.OpenCount, Is.EqualTo(1));

            source.NullCharts.Clear();
            source.Charts[bundle_a] = sp_7k_chart;
            BackbeatSyncResult second = synchronizeAsync(rulesetInfo, source, force: false).GetAwaiter().GetResult();

            Assert.That(second.Succeeded, Is.True);
            Assert.That(source.OpenCount, Is.EqualTo(2), "partial failures must remain eligible for automatic retry");
        }

        [Test]
        public void TestUnreadableChartIsRetriedOnNextSync()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Retry chart", "bme"))
            {
                NullCharts = { bundle_a },
            };

            synchronize(rulesetInfo, source);
            Assert.That(getCircleSize(bundle_a), Is.EqualTo(BmsChartKeyCounter.FALLBACK_KEY_COUNT));
            Assert.That(getBeatmap(bundle_a).Metadata.Tags, Does.Not.Contain("kcv2"));
            Assert.That(source.OpenCount, Is.EqualTo(1));

            source.NullCharts.Clear();
            source.Charts[bundle_a] = sp_7k_chart;
            synchronize(rulesetInfo, source);

            Assert.That(getCircleSize(bundle_a), Is.EqualTo(8));
            Assert.That(getBeatmap(bundle_a).Metadata.Tags, Does.Contain("kcv2"));
            Assert.That(source.OpenCount, Is.EqualTo(2), "unmarked chart rows must be retried");
        }

        [Test]
        public void TestUnchangedStoreSnapshotSkipsFullProjection()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(sp_7k_chart));
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Stable", "bms", hashes.Sha256))
            {
                Charts = { [bundle_a] = sp_7k_chart },
            };

            BackbeatSyncResult first = synchronize(rulesetInfo, source);

            Assert.That(first.Total, Is.EqualTo(1));
            Assert.That(source.OpenCount, Is.EqualTo(1));

            BackbeatSyncResult second = synchronize(rulesetInfo, source);

            Assert.That(second.Changed, Is.False, "an unchanged store snapshot must report no changes");
            Assert.That(second.Total, Is.EqualTo(0));
            Assert.That(source.EnumerateCount, Is.EqualTo(2), "the store must still be enumerated to detect changes");
            Assert.That(source.OpenCount, Is.EqualTo(1), "unchanged bundles must not reopen charts");

            // A changed content hash for the same bundle forces a full pass again.
            BmsContentHashes changed = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(dp_subset_chart));
            var changedSource = new FakeSource(new BackbeatBundleEntry(bundle_a, "Stable", "bms", changed.Sha256))
            {
                Charts = { [bundle_a] = dp_subset_chart },
            };

            BackbeatSyncResult third = synchronize(rulesetInfo, changedSource);

            Assert.That(third.Total, Is.EqualTo(1));
            Assert.That(changedSource.OpenCount, Is.EqualTo(1));
            Assert.That(getCircleSize(bundle_a), Is.EqualTo(16));
        }

        [Test]
        public void TestFullResyncKeepsStatisticsForUnchangedBundles()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            BmsContentHashes hashA = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(sp_7k_chart));
            BmsContentHashes hashB = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(dp_subset_chart));
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, "Stable A", "bms", hashA.Sha256))
            {
                Charts = { [bundle_a] = sp_7k_chart },
            };

            synchronize(rulesetInfo, source);

            write(r =>
            {
                BeatmapInfo beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a))!;
                beatmap.TotalObjectCount = 123;
                beatmap.EndTimeObjectCount = 45;
            });

            // Adding a bundle triggers a full pass; the untouched bundle keeps its computed statistics while the
            // new bundle starts with the "statistics missing" marker.
            var extended = new FakeSource(
                new BackbeatBundleEntry(bundle_a, "Stable A", "bms", hashA.Sha256),
                new BackbeatBundleEntry(bundle_b, "New B", "bme", hashB.Sha256))
            {
                Charts =
                {
                    [bundle_a] = sp_7k_chart,
                    [bundle_b] = dp_subset_chart,
                },
            };

            BackbeatSyncResult result = synchronize(rulesetInfo, extended);

            Assert.That(result.Total, Is.EqualTo(2));
            read(r =>
            {
                BeatmapInfo stable = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a))!;
                BeatmapInfo added = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_b))!;
                Assert.That(stable.TotalObjectCount, Is.EqualTo(123), "unchanged bundles must keep their statistics");
                Assert.That(stable.EndTimeObjectCount, Is.EqualTo(45));
                Assert.That(added.TotalObjectCount, Is.GreaterThan(0), "new rows receive exact note counts from decoded metadata");
            });

            // A changed store rebuilds the projection; changed content invalidates the cached statistics.
            var rebuilt = new FakeSource(new BackbeatBundleEntry(bundle_a, "Stable A", "bms", hashB.Sha256))
            {
                Charts = { [bundle_a] = dp_subset_chart },
            };

            BackbeatSyncResult changed = BmsBackbeatLibrarySynchronizer
                                         .SynchronizeAsync(storage, realm, rulesetInfo, rebuilt, "store-B", force: true, CancellationToken.None)
                                         .GetAwaiter().GetResult();

            Assert.That(changed.Succeeded, Is.True);
            read(r =>
            {
                BeatmapInfo beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a))!;
                Assert.That(beatmap.Hash, Is.EqualTo(hashB.Sha256));
                Assert.That(beatmap.TotalObjectCount, Is.GreaterThan(0), "changed content refreshes note counts from decoded metadata");
            });
        }

        private BeatmapInfo getBeatmap(string bundleId)
            => read(r => r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundleId))!.Detach());

        private BackbeatSyncResult synchronize(RulesetInfo rulesetInfo, IBackbeatContentSource source)
            => synchronizeAsync(rulesetInfo, source, force: true).GetAwaiter().GetResult();

        private Task<BackbeatSyncResult> synchronizeAsync(RulesetInfo rulesetInfo, IBackbeatContentSource source, bool force, Action<double>? progress = null)
            => BmsBackbeatLibrarySynchronizer.SynchronizeAsync(storage, realm, rulesetInfo, source, force, CancellationToken.None, progress);

        private float getCircleSize(string bundleId)
            => read(r => r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundleId))!.Difficulty.CircleSize);

        private int countBackbeatBeatmaps()
            => read(r => r.All<BeatmapInfo>()
                          .ToArray()
                          .Count(BackbeatVirtualLibrary.IsBackbeatBeatmap));

        private Guid addScore(string bundleId)
        {
            Guid scoreId = Guid.NewGuid();

            write(r =>
            {
                BeatmapInfo beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundleId))!;
                RulesetInfo managedRuleset = r.All<RulesetInfo>().First(info => info.ShortName == "bms");
                r.Add(new ScoreInfo(beatmap, managedRuleset) { ID = scoreId, BeatmapHash = beatmap.Hash });
            });

            return scoreId;
        }

        private bool isScoreDetached(Guid scoreId)
            => read(r => r.Find<ScoreInfo>(scoreId)!.BeatmapInfo == null);

        private void assertScoreIsAttachedTo(Guid scoreId, string bundleId)
        {
            read(r =>
            {
                BeatmapInfo beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundleId))!;
                ScoreInfo score = r.Find<ScoreInfo>(scoreId)!;

                Assert.That(score.BeatmapInfo?.ID, Is.EqualTo(beatmap.ID));
                Assert.That(beatmap.Scores.Count(), Is.EqualTo(1));
            });
        }

        [Test]
        public void TestSynchronizeProjectsDecodedChartMetadataLikeLocalBms()
        {
            const string chart = """
                                 #GENRE TRANCE
                                 #TITLE Dance with me
                                 #ARTIST SOMON
                                 #SUBTITLE [DP 202THER]
                                 #PLAYLEVEL 11
                                 #RANK 3
                                 #BPM 145
                                 #STAGEFILE title.bmp
                                 #WAV01 hit.wav
                                 #00111:01
                                 #00118:01
                                 """;

            string chartSha256 = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart)).Sha256;
            const string description = "SOMON - Dance with me (obj:plum)";
            var source = new FakeSource(new BackbeatBundleEntry(bundle_a, description, "bms", chartSha256))
            {
                Charts = { [bundle_a] = chart },
            };

            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS", OnlineID = 0 };
            synchronize(rulesetInfo, source);
            synchronize(rulesetInfo, source);
            Assert.That(source.OpenCount, Is.EqualTo(1), "persisted metadata should avoid reopening an unchanged chart");

            var repository = new BmsBackbeatIndexRepository(BmsStoragePaths.GetBackbeatIndexDatabasePath(storage));
            Assert.That(repository.TryGetByBundleId(bundle_a, out BmsBackbeatIndexedBundle indexed), Is.True);
            BmsChartSummary summary = indexed.ToChartSummary();

            Assert.Multiple(() =>
            {
                Assert.That(indexed.Title, Is.EqualTo("Dance with me"));
                Assert.That(indexed.Artist, Is.EqualTo("SOMON"));
                Assert.That(indexed.SubTitle, Is.EqualTo("[DP 202THER]"));
                Assert.That(indexed.Genre, Is.EqualTo("TRANCE"));
                Assert.That(indexed.PlayLevel, Is.EqualTo(11));
                Assert.That(indexed.Rank, Is.EqualTo(3));
                Assert.That(indexed.Bpm, Is.EqualTo(145d));
                Assert.That(indexed.TotalNotes, Is.EqualTo(2));
                Assert.That(indexed.BackgroundFile, Is.EqualTo("title.bmp"));
                Assert.That(indexed.FeatureTags, Does.Contain("bms key"));
                Assert.That(summary.Duration, Is.GreaterThan(0));
                Assert.That(summary.TotalNotes, Is.EqualTo(2));
            });

            read(r =>
            {
                BeatmapInfo beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a))!;

                Assert.Multiple(() =>
                {
                    Assert.That(beatmap.Metadata.Title, Is.EqualTo("Dance with me"));
                    Assert.That(beatmap.Metadata.Artist, Is.EqualTo("SOMON"));
                    Assert.That(beatmap.Metadata.Source, Is.EqualTo("BMS"));
                    Assert.That(beatmap.DifficultyName, Is.EqualTo("★11 [DP 202THER]"));
                    Assert.That(beatmap.Difficulty.OverallDifficulty, Is.EqualTo(5));
                    Assert.That(beatmap.BPM, Is.EqualTo(145d));
                    Assert.That(beatmap.Metadata.BackgroundFile, Is.EqualTo("title.bmp"));
                    Assert.That(beatmap.TotalObjectCount, Is.EqualTo(2));
                    Assert.That(beatmap.Metadata.Tags, Does.Contain("bms key"));
                    Assert.That(beatmap.Metadata.Tags, Does.Not.Contain("Backbeat"));
                    Assert.That(BackbeatVirtualLibrary.IsBackbeatBeatmap(beatmap), Is.True);
                });
            });

            string updatedChart = chart.Replace("#TITLE Dance with me", "#TITLE Changed song", StringComparison.Ordinal)
                                       .Replace("#BPM 145", "#BPM 160", StringComparison.Ordinal);
            string updatedChartSha256 = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(updatedChart)).Sha256;
            var updatedSource = new FakeSource(new BackbeatBundleEntry(bundle_a, description, "bms", updatedChartSha256))
            {
                Charts = { [bundle_a] = updatedChart },
            };

            synchronize(rulesetInfo, updatedSource);

            Assert.That(updatedSource.OpenCount, Is.EqualTo(1), "changed chart content must be reopened even when its description is unchanged");
            Assert.That(repository.TryGetByBundleId(bundle_a, out BmsBackbeatIndexedBundle updated), Is.True);
            Assert.That(updated.Title, Is.EqualTo("Changed song"));
            Assert.That(updated.Bpm, Is.EqualTo(160d));

            read(r =>
            {
                BeatmapInfo beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a))!;

                Assert.Multiple(() =>
                {
                    Assert.That(beatmap.Metadata.Title, Is.EqualTo("Changed song"));
                    Assert.That(beatmap.BPM, Is.EqualTo(160d));
                });
            });
        }

        // NUnit installs a SynchronizationContext on the test thread. A Realm opened there posts change notifications
        // to it, and one still queued after the instance is gone takes the test host down (0xC0000005 in
        // scheduler_invoke_function). The thread pool has no such context, so every Realm here is opened on it.
        private void read(Action<Realm> action) => Task.Run(() => realm.Run(action)).GetAwaiter().GetResult();

        private T read<T>(Func<Realm, T> action) => Task.Run(() => realm.Run(action)).GetAwaiter().GetResult();

        private void write(Action<Realm> action) => Task.Run(() => realm.Write(action)).GetAwaiter().GetResult();

        private sealed class FakeSource : IBackbeatContentSource
        {
            private readonly IReadOnlyList<BackbeatBundleEntry> entries;

            public FakeSource(params BackbeatBundleEntry[] entries)
            {
                this.entries = entries;
            }

            public Dictionary<string, string> Charts { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

            public HashSet<string> NullCharts { get; } = new HashSet<string>(StringComparer.Ordinal);

            public int OpenCount { get; private set; }

            public int EnumerateCount { get; private set; }

            public bool ThrowOnEnumerate { get; set; }

            public bool FailNextOpenAfterRelease { get; set; }

            public ManualResetEventSlim? OpenStarted { get; init; }

            public ManualResetEventSlim? OpenRelease { get; init; }

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles()
            {
                EnumerateCount++;
                if (ThrowOnEnumerate)
                    throw new InvalidOperationException("store unavailable");

                return entries;
            }

            public BackbeatBmsChart? TryOpenChart(string bundleId)
            {
                OpenCount++;
                OpenStarted?.Set();
                OpenRelease?.Wait(TimeSpan.FromSeconds(30));

                if (FailNextOpenAfterRelease)
                {
                    FailNextOpenAfterRelease = false;
                    throw new InvalidOperationException("chart unavailable");
                }

                if (NullCharts.Contains(bundleId))
                    return null;

                byte[] data = Charts.TryGetValue(bundleId, out string? chart)
                    ? Encoding.UTF8.GetBytes(chart)
                    : Array.Empty<byte>();

                return new BackbeatBmsChart(bundleId, "Test", "bms", data, _ => null);
            }
        }
    }
}
