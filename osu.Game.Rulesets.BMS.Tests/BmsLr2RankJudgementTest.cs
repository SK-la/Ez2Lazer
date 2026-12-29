// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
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

            var windows = BmsLr2JudgeWindows.ForNote(beatmap.Lr2JudgePercent);
            Assert.That(windows.Perfect, Is.EqualTo(pg).Within(0.0005));
            Assert.That(windows.Great, Is.EqualTo(gr).Within(0.0005));
            Assert.That(windows.Good, Is.EqualTo(gd).Within(0.0005));
            Assert.That(windows.Bad, Is.EqualTo(200.0));
            Assert.That(windows.PoorLate, Is.EqualTo(200.0));
            Assert.That(windows.EmptyPoorEarly, Is.EqualTo(1000.0));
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

            var windows = BmsLr2JudgeWindows.ForNote(beatmap.Lr2JudgePercent);
            var normalWindows = BmsLr2JudgeWindows.ForNote(normal.Lr2JudgePercent);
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

            var w4 = BmsLr2JudgeWindows.ForNote(rank4.Lr2JudgePercent);
            var we = BmsLr2JudgeWindows.ForNote(easy.Lr2JudgePercent);
            Assert.That(w4.Perfect, Is.LessThan(we.Perfect));
            Assert.That(w4.Great, Is.LessThan(we.Great));
            Assert.That(w4.Good, Is.LessThan(we.Good));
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
            var windows = BmsLr2JudgeWindows.ForNote(beatmap.Lr2JudgePercent);

            Assert.That(windows.Perfect, Is.EqualTo(63.0).Within(0.0005));
            Assert.That(windows.Great, Is.EqualTo(180.0).Within(0.0005));
            Assert.That(windows.Good, Is.EqualTo(200.0).Within(0.0005), "GOOD is clamped to the fixed BAD window");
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
            var normal = BmsLr2JudgeWindows.ForLongNoteEnd(75);
            Assert.That(normal.Perfect, Is.EqualTo(100.0).Within(0.0005));
            Assert.That(normal.Great, Is.EqualTo(100.0).Within(0.0005));
            Assert.That(normal.Good, Is.EqualTo(100.0).Within(0.0005));
            Assert.That(normal.Bad, Is.EqualTo(200.0));

            var easy = BmsLr2JudgeWindows.ForLongNoteEnd(100);
            Assert.That(easy.Perfect, Is.EqualTo(120.0).Within(0.0005));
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
                                .Where(o => o.HitWindows is BmsLr2HitWindows)
                                .ToList();

            Assert.That(judged.OfType<BMSHoldNoteTail>().Count(), Is.EqualTo(1));
            Assert.That(judged.OfType<BMSHoldNoteHead>().Count(), Is.EqualTo(1));

            foreach (var hitObject in judged)
            {
                var windows = (BmsLr2HitWindows)hitObject.HitWindows;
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
            var windows = new BmsLr2HitWindows(25, longNoteEnd: false);
            windows.SetJudgeMode(EzEnumJudgeMode.IIDX_HD);

            Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo(16.9166666667).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Great), Is.EqualTo(33.5833333333).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Good), Is.EqualTo(116.9166666667).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Meh), Is.EqualTo(250).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Poor, true), Is.EqualTo(350).Within(0.001));
            Assert.That(windows.WindowFor(HitResult.Poor, false), Is.EqualTo(250).Within(0.001));

            var normal = new BmsLr2HitWindows(75, longNoteEnd: false);
            normal.SetJudgeMode(EzEnumJudgeMode.IIDX_HD);
            Assert.That(normal.WindowFor(HitResult.Perfect), Is.EqualTo(windows.WindowFor(HitResult.Perfect)).Within(0.001));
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
                Assert.That(note.HitWindows, Is.InstanceOf<BmsLr2HitWindows>());
                Assert.That(note.HitWindows.WindowFor(HitResult.Perfect), Is.EqualTo(expectedPerfectMs).Within(0.01));
            }

            foreach (var hold in holds)
            {
                Assert.That(hold.Lr2JudgePercent, Is.EqualTo(expectedPercent));
                Assert.That(hold.Head.HitWindows, Is.InstanceOf<BmsLr2HitWindows>());
                Assert.That(hold.Tail.HitWindows, Is.InstanceOf<BmsLr2HitWindows>());
                Assert.That(((BmsLr2HitWindows)hold.Tail.HitWindows).IsLongNoteEnd, Is.True);
                Assert.That(hold.Head.HitWindows.WindowFor(HitResult.Perfect), Is.EqualTo(expectedPerfectMs).Within(0.01));
                Assert.That(hold.Tail.MaximumJudgementOffset, Is.EqualTo(200.0).Within(0.01));
            }
        }
    }
}
