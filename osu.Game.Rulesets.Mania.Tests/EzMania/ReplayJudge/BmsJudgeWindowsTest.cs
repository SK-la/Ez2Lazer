// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Mania.EzMania.Helper;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Mania.Tests.EzMania.ReplayJudge
{
    [TestFixture]
    public class BmsJudgeWindowsTest
    {
        [TestCase(0, 8, 24, 40)]
        [TestCase(1, 15, 30, 60)]
        [TestCase(2, 18, 40, 100)]
        [TestCase(3, 21, 60, 120)]
        [TestCase(4, 18, 40, 100)]
        [TestCase(99, 18, 40, 100)]
        public void TestLr2RankWindows(int rank, double perfect, double great, double good)
        {
            var windows = BmsJudgeWindows.ForLr2Rank(rank);

            Assert.That(windows.Perfect, Is.EqualTo(perfect));
            Assert.That(windows.Great, Is.EqualTo(great));
            Assert.That(windows.Good, Is.EqualTo(good));
            Assert.That(windows.Bad, Is.EqualTo(200));
        }

        [Test]
        public void TestLr2RankInterpolationAndWindowMultiplier()
        {
            var windows = BmsJudgeWindows.ForLr2Percentage(37).WithMultiplier(1.25);

            Assert.That(windows.Perfect, Is.EqualTo(14.2).Within(1e-10));
            Assert.That(windows.Great, Is.EqualTo(33.6).Within(1e-10));
            Assert.That(windows.Good, Is.EqualTo(62).Within(1e-10));
            Assert.That(windows.Bad, Is.EqualTo(250));
        }

        [TestCase(IidxInputType.Key, 2, 7)]
        [TestCase(IidxInputType.SinglePlayScratch, 4, 9)]
        [TestCase(IidxInputType.DoublePlayScratch, 6, 11)]
        public void TestIidxInputWindows(IidxInputType type, double great, double good)
        {
            var windows = BmsJudgeWindows.ForIidx(type);

            Assert.That(windows.Perfect, Is.EqualTo(1000.0 / 60));
            Assert.That(windows.Great, Is.EqualTo(great * 1000.0 / 60).Within(1e-10));
            Assert.That(windows.Good, Is.EqualTo(good * 1000.0 / 60).Within(1e-10));
        }

        [Test]
        public void TestLr2PressAndSearchBoundaries()
        {
            var windows = BmsJudgeWindows.ForLr2Rank(2);

            Assert.That(windows.JudgePress(-18), Is.EqualTo(BmsJudge.Perfect));
            Assert.That(windows.JudgePress(-18.001), Is.EqualTo(BmsJudge.Great));
            Assert.That(windows.JudgePress(-200), Is.EqualTo(BmsJudge.Bad));
            Assert.That(windows.JudgePress(-200.001), Is.EqualTo(BmsJudge.KPoor));
            Assert.That(windows.JudgePress(200), Is.EqualTo(BmsJudge.Bad));
            Assert.That(windows.IsPastMissWindow(200), Is.False);
            Assert.That(windows.IsPastMissWindow(200.001), Is.True);
            Assert.That(windows.JudgePress(-1000), Is.EqualTo(BmsJudge.None));
        }

        [Test]
        public void TestIidxKeyboardFrameReferenceBoundaries()
        {
            var windows = BmsJudgeWindows.ForIidx();

            Assert.That(windows.JudgePress(-250), Is.EqualTo(BmsJudge.KPoor));
            Assert.That(windows.JudgePress(250), Is.EqualTo(BmsJudge.Bad));
            Assert.That(windows.JudgePress(-1000.0 / 60), Is.EqualTo(BmsJudge.Great));
            Assert.That(windows.JudgePress(1000.0 / 60), Is.EqualTo(BmsJudge.Perfect));
            Assert.That(windows.JudgePress(250.001), Is.EqualTo(BmsJudge.None));
        }

        [TestCase(IidxInputType.Key, 2, 7, 15)]
        [TestCase(IidxInputType.SinglePlayScratch, 4, 9, 17)]
        [TestCase(IidxInputType.DoublePlayScratch, 6, 11, 19)]
        public void TestIidxBoundariesAndDisplayedWindowsAgree(IidxInputType type, int greatFrames, int goodFrames, int badFrames)
        {
            var windows = BmsJudgeWindows.ForIidx(type);
            double[] widths = { 1000.0 / 60, greatFrames * 1000.0 / 60, goodFrames * 1000.0 / 60, badFrames * 1000.0 / 60 };
            BmsJudge[] judges = { BmsJudge.Perfect, BmsJudge.Great, BmsJudge.Good, BmsJudge.Bad, BmsJudge.KPoor };
            HitResult[] results = { HitResult.Perfect, HitResult.Great, HitResult.Good, HitResult.Meh };

            for (int i = 0; i < widths.Length; i++)
            {
                double early = -widths[i] + 0.25;
                double late = widths[i] + 0.25;
                Assert.That(windows.WindowFor(results[i], true), Is.EqualTo(-early));
                Assert.That(windows.WindowFor(results[i], false), Is.EqualTo(Math.Min(late, 250)));
                Assert.That(windows.JudgePress(early), Is.EqualTo(judges[i + 1]));
                Assert.That(windows.JudgePress(Math.BitIncrement(early)), Is.EqualTo(judges[i]));

                if (late <= 250)
                {
                    Assert.That(windows.JudgePress(late), Is.EqualTo(judges[i]));
                    Assert.That(windows.JudgePress(Math.BitIncrement(late)), Is.EqualTo(judges[i + 1]));
                }
            }
        }

        [Test]
        public void TestExplicitWindowsWorkThroughBaseHitWindowsAndScaleOnlyOnce()
        {
            var windows = new ManiaHitWindows(EzEnumJudgeMode.IIDX_HD);
            windows.SetBmsWindows(BmsJudgeWindows.ForIidx());
            windows.SpeedMultiplier = 1.5;
            windows.DifficultyMultiplier = 0.75;
            HitWindows polymorphic = windows;

            Assert.That(windows.WindowFor(HitResult.Perfect, true), Is.EqualTo((1000.0 / 60 - 0.25) * 2));
            Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo((1000.0 / 60 + 0.25) * 2));
            Assert.That(polymorphic.ResultFor(-1000.0 / 60 * 2), Is.EqualTo(HitResult.Great));
            Assert.That(polymorphic.ResultFor(1000.0 / 60 * 2), Is.EqualTo(HitResult.Perfect));

            windows.SetDifficulty(9);
            Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo((1000.0 / 60 + 0.25) * 2));
        }

        [Test]
        public void TestBmsModeJudgementUsesExplicitWindowsForPressAndTimeout()
        {
            var windows = new ManiaHitWindows(EzEnumJudgeMode.LR2_HD);
            windows.SetBmsWindows(BmsJudgeWindows.ForLr2Rank(2));

            var perfect = BmsJudgeModeJudgement.Instance.EvaluatePress(-18, windows);
            var bad = BmsJudgeModeJudgement.Instance.EvaluatePress(200, windows);
            var miss = BmsJudgeModeJudgement.Instance.EvaluateAutoMiss(200.001, windows);

            Assert.That(perfect.Result, Is.EqualTo(HitResult.Perfect));
            Assert.That(bad.Result, Is.EqualTo(HitResult.Meh));
            Assert.That(miss.Result, Is.EqualTo(HitResult.Miss));
        }

        [Test]
        public void TestExplicitWindowsKeepExistingManiaPresetsUnchanged()
        {
            var windows = new ManiaHitWindows(EzEnumJudgeMode.LR2_HD);
            windows.SetDifficulty(5);
            double existing = windows.WindowFor(HitResult.Perfect);

            windows.SetBmsWindows(BmsJudgeWindows.ForLr2Rank(2));

            Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo(18));
            Assert.That(existing, Is.EqualTo(15));

            windows.SetBmsWindows(null);

            Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo(existing));
        }

        [Test]
        public void TestLr2CandidateSelectionAndAdditionalBad()
        {
            var windows = BmsJudgeWindows.ForLr2Rank(2);
            BmsJudgeCandidate[] candidates =
            {
                new BmsJudgeCandidate(800),
                new BmsJudgeCandidate(1000),
                new BmsJudgeCandidate(1100),
            };
            var additional = new List<int>();

            int selected = BmsJudgeSelector.SelectPress(candidates, 1000, windows, EzEnumJudgePrecedence.Combo);
            BmsJudgeSelector.CollectAdditionalBad(candidates, selected, 1000, windows, additional);

            Assert.That(selected, Is.EqualTo(1));
            Assert.That(additional, Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void TestIidxCandidateUsesNearestUnjudgedBeforeConsumedFallback()
        {
            var windows = BmsJudgeWindows.ForIidx();
            BmsJudgeCandidate[] candidates =
            {
                new BmsJudgeCandidate(1000, Judged: true),
                new BmsJudgeCandidate(1200),
            };

            Assert.That(BmsJudgeSelector.SelectPress(candidates, 1190, windows), Is.EqualTo(1));
        }
    }
}
