// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsScoreLeaderboardQueryTest
    {
        private static ScoreInfo score(long total, double accuracy, int combo = 0, int misses = 0, int day = 1, params string[] mods) => new ScoreInfo
        {
            TotalScore = total,
            Accuracy = accuracy,
            MaxCombo = combo,
            Date = new DateTimeOffset(2026, 1, day, 0, 0, 0, TimeSpan.Zero),
            Rank = ScoreRank.C,
            Statistics = new Dictionary<HitResult, int> { [HitResult.Miss] = misses },
            Mods = mods.Select<string, Mod>(a => a == "SV2" ? new ModScoreV2() : new ModSynesthesia()).ToArray(),
        };

        [Test]
        public void TestSortModesMatchWedgeOrdering()
        {
            var a = score(100, 0.70, combo: 50, misses: 3, day: 1);
            var b = score(300, 0.60, combo: 20, misses: 0, day: 2);
            var c = score(200, 0.90, combo: 80, misses: 1, day: 3);
            var all = new[] { a, b, c };

            Assert.Multiple(() =>
            {
                Assert.That(BmsScoreLeaderboardQuery.SortAndFilter(all, LeaderboardSortMode.Score, null), Is.EqualTo(new[] { b, c, a }));
                Assert.That(BmsScoreLeaderboardQuery.SortAndFilter(all, LeaderboardSortMode.Accuracy, null), Is.EqualTo(new[] { c, a, b }));
                Assert.That(BmsScoreLeaderboardQuery.SortAndFilter(all, LeaderboardSortMode.MaxCombo, null), Is.EqualTo(new[] { c, a, b }));
                Assert.That(BmsScoreLeaderboardQuery.SortAndFilter(all, LeaderboardSortMode.Misses, null), Is.EqualTo(new[] { b, c, a }));
                Assert.That(BmsScoreLeaderboardQuery.SortAndFilter(all, LeaderboardSortMode.Date, null), Is.EqualTo(new[] { c, b, a }));
            });
        }

        [Test]
        public void TestSelectedModsFilterKeepsExactModSet()
        {
            var none = score(100, 0.5);
            var hd = score(200, 0.5, 0, 0, 1, "SV2");
            var hdhr = score(300, 0.5, 0, 0, 1, "SV2", "SY");

            var filtered = BmsScoreLeaderboardQuery.SortAndFilter(new[] { none, hd, hdhr }, LeaderboardSortMode.Score, new Mod[] { new ModScoreV2() });
            var noMod = BmsScoreLeaderboardQuery.SortAndFilter(new[] { none, hd, hdhr }, LeaderboardSortMode.Score, Array.Empty<Mod>());

            Assert.Multiple(() =>
            {
                Assert.That(filtered, Is.EqualTo(new[] { hd }));
                Assert.That(noMod, Is.EqualTo(new[] { none }));
                Assert.That(BmsScoreLeaderboardQuery.SortAndFilter(new[] { none, hd, hdhr }, LeaderboardSortMode.Score, null), Has.Count.EqualTo(3));
            });
        }

        [Test]
        public void TestGradeUsesBmsRankFromExRateNotStoredRank()
        {
            // 360 PGREAT + 30 GREAT + 110 other = 500 notes. EX = 750, rate 75% -> A, while the stored osu rank is C.
            var s = new ScoreInfo
            {
                Rank = ScoreRank.C,
                Accuracy = 0.75,
                Statistics = new Dictionary<HitResult, int>
                {
                    [HitResult.Perfect] = 360,
                    [HitResult.Great] = 30,
                    [HitResult.Good] = 80,
                    [HitResult.Miss] = 30,
                },
            };

            Assert.That(BmsScoreLeaderboardQuery.GradeOf(s), Is.EqualTo("A"));
        }

        [Test]
        public void TestGradeFallsBackToAccuracyWithBmsThresholds()
        {
            var aa = new ScoreInfo { Rank = ScoreRank.S, Accuracy = 7.5 / 9 };
            var aaa = new ScoreInfo { Rank = ScoreRank.X, Accuracy = 1 };

            Assert.Multiple(() =>
            {
                Assert.That(BmsScoreLeaderboardQuery.GradeOf(aa), Is.EqualTo("AA"));
                Assert.That(BmsScoreLeaderboardQuery.GradeOf(aaa), Is.EqualTo("AAA"));
            });
        }

        [Test]
        public void TestRowsAreRankedInDisplayedOrder()
        {
            var failed = score(100, 0.5, 0, 0, 1, "SV2");
            failed.Passed = false;
            var rows = BmsScoreLeaderboardQuery.BuildRows(new[] { score(300, 0.9), failed });

            Assert.Multiple(() =>
            {
                Assert.That(rows[0].Rank, Is.EqualTo(1));
                Assert.That(rows[1].Rank, Is.EqualTo(2));
                Assert.That(rows[0].Score, Is.EqualTo(300));
                Assert.That(rows[1].Mods, Is.EqualTo("SV2"));
                Assert.That(rows[0].Lamp, Is.Null);
                Assert.That(rows[1].Lamp, Is.Null);
            });
        }

        [Test]
        public void TestRowsUseRecordedLampAndLeaveUnknownLampUnspecified()
        {
            BmsPlayOutcomeCache.Clear();

            var played = score(300, 0.9);
            var unknown = score(200, 0.8);
            BmsPlayOutcomeCache.Record(played, new BmsPlayOutcome(
                Mode: BmsPlayMode.IIDX,
                GaugeType: BmsGaugeType.ExHard,
                FinalGauge: 0.75,
                Lamp: BmsClearLamp.ExHard,
                ExScore: 300,
                MaxExScore: 400,
                Bp: 2));

            var rows = BmsScoreLeaderboardQuery.BuildRows(new[] { played, unknown });

            Assert.Multiple(() =>
            {
                Assert.That(rows[0].Lamp, Is.EqualTo(BmsClearLamp.ExHard));
                Assert.That(rows[1].Lamp, Is.Null);
            });

            BmsPlayOutcomeCache.Clear();
        }

        [TestCase(BmsClearLamp.NoPlay, false)]
        [TestCase(BmsClearLamp.Failed, false)]
        [TestCase(BmsClearLamp.AssistEasy, true)]
        [TestCase(BmsClearLamp.LightAssistEasy, true)]
        [TestCase(BmsClearLamp.Easy, true)]
        [TestCase(BmsClearLamp.Normal, true)]
        [TestCase(BmsClearLamp.Hard, true)]
        [TestCase(BmsClearLamp.ExHard, true)]
        [TestCase(BmsClearLamp.FullCombo, true)]
        [TestCase(BmsClearLamp.Perfect, true)]
        [TestCase(BmsClearLamp.Max, true)]
        public void TestLampClearStateComesFromLampTier(BmsClearLamp lamp, bool isClear)
        {
            Assert.That(lamp.IsClear(), Is.EqualTo(isClear));
        }

        [TestCase(BmsClearLamp.ExHard, "EX HARD")]
        [TestCase(BmsClearLamp.FullCombo, "FULL COMBO")]
        public void TestLampDisplayNameUsesLampTier(BmsClearLamp lamp, string displayName)
        {
            Assert.That(lamp.GetDisplayName(), Is.EqualTo(displayName));
        }

        [Test]
        public void TestRowsUseTheModeStoredOnEachScore()
        {
            var lr2 = score(300, 0.9);
            lr2.JudgeMode = DrawableBMSRuleset.StoredModeValue(BmsPlayMode.LR2);
            lr2.HealthMode = DrawableBMSRuleset.StoredModeValue(BmsPlayMode.IIDX);

            var iidx = score(200, 0.8);
            iidx.JudgeMode = 0;
            iidx.HealthMode = DrawableBMSRuleset.StoredModeValue(BmsPlayMode.IIDX);

            var rows = BmsScoreLeaderboardQuery.BuildRows(new[] { lr2, iidx });

            Assert.Multiple(() =>
            {
                Assert.That(rows[0].Mode, Is.EqualTo(BmsPlayMode.LR2));
                Assert.That(rows[1].Mode, Is.EqualTo(BmsPlayMode.IIDX));
            });
        }
    }
}
