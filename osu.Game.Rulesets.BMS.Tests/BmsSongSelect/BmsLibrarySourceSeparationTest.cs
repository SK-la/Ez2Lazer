// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Models;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;
using osu.Game.Rulesets.BMS.UI.SongSelect;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public partial class BmsLibrarySourceSeparationTest
    {
        private const string shared_chart = "#TITLE Shared Anthem\n#ARTIST Shared Artist\n#WAV01 hit.wav\n#00111:01\n#00116:01\n";
        private const string local_only_chart = "#TITLE Local Exclusive\n#ARTIST Local Artist\n#WAV01 hit.wav\n#00111:01\n";
        private const string backbeat_only_chart = "#TITLE Backbeat Exclusive\n#ARTIST Backbeat Artist\n#WAV01 hit.wav\n#00111:01\n#00115:01\n";

        private const string shared_bundle_id = "b-0000000000000000000000000000000000000000000000000000000000000010";
        private const string bb_only_bundle_id = "b-0000000000000000000000000000000000000000000000000000000000000011";

        private string root = null!;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-source-sep-{Guid.NewGuid():N}");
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
                // Temp directory cleanup is best-effort on Windows.
            }
        }

        [Test]
        public void TestIdenticalChartRemainsIndependentlyVisibleInLocalAndBackbeat()
        {
            BMSBeatmapManager manager = createLocalLibrary(("shared.bms", "Shared Anthem", shared_chart));
            BmsBackbeatIndexRepository backbeatIndex = createBackbeatIndex((shared_bundle_id, "Shared Anthem", shared_chart, 7));
            var backbeatContent = new CountingBackbeatSource((shared_bundle_id, "Shared Anthem", shared_chart));

            BmsBarContext localContext = createContext(manager, BmsLibrarySource.Local, backbeatIndex, backbeatContent, backbeatEnabled: true);
            BmsBarContext backbeatContext = createContext(manager, BmsLibrarySource.Backbeat, backbeatIndex, backbeatContent, backbeatEnabled: true);

            BmsTableEntry sharedEntry = tableEntry(shared_chart);
            var level = new BmsHashBar(new BmsDifficultyTable(), new BmsTableLevel { Name = "1", Entries = new[] { sharedEntry } });

            BmsBar localTableBar = level.GetChildren(localContext).Single();
            BmsBar backbeatTableBar = level.GetChildren(backbeatContext).Single();

            BmsBarPage localSearch = new BmsSearchBar("Shared Anthem").GetPage(localContext, null, 50);
            BmsBarPage backbeatSearch = new BmsSearchBar("Shared Anthem").GetPage(backbeatContext, null, 50);

            Assert.Multiple(() =>
            {
                Assert.That(localTableBar, Is.TypeOf<BmsSongBar>());
                Assert.That(((BmsSongBar)localTableBar).BackbeatBundleId, Is.Null);
                Assert.That(backbeatTableBar, Is.TypeOf<BmsSongBar>());
                Assert.That(((BmsSongBar)backbeatTableBar).BackbeatBundleId, Is.EqualTo(shared_bundle_id));

                Assert.That(localSearch.Bars.OfType<BmsSongBar>().Count(), Is.EqualTo(1));
                Assert.That(localSearch.Bars.OfType<BmsSongBar>().Single().BackbeatBundleId, Is.Null);
                Assert.That(backbeatSearch.Bars.OfType<BmsSongBar>().Count(), Is.EqualTo(1));
                Assert.That(backbeatSearch.Bars.OfType<BmsSongBar>().Single().BackbeatBundleId, Is.EqualTo(shared_bundle_id));
            });
        }

        [Test]
        public void TestDifficultyTableAndTableStatsNeverFallBackAcrossSources()
        {
            BMSBeatmapManager manager = createLocalLibrary(("local.bms", "Local Exclusive", local_only_chart));
            BmsBackbeatIndexRepository backbeatIndex = createBackbeatIndex((bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart, 7));
            var backbeatContent = new CountingBackbeatSource((bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart));

            BmsBarContext localContext = createContext(manager, BmsLibrarySource.Local, backbeatIndex, backbeatContent, backbeatEnabled: true);
            BmsBarContext backbeatContext = createContext(manager, BmsLibrarySource.Backbeat, backbeatIndex, backbeatContent, backbeatEnabled: true);

            BmsTableEntry localEntry = tableEntry(local_only_chart);
            BmsTableEntry backbeatEntry = tableEntry(backbeat_only_chart);
            var levelModel = new BmsTableLevel { Name = "10", Entries = new[] { localEntry, backbeatEntry } };
            var levelBar = new BmsHashBar(new BmsDifficultyTable(), levelModel);

            IReadOnlyList<BmsBar> localChildren = levelBar.GetChildren(localContext);
            IReadOnlyList<BmsBar> backbeatChildren = levelBar.GetChildren(backbeatContext);

            BmsTableProgressSummary localStats = BmsTableProgressSummary.ComputeForLevel(levelModel, localContext);
            BmsTableProgressSummary backbeatStats = BmsTableProgressSummary.ComputeForLevel(levelModel, backbeatContext);

            Assert.Multiple(() =>
            {
                Assert.That(localChildren[0], Is.TypeOf<BmsSongBar>());
                Assert.That(localChildren[1], Is.TypeOf<BmsMissingChartBar>(), "Local must never fall back to Backbeat");

                Assert.That(backbeatChildren[0], Is.TypeOf<BmsMissingChartBar>(), "Backbeat must never fall back to Local");
                Assert.That(backbeatChildren[1], Is.TypeOf<BmsSongBar>());

                Assert.That(localStats.OwnedCount, Is.EqualTo(1));
                Assert.That(localStats.TotalEntries, Is.EqualTo(2));
                Assert.That(backbeatStats.OwnedCount, Is.EqualTo(1));
                Assert.That(backbeatStats.TotalEntries, Is.EqualTo(2));
            });
        }

        [Test]
        public void TestSearchAndRandomSelectionStayStrictlyWithinActiveSource()
        {
            BMSBeatmapManager manager = createLocalLibrary(("local.bms", "Local Exclusive", local_only_chart));
            BmsBackbeatIndexRepository backbeatIndex = createBackbeatIndex((bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart, 7));
            var backbeatContent = new CountingBackbeatSource((bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart));

            BmsBarContext localContext = createContext(manager, BmsLibrarySource.Local, backbeatIndex, backbeatContent, backbeatEnabled: true);
            BmsBarContext backbeatContext = createContext(manager, BmsLibrarySource.Backbeat, backbeatIndex, backbeatContent, backbeatEnabled: true);

            BmsBarPage localSearchingBackbeat = new BmsSearchBar("Backbeat Exclusive").GetPage(localContext, null, 50);
            BmsBarPage backbeatSearchingLocal = new BmsSearchBar("Local Exclusive").GetPage(backbeatContext, null, 50);

            BmsChartSummary? localRandom = localContext.ActiveSource.GetRandomChart(localContext);
            BmsChartSummary? backbeatRandom = backbeatContext.ActiveSource.GetRandomChart(backbeatContext);

            Assert.Multiple(() =>
            {
                Assert.That(localSearchingBackbeat.Bars, Is.Empty);
                Assert.That(backbeatSearchingLocal.Bars, Is.Empty);
                Assert.That(localRandom?.Title, Is.EqualTo("Local Exclusive"));
                Assert.That(backbeatRandom?.Title, Is.EqualTo("Backbeat Exclusive"));
                Assert.That(backbeatContent.EnumerateCalls, Is.Zero, "Local mode must never enumerate Backbeat");
                Assert.That(backbeatContent.OpenCalls, Is.Zero);
            });
        }

        [Test]
        public void TestDisabledOrUnavailableBackbeatNeverSubstitutesLocalAndOffersSwitchBar()
        {
            BMSBeatmapManager manager = createLocalLibrary(("local.bms", "Local Exclusive", local_only_chart));
            BmsBackbeatIndexRepository backbeatIndex = createBackbeatIndex((bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart, 7));
            var backbeatContent = new CountingBackbeatSource((bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart));

            BmsBarContext disabledBackbeat = createContext(manager, BmsLibrarySource.Backbeat, backbeatIndex, backbeatContent, backbeatEnabled: false);

            var navigator = new BmsSongSelectNavigator(disabledBackbeat, new BmsEmptyDifficultyTableProvider());
            BmsLibrarySource? requestedSwitch = null;
            navigator.SwitchLibrarySourceRequested += target => requestedSwitch = target;
            navigator.Reset();

            int switchIndex = navigator.SourceBars.ToList().FindIndex(b => b is BmsSwitchLibrarySourceBar);
            Assert.That(switchIndex, Is.GreaterThanOrEqualTo(0), "Unavailable Backbeat must expose an explicit switch-to-Local action");

            navigator.SelectSourceIndex(switchIndex);
            navigator.ActivateSource();

            BmsBarPage searchPage = new BmsSearchBar("Local").GetPage(disabledBackbeat, null, 50);

            Assert.Multiple(() =>
            {
                Assert.That(disabledBackbeat.ActiveSource.IsAvailable, Is.False);
                Assert.That(disabledBackbeat.ActiveSource.UnavailableReason, Is.Not.Null.And.Not.Empty);
                Assert.That(navigator.SourceBars.OfType<BmsFolderBar>(), Is.Empty, "Unavailable Backbeat must never show Local folders");
                Assert.That(searchPage.Bars, Is.Empty, "Unavailable Backbeat must never fall back to Local search");
                Assert.That(disabledBackbeat.ActiveSource.GetRandomChart(disabledBackbeat), Is.Null);
                Assert.That(requestedSwitch, Is.EqualTo(BmsLibrarySource.Local));
                Assert.That(backbeatContent.EnumerateCalls, Is.Zero);
                Assert.That(backbeatContent.OpenCalls, Is.Zero);
            });
        }

        [Test]
        public void TestPlaybackAndAudioResolutionRejectCrossSourceBeatmaps()
        {
            BMSBeatmapManager manager = createLocalLibrary(("local.bms", "Local Exclusive", local_only_chart));
            var backbeatContent = new CountingBackbeatSource((bb_only_bundle_id, "Backbeat Exclusive", backbeat_only_chart));
            var bmsRuleset = new RulesetInfo { ShortName = "bms", Name = "BMS" };

            string localFolder = Path.Combine(root, "library");
            var localSet = new BeatmapSetInfo
            {
                HostingKind = BeatmapSetHostingKind.External,
                ExternalContentRoot = localFolder,
            };
            localSet.Files.Add(new RealmNamedFileUsage(new RealmFile { Hash = "local-hash" }, "local.bms"));
            var localInfo = new BeatmapInfo(bmsRuleset, new BeatmapDifficulty(), new BeatmapMetadata { Title = "Local Exclusive" })
            {
                BeatmapSet = localSet,
                Hash = "local-hash",
            };

            var backbeatInfo = new BeatmapInfo(bmsRuleset, new BeatmapDifficulty(), new BeatmapMetadata
            {
                Title = "Backbeat Exclusive",
                Source = "Backbeat",
                Tags = BackbeatVirtualLibrary.CreateTag(bb_only_bundle_id, 7, null),
            })
            {
                ID = BackbeatVirtualLibrary.CreateBeatmapId(bb_only_bundle_id),
                Hash = bb_only_bundle_id,
            };

            Assert.Multiple(() =>
            {
                // PlayHelper strict source checks
                Assert.That(BmsSongSelectPlayHelper.TryResolveSource(manager, backbeatInfo, BmsLibrarySource.Local, backbeatContent, out _, out _, out _), Is.False);
                Assert.That(BmsSongSelectPlayHelper.TryResolveSource(manager, localInfo, BmsLibrarySource.Backbeat, backbeatContent, out _, out _, out _), Is.False);
                Assert.That(BmsSongSelectPlayHelper.TryResolveSource(manager, localInfo, BmsLibrarySource.Local, null, out string resolvedLocalPath, out _, out _), Is.True);
                Assert.That(resolvedLocalPath, Is.EqualTo(Path.Combine(localFolder, "local.bms")));
                Assert.That(BmsSongSelectPlayHelper.TryResolveSource(manager, backbeatInfo, BmsLibrarySource.Backbeat, backbeatContent, out _, out _, out IBmsChartResourceProvider? bbProvider), Is.True);
                Assert.That(bbProvider, Is.Not.Null);

                // AudioResolver strict source checks
                Assert.That(BmsBeatmapAudioResolver.TryResolveContentSource(backbeatInfo, BmsLibrarySource.Local, backbeatContent, out _, out _), Is.False);
                Assert.That(BmsBeatmapAudioResolver.TryResolveContentSource(localInfo, BmsLibrarySource.Backbeat, backbeatContent, out _, out _), Is.False);
                Assert.That(BmsBeatmapAudioResolver.TryResolveContentSource(localInfo, BmsLibrarySource.Local, null, out string resolvedFolder, out _), Is.True);
                Assert.That(resolvedFolder, Is.EqualTo(localFolder));
                Assert.That(BmsBeatmapAudioResolver.TryResolveContentSource(backbeatInfo, BmsLibrarySource.Backbeat, backbeatContent, out _, out IBmsChartResourceProvider? audioProvider), Is.True);
                Assert.That(audioProvider, Is.Not.Null);
            });
        }

        [Test]
        public void TestSoloSongSelectLocalRecoveryNeverMatchesBackbeatBeatmap()
        {
            var bmsRuleset = new RulesetInfo { ShortName = "bms", Name = "BMS" };
            var backbeatBeatmap = new BeatmapInfo(bmsRuleset, new BeatmapDifficulty(), new BeatmapMetadata
            {
                Title = "Backbeat Chart",
                Source = "Backbeat",
                Tags = BackbeatVirtualLibrary.CreateTag(bb_only_bundle_id, 7, null),
            })
            {
                ID = BackbeatVirtualLibrary.CreateBeatmapId(bb_only_bundle_id),
                Hash = bb_only_bundle_id,
                MD5Hash = "deadbeef",
            };

            var localSet = new BeatmapSetInfo
            {
                HostingKind = BeatmapSetHostingKind.External,
                ExternalContentRoot = Path.Combine(root, "library"),
            };
            localSet.Files.Add(new RealmNamedFileUsage(new RealmFile { Hash = "local-recovery-hash" }, "local.bms"));
            var localBeatmap = new BeatmapInfo(bmsRuleset, new BeatmapDifficulty(), new BeatmapMetadata { Title = "Local Chart" })
            {
                BeatmapSet = localSet,
                Hash = "local-recovery-hash",
                MD5Hash = "deadbeef",
            };

            var sourceRef = new BMSSourceReference
            {
                BeatmapId = Guid.NewGuid(),
                Md5Hash = "deadbeef",
                FolderPath = Path.Combine(root, "library"),
                ChartPath = Path.Combine(root, "library", "local.bms"),
            };

            BeatmapInfo? onlyBackbeatResult = BmsSoloSongSelect.FindLocalReplacementBeatmap(
                new[] { backbeatBeatmap },
                sourceRef,
                "local.bms",
                "local.bms");

            BeatmapInfo? mixedResult = BmsSoloSongSelect.FindLocalReplacementBeatmap(
                new[] { backbeatBeatmap, localBeatmap },
                sourceRef,
                "local.bms",
                "local.bms");

            Assert.Multiple(() =>
            {
                Assert.That(onlyBackbeatResult, Is.Null, "Local stale recovery must never select a Backbeat beatmap");
                Assert.That(mixedResult, Is.SameAs(localBeatmap));
            });
        }

        private BMSBeatmapManager createLocalLibrary(params (string FileName, string Title, string Content)[] charts)
        {
            string libraryPath = Path.Combine(root, "library");
            Directory.CreateDirectory(libraryPath);

            var manager = new BMSBeatmapManager(root);
            var index = new BmsLibraryIndexRepository(Path.Combine(root, BmsStoragePaths.INDEX_DATABASE_FILE));
            index.UpsertSong(new BMSSongCache { FolderPath = libraryPath, Title = "Library" });

            foreach (var (fileName, title, content) in charts)
            {
                string chartPath = Path.Combine(libraryPath, fileName);
                File.WriteAllBytes(chartPath, Encoding.UTF8.GetBytes(content));
                BmsContentHashes hashes = BmsContentHash.ComputeFile(chartPath);
                var cache = new BMSChartCache
                {
                    FolderPath = libraryPath,
                    FileName = fileName,
                    Title = title,
                    Artist = "Local Artist",
                    ContentMd5 = hashes.Md5,
                    ContentSha256 = hashes.Sha256,
                    KeyCount = 7,
                    PlayLevel = 5,
                    TotalNotes = 10,
                };
                index.UpsertChart(cache, Guid.NewGuid(), BmsPathKeys.ComputeChartPathKey(chartPath));
            }

            manager.LoadCache();
            manager.SetRootPaths(new[] { libraryPath });
            return manager;
        }

        private BmsBackbeatIndexRepository createBackbeatIndex(params (string BundleId, string Title, string Content, int KeyCount)[] bundles)
        {
            var repo = new BmsBackbeatIndexRepository(Path.Combine(root, BmsStoragePaths.BACKBEAT_INDEX_DATABASE_FILE));
            repo.ReplaceStoreSnapshot("test-store", bundles.Select(b =>
            {
                BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(b.Content));
                return new BmsBackbeatIndexedBundle(
                    b.BundleId,
                    "test-store",
                    b.Title,
                    "Backbeat",
                    b.Title,
                    "bms",
                    b.KeyCount,
                    5,
                    hashes.Sha256,
                    hashes.Md5,
                    $"{b.Title}|bms",
                    DateTime.UtcNow.Ticks);
            }));
            return repo;
        }

        private BmsBarContext createContext(
            BMSBeatmapManager manager,
            BmsLibrarySource librarySource,
            BmsBackbeatIndexRepository backbeatIndex,
            IBackbeatContentSource backbeatContent,
            bool backbeatEnabled)
        {
            var folderTree = BmsFolderTree.Build(manager.RootPaths);
            string filterPath = Path.Combine(root, "filter.db");
            var sqlQuery = new BmsSqlSongQuery(filterPath, manager);

            if (librarySource == BmsLibrarySource.Backbeat)
            {
                var bbSource = new BmsBackbeatLibrarySource(manager, backbeatIndex, backbeatEnabled ? backbeatContent : null, backbeatEnabled);
                return new BmsBarContext
                {
                    BeatmapManager = manager,
                    FolderTree = folderTree,
                    SqlQuery = sqlQuery,
                    FilterDatabasePath = filterPath,
                    Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics.db")),
                    LampStore = new BmsLampStore(),
                    Realm = null!,
                    BackbeatIndexRepository = bbSource.IsAvailable ? backbeatIndex : null,
                    BackbeatContentSource = bbSource.IsAvailable ? backbeatContent : null,
                    ActiveSource = bbSource,
                };
            }

            return new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = folderTree,
                SqlQuery = sqlQuery,
                FilterDatabasePath = filterPath,
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics.db")),
                LampStore = new BmsLampStore(),
                Realm = null!,
                ActiveSource = new BmsLocalLibrarySource(manager, folderTree, sqlQuery),
            };
        }

        private static BmsTableEntry tableEntry(string content)
        {
            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(content));
            return new BmsTableEntry { Sha256 = hashes.Sha256, Md5 = hashes.Md5 };
        }

        private sealed class CountingBackbeatSource : IBackbeatContentSource
        {
            private readonly Dictionary<string, (string Title, byte[] Data)> bundles = new Dictionary<string, (string, byte[])>(StringComparer.Ordinal);

            public CountingBackbeatSource(params (string BundleId, string Title, string Content)[] items)
            {
                foreach (var item in items)
                    bundles[item.BundleId] = (item.Title, Encoding.UTF8.GetBytes(item.Content));
            }

            public int EnumerateCalls { get; private set; }
            public int OpenCalls { get; private set; }

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles()
            {
                EnumerateCalls++;
                return bundles.Select(kv => new BackbeatBundleEntry(kv.Key, kv.Value.Title, "bms")).ToArray();
            }

            public BackbeatBmsChart? TryOpenChart(string bundleId)
            {
                OpenCalls++;
                return bundles.TryGetValue(bundleId, out var entry)
                    ? new BackbeatBmsChart(bundleId, entry.Title, "bms", entry.Data, _ => null)
                    : null;
            }
        }
    }
}
