// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    /// <summary>
    /// Regression tests for LR2 LNTYPE_LONGNOTE judgement, note count, EX score, combo, and BP semantics (#421 section 3).
    /// </summary>
    [TestFixture]
    public class BmsLr2LongNoteTest
    {
        private static readonly BmsLr2HitWindows normal_head_windows = new BmsLr2HitWindows(75, longNoteEnd: false);
        private static readonly BmsLr2HitWindows normal_tail_windows = new BmsLr2HitWindows(75, longNoteEnd: true);

        [Test]
        public void TestLongNoteCountsAsSingleJudgedNote()
        {
            var hold = new BMSHoldNote { StartTime = 1000, Duration = 500, Column = 0 };
            hold.ApplyDefaults(new ControlPointInfo(), new osu.Game.Beatmaps.BeatmapDifficulty());

            var scorables = hold.NestedHitObjects.Where(n => n.CreateJudgement() is not IgnoreJudgement).ToList();

            Assert.That(hold.CreateJudgement(), Is.TypeOf<IgnoreJudgement>());
            Assert.That(hold.Head!.CreateJudgement(), Is.TypeOf<IgnoreJudgement>());
            Assert.That(hold.Body!.CreateJudgement(), Is.TypeOf<IgnoreJudgement>());
            Assert.That(hold.Tail!.CreateJudgement(), Is.TypeOf<Judgement>());
            Assert.That(scorables.Count, Is.EqualTo(1));
        }

        [Test]
        public void TestHeadPressAcceptsPgGrGdAndEarlyBadButRejectsLateBad()
        {
            // Normal (75%): PG=18ms, GR=40ms, GD=100ms, BAD=200ms
            Assert.That(BmsLr2LongNoteRules.EvaluateHeadPress(normal_head_windows, 0),
                Is.EqualTo(new BmsLr2LongNoteHeadOutcome(true, HitResult.Perfect, false)));
            Assert.That(BmsLr2LongNoteRules.EvaluateHeadPress(normal_head_windows, -30),
                Is.EqualTo(new BmsLr2LongNoteHeadOutcome(true, HitResult.Great, false)));
            Assert.That(BmsLr2LongNoteRules.EvaluateHeadPress(normal_head_windows, 80),
                Is.EqualTo(new BmsLr2LongNoteHeadOutcome(true, HitResult.Good, false)));
            Assert.That(BmsLr2LongNoteRules.EvaluateHeadPress(normal_head_windows, -150),
                Is.EqualTo(new BmsLr2LongNoteHeadOutcome(true, HitResult.Meh, false)));

            // Late BAD (+150ms > 100ms GOOD) is rejected on LN head in LR2oraja.
            Assert.That(BmsLr2LongNoteRules.EvaluateHeadPress(normal_head_windows, 150),
                Is.EqualTo(new BmsLr2LongNoteHeadOutcome(false, HitResult.None, false)));

            // Early press outside BAD (-300ms) emits empty POOR without consuming the LN.
            Assert.That(BmsLr2LongNoteRules.EvaluateHeadPress(normal_head_windows, -300),
                Is.EqualTo(new BmsLr2LongNoteHeadOutcome(false, HitResult.Poor, true)));

            Assert.That(BmsLr2LongNoteRules.EvaluateHeadPress(normal_head_windows, -1000),
                Is.EqualTo(new BmsLr2LongNoteHeadOutcome(false, HitResult.None, false)));
        }

        [Test]
        public void TestEmptyPoorEligibilityRequiresAnUnjudgedEarlyWindowNote()
        {
            Assert.That(BmsLr2LongNoteRules.CanEmitEmptyPoor(true, true), Is.True);
            Assert.That(BmsLr2LongNoteRules.CanEmitEmptyPoor(true, false), Is.False);
            Assert.That(BmsLr2LongNoteRules.CanEmitEmptyPoor(false, true), Is.False);
        }

        [Test]
        public void TestEarlyReleaseSettlesAsBadAndLateHoldPreservesHeadJudgement()
        {
            // Early release well before EndTime -> BAD
            Assert.That(BmsLr2LongNoteRules.EvaluateRelease(normal_tail_windows, HitResult.Perfect, -300), Is.EqualTo(HitResult.Meh));

            // Release inside end window -> worse of head and release
            Assert.That(BmsLr2LongNoteRules.EvaluateRelease(normal_tail_windows, HitResult.Perfect, -20), Is.EqualTo(HitResult.Perfect));
            Assert.That(BmsLr2LongNoteRules.EvaluateRelease(normal_tail_windows, HitResult.Great, -20), Is.EqualTo(HitResult.Great));

            // Holding past EndTime (+500ms) is NOT penalised in LR2 LN
            Assert.That(BmsLr2LongNoteRules.EvaluateRelease(normal_tail_windows, HitResult.Perfect, 500), Is.EqualTo(HitResult.Perfect));
            Assert.That(BmsLr2LongNoteRules.EvaluateRelease(normal_tail_windows, HitResult.Good, 500), Is.EqualTo(HitResult.Good));
        }

        [Test]
        public void TestMaxExScoreUsesFullChartCountWhenPlayEndsEarly()
        {
            var stats = new Dictionary<HitResult, int>
            {
                [HitResult.Perfect] = 10,
                [HitResult.Great] = 2,
                [HitResult.Miss] = 3,
                [HitResult.Poor] = 5,
            };

            Assert.That(BmsLr2ScoreMetrics.ComputeMaxExScore(100, stats), Is.EqualTo(200));
            Assert.That(BmsLr2ScoreMetrics.ComputeMaxExScore(0, stats), Is.EqualTo(30), "without full-chart metadata, the judged note count is the safe fallback");
        }

        [Test]
        public void TestMixedChartScoringExScoreComboAndBp()
        {
            var scoreProcessor = new BMSScoreProcessor();

            var tap1 = new BMSNote { StartTime = 1000 };
            var tap2 = new BMSNote { StartTime = 1500 };
            var ln1 = new BMSHoldNote { StartTime = 2000, Duration = 500 };
            var ln2 = new BMSHoldNote { StartTime = 3000, Duration = 500 };
            var ln3 = new BMSHoldNote { StartTime = 4000, Duration = 500 };

            // 1. Tap1 = PGREAT (+2 EX, combo 1)
            apply(scoreProcessor, tap1, HitResult.Perfect);
            // 2. Tap2 = GREAT (+1 EX, combo 2)
            apply(scoreProcessor, tap2, HitResult.Great);
            // 3. LN1 = PG head + held past end -> PGREAT (+2 EX, combo 3)
            var ln1Head = BmsLr2LongNoteRules.EvaluateHeadPress(normal_head_windows, 5);
            var ln1Final = BmsLr2LongNoteRules.EvaluateRelease(normal_tail_windows, ln1Head.HeadResult, 100);
            apply(scoreProcessor, ln1, ln1Final);
            // 4. LN2 = PG head + early release -> BAD (+0 EX, combo breaks, BP +1)
            var ln2Head = BmsLr2LongNoteRules.EvaluateHeadPress(normal_head_windows, 0);
            var ln2Final = BmsLr2LongNoteRules.EvaluateRelease(normal_tail_windows, ln2Head.HeadResult, -250);
            apply(scoreProcessor, ln2, ln2Final);
            // 5. LN3 = Missed head -> 1 MISS (+0 EX, combo breaks, BP +1)
            apply(scoreProcessor, ln3, BmsLr2LongNoteRules.EvaluateHeadMiss());

            Assert.That(scoreProcessor.TotalScore.Value, Is.EqualTo(5)); // 2 + 1 + 2 + 0 + 0
            Assert.That(scoreProcessor.HighestCombo.Value, Is.EqualTo(3));
            Assert.That(scoreProcessor.Combo.Value, Is.EqualTo(0));

            var scoreInfo = new osu.Game.Scoring.ScoreInfo();
            scoreProcessor.PopulateScore(scoreInfo);

            Assert.That(BmsLr2ScoreMetrics.ComputeExScore(scoreInfo.Statistics), Is.EqualTo(5));
            Assert.That(BmsLr2ScoreMetrics.ComputeJudgedNotes(scoreInfo.Statistics), Is.EqualTo(5));
            Assert.That(BmsLr2ScoreMetrics.ComputeBp(scoreInfo.Statistics), Is.EqualTo(2)); // 1 BAD + 1 MISS
        }

        private static void apply(BMSScoreProcessor processor, BMSHitObject obj, HitResult result)
        {
            var jr = new JudgementResult(obj, new Judgement())
            {
                Type = result,
            };
            if (BmsLr2LongNoteRules.BreaksCombo(result))
                jr.IsComboHit = false;

            processor.ApplyResult(jr);
        }
    }
}
