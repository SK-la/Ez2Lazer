// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
    [TestFixture]
    public class BmsHashBarSourceResolutionTest
    {
        private const string chart_text = "#TITLE Shared chart\n#WAV01 hit.wav\n#00111:01\n";
        private const string bundle_id = "b-0000000000000000000000000000000000000000000000000000000000000001";

        private string root = null!;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-table-source-{Guid.NewGuid():N}");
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
                // SQLite handles may briefly outlive the fixture on Windows.
            }
        }

        [Test]
        public void TestLocalBmsWinsWhenBothSourcesHaveTheSameContent()
        {
            BMSBeatmapManager manager = createManager(chart_text);
            var backbeat = new FakeBackbeatSource(bundle_id, chart_text);
            BmsTableEntry entry = tableEntry(chart_text);

            BmsBar result = new BmsHashBar(new BmsDifficultyTable(), new BmsTableLevel { Entries = new[] { entry } })
                            .GetChildren(createContext(manager, backbeat)).Single();

            Assert.That(result, Is.TypeOf<BmsSongBar>());
            Assert.That(((BmsSongBar)result).BackbeatBundleId, Is.Null);
            Assert.That(backbeat.OpenCount, Is.Zero, "the local content match should avoid opening Backbeat bundles");
        }

        [Test]
        public void TestGlobalSearchUsesBackbeatForUnmatchedChartHash()
        {
            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_text));
            var backbeat = new FakeBackbeatSource(bundle_id, chart_text);
            BmsBarContext context = createContext(createManager(), backbeat);
            context.SetBackbeatProjectionsForTesting(new[]
            {
                new BmsBackbeatChartProjection(new BackbeatBundleEntry(bundle_id, "Backbeat chart", "bms"), hashes.Sha256, hashes.Md5, 7),
            });
            var table = new BmsDifficultyTable();
            var navigator = new BmsSongSelectNavigator(context, new SingleTableProvider(table));
            var hashIndex = new BmsBackbeatHashIndex(createManager(), backbeat);
            hashIndex.Refresh();
            navigator.SetGlobalBackbeatHashIndex(hashIndex);
            navigator.Reset();
            navigator.AddSearch("Backbeat chart");

            Assert.That(navigator.ListBars.OfType<BmsSongBar>().Select(song => song.BackbeatBundleId), Is.EqualTo(new[] { bundle_id }));
        }

        [Test]
        public void TestOpenTableLevelRefreshesWhenBackbeatProjectionArrives()
        {
            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_text));
            var backbeat = new FakeBackbeatSource(bundle_id, chart_text);
            BmsBarContext context = createContext(createManager(), backbeat);
            var level = new BmsTableLevel { Name = "10", Entries = new[] { new BmsTableEntry { Sha256 = hashes.Sha256, Md5 = hashes.Md5 } } };
            var table = new BmsDifficultyTable { Name = "Test table", Levels = new[] { level } };
            var navigator = new BmsSongSelectNavigator(context, new SingleTableProvider(table));
            navigator.Reset();
            navigator.SelectSourceIndex(navigator.SourceBars.ToList().FindIndex(bar => bar is BmsTableBar));
            navigator.ActivateSource();
            navigator.SelectSourceIndex(navigator.SourceBars.ToList().FindIndex(bar => bar is BmsHashBar));
            navigator.ActivateSource();

            Assert.That(navigator.ListBars.Single(), Is.TypeOf<BmsMissingChartBar>());

            context.SetBackbeatProjectionsForTesting(new[]
            {
                new BmsBackbeatChartProjection(new BackbeatBundleEntry(bundle_id, "Backbeat", "bms"), hashes.Sha256, hashes.Md5, 7),
            });
            navigator.RefreshOpenTableLevel();

            Assert.That(((BmsSongBar)navigator.ListBars.Single()).BackbeatBundleId, Is.EqualTo(bundle_id));
            Assert.That(backbeat.OpenCount, Is.Zero);
        }

        [Test]
        public void TestBackbeatProjectionUsesSha256MatchBeforeMd5Fallback()
        {
            const string other_bundle_id = "b-0000000000000000000000000000000000000000000000000000000000000002";
            const string other_chart = "#TITLE Other chart\n#00111:02\n";
            BmsContentHashes preferred = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_text));
            BmsContentHashes fallback = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(other_chart));
            var backbeat = new FakeBackbeatSource(bundle_id, chart_text);
            BmsBarContext context = createContext(createManager(), backbeat);
            context.SetBackbeatProjectionsForTesting(new[]
            {
                new BmsBackbeatChartProjection(new BackbeatBundleEntry(bundle_id, "Preferred", "bms"), preferred.Sha256, preferred.Md5, 7),
                new BmsBackbeatChartProjection(new BackbeatBundleEntry(other_bundle_id, "Fallback", "bms"), fallback.Sha256, fallback.Md5, 7),
            });
            var entry = new BmsTableEntry { Sha256 = preferred.Sha256, Md5 = fallback.Md5 };

            BmsBar result = new BmsHashBar(new BmsDifficultyTable(), new BmsTableLevel { Entries = new[] { entry } })
                            .GetChildren(context).Single();

            Assert.That(((BmsSongBar)result).BackbeatBundleId, Is.EqualTo(bundle_id));
            Assert.That(backbeat.OpenCount, Is.Zero);
        }

        [Test]
        public void TestBackbeatProjectionMatchesShaAndMd5WithoutOpeningBundle()
        {
            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_text));
            var backbeat = new FakeBackbeatSource(bundle_id, chart_text);
            BmsBarContext context = createContext(createManager(), backbeat);
            context.SetBackbeatProjectionsForTesting(new[]
            {
                new BmsBackbeatChartProjection(new BackbeatBundleEntry(bundle_id, "Backbeat", "bms"), hashes.Sha256, hashes.Md5, 7),
            });

            BmsTableEntry shaEntry = new BmsTableEntry { Sha256 = hashes.Sha256 };
            BmsTableEntry md5Entry = new BmsTableEntry { Md5 = hashes.Md5 };
            var level = new BmsHashBar(new BmsDifficultyTable(), new BmsTableLevel { Entries = new[] { shaEntry, md5Entry } });

            IReadOnlyList<BmsBar> bars = level.GetChildren(context);

            Assert.That(bars.OfType<BmsSongBar>().Select(bar => bar.BackbeatBundleId), Is.EqualTo(new[] { bundle_id, bundle_id }));
            Assert.That(backbeat.OpenCount, Is.Zero);
        }

        [Test]
        public void TestBackbeatRemainsMissingUntilProjectionIsReady()
        {
            var backbeat = new FakeBackbeatSource(bundle_id, chart_text);
            BmsTableEntry entry = tableEntry(chart_text);

            BmsBar result = new BmsHashBar(new BmsDifficultyTable(), new BmsTableLevel { Entries = new[] { entry } })
                            .GetChildren(createContext(createManager(), backbeat)).Single();

            Assert.That(result, Is.TypeOf<BmsMissingChartBar>());
            Assert.That(backbeat.OpenCount, Is.Zero, "opening a difficulty table must not open chart bundles");
        }

        [Test]
        public void TestBackbeatMd5LookupDoesNotOpenChartBundles()
        {
            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_text));
            var entry = new BmsTableEntry { Md5 = hashes.Md5 };
            var backbeat = new FakeBackbeatSource(bundle_id, chart_text);

            BmsBar result = new BmsHashBar(new BmsDifficultyTable(), new BmsTableLevel { Entries = new[] { entry } })
                            .GetChildren(createContext(createManager(), backbeat)).Single();

            Assert.That(result, Is.TypeOf<BmsMissingChartBar>());
            Assert.That(backbeat.OpenCount, Is.Zero);
        }

        [Test]
        public void TestUnmatchedBackbeatRemainsMissingWithoutOpeningBundles()
        {
            var entry = new BmsTableEntry { Sha256 = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes("other chart")).Sha256 };
            var backbeat = new FakeBackbeatSource(bundle_id, chart_text);
            var level = new BmsHashBar(new BmsDifficultyTable(), new BmsTableLevel { Entries = new[] { entry } });

            BmsBar unmatched = level.GetChildren(createContext(createManager(), backbeat)).Single();

            Assert.That(unmatched, Is.TypeOf<BmsMissingChartBar>());
            Assert.That(backbeat.OpenCount, Is.Zero);
        }

        private BMSBeatmapManager createManager(string? content = null)
        {
            var manager = new BMSBeatmapManager(root);
            if (content == null)
                return manager;

            string libraryPath = Path.Combine(root, "library");
            Directory.CreateDirectory(libraryPath);
            string chartPath = Path.Combine(libraryPath, "chart.bms");
            File.WriteAllBytes(chartPath, Encoding.UTF8.GetBytes(content));
            BmsContentHashes hashes = BmsContentHash.ComputeFile(chartPath);
            var chart = new BMSChartCache
            {
                FolderPath = libraryPath,
                FileName = "chart.bms",
                Title = "Local chart",
                Artist = "Local artist",
                ContentMd5 = hashes.Md5,
                ContentSha256 = hashes.Sha256,
                KeyCount = 7,
                PlayLevel = 3,
                TotalNotes = 1,
            };
            var index = new BmsLibraryIndexRepository(Path.Combine(root, BmsStoragePaths.INDEX_DATABASE_FILE));
            index.UpsertSong(new BMSSongCache { FolderPath = libraryPath, Title = "Local chart" });
            index.UpsertChart(chart, Guid.NewGuid(), BmsPathKeys.ComputeChartPathKey(chartPath));
            manager.LoadCache();
            return manager;
        }

        private BmsBarContext createContext(BMSBeatmapManager manager, IBackbeatContentSource? source)
            => new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = BmsFolderTree.Build(manager.RootPaths),
                SqlQuery = new BmsSqlSongQuery(Path.Combine(root, "filter.db"), manager),
                FilterDatabasePath = Path.Combine(root, "filter.db"),
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics.db")),
                LampStore = new BmsLampStore(new BeatorajaLampScheme()),
                Realm = null!,
                BackbeatContentSource = source,
            };

        private static BmsTableEntry tableEntry(string chart)
        {
            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart));
            return new BmsTableEntry { Sha256 = hashes.Sha256, Md5 = hashes.Md5 };
        }

        private sealed class SingleTableProvider : IBmsDifficultyTableProvider
        {
            private readonly BmsTableBar table;

            public SingleTableProvider(BmsDifficultyTable value)
            {
                table = new BmsTableBar(value);
            }

            public IReadOnlyList<BmsTableBar> GetTables() => new[] { table };
        }

        private sealed class FakeBackbeatSource : IBackbeatContentSource
        {
            private readonly Dictionary<string, byte[]> charts = new Dictionary<string, byte[]>(StringComparer.Ordinal);

            public FakeBackbeatSource(string id, string chart)
            {
                AddBundle(id, chart);
            }

            public int OpenCount { get; private set; }
            public bool ThrowOnOpen { get; set; }
            public Func<string, Stream?>? AssetResolver { get; set; }

            public void AddBundle(string id, string chart)
                => charts[id] = Encoding.UTF8.GetBytes(chart);

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles()
                => charts.Keys.Select(id => new BackbeatBundleEntry(id, "Backbeat chart", "bms")).ToArray();

            public BackbeatBmsChart? TryOpenChart(string bundleId)
            {
                OpenCount++;
                if (ThrowOnOpen)
                    throw new InvalidOperationException("bundle unavailable");

                return charts.TryGetValue(bundleId, out byte[]? chart) ? new BackbeatBmsChart(bundleId, "Backbeat chart", "bms", chart, path => AssetResolver?.Invoke(path)) : null;
            }
        }
    }
}
