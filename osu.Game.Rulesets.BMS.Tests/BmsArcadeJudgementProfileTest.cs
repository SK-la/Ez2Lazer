// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsArcadeJudgementProfileTest
    {
        private BMSRulesetConfigManager config = null!;

        [SetUp]
        public void SetUp()
        {
            config = new BMSRulesetConfigManager(null, new BMSRuleset().RulesetInfo);
            config.SetValue(BMSRulesetSetting.BmsPlayMode, BmsPlayMode.IIDX);
            config.SetValue(BMSRulesetSetting.BmsTimingProfile, BmsTimingProfile.Arcade60Hz);
        }

        [TearDown]
        public void TearDown()
        {
            config.SetValue(BMSRulesetSetting.BmsPlayMode, BmsPlayMode.LR2);
            config.SetValue(BMSRulesetSetting.BmsTimingProfile, BmsTimingProfile.Arcade60Hz);
            config.Dispose();
        }

        [Test]
        public void TestNineThresholdTablesMatchKeySpScratchAndDpScratch()
        {
            Assert.That(BmsArcadeJudgeWindowProvider.GetFrameThresholds(BmsJudgeLaneKind.Key).ToArray(),
                Is.EqualTo(new[] { -15, -7, -2, -1, 0, 1, 2, 7, 15 }));

            Assert.That(BmsArcadeJudgeWindowProvider.GetFrameThresholds(BmsJudgeLaneKind.SinglePlayScratch).ToArray(),
                Is.EqualTo(new[] { -17, -9, -4, -1, 0, 1, 4, 9, 17 }));

            Assert.That(BmsArcadeJudgeWindowProvider.GetFrameThresholds(BmsJudgeLaneKind.DoublePlayScratch).ToArray(),
                Is.EqualTo(new[] { -19, -11, -6, -1, 0, 1, 6, 11, 19 }));
        }

        [TestCase(BmsJudgeLaneKind.Key, -15, -7, -2, -1, 1, 2, 7, 15)]
        [TestCase(BmsJudgeLaneKind.SinglePlayScratch, -17, -9, -4, -1, 1, 4, 9, 17)]
        [TestCase(BmsJudgeLaneKind.DoublePlayScratch, -19, -11, -6, -1, 1, 6, 11, 19)]
        public void TestAsymmetricPlusQuarterMillisecondBoundaries(
            BmsJudgeLaneKind laneKind,
            int earlyBadFrame,
            int earlyGoodFrame,
            int earlyGreatFrame,
            int earlyPerfectFrame,
            int latePerfectFrame,
            int lateGreatFrame,
            int lateGoodFrame,
            int lateBadFrame)
        {
            const double epsilon = 0.001;

            float earlyBad = BmsArcadeJudgeWindowProvider.FrameToThresholdMs(earlyBadFrame);
            float earlyGood = BmsArcadeJudgeWindowProvider.FrameToThresholdMs(earlyGoodFrame);
            float earlyGreat = BmsArcadeJudgeWindowProvider.FrameToThresholdMs(earlyGreatFrame);
            float earlyPerfect = BmsArcadeJudgeWindowProvider.FrameToThresholdMs(earlyPerfectFrame);
            float latePerfect = BmsArcadeJudgeWindowProvider.FrameToThresholdMs(latePerfectFrame);
            float lateGreat = BmsArcadeJudgeWindowProvider.FrameToThresholdMs(lateGreatFrame);
            float lateGood = BmsArcadeJudgeWindowProvider.FrameToThresholdMs(lateGoodFrame);
            float lateBad = BmsArcadeJudgeWindowProvider.FrameToThresholdMs(lateBadFrame);

            // Early edges: strictly greater than threshold enters the tighter tier; equal stays in the outer tier.
            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, earlyBad), Is.EqualTo(BmsThresholdOutcome.EarlyEmptyPoor));
            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, earlyBad + epsilon), Is.EqualTo(BmsThresholdOutcome.Bad));

            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, earlyGood), Is.EqualTo(BmsThresholdOutcome.Bad));
            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, earlyGood + epsilon), Is.EqualTo(BmsThresholdOutcome.Good));

            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, earlyGreat), Is.EqualTo(BmsThresholdOutcome.Good));
            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, earlyGreat + epsilon), Is.EqualTo(BmsThresholdOutcome.Great));

            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, earlyPerfect), Is.EqualTo(BmsThresholdOutcome.Great));
            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, earlyPerfect + epsilon), Is.EqualTo(BmsThresholdOutcome.Perfect));

            // Late edges: equal to threshold stays in the tighter tier; strictly greater enters the outer tier.
            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, latePerfect), Is.EqualTo(BmsThresholdOutcome.Perfect));
            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, latePerfect + epsilon), Is.EqualTo(BmsThresholdOutcome.Great));

            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, lateGreat), Is.EqualTo(BmsThresholdOutcome.Great));
            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, lateGreat + epsilon), Is.EqualTo(BmsThresholdOutcome.Good));

            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, lateGood), Is.EqualTo(BmsThresholdOutcome.Good));
            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, lateGood + epsilon), Is.EqualTo(BmsThresholdOutcome.Bad));

            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, lateBad), Is.EqualTo(BmsThresholdOutcome.Bad));
            Assert.That(BmsArcadeJudgeWindowProvider.EvaluateThresholdOutcome(laneKind, lateBad + epsilon), Is.EqualTo(BmsThresholdOutcome.Outside));
        }

        [Test]
        public void TestScratchRelaxesOuterTiersWhileKeepingPerfectIdentical()
        {
            var keyWindows = new BmsHitWindows(75, longNoteEnd: false, isScratch: false, isDoublePlay: false);
            var spScratchWindows = new BmsHitWindows(75, longNoteEnd: false, isScratch: true, isDoublePlay: false);
            var dpScratchWindows = new BmsHitWindows(75, longNoteEnd: false, isScratch: true, isDoublePlay: true);

            keyWindows.SetJudgeMode(EzEnumJudgeMode.IIDX_HD);
            spScratchWindows.SetJudgeMode(EzEnumJudgeMode.IIDX_HD);
            dpScratchWindows.SetJudgeMode(EzEnumJudgeMode.IIDX_HD);

            // PGREAT is identical across Key, SP Scratch, and DP Scratch.
            Assert.That(keyWindows.ResultFor(-16.4), Is.EqualTo(HitResult.Perfect));
            Assert.That(spScratchWindows.ResultFor(-16.4), Is.EqualTo(HitResult.Perfect));
            Assert.That(dpScratchWindows.ResultFor(-16.4), Is.EqualTo(HitResult.Perfect));

            Assert.That(keyWindows.ResultFor(-16.5), Is.EqualTo(HitResult.Great));
            Assert.That(spScratchWindows.ResultFor(-16.5), Is.EqualTo(HitResult.Great));
            Assert.That(dpScratchWindows.ResultFor(-16.5), Is.EqualTo(HitResult.Great));

            // At +50 ms: Key is GOOD (past 33.58 ms), SP Scratch is GREAT (within 66.92 ms), DP Scratch is GREAT (within 100.25 ms).
            Assert.That(keyWindows.ResultFor(50), Is.EqualTo(HitResult.Good));
            Assert.That(spScratchWindows.ResultFor(50), Is.EqualTo(HitResult.Great));
            Assert.That(dpScratchWindows.ResultFor(50), Is.EqualTo(HitResult.Great));

            // At +80 ms: Key is GOOD, SP Scratch is GOOD (past 66.92 ms), DP Scratch is GREAT (within 100.25 ms).
            Assert.That(keyWindows.ResultFor(80), Is.EqualTo(HitResult.Good));
            Assert.That(spScratchWindows.ResultFor(80), Is.EqualTo(HitResult.Good));
            Assert.That(dpScratchWindows.ResultFor(80), Is.EqualTo(HitResult.Great));

            // At +270 ms: Key is outside BAD (> 250.25 ms), SP Scratch is BAD (<= 283.58 ms), DP Scratch is BAD (<= 316.92 ms).
            Assert.That(keyWindows.ResultFor(270), Is.EqualTo(HitResult.None));
            Assert.That(spScratchWindows.ResultFor(270), Is.EqualTo(HitResult.Meh));
            Assert.That(dpScratchWindows.ResultFor(270), Is.EqualTo(HitResult.Meh));

            // At +300 ms: SP Scratch is outside BAD (> 283.58 ms), DP Scratch is still BAD (<= 316.92 ms).
            Assert.That(spScratchWindows.ResultFor(300), Is.EqualTo(HitResult.None));
            Assert.That(dpScratchWindows.ResultFor(300), Is.EqualTo(HitResult.Meh));
        }

        [Test]
        public void TestTimingProfileFrameScaledTimersAndRapidInputGuard()
        {
            Assert.That(BmsTimingProfile.Arcade60Hz.GetFrameRate(), Is.EqualTo(60));
            Assert.That(BmsTimingProfile.Arcade60Hz.GetMissTimeoutFrames(), Is.EqualTo(15));
            Assert.That(BmsTimingProfile.Arcade60Hz.GetMissTimeoutMs(), Is.EqualTo(250.0).Within(1e-6));
            Assert.That(BmsTimingProfile.Arcade60Hz.GetHcnTickPeriodFrames(), Is.EqualTo(8));
            Assert.That(BmsTimingProfile.Arcade60Hz.HasRapidInputFilter(), Is.False);

            Assert.That(BmsTimingProfile.Arcade120Hz.GetFrameRate(), Is.EqualTo(120));
            Assert.That(BmsTimingProfile.Arcade120Hz.GetMissTimeoutFrames(), Is.EqualTo(30));
            Assert.That(BmsTimingProfile.Arcade120Hz.GetMissTimeoutMs(), Is.EqualTo(250.0).Within(1e-6));
            Assert.That(BmsTimingProfile.Arcade120Hz.GetHcnTickPeriodFrames(), Is.EqualTo(16));
            Assert.That(BmsTimingProfile.Arcade120Hz.HasRapidInputFilter(), Is.True);
            Assert.That(BmsTimingProfile.Arcade120Hz.GetRapidInputGuardMs(), Is.EqualTo(4000.0 / 120.0).Within(1e-6));

            Assert.That(BmsTimingProfile.Arcade120HzUnfiltered.GetFrameRate(), Is.EqualTo(120));
            Assert.That(BmsTimingProfile.Arcade120HzUnfiltered.GetMissTimeoutFrames(), Is.EqualTo(30));
            Assert.That(BmsTimingProfile.Arcade120HzUnfiltered.GetHcnTickPeriodFrames(), Is.EqualTo(16));
            Assert.That(BmsTimingProfile.Arcade120HzUnfiltered.HasRapidInputFilter(), Is.False);

            // Rapid-input guard suppresses <= 4 frames at 120 Hz (~33.33 ms) only on Arcade120Hz.
            Assert.That(BmsArcadeJudgeWindowProvider.ShouldSuppressRapidInput(1033.33, 1000.0, BmsTimingProfile.Arcade120Hz), Is.True);
            Assert.That(BmsArcadeJudgeWindowProvider.ShouldSuppressRapidInput(1033.34, 1000.0, BmsTimingProfile.Arcade120Hz), Is.False);
            Assert.That(BmsArcadeJudgeWindowProvider.ShouldSuppressRapidInput(1010.0, 1000.0, BmsTimingProfile.Arcade60Hz), Is.False);
            Assert.That(BmsArcadeJudgeWindowProvider.ShouldSuppressRapidInput(1010.0, 1000.0, BmsTimingProfile.Arcade120HzUnfiltered), Is.False);
            Assert.That(BmsArcadeJudgeWindowProvider.ShouldSuppressRapidInput(990.0, 1000.0, BmsTimingProfile.Arcade120Hz), Is.False);
        }

        [Test]
        public void TestHcnBodyStateRespectsActiveTimingProfileFramePeriod()
        {
            var hcn60 = new BmsIidxHcnBodyState(BmsTimingProfile.Arcade60Hz);
            hcn60.Begin(startedHolding: true);
            Assert.That(hcn60.FramePeriod, Is.EqualTo(8));
            Assert.That(hcn60.StepFrame(8, keyHeld: true), Is.EqualTo(BmsHcnTickKind.Recovery));

            var hcn120 = new BmsIidxHcnBodyState(BmsTimingProfile.Arcade120Hz);
            hcn120.Begin(startedHolding: true);
            Assert.That(hcn120.FramePeriod, Is.EqualTo(16));
            Assert.That(hcn120.StepFrame(8, keyHeld: true), Is.EqualTo(BmsHcnTickKind.None));
            Assert.That(hcn120.StepFrame(16, keyHeld: true), Is.EqualTo(BmsHcnTickKind.Recovery));
        }

        [Test]
        public void TestCandidateWindowNearestNotePrecedenceAndEmptyPoorBounds()
        {
            // Candidate range is strictly > -350 ms and <= +250 ms.
            Assert.That(BmsArcadeJudgeWindowProvider.IsInCandidateWindow(-350.0), Is.False);
            Assert.That(BmsArcadeJudgeWindowProvider.IsInCandidateWindow(-349.99), Is.True);
            Assert.That(BmsArcadeJudgeWindowProvider.IsInCandidateWindow(250.0), Is.True);
            Assert.That(BmsArcadeJudgeWindowProvider.IsInCandidateWindow(250.01), Is.False);

            // Early empty POOR fires only inside (-350, -249.75] for standard keys.
            Assert.That(BmsArcadeJudgeWindowProvider.IsEarlyEmptyPoor(BmsJudgeLaneKind.Key, -350.0), Is.False);
            Assert.That(BmsArcadeJudgeWindowProvider.IsEarlyEmptyPoor(BmsJudgeLaneKind.Key, -349.99), Is.True);
            Assert.That(BmsArcadeJudgeWindowProvider.IsEarlyEmptyPoor(BmsJudgeLaneKind.Key, -249.75), Is.True);
            Assert.That(BmsArcadeJudgeWindowProvider.IsEarlyEmptyPoor(BmsJudgeLaneKind.Key, -249.74), Is.False);

            // No-candidate fallback empty POOR is disabled.
            Assert.That(BmsArcadeJudgeWindowProvider.CanEmitEmptyPoor(emptyPoorEnabled: true, hasCandidate: false), Is.False);
            Assert.That(BmsArcadeJudgeWindowProvider.CanEmitEmptyPoor(emptyPoorEnabled: true, hasCandidate: true), Is.True);
            Assert.That(BmsArcadeJudgeWindowProvider.CanEmitEmptyPoor(emptyPoorEnabled: false, hasCandidate: true), Is.False);

            // Nearest-note precedence vs Combo precedence.
            var candidates = new[]
            {
                new BmsLaneCandidate(1, NoteTime: 1000, IsLongNote: false, GoodEarlyWindow: 116.42, GoodLateWindow: 116.92, BadEarlyWindow: 249.75, BadLateWindow: 250.25),
                new BmsLaneCandidate(2, NoteTime: 1120, IsLongNote: false, GoodEarlyWindow: 116.42, GoodLateWindow: 116.92, BadEarlyWindow: 249.75, BadLateWindow: 250.25),
            };

            // At 1090 ms: note 1 offset is +90 ms (still inside GOOD late), note 2 offset is -30 ms (closer).
            EzEnumJudgePrecedence arcadePrecedence = BmsLaneCandidateSelector.ResolvePrecedence(BmsPlayMode.IIDX, EzEnumJudgePrecedence.Combo);
            EzEnumJudgePrecedence rankPrecedence = BmsLaneCandidateSelector.ResolvePrecedence(BmsPlayMode.LR2, EzEnumJudgePrecedence.Combo);

            Assert.That(arcadePrecedence, Is.EqualTo(EzEnumJudgePrecedence.Duration));
            Assert.That(rankPrecedence, Is.EqualTo(EzEnumJudgePrecedence.Combo));

            BmsLaneCandidate? arcadeSelected = BmsLaneCandidateSelector.SelectPrimary(candidates, inputTime: 1090, arcadePrecedence);
            BmsLaneCandidate? rankSelected = BmsLaneCandidateSelector.SelectPrimary(candidates, inputTime: 1090, rankPrecedence);

            Assert.That(arcadeSelected?.Id, Is.EqualTo(2));
            Assert.That(rankSelected?.Id, Is.EqualTo(1));
        }

        [Test]
        public void TestHoldNotePropagatesScratchAndDoublePlayToHeadAndTail()
        {
            // SP scratch hold note (channel 56) on native converter and ManiaCompatibility converter.
            BMSBeatmap spSource = decode("#LNTYPE 1\n#WAV01 hold.wav\n#00118:0100\n#00156:0100\n#00256:0100\n");
            Assert.That(spSource.Mode, Is.EqualTo(BmsMode.SP));

            var nativeSp = new BMSBeatmapConverter(spSource, new BMSRuleset()).Convert();
            var nativeSpHold = nativeSp.HitObjects.OfType<BMSHoldNote>().Single();
            nativeSpHold.ApplyDefaults(nativeSp.ControlPointInfo, nativeSp.Difficulty);

            Assert.That(nativeSpHold.IsScratch, Is.True);
            Assert.That(nativeSpHold.IsDoublePlay, Is.False);
            Assert.That(nativeSpHold.Head, Is.Not.Null);
            Assert.That(nativeSpHold.Body, Is.Not.Null);
            Assert.That(nativeSpHold.Tail, Is.Not.Null);
            Assert.That(nativeSpHold.Head!.IsScratch, Is.True);
            Assert.That(nativeSpHold.Head.IsDoublePlay, Is.False);
            Assert.That(nativeSpHold.Body!.IsScratch, Is.True);
            Assert.That(nativeSpHold.Tail!.IsScratch, Is.True);
            Assert.That(nativeSpHold.Tail.IsDoublePlay, Is.False);
            Assert.That(((BmsHitWindows)nativeSpHold.Head.HitWindows).LaneKind, Is.EqualTo(BmsJudgeLaneKind.SinglePlayScratch));
            Assert.That(((BmsHitWindows)nativeSpHold.Tail.HitWindows).LaneKind, Is.EqualTo(BmsJudgeLaneKind.SinglePlayScratch));

            var maniaSp = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(spSource);
            var maniaSpHold = maniaSp.HitObjects.OfType<BmsManiaHoldNote>().Single();
            Assert.That(maniaSpHold.IsScratch, Is.True);
            Assert.That(maniaSpHold.IsDoublePlay, Is.False);
            Assert.That(((BmsManiaHeadNote)maniaSpHold.Head).IsScratch, Is.True);
            Assert.That(((BmsManiaTailNote)maniaSpHold.Tail).IsScratch, Is.True);
            Assert.That(((BmsHitWindows)maniaSpHold.Head.HitWindows).LaneKind, Is.EqualTo(BmsJudgeLaneKind.SinglePlayScratch));
            Assert.That(((BmsHitWindows)maniaSpHold.Tail.HitWindows).LaneKind, Is.EqualTo(BmsJudgeLaneKind.SinglePlayScratch));

            // DP scratch hold note (channel 56 + 2P channel 21 so decoder infers DP).
            BMSBeatmap dpSource = decode("#LNTYPE 1\n#WAV01 hold.wav\n#00128:0100\n#00156:0100\n#00256:0100\n");
            Assert.That(dpSource.Mode, Is.EqualTo(BmsMode.DP));

            var nativeDp = new BMSBeatmapConverter(dpSource, new BMSRuleset()).Convert();
            var nativeDpHold = nativeDp.HitObjects.OfType<BMSHoldNote>().Single();
            nativeDpHold.ApplyDefaults(nativeDp.ControlPointInfo, nativeDp.Difficulty);

            Assert.That(nativeDpHold.IsScratch, Is.True);
            Assert.That(nativeDpHold.IsDoublePlay, Is.True);
            Assert.That(nativeDpHold.Head, Is.Not.Null);
            Assert.That(nativeDpHold.Tail, Is.Not.Null);
            Assert.That(nativeDpHold.Head!.IsScratch, Is.True);
            Assert.That(nativeDpHold.Head.IsDoublePlay, Is.True);
            Assert.That(nativeDpHold.Tail!.IsScratch, Is.True);
            Assert.That(nativeDpHold.Tail.IsDoublePlay, Is.True);
            Assert.That(((BmsHitWindows)nativeDpHold.Head.HitWindows).LaneKind, Is.EqualTo(BmsJudgeLaneKind.DoublePlayScratch));
            Assert.That(((BmsHitWindows)nativeDpHold.Tail.HitWindows).LaneKind, Is.EqualTo(BmsJudgeLaneKind.DoublePlayScratch));

            var maniaDp = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(dpSource);
            var maniaDpHold = maniaDp.HitObjects.OfType<BmsManiaHoldNote>().Single();
            Assert.That(((BmsHitWindows)maniaDpHold.Head.HitWindows).LaneKind, Is.EqualTo(BmsJudgeLaneKind.DoublePlayScratch));
            Assert.That(((BmsHitWindows)maniaDpHold.Tail.HitWindows).LaneKind, Is.EqualTo(BmsJudgeLaneKind.DoublePlayScratch));

            // Scratch CN head and tail use scratch windows while keeping CN head BAD consumption and GOOD->PGREAT release promotion.
            var scratchHeadWindows = (BmsHitWindows)maniaDpHold.Head.HitWindows;
            var scratchTailWindows = (BmsHitWindows)maniaDpHold.Tail.HitWindows;
            scratchHeadWindows.SetJudgeMode(EzEnumJudgeMode.IIDX_HD);
            scratchTailWindows.SetJudgeMode(EzEnumJudgeMode.IIDX_HD);

            // +300 ms is BAD on DP scratch (outside BAD on standard keys), consumes CN head without opening hold.
            BmsChargeHeadOutcome dpScratchHeadBad = BmsLr2LongNoteRules.EvaluateChargeHeadPress(scratchHeadWindows, 300, BmsPlayMode.IIDX);
            Assert.That(dpScratchHeadBad.ConsumesHead, Is.True);
            Assert.That(dpScratchHeadBad.StartsHold, Is.False);
            Assert.That(dpScratchHeadBad.HeadResult, Is.EqualTo(HitResult.Meh));

            // -170 ms is GOOD on DP scratch (within -11 frames = -183.08 ms), promoting CN release to PGREAT.
            Assert.That(BmsLr2LongNoteRules.EvaluateChargeTailRelease(scratchTailWindows, -170), Is.EqualTo(HitResult.Perfect));
        }

        [Test]
        public void TestTimingProfileConfigStateAndPlainEnglishDescriptions()
        {
            Assert.That(BmsTimingProfileState.Current, Is.EqualTo(BmsTimingProfile.Arcade60Hz));

            config.SetValue(BMSRulesetSetting.BmsTimingProfile, BmsTimingProfile.Arcade120Hz);
            Assert.That(BmsTimingProfileState.Current, Is.EqualTo(BmsTimingProfile.Arcade120Hz));

            foreach (BmsTimingProfile value in Enum.GetValues<BmsTimingProfile>())
            {
                FieldInfo field = typeof(BmsTimingProfile).GetField(value.ToString())!;
                System.ComponentModel.DescriptionAttribute? description = field.GetCustomAttribute<System.ComponentModel.DescriptionAttribute>();
                Assert.That(description, Is.Not.Null);
                Assert.That(description!.Description, Is.Not.Empty);
            }
        }

        private static BMSBeatmap decode(string chart)
        {
            var decoder = new BMSBeatmapDecoder();
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(chart));
            using var reader = new LineBufferedReader(stream);
            return (BMSBeatmap)decoder.Decode(reader);
        }
    }
}
