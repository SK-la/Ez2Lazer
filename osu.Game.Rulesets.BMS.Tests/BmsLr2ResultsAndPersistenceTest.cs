// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    }
}
