// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;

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
            realm = new RealmAccess(storage, "backbeat-sync-test", useDevelopmentVersionedFilenames: false);

            realm.Write(r => r.Add(new RulesetInfo
            {
                ShortName = "bms",
                Name = "BMS",
                OnlineID = 0,
            }));
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            realm?.Dispose();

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
            Assert.That(countBackbeatSets(), Is.Zero, "each test must start from an empty Backbeat projection");
        }

        [Test]
        public void TestSynchronizeAddsUpdatesAndRemovesBackbeatSets()
        {
            var rulesetInfo = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var source = new FakeSource(
                new BackbeatBundleEntry(bundle_a, "Artist - First [ANOTHER]", "bms"),
                new BackbeatBundleEntry(bundle_b, "Artist - Second [HYPER]", "bme"));

            var first = synchronize(rulesetInfo, source);

            Assert.That(first.Total, Is.EqualTo(2));
            Assert.That(countBackbeatSets(), Is.EqualTo(2));

            realm.Run(r =>
            {
                BeatmapSetInfo? set = r.Find<BeatmapSetInfo>(BackbeatVirtualLibrary.CreateSetId(bundle_a));
                Assert.That(set, Is.Not.Null);
                Assert.That(set!.HostingKind, Is.EqualTo(BeatmapSetHostingKind.External));
                Assert.That(set.ExternalContentRoot, Does.Contain(BackbeatVirtualLibrary.VIRTUAL_DIRECTORY_NAME));
                Assert.That(set.Beatmaps, Has.Count.EqualTo(1));

                BeatmapInfo beatmap = set.Beatmaps[0];
                Assert.That(beatmap.ID, Is.EqualTo(BackbeatVirtualLibrary.CreateBeatmapId(bundle_a)));
                Assert.That(beatmap.Ruleset.ShortName, Is.EqualTo("bms"));
                Assert.That(beatmap.Path, Is.EqualTo(BackbeatVirtualLibrary.GetChartFilename(bundle_a, "bms")));
                Assert.That(beatmap.File, Is.Not.Null);
                Assert.That(beatmap.Metadata.Title, Is.EqualTo("Artist - First [ANOTHER]"));
                Assert.That(beatmap.Metadata.Source, Is.EqualTo("Backbeat"));
                Assert.That(beatmap.Metadata.AudioFile, Is.Empty);

                // No chart content in this fake source: jbms-parser's default mode is BEAT_5K (6 lanes).
                Assert.That(beatmap.Difficulty.CircleSize, Is.EqualTo(6));
                Assert.That(beatmap.Metadata.Tags, Does.Contain("kcv2"));
            });

            var second = synchronize(
                rulesetInfo,
                new FakeSource(new BackbeatBundleEntry(bundle_a, "Artist - First [ANOTHER]", "bms")));

            Assert.That(second.Total, Is.EqualTo(1));
            Assert.That(second.Removed, Is.EqualTo(1));
            Assert.That(countBackbeatSets(), Is.EqualTo(1));

            BmsBackbeatLibrarySynchronizer.RemoveAllAsync(storage, realm).GetAwaiter().GetResult();
            Assert.That(countBackbeatSets(), Is.Zero);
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
            Assert.That(realm.Run(r => r.Find<BeatmapSetInfo>(BackbeatVirtualLibrary.CreateSetId(bundle_a))), Is.Null);
        }

        private BackbeatSyncResult synchronize(RulesetInfo rulesetInfo, IBackbeatContentSource source)
            => BmsBackbeatLibrarySynchronizer.SynchronizeAsync(storage, realm, rulesetInfo, source, force: true, CancellationToken.None)
                                               .GetAwaiter().GetResult();

        private float getCircleSize(string bundleId)
            => realm.Run(r => r.Find<BeatmapSetInfo>(BackbeatVirtualLibrary.CreateSetId(bundleId))!.Beatmaps.Single().Difficulty.CircleSize);

        private int countBackbeatSets()
            => realm.Run(r => r.All<BeatmapSetInfo>()
                               .ToArray()
                               .Count(set => BackbeatVirtualLibrary.TryGetBundleId(set, out _)));

        private sealed class FakeSource : IBackbeatContentSource
        {
            private readonly IReadOnlyList<BackbeatBundleEntry> entries;

            public FakeSource(params BackbeatBundleEntry[] entries)
            {
                this.entries = entries;
            }

            public Dictionary<string, string> Charts { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

            public int OpenCount { get; private set; }

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles() => entries;

            public BackbeatBmsChart? TryOpenChart(string bundleId)
            {
                OpenCount++;

                byte[] data = Charts.TryGetValue(bundleId, out string? chart)
                    ? Encoding.UTF8.GetBytes(chart)
                    : Array.Empty<byte>();

                return new BackbeatBmsChart(bundleId, "Test", "bms", data, _ => null);
            }
        }
    }
}
