// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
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
        public void TestLr2LampSchemeDoesNotProduceBeatorajaPerfectOrMax()
        {
            var scheme = new Lr2LampScheme();

            var allPg = new BmsLampContext(
                HasPlayed: true,
                Cleared: true,
                Gauge: BmsGaugeType.ExHard,
                MissCount: 0,
                GreatCount: 0,
                GoodCount: 0,
                BadCount: 0,
                PerfectGreatCount: 500,
                TotalNotes: 500,
                UsedHighestJudgementWindow: true);

            // LR2 caps at FullCombo; never returns beatoraja Perfect or Max.
            Assert.That(scheme.ResolveLamp(allPg), Is.EqualTo(BmsClearLamp.FullCombo));

            // BAD breaks combo in LR2 -> falls back to clearing gauge lamp (Hard), NOT FullCombo.
            var withBad = allPg with { Gauge = BmsGaugeType.Hard, BadCount = 1, PerfectGreatCount = 499 };
            Assert.That(scheme.ResolveLamp(withBad), Is.EqualTo(BmsClearLamp.Hard));

            // Not cleared -> Failed regardless of gauge.
            var failed = allPg with { Cleared = false, Gauge = BmsGaugeType.Normal, MissCount = 10 };
            Assert.That(scheme.ResolveLamp(failed), Is.EqualTo(BmsClearLamp.Failed));

            Assert.That(scheme.ResolveLamp(BmsLampContext.NoPlay()), Is.EqualTo(BmsClearLamp.NoPlay));
        }

        [TestCase(BmsGaugeType.LightAssistEasy, BmsClearLamp.LightAssistEasy)]
        [TestCase(BmsGaugeType.FullCombo, BmsClearLamp.FullCombo)]
        [TestCase(BmsGaugeType.Class, BmsClearLamp.Normal)]
        [TestCase(BmsGaugeType.ExClass, BmsClearLamp.Hard)]
        [TestCase(BmsGaugeType.ExHardClass, BmsClearLamp.ExHard)]
        public void TestExtendedLr2GaugesMapToTheirClearLamps(BmsGaugeType gauge, BmsClearLamp expected)
        {
            var context = new BmsLampContext(
                HasPlayed: true,
                Cleared: true,
                Gauge: gauge,
                MissCount: 1,
                GreatCount: 20,
                GoodCount: 2,
                BadCount: 1,
                PerfectGreatCount: 100,
                TotalNotes: 124,
                UsedHighestJudgementWindow: false);

            Assert.That(new Lr2LampScheme().ResolveLamp(context), Is.EqualTo(expected));
            Assert.That(new BeatorajaLampScheme().ResolveLamp(context), Is.EqualTo(expected));
        }

        [Test]
        public void TestLampStorePersistsGaugeExScoreMinBpAndContentHashAcrossRestart()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"bms-lamp-v2-{Guid.NewGuid():N}");
            string dbPath = Path.Combine(tempDir, "lamps.sqlite");

            try
            {
                var diffA = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "sha256_diff_hyper" };
                var diffB = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "sha256_diff_another" };

                using (var repo = new BmsLampSqliteRepository(dbPath))
                {
                    var store = new BmsLampStore(new Lr2LampScheme());
                    store.AttachRepository(repo);

                    // Play 1 on diffA: Normal Clear, EX=150, BP=8
                    var play1 = new BmsLampContext(
                        HasPlayed: true, Cleared: true, Gauge: BmsGaugeType.Normal,
                        MissCount: 5, GreatCount: 30, GoodCount: 5, BadCount: 2, PerfectGreatCount: 60,
                        TotalNotes: 102, UsedHighestJudgementWindow: false, EmptyPoorCount: 1, FinalGauge: 0.86);
                    store.ReportPlay(diffA, play1);

                    // Play 2 on diffA: Failed on Hard, but higher EX=170 and lower BP=4 -> updates BestExScore & MinBp without downgrading Lamp!
                    var play2 = new BmsLampContext(
                        HasPlayed: true, Cleared: false, Gauge: BmsGaugeType.Hard,
                        MissCount: 3, GreatCount: 30, GoodCount: 0, BadCount: 1, PerfectGreatCount: 70,
                        TotalNotes: 104, UsedHighestJudgementWindow: false, EmptyPoorCount: 0, FinalGauge: 0.0);
                    store.ReportPlay(diffA, play2);

                    // Directly upsert synchronously to avoid async threadpool race in unit test
                    Assert.That(store.TryGetRecord(diffA.ID, out var merged), Is.True);
                    repo.Upsert(merged);
                }

                // Simulate app restart with fresh repository + store
                using (var repo2 = new BmsLampSqliteRepository(dbPath))
                {
                    var store2 = new BmsLampStore(new Lr2LampScheme());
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
        public void TestReplayLampContextKeepsEmptyPoorOutOfBadCount()
        {
            var context = new BmsLampContext(
                HasPlayed: true,
                Cleared: true,
                Gauge: BmsGaugeType.Normal,
                MissCount: 1,
                GreatCount: 5,
                GoodCount: 2,
                BadCount: 3,
                PerfectGreatCount: 8,
                TotalNotes: 19,
                UsedHighestJudgementWindow: false,
                EmptyPoorCount: 4);

            Assert.That(context.BadCount, Is.EqualTo(3));
            Assert.That(context.IsLr2FullCombo, Is.False);
            Assert.That(context.Bp, Is.EqualTo(8));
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
                Cleared: false,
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
            Cleared: true,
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
            public readonly Dictionary<Guid, BmsLampRecord> Rows = new Dictionary<Guid, BmsLampRecord>();

            public IReadOnlyCollection<BmsLampRecord> LoadAll() => Rows.Values.ToList();

            public void Upsert(BmsLampRecord record) => Rows[record.BeatmapId] = record;

            public void Delete(Guid beatmapId) => Rows.Remove(beatmapId);

            public void Dispose()
            {
            }
        }

        private static BmsLampContext clear(BmsGaugeType gauge) => new BmsLampContext(
            HasPlayed: true, Cleared: true, Gauge: gauge,
            MissCount: 0, GreatCount: 10, GoodCount: 0, BadCount: 0, PerfectGreatCount: 90,
            TotalNotes: 100, UsedHighestJudgementWindow: false, EmptyPoorCount: 0, FinalGauge: 0.9);

        [Test]
        public void TestAttachRepositoryDropsRecordsOfPreviousRepository()
        {
            var shared = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "hash_shared" };
            var onlyInFirst = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "hash_only_first" };

            var first = new MemoryLampRepository();
            var store = new BmsLampStore(new Lr2LampScheme());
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
        public void TestSetLampDowngradeUpdatesContentHashIndex()
        {
            var beatmap = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "hash_downgrade" };
            var store = new BmsLampStore(new Lr2LampScheme());
            store.ReportPlay(beatmap, clear(BmsGaugeType.Hard));

            BmsClearLamp higher = store.GetLamp(beatmap.ID);
            Assert.That(higher, Is.Not.EqualTo(BmsClearLamp.Failed));

            store.SetLamp(beatmap, BmsClearLamp.Failed);

            Assert.That(store.GetLamp(beatmap.ID), Is.EqualTo(BmsClearLamp.Failed));
            Assert.That(store.GetLampByContentHash("hash_downgrade"), Is.EqualTo(BmsClearLamp.Failed));

            var reimported = new BeatmapInfo { ID = Guid.NewGuid(), Hash = "hash_downgrade" };
            Assert.That(store.GetLamp(reimported), Is.EqualTo(BmsClearLamp.Failed));
        }

        [Test]
        public void TestClearPersistentIsNotUndoneByQueuedPersist()
        {
            var repo = new MemoryLampRepository();
            var store = new BmsLampStore(new Lr2LampScheme());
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
