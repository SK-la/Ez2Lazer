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
    /// Opt-in real-corpus test for PR C: samples 50 real Backbeat charts, imports 10 of them as local BMS files,
    /// and verifies PR C's per-chart multi-source fallback, standalone Backbeat folder and non-duplicated queries.
    /// </summary>
    [TestFixture]
    public class BmsMultiSourceCorpusSampledTest
    {
        private string root = null!;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "ez2lazer-corpus-prc-" + Guid.NewGuid().ToString("N"));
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
        public void TestRandom50ChartsMultiSourceFallback()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("EZ2LAZER_BACKBEAT_CORPUS_TEST"), "1", StringComparison.Ordinal))
                Assert.Ignore("Set EZ2LAZER_BACKBEAT_CORPUS_TEST=1 to run the 50-chart multi-source test.");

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
            string libraryPath = Path.Combine(root, "library");
            Directory.CreateDirectory(libraryPath);

            var backbeatRecords = new List<(string BundleId, string Title, string Extension, BmsContentHashes Hashes, int KeyCount, string FileName)>();
            var localExpected = new List<string>();
            var sw = Stopwatch.StartNew();

            for (int i = 0; i < sampled.Count; i++)
            {
                BackbeatBundleEntry entry = sampled[i];
                BackbeatBmsChart? chart = reader.TryOpenChart(entry.BundleId);
                Assert.That(chart, Is.Not.Null, $"sampled chart {entry.BundleId} must be readable");

                BmsContentHashes hashes = BmsContentHash.ComputeBytes(chart!.ChartData.Span);
                string title = string.IsNullOrWhiteSpace(entry.Description) ? $"Chart {i}" : entry.Description;
                string extension = string.IsNullOrWhiteSpace(chart.Extension) ? "bms" : chart.Extension.TrimStart('.');
                string fileName = $"local-sample-{i}.{extension}";
                backbeatRecords.Add((entry.BundleId, title, extension, hashes, BmsChartKeyCounter.FALLBACK_KEY_COUNT, fileName));

                // Make the first 10 sampled charts also exist as local plain BMS files.
                if (i < Math.Min(10, sampleSize))
                {
                    File.WriteAllBytes(Path.Combine(libraryPath, fileName), chart.ChartData.ToArray());
                    localExpected.Add(entry.BundleId);
                }
            }

            sw.Stop();
            TestContext.Out.WriteLine($"Opened {sampled.Count} real Backbeat charts from store in {sw.ElapsedMilliseconds} ms; local overlap count = {localExpected.Count}");

            var manager = new BMSBeatmapManager(root);
            var localIndex = new BmsLibraryIndexRepository(Path.Combine(root, BmsStoragePaths.INDEX_DATABASE_FILE));
            localIndex.UpsertSong(new BMSSongCache { FolderPath = libraryPath, Title = "Sampled Local" });

            foreach (var rec in backbeatRecords.Where((r, idx) => idx < localExpected.Count))
            {
                string fullPath = Path.Combine(libraryPath, rec.FileName);
                localIndex.UpsertChart(new BMSChartCache
                {
                    FolderPath = libraryPath,
                    FileName = rec.FileName,
                    Title = rec.Title,
                    Artist = "Local Artist",
                    ContentMd5 = rec.Hashes.Md5,
                    ContentSha256 = rec.Hashes.Sha256,
                    KeyCount = 7,
                    PlayLevel = 5,
                    TotalNotes = 10,
                }, Guid.NewGuid(), BmsPathKeys.ComputeChartPathKey(fullPath));
            }

            manager.LoadCache();
            manager.SetRootPaths(new[] { libraryPath });

            var backbeatIndex = new BmsBackbeatIndexRepository(Path.Combine(root, BmsStoragePaths.BACKBEAT_INDEX_DATABASE_FILE));
            const string probeSubTitle = "CorpusProbeSubtitleXYZ";
            backbeatIndex.ReplaceStoreSnapshot("sample-store", backbeatRecords.Select((rec, idx) => new BmsBackbeatIndexedBundle(
                rec.BundleId,
                "sample-store",
                rec.Title,
                "Backbeat",
                rec.Title,
                rec.Extension,
                7,
                5,
                rec.Hashes.Sha256,
                rec.Hashes.Md5,
                $"{rec.Title}|{rec.Extension}",
                DateTime.UtcNow.Ticks,
                SubTitle: idx == 10 ? probeSubTitle : string.Empty)));

            var contentSource = new SampledContentSource(sampled);
            var folderTree = BmsFolderTree.Build(manager.RootPaths);
            string filterPath = Path.Combine(root, "filter-multisource.db");
            seedLocalFilterDatabase(filterPath, manager);
            var sqlQuery = new BmsSqlSongQuery(filterPath, manager);
            var backbeatSource = new BmsBackbeatLibrarySource(manager, backbeatIndex, contentSource, isEnabled: true);
            var multiSource = new BmsMultiSourceLibrarySource(new BmsLocalLibrarySource(manager, folderTree, sqlQuery), backbeatSource);

            var context = new BmsBarContext
            {
                BeatmapManager = manager,
                FolderTree = folderTree,
                SqlQuery = sqlQuery,
                FilterDatabasePath = filterPath,
                Analytics = new BmsAnalyticsSqliteRepository(Path.Combine(root, "analytics-multisource.db")),
                LampStore = new BmsLampStore(),
                Realm = null!,
                BackbeatIndexRepository = backbeatIndex,
                BackbeatContentSource = contentSource,
                ActiveSource = multiSource,
            };

            sw.Restart();
            var localHits = 0;
            var backbeatHits = 0;

            for (int i = 0; i < backbeatRecords.Count; i++)
            {
                var rec = backbeatRecords[i];
                bool ok = multiSource.TryResolveDifficultyTableEntry(new BmsTableEntry { Sha256 = rec.Hashes.Sha256, Md5 = rec.Hashes.Md5 }, out BmsSongBar? bar);
                Assert.That(ok, Is.True, $"entry {rec.BundleId} should resolve from one of the sources");

                Assert.That(bar!.Summary.ContentHash, Is.EqualTo(rec.Hashes.Sha256), $"resolved bar for {rec.BundleId} must carry its own content hash");

                if (i < localExpected.Count)
                {
                    if (bar.BackbeatBundleId == null)
                        localHits++;
                }
                else if (bar.BackbeatBundleId == rec.BundleId)
                {
                    backbeatHits++;
                }
            }

            IReadOnlyList<BmsBar> rootBars = multiSource.BuildRootSourceBars(context);
            var bbFolder = rootBars.OfType<BmsBackbeatFolderBar>().SingleOrDefault();
            int bbFolderCount = bbFolder?.CountMatches(context) ?? -1;

            BmsBarPage subTitleSearch = multiSource.Search(context, probeSubTitle, null, 10);
            bool subTitleFound = subTitleSearch.Bars.OfType<BmsSongBar>().Any(b => b.BackbeatBundleId == backbeatRecords[10].BundleId);
            var localFolderBars = rootBars.OfType<BmsFolderBar>().ToList();

            int commandCount = multiSource.CountCommandMatches(context, "1=1", true);
            BmsBarPage commandPage = multiSource.ExecuteCommand(context, "1=1", true, null, sampleSize + 50);
            long searchMs = sw.ElapsedMilliseconds;

            TestContext.Out.WriteLine($"MultiSource sample results: localHits={localHits}/{localExpected.Count}, backbeatHits={backbeatHits}/{backbeatRecords.Count - localExpected.Count}, bbFolderCount={bbFolderCount}, commandCount={commandCount}, commandPageBars={commandPage.Bars.Count} (elapsed {searchMs} ms)");

            Assert.Multiple(() =>
            {
                Assert.That(localFolderBars, Is.Not.Empty, "local real folders must be listed (guards against vacuous All on empty set)");
                Assert.That(localFolderBars, Has.Count.EqualTo(1));
                Assert.That(localFolderBars.Single().FullPath, Is.EqualTo(libraryPath), "plain BMS folders must only list local folders");
                Assert.That(subTitleFound, Is.True, "Backbeat search must match indexed SubTitle");
                Assert.That(bbFolder, Is.Not.Null);
                Assert.That(bbFolderCount, Is.EqualTo(sampleSize), "Backbeat standalone folder lists ALL Backbeat charts without local dedup");
                Assert.That(localHits, Is.EqualTo(localExpected.Count), "overlapping charts must resolve to local first");
                Assert.That(backbeatHits, Is.EqualTo(backbeatRecords.Count - localExpected.Count), "non-overlapping charts must fall back to Backbeat");
                Assert.That(commandCount, Is.EqualTo(sampleSize), "command count must deduplicate overlapping local/Backbeat charts per song");
                Assert.That(commandPage.Bars, Has.Count.EqualTo(sampleSize));
            });
        }

        private static void seedLocalFilterDatabase(string filterPath, BMSBeatmapManager manager)
        {
            if (File.Exists(filterPath))
                File.Delete(filterPath);

            using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={filterPath}"))
            {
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
        }

        private sealed class SampledContentSource : IBackbeatContentSource
        {
            private readonly IReadOnlyList<BackbeatBundleEntry> entries;

            public SampledContentSource(IReadOnlyList<BackbeatBundleEntry> entries) => this.entries = entries;

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles() => entries;

            public BackbeatBmsChart? TryOpenChart(string bundleId) => null;
        }
    }
}
