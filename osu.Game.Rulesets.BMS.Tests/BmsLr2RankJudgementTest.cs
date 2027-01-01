// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    /// <summary>
    /// LR2-compatible #RANK / #DEFEXRANK regression tests (#421 section 1).
    /// Expected windows come from lr2oraja-endlessdream JudgeProperty.LR2 / createLR2.
    /// </summary>
    [TestFixture]
    public class BmsLr2RankJudgementTest
    {
        private static BMSBeatmap decode(string headers)
        {
            string chart = headers + "\n#WAV01 hit.wav\n#00111:0100\n";
            var decoder = new BMSBeatmapDecoder();
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(chart));
            using var reader = new LineBufferedReader(stream);
            return (BMSBeatmap)decoder.Decode(reader);
        }

        // raw rank, expected judge percent, expected PG, GR, GD (note windows, ms)
        [TestCase(-1, 75, 18.0, 40.0, 100.0)]
        [TestCase(0, 25, 8.0, 24.0, 40.0)]
        [TestCase(1, 50, 15.0, 30.0, 60.0)]
        [TestCase(2, 75, 18.0, 40.0, 100.0)]
        [TestCase(3, 100, 21.0, 60.0, 120.0)]
        [TestCase(4, 75, 18.0, 40.0, 100.0)]
        [TestCase(5, 75, 18.0, 40.0, 100.0)]
        public void TestLr2RankResolvesAndScalesWindows(int rawRank, int expectedPercent, double pg, double gr, double gd)
        {
            var beatmap = decode($"#RANK {rawRank}");

            Assert.That(beatmap.Rank, Is.EqualTo(rawRank), "raw #RANK must be kept, including values outside 0..4");
            Assert.That(beatmap.Lr2JudgePercent, Is.EqualTo(expectedPercent));

            var windows = new BmsHitWindows(beatmap.Lr2JudgePercent, longNoteEnd: false).Windows;
            assertSymmetric(windows.Perfect, pg);
            assertSymmetric(windows.Great, gr);
            assertSymmetric(windows.Good, gd);
            assertSymmetric(windows.Bad, 200);
            assertSymmetric(windows.Miss, 200);
            Assert.That(windows.EmptyPoor.Early, Is.EqualTo(1000.0));
            Assert.That(windows.EmptyPoor.Late, Is.Zero);
        }

        [TestCase(-1)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(6)]
        [TestCase(-100)]
        public void TestOutOfRangeRankFallsBackToLr2Normal(int rawRank)
        {
            var beatmap = decode($"#RANK {rawRank}");
            var normal = decode("#RANK 2");

            Assert.That(beatmap.Lr2JudgePercent, Is.EqualTo(BmsJudgeRankProfile.Lr2Compatible.NormalPercent));
            Assert.That(beatmap.Lr2JudgePercent, Is.EqualTo(normal.Lr2JudgePercent));

            var windows = new BmsHitWindows(beatmap.Lr2JudgePercent, longNoteEnd: false).Windows;
            var normalWindows = new BmsHitWindows(normal.Lr2JudgePercent, longNoteEnd: false).Windows;
            Assert.That(windows.Perfect, Is.EqualTo(normalWindows.Perfect));
            Assert.That(windows.Great, Is.EqualTo(normalWindows.Great));
            Assert.That(windows.Good, Is.EqualTo(normalWindows.Good));
        }

        [Test]
        public void TestRankFourIsNotVeryEasy()
        {
            var rank4 = decode("#RANK 4");
            var easy = decode("#RANK 3");

            // beatoraja-native VERY EASY would be 125%: PG 26.25 / GR 75 / GD 150.
            Assert.That(rank4.Lr2JudgePercent, Is.EqualTo(75));
            Assert.That(rank4.Lr2JudgePercent, Is.LessThan(easy.Lr2JudgePercent));

            var w4 = new BmsHitWindows(rank4.Lr2JudgePercent, longNoteEnd: false).Windows;
            var we = new BmsHitWindows(easy.Lr2JudgePercent, longNoteEnd: false).Windows;
            Assert.That(w4.Perfect.Early, Is.LessThan(we.Perfect.Early));
            Assert.That(w4.Great.Early, Is.LessThan(we.Great.Early));
            Assert.That(w4.Good.Early, Is.LessThan(we.Good.Early));
            Assert.That(rank4.Difficulty.OverallDifficulty, Is.EqualTo(7f), "RANK 4 must not map to the Very Easy OD");
        }

        [Test]
        public void TestNoRankDefaultsToNormal()
        {
            var beatmap = decode("#TITLE no rank");

            Assert.That(beatmap.Rank, Is.EqualTo(2));
            Assert.That(beatmap.JudgeRankSource, Is.EqualTo(BmsJudgeRankSource.Default));
            Assert.That(beatmap.Lr2JudgePercent, Is.EqualTo(75));
        }

        [TestCase(1, 0)]
        [TestCase(50, 37)]
        [TestCase(100, 75)]
        [TestCase(120, 90)]
        [TestCase(133, 99)]
        [TestCase(400, 300)]
        public void TestDefExRankIsPercentageScaledByNormalAndNotClipped(int defExRank, int expectedPercent)
        {
            var beatmap = decode($"#DEFEXRANK {defExRank}");

            Assert.That(beatmap.DefExRank, Is.EqualTo(defExRank));
            Assert.That(beatmap.JudgeRankSource, Is.EqualTo(BmsJudgeRankSource.DefExRank));
            Assert.That(beatmap.Lr2JudgePercent, Is.EqualTo(expectedPercent));
        }

        [Test]
        public void TestDefExRankWindowsAboveEasyScaleLinearly()
        {
            var beatmap = decode("#DEFEXRANK 400");
            var windows = new BmsHitWindows(beatmap.Lr2JudgePercent, longNoteEnd: false).Windows;

            assertSymmetric(windows.Perfect, 63);
            assertSymmetric(windows.Great, 180);
            assertSymmetric(windows.Good, 200, "GOOD is clamped to the fixed BAD window");
        }

        [Test]
        public void TestInvalidDefExRankIsIgnored()
        {
            var beatmap = decode("#RANK 1\n#DEFEXRANK 0");

            Assert.That(beatmap.DefExRank, Is.Null);
            Assert.That(beatmap.Lr2JudgePercent, Is.EqualTo(50));
        }

        [Test]
        public void TestLastAcceptedRankCommandWins()
        {
            Assert.That(decode("#RANK 3\n#DEFEXRANK 50").Lr2JudgePercent, Is.EqualTo(37));
            Assert.That(decode("#DEFEXRANK 50\n#RANK 3").Lr2JudgePercent, Is.EqualTo(100));
        }

        [Test]
        public void TestOutOfRangeRankDoesNotOverrideEarlierAcceptedCommand()
        {
            // jbms-parser ignores #RANK outside 0..4, so the earlier accepted command stays in effect.
            var afterDefEx = decode("#DEFEXRANK 120\n#RANK 5");
            Assert.That(afterDefEx.Rank, Is.EqualTo(5), "raw value is still kept");
            Assert.That(afterDefEx.Lr2JudgePercent, Is.EqualTo(90));

            var afterRank = decode("#RANK 0\n#RANK -1");
            Assert.That(afterRank.Rank, Is.EqualTo(-1));
            Assert.That(afterRank.Lr2JudgePercent, Is.EqualTo(25));

            // #RANK 4 is accepted by the parser and LR2 maps it to the Normal percentage.
            var rankFourAfterHard = decode("#RANK 0\n#RANK 4");
            Assert.That(rankFourAfterHard.Rank, Is.EqualTo(4));
            Assert.That(rankFourAfterHard.JudgementRank, Is.EqualTo(4));
            Assert.That(rankFourAfterHard.JudgeRankSource, Is.EqualTo(BmsJudgeRankSource.Rank));
            Assert.That(rankFourAfterHard.Lr2JudgePercent, Is.EqualTo(75));
        }

        [Test]
        public void TestLongNoteEndWindowsFollowGoodCurve()
        {
            var normal = new BmsHitWindows(75, longNoteEnd: true).Windows;
            assertSymmetric(normal.Perfect, 100);
            assertSymmetric(normal.Great, 100);
            assertSymmetric(normal.Good, 100);
            assertSymmetric(normal.Bad, 200);

            var easy = new BmsHitWindows(100, longNoteEnd: true).Windows;
            assertSymmetric(easy.Perfect, 120);
        }

        [Test]
        public void TestConvertedObjectsUseLr2Windows()
        {
            var source = decode("#RANK 0\n#WAV02 hold.wav\n#00051:0100\n#00251:0200");
            var converted = new BMSBeatmapConverter(source, new BMSRuleset()).Convert();

            var objects = converted.HitObjects.OfType<BMSHitObject>().ToList();
            Assert.That(objects, Is.Not.Empty);
            Assert.That(objects.OfType<BMSHoldNote>().Count(), Is.EqualTo(1));

            foreach (var hitObject in objects)
            {
                hitObject.ApplyDefaults(converted.ControlPointInfo, converted.Difficulty);

                foreach (var nested in hitObject.NestedHitObjects.OfType<BMSHitObject>())
                    nested.ApplyDefaults(converted.ControlPointInfo, converted.Difficulty);
            }

            var judged = objects.SelectMany(o => new[] { o }.Concat(o.NestedHitObjects.OfType<BMSHitObject>()))
                                .Where(o => o.HitWindows is BmsHitWindows)
                                .ToList();

            Assert.That(judged.OfType<BMSHoldNoteTail>().Count(), Is.EqualTo(1));
            Assert.That(judged.OfType<BMSHoldNoteHead>().Count(), Is.EqualTo(1));

            foreach (var hitObject in judged)
            {
                var windows = (BmsHitWindows)hitObject.HitWindows;
                Assert.That(windows.JudgePercent, Is.EqualTo(25));

                if (hitObject is BMSHoldNoteTail)
                {
                    Assert.That(windows.IsLongNoteEnd, Is.True);
                    Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo(40.0).Within(0.0005));
                }
                else
                {
                    Assert.That(windows.IsLongNoteEnd, Is.False);
                    Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo(8.0).Within(0.0005));
                    Assert.That(windows.WindowFor(HitResult.Great), Is.EqualTo(24.0).Within(0.0005));
                    Assert.That(windows.WindowFor(HitResult.Good), Is.EqualTo(40.0).Within(0.0005));
                }

                Assert.That(windows.WindowFor(HitResult.Meh), Is.EqualTo(200.0));
                Assert.That(windows.WindowFor(HitResult.Poor, true), Is.EqualTo(1000.0));
                Assert.That(windows.WindowFor(HitResult.Miss, false), Is.EqualTo(200.0));
                Assert.That(windows.ResultFor(8.0), Is.EqualTo(HitResult.Perfect));

                if (hitObject is not BMSHoldNoteTail)
                {
                    // 12 ms is outside RANK 0 PGREAT (8 ms) but inside the fixed LR2 Hard PGREAT (15 ms).
                    // The mania ResultFor overload must use the chart rank, not that fixed table.
                    Assert.That(windows.ResultFor(12.0), Is.EqualTo(HitResult.Great));
                }

                Assert.That(windows.ResultFor(250.0), Is.EqualTo(HitResult.None));
            }
        }

        [Test]
        public void TestIidxModeUsesExistingIidxWindowsAndIgnoresRank()
        {
            var windows = new BmsHitWindows(25, longNoteEnd: false);
            windows.SetJudgeMode(EzEnumJudgeMode.IIDX_HD);

            Assert.That(windows.WindowFor(HitResult.Perfect, true), Is.EqualTo(1000f / 60f - 0.25f).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Perfect, false), Is.EqualTo(1000f / 60f + 0.25f).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Great, true), Is.EqualTo(2000f / 60f - 0.25f).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Great, false), Is.EqualTo(2000f / 60f + 0.25f).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Good, true), Is.EqualTo(7000f / 60f - 0.25f).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Good, false), Is.EqualTo(7000f / 60f + 0.25f).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Meh, true), Is.EqualTo(249.75).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Meh, false), Is.EqualTo(250.25).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Poor, true), Is.EqualTo(350).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Poor, false), Is.EqualTo(250).Within(0.001));

            var normal = new BmsHitWindows(75, longNoteEnd: false);
            normal.SetJudgeMode(EzEnumJudgeMode.IIDX_HD);
            Assert.That(normal.WindowFor(HitResult.Perfect), Is.EqualTo(windows.WindowFor(HitResult.Perfect)).Within(0.001));
        }

        private static void assertSymmetric(BmsJudgeWindow window, double expected, string? message = null)
        {
            Assert.That(window.Early, Is.EqualTo(expected).Within(0.0005), message);
            Assert.That(window.Late, Is.EqualTo(expected).Within(0.0005), message);
        }

        [TestCase(-1, 75, 18.0)]
        [TestCase(0, 25, 8.0)]
        [TestCase(1, 50, 15.0)]
        [TestCase(2, 75, 18.0)]
        [TestCase(3, 100, 21.0)]
        [TestCase(4, 75, 18.0)]
        [TestCase(5, 75, 18.0)]
        public void TestManiaCompatibilityRouteUsesLr2HitWindows(int rawRank, int expectedPercent, double expectedPerfectMs)
        {
            BMSBeatmap decoded = decode($"#LNTYPE 1\n#RANK {rawRank}\n#00152:0101");
            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(decoded);

            var notes = converted.HitObjects.OfType<BmsManiaNote>().ToList();
            var holds = converted.HitObjects.OfType<BmsManiaHoldNote>().ToList();

            Assert.That(notes, Is.Not.Empty);
            Assert.That(holds, Is.Not.Empty);

            foreach (var note in notes)
            {
                Assert.That(note.Lr2JudgePercent, Is.EqualTo(expectedPercent));
                Assert.That(note.HitWindows, Is.InstanceOf<BmsHitWindows>());
                Assert.That(note.HitWindows.WindowFor(HitResult.Perfect), Is.EqualTo(expectedPerfectMs).Within(0.01));
            }

            foreach (var hold in holds)
            {
                Assert.That(hold.Lr2JudgePercent, Is.EqualTo(expectedPercent));
                Assert.That(hold.Head.HitWindows, Is.InstanceOf<BmsHitWindows>());
                Assert.That(hold.Tail.HitWindows, Is.InstanceOf<BmsHitWindows>());
                Assert.That(((BmsHitWindows)hold.Tail.HitWindows).IsLongNoteEnd, Is.True);
                Assert.That(hold.Head.HitWindows.WindowFor(HitResult.Perfect), Is.EqualTo(expectedPerfectMs).Within(0.01));
                Assert.That(hold.Tail.MaximumJudgementOffset, Is.EqualTo(200.0).Within(0.01));
            }
        }

        [Test]
        public void TestLr2PerTierJudgeWindowRatesAndClamping()
        {
            // Normal (75%): base PG 18ms, GR 40ms, GD 100ms, BAD 200ms.
            var scaled = BmsLr2JudgeWindowProvider.ForNote(75, new BmsJudgeWindowRates(50, 75, 80));
            assertSymmetric(scaled.Perfect, 9.0, "PG 50%");
            assertSymmetric(scaled.Great, 30.0, "GR 75%");
            assertSymmetric(scaled.Good, 80.0, "GD 80%");
            assertSymmetric(scaled.Bad, 200.0, "BAD unchanged");

            // Monotonicity: PG scaled above GR pulls GR up; GD scaled above BAD clamps to BAD.
            var clamped = BmsLr2JudgeWindowProvider.ForNote(75, new BmsJudgeWindowRates(200, 50, 300));
            assertSymmetric(clamped.Perfect, 36.0, "PG 200%");
            assertSymmetric(clamped.Great, 36.0, "GR clamped up to PG");
            assertSymmetric(clamped.Good, 200.0, "GD clamped to BAD");
            assertSymmetric(clamped.Bad, 200.0, "BAD unchanged");
        }

        [Test]
        public void TestBmsHitWindowsFollowConfiguredJudgeWindowRates()
        {
            var config = new BMSRulesetConfigManager(null, new BMSRuleset().RulesetInfo);

            try
            {
                config.SetValue(BMSRulesetSetting.BmsJudgeWindowRatePGreat, 50);
                config.SetValue(BMSRulesetSetting.BmsJudgeWindowRateGreat, 75);
                config.SetValue(BMSRulesetSetting.BmsJudgeWindowRateGood, 80);

                var windows = new BmsHitWindows(75, longNoteEnd: false);
                Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo(9.0).Within(0.001));
                Assert.That(windows.WindowFor(HitResult.Great), Is.EqualTo(30.0).Within(0.001));
                Assert.That(windows.WindowFor(HitResult.Good), Is.EqualTo(80.0).Within(0.001));
                Assert.That(windows.WindowFor(HitResult.Meh), Is.EqualTo(200.0).Within(0.001));
            }
            finally
            {
                BmsJudgeWindowRateState.Attach(null);
            }
        }
    }
}
