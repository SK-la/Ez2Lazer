// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania.EzMania.Helper;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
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

        [TestCase(IidxInputType.Key, new double[] { -249.750, -116.417, -33.083, -16.417, 0.250, 16.917, 33.583, 116.917, 250.250 })]
        [TestCase(IidxInputType.SinglePlayScratch, new double[] { -283.083, -149.750, -66.417, -16.417, 0.250, 16.917, 66.917, 150.250, 283.583 })]
        [TestCase(IidxInputType.DoublePlayScratch, new double[] { -316.417, -183.083, -99.750, -16.417, 0.250, 16.917, 100.250, 183.583, 316.917 })]
        public void TestIidxMillisecondThresholdsAndBoundaries(IidxInputType type, double[] thresholds)
        {
            var windows = BmsJudgeWindows.ForIidx(type);

            Assert.That(windows.Perfect, Is.EqualTo(thresholds[5]));
            Assert.That(windows.Great, Is.EqualTo(thresholds[6]));
            Assert.That(windows.Good, Is.EqualTo(thresholds[7]));
            Assert.That(windows.WindowFor(HitResult.Perfect, true), Is.EqualTo(-thresholds[3]));
            Assert.That(windows.WindowFor(HitResult.Perfect, false), Is.EqualTo(thresholds[5]));
            Assert.That(windows.WindowFor(HitResult.Great, true), Is.EqualTo(-thresholds[2]));
            Assert.That(windows.WindowFor(HitResult.Great, false), Is.EqualTo(thresholds[6]));
            Assert.That(windows.WindowFor(HitResult.Good, true), Is.EqualTo(-thresholds[1]));
            Assert.That(windows.WindowFor(HitResult.Good, false), Is.EqualTo(thresholds[7]));
            Assert.That(windows.WindowFor(HitResult.Meh, true), Is.EqualTo(-thresholds[0]));
            Assert.That(windows.WindowFor(HitResult.Meh, false), Is.EqualTo(Math.Min(thresholds[8], 250)));

            for (int i = 0; i < thresholds.Length; i++)
            {
                BmsJudge atBoundary = expectedPressJudge(i);
                BmsJudge afterBoundary = expectedPressJudge(i + 1);

                if (thresholds[i] > 250)
                {
                    Assert.That(windows.JudgePress(thresholds[i]), Is.EqualTo(BmsJudge.None));
                    Assert.That(windows.JudgePress(Math.BitIncrement(thresholds[i])), Is.EqualTo(BmsJudge.None));
                    continue;
                }

                Assert.That(windows.JudgePress(thresholds[i]), Is.EqualTo(atBoundary));

                if (Math.BitIncrement(thresholds[i]) <= 250)
                    Assert.That(windows.JudgePress(Math.BitIncrement(thresholds[i])), Is.EqualTo(afterBoundary));
                else
                    Assert.That(windows.JudgePress(Math.BitIncrement(thresholds[i])), Is.EqualTo(BmsJudge.None));
            }
        }

        private static BmsJudge expectedPressJudge(int thresholdCount) => thresholdCount switch
        {
            0 or 9 => BmsJudge.KPoor,
            1 or 8 => BmsJudge.Bad,
            2 or 7 => BmsJudge.Good,
            3 or 6 => BmsJudge.Great,
            4 or 5 => BmsJudge.Perfect,
            _ => BmsJudge.None,
        };

        [TestCase(IidxInputType.Key, new double[] { -249.750, -116.417, -33.083, -16.417, 0.250, 16.917, 33.583, 116.917, 250.250 })]
        [TestCase(IidxInputType.SinglePlayScratch, new double[] { -283.083, -149.750, -66.417, -16.417, 0.250, 16.917, 66.917, 150.250, 283.583 })]
        [TestCase(IidxInputType.DoublePlayScratch, new double[] { -316.417, -183.083, -99.750, -16.417, 0.250, 16.917, 100.250, 183.583, 316.917 })]
        public void TestIidxReleaseUsesItsOwnPoorAndBadMapping(IidxInputType type, double[] thresholds)
        {
            var windows = BmsJudgeWindows.ForIidx(type);

            Assert.That(windows.JudgeRelease(thresholds[0]), Is.EqualTo(BmsJudge.Poor));
            Assert.That(windows.JudgeRelease(Math.BitIncrement(thresholds[0])), Is.EqualTo(BmsJudge.Bad));
            Assert.That(windows.JudgeRelease(thresholds[1]), Is.EqualTo(BmsJudge.Bad));
            Assert.That(windows.JudgeRelease(Math.BitIncrement(thresholds[1])), Is.EqualTo(BmsJudge.Perfect));
            Assert.That(windows.JudgeRelease(thresholds[7]), Is.EqualTo(BmsJudge.Perfect));
            Assert.That(windows.JudgeRelease(Math.BitIncrement(thresholds[7])), Is.EqualTo(BmsJudge.Bad));
            Assert.That(windows.JudgeRelease(thresholds[8]), Is.EqualTo(BmsJudge.Bad));
            Assert.That(windows.JudgeRelease(Math.BitIncrement(thresholds[8])), Is.EqualTo(BmsJudge.None));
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

        [Test]
        public void TestIidxReleaseUsesTheSameMillisecondSearchBounds()
        {
            var windows = BmsJudgeWindows.ForIidx();

            Assert.That(windows.JudgeRelease(-350.000), Is.EqualTo(BmsJudge.None));
            Assert.That(windows.JudgeRelease(283.584), Is.EqualTo(BmsJudge.None));
            Assert.That(windows.JudgeRelease(-349.999), Is.Not.EqualTo(BmsJudge.None));
            Assert.That(windows.JudgeRelease(250.000), Is.Not.EqualTo(BmsJudge.None));
        }

        [Test]
        public void TestBmsWindowsUseEarlySideForLegacySingleArgumentPoorWindow()
        {
            var windows = new BmsLr2HitWindows(75, longNoteEnd: false);
            windows.SetJudgeMode(EzEnumJudgeMode.LR2_HD);

            Assert.That(windows.WindowFor(HitResult.Poor), Is.EqualTo(1000.000));
            Assert.That(windows.WindowFor(HitResult.Poor, true), Is.EqualTo(1000.000));
            Assert.That(windows.WindowFor(HitResult.Poor, false), Is.EqualTo(0.000));
            Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo(18.000));
        }

        [TestCase(IidxInputType.Key, 2, 7, 15)]
        [TestCase(IidxInputType.SinglePlayScratch, 4, 9, 17)]
        [TestCase(IidxInputType.DoublePlayScratch, 6, 11, 19)]
        public void TestIidxBoundariesAndDisplayedWindowsAgree(IidxInputType type, int greatFrames, int goodFrames, int badFrames)
        {
            var windows = BmsJudgeWindows.ForIidx(type);
            BmsJudge[] judges = { BmsJudge.Perfect, BmsJudge.Great, BmsJudge.Good, BmsJudge.Bad, BmsJudge.KPoor };
            HitResult[] results = { HitResult.Perfect, HitResult.Great, HitResult.Good, HitResult.Meh };

            for (int i = 0; i < results.Length; i++)
            {
                double early = -windows.WindowFor(results[i], true);
                double late = windows.WindowFor(results[i], false);
                Assert.That(windows.JudgePress(early), Is.EqualTo(judges[i + 1]));
                Assert.That(windows.JudgePress(Math.BitIncrement(early)), Is.EqualTo(judges[i]));

                Assert.That(windows.JudgePress(late), Is.EqualTo(judges[i]));

                if (Math.BitIncrement(late) <= windows.MissLate)
                    Assert.That(windows.JudgePress(Math.BitIncrement(late)), Is.EqualTo(judges[i + 1]));
                else
                    Assert.That(windows.JudgePress(Math.BitIncrement(late)), Is.EqualTo(BmsJudge.None));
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

            Assert.That(windows.WindowFor(HitResult.Perfect, true), Is.EqualTo(16.417 * 2));
            Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo(16.917 * 2));
            Assert.That(polymorphic.ResultFor(-1000.0 / 60 * 2), Is.EqualTo(HitResult.Great));
            Assert.That(polymorphic.ResultFor(1000.0 / 60 * 2), Is.EqualTo(HitResult.Perfect));

            windows.SetDifficulty(9);
            Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo(16.917 * 2));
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
        public void TestNonMatchingJudgeModeDoesNotConsumeExplicitBmsWindows()
        {
            var windows = new ManiaHitWindows(EzEnumJudgeMode.Lazer);
            windows.SetDifficulty(5);
            double existing = windows.WindowFor(HitResult.Perfect);
            windows.SetBmsWindows(BmsJudgeWindows.ForLr2Rank(2));

            Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo(existing));
            Assert.That(windows.ResultFor(existing + 0.1), Is.Not.EqualTo(HitResult.None));
        }

        [Test]
        public void TestConfiguredPressKeepsKpoorDedupeAndRouteState()
        {
            var windows = new ManiaHitWindows(EzEnumJudgeMode.LR2_HD);
            windows.SetBmsWindows(BmsJudgeWindows.ForLr2Rank(2));
            var state = new BmsJudgeModeJudgement.BmsRouteState { CanRouteToKPoor = true };

            var action = BmsJudgeModeJudgement.Instance.EvaluatePressAction(
                windows,
                0,
                state,
                poorEnabled: true,
                checkCanRouteOnPress: true);

            Assert.That(action.Handled, Is.True);
            Assert.That(action.DispatchExtra, Is.True);
            Assert.That(action.Judge, Is.EqualTo(BmsJudge.KPoor));
            Assert.That(state.CanRouteToKPoor, Is.True);
        }

        [Test]
        public void TestConfiguredTailCannotRecoverBrokenHold()
        {
            var windows = new ManiaHitWindows(EzEnumJudgeMode.LR2_HD);
            windows.SetBmsWindows(BmsJudgeWindows.ForLr2Rank(2));

            var judge = BmsJudgeModeJudgement.Instance.EvaluateTailJudge(new HoldTailEvaluationContext
            {
                HitWindows = windows,
                TimeOffsetForJudgement = 0,
                HeadHit = true,
                WasHoldingBeforeRelease = true,
                HoldBroken = true,
            });

            Assert.That(judge, Is.EqualTo(BmsJudge.Poor));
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
