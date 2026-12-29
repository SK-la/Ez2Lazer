// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Microsoft.Data.Sqlite;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    /// <summary>
    /// Regression tests for LR2 Clear Lamp scheme, Gauge/EX Score/MINBP/ContentHash persistence,
    /// cross-difficulty isolation, and Results LR2 summary (#421 sections 4 &amp; 5).
    /// </summary>
    [TestFixture]
    public class BmsLr2ResultsAndPersistenceTest
    {
        [Test]
        public void TestLr2LampRulesCapAtFullCombo()
        {
            var allPg = new BmsLampContext(
                Cleared: true,
                Gauge: BmsGaugeType.ExHard,
                MissCount: 0,
                GreatCount: 0,
                GoodCount: 0,
                BadCount: 0,
                PerfectGreatCount: 500,
                TotalNotes: 500);

            // LR2 stops at FullCombo.
            Assert.That(BmsLampRules.ResolveLamp(allPg, BmsPlayMode.LR2), Is.EqualTo(BmsClearLamp.FullCombo));

            // BAD breaks combo in LR2 -> falls back to clearing gauge lamp (Hard), NOT FullCombo.
            var withBad = allPg with { Gauge = BmsGaugeType.Hard, BadCount = 1, PerfectGreatCount = 499 };
            Assert.That(BmsLampRules.ResolveLamp(withBad, BmsPlayMode.LR2), Is.EqualTo(BmsClearLamp.Hard));

            // Not cleared -> Failed regardless of gauge.
            var failed = allPg with { Cleared = false, Gauge = BmsGaugeType.Normal, MissCount = 10 };
            Assert.That(BmsLampRules.ResolveLamp(failed, BmsPlayMode.LR2), Is.EqualTo(BmsClearLamp.Failed));
        }

        [TestCase(BmsGaugeType.LightAssistEasy, BmsClearLamp.LightAssistEasy)]
        [TestCase(BmsGaugeType.FullCombo, BmsClearLamp.FullCombo)]
        [TestCase(BmsGaugeType.Class, BmsClearLamp.Normal)]
        [TestCase(BmsGaugeType.ExClass, BmsClearLamp.Hard)]
        [TestCase(BmsGaugeType.ExHardClass, BmsClearLamp.ExHard)]
        public void TestExtendedLr2GaugesMapToTheirClearLamps(BmsGaugeType gauge, BmsClearLamp expected)
        {
            var context = new BmsLampContext(
                Cleared: true,
                Gauge: gauge,
                MissCount: 1,
                GreatCount: 20,
                GoodCount: 2,
                BadCount: 1,
                PerfectGreatCount: 100,
                TotalNotes: 124);

            Assert.That(BmsLampRules.ResolveLamp(context, BmsPlayMode.LR2), Is.EqualTo(expected));
        }

        [Test]
        public void TestIidxLampUsesBpForFullComboAndDoesNotCreatePerfectOrMax()
        {
            var fullCombo = new BmsLampContext(
                Cleared: true,
                Gauge: BmsGaugeType.Normal,
                MissCount: 0,
                GreatCount: 0,
                GoodCount: 0,
                BadCount: 0,
                PerfectGreatCount: 100,
                TotalNotes: 100);

            Assert.That(BmsLampRules.ResolveLamp(fullCombo, BmsPlayMode.IIDX), Is.EqualTo(BmsClearLamp.FullCombo));
            Assert.That(BmsLampRules.ResolveLamp(fullCombo with { EmptyPoorCount = 1 }, BmsPlayMode.IIDX), Is.EqualTo(BmsClearLamp.Normal));
            Assert.That(BmsLampRules.ResolveLamp(fullCombo with { BadCount = 1, PerfectGreatCount = 99 }, BmsPlayMode.IIDX), Is.EqualTo(BmsClearLamp.Normal));
        }

        [Test]
        public void TestLampRulesUseExplicitPlayMode()
        {
            var context = new BmsLampContext(
                Cleared: true,
                Gauge: BmsGaugeType.Normal,
                MissCount: 0,
                GreatCount: 0,
                GoodCount: 0,
                BadCount: 0,
                PerfectGreatCount: 100,
                TotalNotes: 100,
                EmptyPoorCount: 1);

            Assert.That(BmsLampRules.ResolveLamp(context, BmsPlayMode.LR2), Is.EqualTo(BmsClearLamp.FullCombo));
            Assert.That(BmsLampRules.ResolveLamp(context, BmsPlayMode.IIDX), Is.EqualTo(BmsClearLamp.Normal));
        }

        [Test]
        public void TestLampContextMapsScoreStatistics()
        {
            var statistics = new Dictionary<HitResult, int>
            {
                [HitResult.Perfect] = 10,
                [HitResult.Great] = 4,
                [HitResult.Good] = 2,
                [HitResult.Ok] = 1,
                [HitResult.Meh] = 3,
                [HitResult.Miss] = 5,
                [HitResult.Poor] = 6,
            };

            var context = BmsLampContext.FromStatistics(statistics, cleared: true, gauge: BmsGaugeType.Hard, finalGauge: 0.75);

            Assert.That(context.PerfectGreatCount, Is.EqualTo(10));
            Assert.That(context.GreatCount, Is.EqualTo(4));
            Assert.That(context.GoodCount, Is.EqualTo(3));
            Assert.That(context.BadCount, Is.EqualTo(3));
            Assert.That(context.MissCount, Is.EqualTo(5));
            Assert.That(context.EmptyPoorCount, Is.EqualTo(6));
            Assert.That(context.TotalNotes, Is.EqualTo(25));
            Assert.That(context.Bp, Is.EqualTo(14));
            Assert.That(context.ExScore, Is.EqualTo(24));
            Assert.That(context.FinalGauge, Is.EqualTo(0.75));
        }

        [Test]
        public void TestLampStoreKeepsModeRecordsSeparate()
        {
            var beatmap = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "same_chart_content" };
            var store = new BmsLampStore();
            store.ReportPlay(beatmap, clear(BmsGaugeType.Easy) with { BadCount = 1 }, BmsPlayMode.LR2);
            store.ReportPlay(beatmap, clear(BmsGaugeType.Normal) with { EmptyPoorCount = 1 }, BmsPlayMode.IIDX);

            Assert.That(store.TryGetRecord(beatmap.ID, BmsPlayMode.LR2, out _), Is.True);

            Assert.That(store.GetLamp(beatmap.ID, BmsPlayMode.LR2), Is.EqualTo(BmsClearLamp.Easy));
            Assert.That(store.GetLamp(beatmap.ID, BmsPlayMode.IIDX), Is.EqualTo(BmsClearLamp.Normal));
            Assert.That(store.GetLamp(beatmap.ID), Is.EqualTo(BmsClearLamp.Normal));
            Assert.That(store.TryGetRecord(beatmap.ID, out var best), Is.True);
            Assert.That(best.PlayMode, Is.EqualTo(BmsPlayMode.IIDX));
            Assert.That(store.TryGetRecordByContentHash("same_chart_content", BmsPlayMode.LR2, out var lr2ByHash), Is.True);
            Assert.That(lr2ByHash.PlayMode, Is.EqualTo(BmsPlayMode.LR2));
            Assert.That(store.GetLampByContentHash("same_chart_content", BmsPlayMode.IIDX), Is.EqualTo(BmsClearLamp.Normal));
            Assert.That(store.GetLampByContentHash("same_chart_content"), Is.EqualTo(BmsClearLamp.Normal));
        }

        [Test]
        public void TestLampV2MigrationPreservesRowsAsLr2()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"bms-lamp-v2-migration-{Guid.NewGuid():N}");
            string dbPath = Path.Combine(tempDir, "lamps.sqlite");
            Guid beatmapId = Guid.NewGuid();

            try
            {
                Directory.CreateDirectory(tempDir);

                using (var connection = new SqliteConnection($"Data Source={dbPath}"))
                {
                    connection.Open();
                    using var command = connection.CreateCommand();
                    command.CommandText = @"
CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
INSERT INTO meta (key, value) VALUES ('schema_version', '2');
CREATE TABLE bms_lamp (
    beatmap_id TEXT PRIMARY KEY,
    lamp INTEGER NOT NULL,
    miss INTEGER NOT NULL DEFAULT 0,
    great INTEGER NOT NULL DEFAULT 0,
    good INTEGER NOT NULL DEFAULT 0,
    bad INTEGER NOT NULL DEFAULT 0,
    pgreat INTEGER NOT NULL DEFAULT 0,
    total INTEGER NOT NULL DEFAULT 0,
    updated_at INTEGER NOT NULL DEFAULT 0,
    gauge_type INTEGER NOT NULL DEFAULT 2,
    best_ex_score INTEGER NOT NULL DEFAULT 0,
    min_bp INTEGER NOT NULL DEFAULT -1,
    final_gauge REAL NOT NULL DEFAULT 0,
    content_hash TEXT NOT NULL DEFAULT ''
);
INSERT INTO bms_lamp (beatmap_id, lamp, miss, great, good, bad, pgreat, total, updated_at, gauge_type, best_ex_score, min_bp, final_gauge, content_hash)
VALUES ($id, 7, 1, 20, 3, 1, 80, 104, 1234, 3, 180, 5, 0.75, 'migrated_hash');";
                    command.Parameters.AddWithValue("$id", beatmapId.ToString("D"));
                    command.ExecuteNonQuery();
                }

                using var repository = new BmsLampSqliteRepository(dbPath);
                BmsLampRecord migrated = repository.LoadAll().Single();

                Assert.Multiple(() =>
                {
                    Assert.That(migrated.BeatmapId, Is.EqualTo(beatmapId));
                    Assert.That(migrated.PlayMode, Is.EqualTo(BmsPlayMode.LR2));
                    Assert.That(migrated.Lamp, Is.EqualTo(BmsClearLamp.ExHard));
                    Assert.That(migrated.BestExScore, Is.EqualTo(180));
                    Assert.That(migrated.MinBp, Is.EqualTo(5));
                    Assert.That(migrated.ContentHash, Is.EqualTo("migrated_hash"));
                });

                repository.Upsert(migrated with { PlayMode = BmsPlayMode.IIDX, Lamp = BmsClearLamp.Hard });
                Assert.That(repository.LoadAll().Select(row => row.PlayMode).OrderBy(mode => mode).ToArray(), Is.EqualTo(new[] { BmsPlayMode.LR2, BmsPlayMode.IIDX }.OrderBy(mode => mode).ToArray()));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void TestLampV1MigrationPreservesRowsAsLr2()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"bms-lamp-v1-migration-{Guid.NewGuid():N}");
            string dbPath = Path.Combine(tempDir, "lamps.sqlite");
            Guid beatmapId = Guid.NewGuid();

            try
            {
                Directory.CreateDirectory(tempDir);

                using (var connection = new SqliteConnection($"Data Source={dbPath}"))
                {
                    connection.Open();
                    using var command = connection.CreateCommand();
                    command.CommandText = @"
CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
INSERT INTO meta (key, value) VALUES ('schema_version', '1');
CREATE TABLE bms_lamp (
    beatmap_id TEXT PRIMARY KEY,
    lamp INTEGER NOT NULL,
    miss INTEGER NOT NULL DEFAULT 0,
    great INTEGER NOT NULL DEFAULT 0,
    good INTEGER NOT NULL DEFAULT 0,
    bad INTEGER NOT NULL DEFAULT 0,
    pgreat INTEGER NOT NULL DEFAULT 0,
    total INTEGER NOT NULL DEFAULT 0,
    updated_at INTEGER NOT NULL DEFAULT 0
);
INSERT INTO bms_lamp (beatmap_id, lamp, miss, great, good, bad, pgreat, total, updated_at)
VALUES ($id, 5, 2, 20, 3, 1, 70, 96, 321);";
                    command.Parameters.AddWithValue("$id", beatmapId.ToString("D"));
                    command.ExecuteNonQuery();
                }

                using var repository = new BmsLampSqliteRepository(dbPath);
                BmsLampRecord migrated = repository.LoadAll().Single();

                Assert.Multiple(() =>
                {
                    Assert.That(migrated.BeatmapId, Is.EqualTo(beatmapId));
                    Assert.That(migrated.PlayMode, Is.EqualTo(BmsPlayMode.LR2));
                    Assert.That(migrated.Lamp, Is.EqualTo(BmsClearLamp.Normal));
                    Assert.That(migrated.GaugeType, Is.EqualTo(BmsGaugeType.Normal));
                    Assert.That(migrated.BestExScore, Is.EqualTo(160));
                    Assert.That(migrated.MinBp, Is.EqualTo(-1));
                });
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void TestLampStoreMergesMetricsAndContentHashAcrossReload()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"bms-lamp-v2-{Guid.NewGuid():N}");
            string dbPath = Path.Combine(tempDir, "lamps.sqlite");

            try
            {
                var diffA = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "sha256_diff_hyper" };
                var diffB = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "sha256_diff_another" };

                var store = new BmsLampStore();

                // Play 1 on diffA: Normal Clear, EX=150, BP=8
                var play1 = new BmsLampContext(
                    Cleared: true, Gauge: BmsGaugeType.Normal,
                    MissCount: 5, GreatCount: 30, GoodCount: 5, BadCount: 2, PerfectGreatCount: 60,
                    TotalNotes: 102, EmptyPoorCount: 1, FinalGauge: 0.86);
                store.ReportPlay(diffA, play1);

                // Play 2 on diffA: Failed on Hard, but higher EX=170 and lower BP=4 -> updates BestExScore & MinBp without downgrading Lamp!
                var play2 = new BmsLampContext(
                    Cleared: false, Gauge: BmsGaugeType.Hard,
                    MissCount: 3, GreatCount: 30, GoodCount: 0, BadCount: 1, PerfectGreatCount: 70,
                    TotalNotes: 104, EmptyPoorCount: 0, FinalGauge: 0.0);
                store.ReportPlay(diffA, play2);

                Assert.That(store.TryGetRecord(diffA.ID, out var merged), Is.True);

                using (var repo = new BmsLampSqliteRepository(dbPath))
                {
                    Assert.That(merged.MinBp, Is.EqualTo(4));
                    repo.Upsert(merged);

                // Simulate app restart with fresh repository + store
                using (var repo2 = new BmsLampSqliteRepository(dbPath))
                {
                    var store2 = new BmsLampStore();
                    store2.AttachRepository(repo2);

                    // Lookup by BeatmapId AND by stable ContentHash (even if BeatmapId changed after rescan/move!)
                    var movedDiffA = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "sha256_diff_hyper" };

                    Assert.That(store2.GetLamp(diffA), Is.EqualTo(BmsClearLamp.Normal));
                    Assert.That(store2.GetLamp(movedDiffA), Is.EqualTo(BmsClearLamp.Normal));
                    Assert.That(store2.TryGetRecordByContentHash("sha256_diff_hyper", out var recA), Is.True);
                    Assert.That(recA.GaugeType, Is.EqualTo(BmsGaugeType.Normal));
                    Assert.That(recA.BestExScore, Is.EqualTo(170));
                    Assert.That(recA.MinBp, Is.EqualTo(4));
                    Assert.That(recA.FinalGauge, Is.EqualTo(0.86).Within(1e-6));

                    // Different difficulty of the same song has a different content hash -> never mixes scores!
                    Assert.That(store2.GetLamp(diffB), Is.EqualTo(BmsClearLamp.NoPlay));
                    Assert.That(store2.TryGetRecordByContentHash("sha256_diff_another", out _), Is.False);
                }
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void TestLampContextKeepsEmptyPoorOutOfBadCount()
        {
            var context = new BmsLampContext(
                Cleared: true,
                Gauge: BmsGaugeType.Normal,
                MissCount: 1,
                GreatCount: 5,
                GoodCount: 2,
                BadCount: 3,
                PerfectGreatCount: 8,
                TotalNotes: 19,
                EmptyPoorCount: 4);

            Assert.That(context.BadCount, Is.EqualTo(3));
            Assert.That(context.IsLr2FullCombo, Is.False);
            Assert.That(context.Bp, Is.EqualTo(8));
        }

        [Test]
        public void TestLampRecordStoresEmptyPoorInsideMinBp()
        {
            var beatmap = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "hash_minbp_empty_poor" };
            var store = new BmsLampStore(new Lr2LampScheme());
            var context = new BmsLampContext(
                HasPlayed: true,
                Cleared: false,
                Gauge: BmsGaugeType.Normal,
                MissCount: 2,
                GreatCount: 10,
                GoodCount: 3,
                BadCount: 1,
                PerfectGreatCount: 4,
                TotalNotes: 20,
                UsedHighestJudgementWindow: false,
                EmptyPoorCount: 3);

            store.ReportPlay(beatmap, context);

            Assert.That(store.TryGetRecord(beatmap.ID, out var record), Is.True);
            Assert.That(record.MinBp, Is.EqualTo(6));
        }

        [Test]
        public void TestResultsCreateStatisticsIncludesLr2Summary()
        {
            BmsPlayOutcomeCache.Clear();
            var ruleset = new BMSRuleset();
            var score = new ScoreInfo
            {
                BeatmapHash = "hash_results_test",
                TotalScore = 150,
                MaxCombo = 88,
                Passed = false,
                Date = DateTimeOffset.UtcNow,
                Statistics = new Dictionary<HitResult, int>
                {
                    [HitResult.Perfect] = 60,
                    [HitResult.Great] = 30,
                    [HitResult.Good] = 5,
                    [HitResult.Meh] = 2,
                    [HitResult.Miss] = 3,
                    [HitResult.Poor] = 1,
                }
            };

            BmsPlayOutcomeCache.Record(score, new BmsPlayOutcome(
                Mode: BmsPlayMode.LR2,
                GaugeType: BmsGaugeType.Normal,
                FinalGauge: 0.74,
                Lamp: BmsClearLamp.Failed,
                ExScore: 150,
                MaxExScore: 200,
                Bp: 6));

            var items = ruleset.CreateStatisticsForScore(score, new BMSBeatmap());
            Assert.That(items.Any(i => i.Name.ToString() == "LR2 Summary"), Is.True);
        }

        private static BmsPlayOutcome outcome(double finalGauge) => new BmsPlayOutcome(
            Mode: BmsPlayMode.LR2,
            GaugeType: BmsGaugeType.Normal,
            FinalGauge: finalGauge,
            Lamp: BmsClearLamp.Hard,
            ExScore: 100,
            MaxExScore: 200,
            Bp: 3);

        [Test]
        public void TestOutcomeCacheFollowsScoreIdAcrossCloneAndLaterChanges()
        {
            BmsPlayOutcomeCache.Clear();

            var played = new ScoreInfo { BeatmapHash = "hash_cache", TotalScore = 1000, MaxCombo = 50, Date = DateTimeOffset.UtcNow };
            var sameSecondTwin = new ScoreInfo { BeatmapHash = "hash_cache", TotalScore = 1000, MaxCombo = 50, Date = played.Date };

            BmsPlayOutcomeCache.Record(played, outcome(0.8));
            BmsPlayOutcomeCache.Record(sameSecondTwin, outcome(0.2));

            // Two identical plays in the same second stay separate.
            Assert.That(BmsPlayOutcomeCache.TryGet(played, out var first), Is.True);
            Assert.That(first.FinalGauge, Is.EqualTo(0.8));
            Assert.That(BmsPlayOutcomeCache.TryGet(sameSecondTwin, out var second), Is.True);
            Assert.That(second.FinalGauge, Is.EqualTo(0.2));

            // Results receives a clone; later changes to score fields must not hide the outcome.
            var clone = played.DeepClone();
            clone.TotalScore = 1234;
            clone.Date = played.Date.AddMinutes(5);
            Assert.That(BmsPlayOutcomeCache.TryGet(clone, out var cloned), Is.True);
            Assert.That(cloned.FinalGauge, Is.EqualTo(0.8));
        }

        [Test]
        public void TestOutcomeCacheEvictsOldestPlays()
        {
            BmsPlayOutcomeCache.Clear();

            var scores = new List<ScoreInfo>();

            for (int i = 0; i < 80; i++)
            {
                var score = new ScoreInfo { BeatmapHash = "hash_evict" };
                scores.Add(score);
                BmsPlayOutcomeCache.Record(score, outcome(i / 100.0));
            }

            Assert.That(BmsPlayOutcomeCache.TryGet(scores[0], out _), Is.False);
            Assert.That(BmsPlayOutcomeCache.TryGet(scores[^1], out var newest), Is.True);
            Assert.That(newest.FinalGauge, Is.EqualTo(0.79).Within(1e-9));

            int retained = scores.Count(s => BmsPlayOutcomeCache.TryGet(s, out _));
            Assert.That(retained, Is.EqualTo(64));
            BmsPlayOutcomeCache.Clear();
        }

        private sealed class MemoryLampRepository : IBmsLampRepository
        {
            public readonly Dictionary<(BmsPlayMode Mode, Guid BeatmapId), BmsLampRecord> Rows = new Dictionary<(BmsPlayMode, Guid), BmsLampRecord>();

            public IReadOnlyCollection<BmsLampRecord> LoadAll() => Rows.Values.ToList();

            public void Upsert(BmsLampRecord record) => Rows[(record.PlayMode, record.BeatmapId)] = record;

            public void Delete(Guid beatmapId)
            {
                foreach (var key in Rows.Keys.Where(key => key.BeatmapId == beatmapId).ToArray())
                    Rows.Remove(key);
            }

            public void Dispose()
            {
            }
        }

        private static BmsLampContext clear(BmsGaugeType gauge) => new BmsLampContext(
            Cleared: true, Gauge: gauge,
            MissCount: 0, GreatCount: 10, GoodCount: 0, BadCount: 0, PerfectGreatCount: 90,
            TotalNotes: 100, EmptyPoorCount: 0, FinalGauge: 0.9);

        [Test]
        public void TestAttachRepositoryDropsRecordsOfPreviousRepository()
        {
            var shared = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "hash_shared" };
            var onlyInFirst = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "hash_only_first" };

            var first = new MemoryLampRepository();
            var store = new BmsLampStore();
            store.AttachRepository(first);
            store.ReportPlay(shared, clear(BmsGaugeType.Hard));
            store.ReportPlay(onlyInFirst, clear(BmsGaugeType.Normal));
            Assert.That(store.TryGetRecord(shared.ID, out var sharedRecord), Is.True);
            first.Upsert(sharedRecord);
            Assert.That(store.TryGetRecord(onlyInFirst.ID, out var onlyFirstRecord), Is.True);
            first.Upsert(onlyFirstRecord);

            var second = new MemoryLampRepository();
            store.AttachRepository(second);

            Assert.That(store.GetLamp(onlyInFirst), Is.EqualTo(BmsClearLamp.NoPlay));
            Assert.That(store.GetLampByContentHash("hash_only_first"), Is.EqualTo(BmsClearLamp.NoPlay));
            Assert.That(store.GetLamp(shared), Is.EqualTo(BmsClearLamp.NoPlay));
        }

        [Test]
        public void TestReportPlayRebuildsContentHashIndexWhenChartHashChanges()
        {
            var beatmap = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "hash_before_update" };
            var otherBeatmap = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "hash_before_update" };
            var store = new BmsLampStore();
            store.ReportPlay(beatmap, clear(BmsGaugeType.ExHard) with { BadCount = 1 });
            store.ReportPlay(otherBeatmap, clear(BmsGaugeType.Normal) with { BadCount = 1 });

            beatmap.Hash = "hash_after_update";
            store.ReportPlay(beatmap, clear(BmsGaugeType.Easy) with { BadCount = 1 });

            Assert.That(store.GetLampByContentHash("hash_before_update"), Is.EqualTo(BmsClearLamp.Normal));
            Assert.That(store.GetLampByContentHash("hash_after_update"), Is.EqualTo(BmsClearLamp.ExHard));
        }

        [Test]
        public void TestLampRepositoryMergesBestLampAndMetrics()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"bms-lamp-merge-{Guid.NewGuid():N}");
            string dbPath = Path.Combine(tempDir, "lamps.sqlite");

            try
            {
                using var repo = new BmsLampSqliteRepository(dbPath);
                Guid beatmapId = Guid.NewGuid();

                repo.Upsert(new BmsLampRecord(
                    BeatmapId: beatmapId,
                    Lamp: BmsClearLamp.ExHard,
                    MissCount: 0,
                    GreatCount: 10,
                    GoodCount: 0,
                    BadCount: 0,
                    PerfectGreatCount: 90,
                    TotalNotes: 100,
                    UpdatedAtUnixMs: 1,
                    GaugeType: BmsGaugeType.ExHard,
                    BestExScore: 100,
                    MinBp: 10,
                    ContentHash: "hash_before_update"));

                repo.Upsert(new BmsLampRecord(
                    BeatmapId: beatmapId,
                    Lamp: BmsClearLamp.Failed,
                    MissCount: 10,
                    GreatCount: 20,
                    GoodCount: 0,
                    BadCount: 0,
                    PerfectGreatCount: 70,
                    TotalNotes: 100,
                    UpdatedAtUnixMs: 2,
                    GaugeType: BmsGaugeType.Normal,
                    BestExScore: 120,
                    MinBp: 4,
                    ContentHash: "hash_after_update"));

                BmsLampRecord merged = repo.LoadAll().Single();

                Assert.That(merged.Lamp, Is.EqualTo(BmsClearLamp.ExHard));
                Assert.That(merged.GaugeType, Is.EqualTo(BmsGaugeType.ExHard));
                Assert.That(merged.BestExScore, Is.EqualTo(120));
                Assert.That(merged.MinBp, Is.EqualTo(4));
                Assert.That(merged.ContentHash, Is.EqualTo("hash_after_update"));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void TestLampRecordMergeKeepsNewestTimestampWhenLampImproves()
        {
            var existing = new BmsLampRecord(
                BeatmapId: Guid.NewGuid(),
                Lamp: BmsClearLamp.Normal,
                MissCount: 1,
                GreatCount: 10,
                GoodCount: 0,
                BadCount: 0,
                PerfectGreatCount: 89,
                TotalNotes: 100,
                UpdatedAtUnixMs: 20);

            BmsLampRecord incoming = existing with
            {
                Lamp = BmsClearLamp.ExHard,
                UpdatedAtUnixMs = 10,
            };

            Assert.That(existing.Merge(incoming).UpdatedAtUnixMs, Is.EqualTo(20));
        }

        [Test]
        public void TestClearPersistentIsNotUndoneByQueuedPersist()
        {
            var repo = new MemoryLampRepository();
            var store = new BmsLampStore();
            store.AttachRepository(repo);

            var inserted = new List<BeatmapInfo>();

            for (int i = 0; i < 50; i++)
            {
                var beatmap = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "hash_clear_" + i };
                inserted.Add(beatmap);
                store.ReportPlay(beatmap, clear(BmsGaugeType.Normal));
                store.Clear(alsoPersistent: true);
            }

            // Let queued background persists run.
            Thread.Sleep(500);

            Assert.That(repo.Rows, Is.Empty);

            foreach (var beatmap in inserted)
            {
                Assert.That(store.TryGetRecord(beatmap.ID, out _), Is.False);
                Assert.That(store.TryGetRecordByContentHash(beatmap.Hash, out _), Is.False);
            }
        }
    }
}
