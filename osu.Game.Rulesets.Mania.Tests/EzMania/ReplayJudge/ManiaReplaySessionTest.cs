// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Mania.EzMania.Mods.LAsMods;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Rulesets.Mania.Tests.EzMania.ReplayJudge
{
    [TestFixture]
    public class ManiaReplaySessionTest
    {
        [SetUp]
        public void SetUp() => ReplayJudgeTestConfig.ApplyToGlobalConfig(LazerTapReplayFixtures.CreateTwoNoteColumnTap().environment);

        [TearDown]
        public void TearDown()
        {
            GlobalConfigStore.EzConfig.SetValue(Ez2Setting.BmsPoorHitResultEnable, false);
            ReplayJudgeTestConfig.ApplyToGlobalConfig(LazerTapReplayFixtures.CreateTwoNoteColumnTap().environment);
        }

        [Test]
        public void TestLazerTapReplayProducesExpectedHitEvents()
        {
            var (score, beatmap, environment) = LazerTapReplayFixtures.CreateTwoNoteColumnTap();

            var hitEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);

            Assert.That(hitEvents.Count, Is.EqualTo(2));
            Assert.That(hitEvents.Single(e => e.HitObject.StartTime == 1000).Result.IsHit(), Is.True);
            Assert.That(hitEvents.Single(e => e.HitObject.StartTime == 2000).Result.IsHit(), Is.True);
            Assert.That(hitEvents, Has.All.Matches<HitEvent>(e => e.GameplayRate != null));
        }

        [Test]
        public void TestUntriggeredBombCompletesWithoutMiss()
        {
            var (score, beatmap, environment) = LazerTapReplayFixtures.CreateTwoNoteColumnTap();
            var bomb = new ManiaModBombDrop.BombNote { StartTime = 1000, Column = 1 };
            var testBeatmap = (TestBeatmap)beatmap;
            var hitObjects = testBeatmap.HitObjects.ToList();
            hitObjects.Add(bomb);
            testBeatmap.HitObjects = hitObjects;
            bomb.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);

            var hitEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);
            var bombEvent = hitEvents.Single(e => e.HitObject == bomb);
            var sessionScore = ManiaReplaySession.Run(score, beatmap, environment);

            Assert.That(bombEvent.Result, Is.EqualTo(HitResult.Poor));
            Assert.That(hitEvents.Count(e => e.Result == HitResult.Miss), Is.Zero);
            Assert.That(sessionScore.ScoreInfo.Statistics.GetValueOrDefault(HitResult.Miss), Is.Zero);
            Assert.That(sessionScore.ScoreInfo.Statistics.GetValueOrDefault(HitResult.Poor), Is.EqualTo(1));
        }

        [Test]
        public void TestReplaceBombPressProducesMiss()
        {
            var (score, beatmap, environment) = LazerTapReplayFixtures.CreateTwoNoteColumnTap();
            var bomb = new ManiaModBombDrop.BombNote
            {
                StartTime = 1000,
                Column = 0,
                ShouldMissOnPress = true
            };
            var testBeatmap = (TestBeatmap)beatmap;
            var hitObjects = testBeatmap.HitObjects.ToList();
            hitObjects[0] = bomb;
            testBeatmap.HitObjects = hitObjects;
            bomb.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);

            var hitEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);
            var bombEvent = hitEvents.Single(e => e.HitObject == bomb);

            Assert.That(bombEvent.Result, Is.EqualTo(HitResult.Miss));
            Assert.That(hitEvents.Count(e => e.Result == HitResult.Miss), Is.EqualTo(1));
        }

        [Test]
        public void TestRunTimelineFinalScoreMatchesSessionRunTotal()
        {
            var (score, beatmap, environment) = LazerTapReplayFixtures.CreateTwoNoteColumnTap();

            var hitEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);
            long sessionTotal = ManiaReplaySession.Run(score, beatmap, environment).ScoreInfo.TotalScore;
            var timeline = ManiaReplaySession.RunTimeline(score, beatmap, environment);

            Assert.That(hitEvents, Has.Count.EqualTo(2));
            Assert.That(sessionTotal, Is.GreaterThan(0));
            Assert.That(timeline.FinalTotalScore, Is.EqualTo(sessionTotal));
            Assert.That(timeline.QueryAtTime(0).TotalScore, Is.EqualTo(0));
            Assert.That(timeline.QueryAtTime(2500).TotalScore, Is.EqualTo(timeline.FinalTotalScore));
        }

        [Test]
        public void TestRunWithTimelineMatchesSeparateRunAndTimeline()
        {
            var (score, beatmap, environment) = LazerTapReplayFixtures.CreateTwoNoteColumnTap();

            long separateTotal = ManiaReplaySession.Run(score.DeepClone(), beatmap, environment).ScoreInfo.TotalScore;
            var separateTimeline = ManiaReplaySession.RunTimeline(score.DeepClone(), beatmap, environment);
            var (combinedScore, combinedTimeline) = ManiaReplaySession.RunWithTimeline(score.DeepClone(), beatmap, environment);

            Assert.That(combinedScore.ScoreInfo.TotalScore, Is.EqualTo(separateTotal));
            Assert.That(combinedTimeline.FinalTotalScore, Is.EqualTo(separateTimeline.FinalTotalScore));
            Assert.That(combinedTimeline.FinalTotalScore, Is.EqualTo(combinedScore.ScoreInfo.TotalScore));
        }

        [Test]
        public void TestRunTimelineIsDeterministic()
        {
            var (score, beatmap, environment) = LazerTapReplayFixtures.CreateTwoNoteColumnTap();

            var timeline = ManiaReplaySession.RunTimeline(score, beatmap, environment);
            var timelineRepeat = ManiaReplaySession.RunTimeline(score, beatmap, environment);

            Assert.That(timelineRepeat.FinalTotalScore, Is.EqualTo(timeline.FinalTotalScore));
        }

        [Test]
        public void TestRunTimelineUsesLiveJudgeModeNotScoreEmbedded()
        {
            var (score, beatmap, lazerEnvironment) = LazerTapReplayFixtures.CreateTwoNoteColumnTap();
            var iidxEnvironment = BmsTapReplayFixtures.CreateTwoNoteColumnTap().environment;

            ReplayJudgeTestConfig.ApplyEmbeddedModes(score, iidxEnvironment);

            var liveTimeline = ManiaReplaySession.RunTimeline(score, beatmap, GlobalConfigStore.EzConfig.ResolveEnvironment(ReplayRunPurpose.ForLive, score.ScoreInfo, ignoreOffset: true));
            var lazerTimeline = ManiaReplaySession.RunTimeline(score, beatmap, lazerEnvironment);
            var iidxTimeline = ManiaReplaySession.RunTimeline(score, beatmap, iidxEnvironment);

            Assert.That(liveTimeline.FinalTotalScore, Is.EqualTo(lazerTimeline.FinalTotalScore));
            Assert.That(liveTimeline.FinalTotalScore, Is.Not.EqualTo(iidxTimeline.FinalTotalScore));

            var service = new ManiaReplaySessionService();
            var builderTimeline = service.RunTimelineDirectAsync(
                score,
                beatmap,
                ReplayRunPurpose.ForLive).GetAwaiter().GetResult();

            Assert.That(builderTimeline.FinalTotalScore, Is.EqualTo(lazerTimeline.FinalTotalScore));
        }

        [Test]
        public void TestManiaTimelineBuilderPathMatchesRunTimeline()
        {
            var (score, beatmap, environment) = LazerTapReplayFixtures.CreateTwoNoteColumnTap();

            var sessionTimeline = ManiaReplaySession.RunTimeline(score, beatmap, environment);
            var service = new ManiaReplaySessionService();
            var directTimeline = service.RunTimelineDirectAsync(score, beatmap, ReplayRunPurpose.ForStored).GetAwaiter().GetResult();

            Assert.That(directTimeline.FinalTotalScore, Is.EqualTo(sessionTimeline.FinalTotalScore));
            Assert.That(directTimeline.QueryAtTime(2500).TotalScore, Is.EqualTo(sessionTimeline.FinalTotalScore));
        }

        [Test]
        public void TestRunTimelineReturnsEmptyForEmptyReplayFrames()
        {
            var (score, beatmap, environment) = LazerTapReplayFixtures.CreateTwoNoteColumnTap();
            score.Replay!.Frames.Clear();

            var timeline = ManiaReplaySession.RunTimeline(score, beatmap, environment);

            Assert.That(timeline.FinalTotalScore, Is.EqualTo(0));
            Assert.That(timeline.QueryAtTime(0).TotalScore, Is.EqualTo(0));
        }

        [Test]
        public void TestLazerTapSessionMatchesGeneratorJudgements()
        {
            var (score, beatmap, environment) = LazerTapReplayFixtures.CreateTwoNoteColumnTap();

            var sessionEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);
            var generatorEvents = new ManiaReplaySessionService().RunHitEventsAsync(score, beatmap).GetAwaiter().GetResult();

            Assert.That(ManiaReplayParityHelper.AreJudgementsEquivalent(generatorEvents, sessionEvents), Is.True,
                () => $"generator=[{ManiaReplayParityHelper.DescribeJudgements(generatorEvents)}] session=[{ManiaReplayParityHelper.DescribeJudgements(sessionEvents)}]");
        }

        [Test]
        public void TestLazerHoldPerfectSessionMatchesGenerator()
        {
            var (score, beatmap, environment) = LazerTapReplayFixtures.CreateSingleHoldPerfect();

            var sessionEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);
            var generatorEvents = new ManiaReplaySessionService().RunHitEventsAsync(score, beatmap).GetAwaiter().GetResult();

            Assert.That(ManiaReplayParityHelper.AreJudgementsEquivalent(generatorEvents, sessionEvents), Is.True,
                () => $"generator=[{ManiaReplayParityHelper.DescribeJudgements(generatorEvents)}] session=[{ManiaReplayParityHelper.DescribeJudgements(sessionEvents)}]");
            Assert.That(sessionEvents.Single(e => e.HitObject is HeadNote).Result, Is.EqualTo(HitResult.Perfect));
            Assert.That(sessionEvents.Single(e => e.HitObject is TailNote).Result, Is.EqualTo(HitResult.Perfect));
        }

        [Test]
        public void TestLazerHoldLateReleaseSessionMatchesGenerator()
        {
            var (score, beatmap, environment) = LazerTapReplayFixtures.CreateSingleHoldLateRelease();

            var sessionEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);
            var generatorEvents = new ManiaReplaySessionService().RunHitEventsAsync(score, beatmap).GetAwaiter().GetResult();

            Assert.That(ManiaReplayParityHelper.AreJudgementsEquivalent(generatorEvents, sessionEvents), Is.True,
                () => $"generator=[{ManiaReplayParityHelper.DescribeJudgements(generatorEvents)}] session=[{ManiaReplayParityHelper.DescribeJudgements(sessionEvents)}]");
            Assert.That(sessionEvents.Single(e => e.HitObject is HeadNote).Result, Is.EqualTo(HitResult.Perfect));
            Assert.That(sessionEvents.Single(e => e.HitObject is TailNote).Result, Is.EqualTo(HitResult.Miss));
        }

        [Test]
        public void TestIidxTapSessionMatchesGenerator()
        {
            var (score, beatmap, environment) = BmsTapReplayFixtures.CreateTwoNoteColumnTap();
            ReplayJudgeTestConfig.ApplyToGlobalConfig(environment);

            var sessionEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);
            var generatorEvents = new ManiaReplaySessionService().RunHitEventsAsync(score, beatmap).GetAwaiter().GetResult();

            Assert.That(ManiaReplayParityHelper.AreJudgementsEquivalent(generatorEvents, sessionEvents), Is.True,
                () => $"generator=[{ManiaReplayParityHelper.DescribeJudgements(generatorEvents)}] session=[{ManiaReplayParityHelper.DescribeJudgements(sessionEvents)}]");
        }

        [Test]
        public void TestRegistryReturnsBmsStrategyForIidx()
        {
            var environment = ReplayJudgeTestConfig.Create(EzEnumJudgeMode.IIDX_HD, EzEnumHealthMode.IIDX_HD);

            Assert.That(ManiaJudgementRegistry.GetJudgeModeJudgement(EzEnumJudgeMode.IIDX_HD), Is.SameAs(BmsJudgeModeJudgement.Instance));
            Assert.That(ManiaJudgementRegistry.GetNoteStrategy(environment), Is.SameAs(BmsJudgeModeJudgement.Instance));
            Assert.That(ManiaJudgementRegistry.GetHoldStrategy(environment), Is.SameAs(BmsJudgeModeJudgement.Instance));
            Assert.That(BmsJudgeModeJudgement.MapTo(BmsJudge.Bad), Is.EqualTo(HitResult.Meh));
            Assert.That(BmsJudgeModeJudgement.MapTo(BmsJudge.KPoor), Is.EqualTo(HitResult.Poor));
        }

        [Test]
        public void TestGeneratorUsesLiveJudgeModeNotScoreEmbedded()
        {
            var (score, beatmap, iidxEnvironment) = JudgeModeReplayFixtures.CreateBmsEarlyBadWithPostBadKPoor();
            ReplayJudgeTestConfig.ApplyEmbeddedModes(score, iidxEnvironment);

            var lazerEnvironment = LazerTapReplayFixtures.CreateTwoNoteColumnTap().environment;
            ReplayJudgeTestConfig.ApplyToGlobalConfig(lazerEnvironment);

            var fromLive = GlobalConfigStore.EzConfig.ResolveEnvironment(ReplayRunPurpose.ForLive, score.ScoreInfo, ignoreOffset: true);
            var fromStored = GlobalConfigStore.EzConfig.ResolveEnvironment(ReplayRunPurpose.ForStored, score.ScoreInfo);
            var generatorEvents = new ManiaReplaySessionService().RunHitEventsAsync(score, beatmap).GetAwaiter().GetResult();
            var sessionLive = ManiaReplaySession.RunHitEvents(score, beatmap, fromLive);
            var sessionStored = ManiaReplaySession.RunHitEvents(score, beatmap, fromStored);

            Assert.That(fromLive.JudgeMode, Is.EqualTo(EzEnumJudgeMode.Lazer));
            Assert.That(fromStored.JudgeMode, Is.EqualTo(EzEnumJudgeMode.IIDX_HD));
            Assert.That(ManiaReplayParityHelper.AreJudgementsEquivalent(generatorEvents, sessionLive), Is.True,
                () => ManiaReplayParityHelper.DescribeJudgements(generatorEvents));
            Assert.That(ManiaReplayParityHelper.AreJudgementsEquivalent(generatorEvents, sessionStored), Is.False);
        }

        private static void runSessionAndGeneratorParity(
            Score score,
            IBeatmap beatmap,
            GameplayEnvironment environment,
            Action? configure = null)
        {
            ReplayJudgeTestConfig.ApplyToGlobalConfig(environment);
            ReplayJudgeTestConfig.ApplyEmbeddedModes(score, environment);
            configure?.Invoke();

            var sessionEnvironment = GlobalConfigStore.EzConfig.ResolveEnvironment(ReplayRunPurpose.ForLive, score.ScoreInfo, ignoreOffset: true);
            var sessionEvents = ManiaReplaySession.RunHitEvents(score, beatmap, sessionEnvironment);
            var generatorEvents = new ManiaReplaySessionService().RunHitEventsAsync(score, beatmap).GetAwaiter().GetResult();

            Assert.That(ManiaReplayParityHelper.AreJudgementsEquivalent(generatorEvents, sessionEvents), Is.True,
                () => $"generator=[{ManiaReplayParityHelper.DescribeJudgements(generatorEvents)}] session=[{ManiaReplayParityHelper.DescribeJudgements(sessionEvents)}]");
        }

        [Test]
        public void TestBmsEarlyBadSessionProducesBadJudge()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateBmsEarlyBadWithPostBadKPoor();

            var sessionEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);

            Assert.That(sessionEvents.Any(e => e.HitObject.StartTime == 1000 && JudgeModeReplayFixtures.ToBmsJudge(e.Result) == BmsJudge.Bad), Is.True,
                () => ManiaReplayParityHelper.DescribeJudgements(sessionEvents));
        }

        [Test]
        public void TestBmsPostBadKPoorSessionMatchesGenerator()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateBmsEarlyBadWithPostBadKPoor();
            runSessionAndGeneratorParity(score, beatmap, environment);
        }

        [Test]
        public void TestBmsEarlyKPoorPressSessionProducesKPoor()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateBmsEarlyKPoorPress();

            var sessionEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);

            Assert.That(sessionEvents.Any(e => JudgeModeReplayFixtures.ToBmsJudge(e.Result) == BmsJudge.KPoor), Is.True,
                () => ManiaReplayParityHelper.DescribeJudgements(sessionEvents));
        }

        [Test]
        public void TestO2PillUpgradesBadRangeToCool()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateO2PillUpgradeOnBadRange();
            const int pill_note_time = 1000 + 15 * 400;

            var sessionEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);

            Assert.That(sessionEvents.Any(e => e.HitObject.StartTime == pill_note_time && JudgeModeReplayFixtures.ToO2Judge(e.Result) == O2Judge.Cool), Is.True,
                () => ManiaReplayParityHelper.DescribeJudgements(sessionEvents));
        }

        [Test]
        public void TestO2PillSessionMatchesGenerator()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateO2PillUpgradeOnBadRange();
            runSessionAndGeneratorParity(score, beatmap, environment);
        }

        [Test]
        public void TestEz2AcHoldHeadGreatSoftenedToPerfect()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateEz2AcHoldHeadGreatSoftened();

            var sessionEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);

            Assert.That(sessionEvents.Single(e => e.HitObject is HeadNote).Result, Is.EqualTo(Ez2AcJudgeModeJudgement.MapTo(Ez2AcJudge.Kool)),
                () => ManiaReplayParityHelper.DescribeJudgements(sessionEvents));
        }

        [Test]
        public void TestEz2AcHoldHeadSoftenSessionMatchesGenerator()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateEz2AcHoldHeadGreatSoftened();

            var sessionEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);
            var generatorEvents = new ManiaReplaySessionService().RunHitEventsAsync(score, beatmap).GetAwaiter().GetResult();

            Assert.That(ManiaReplayParityHelper.AreJudgementsEquivalent(generatorEvents, sessionEvents), Is.True,
                () => $"generator=[{ManiaReplayParityHelper.DescribeJudgements(generatorEvents)}] session=[{ManiaReplayParityHelper.DescribeJudgements(sessionEvents)}]");
        }

        [Test]
        public void TestO2TapSessionMatchesGenerator()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateO2TwoNoteTap();

            var sessionEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);
            var generatorEvents = new ManiaReplaySessionService().RunHitEventsAsync(score, beatmap).GetAwaiter().GetResult();

            Assert.That(ManiaReplayParityHelper.AreJudgementsEquivalent(generatorEvents, sessionEvents), Is.True,
                () => $"generator=[{ManiaReplayParityHelper.DescribeJudgements(generatorEvents)}] session=[{ManiaReplayParityHelper.DescribeJudgements(sessionEvents)}]");
        }

        [Test]
        public void TestMalodyHoldSessionMatchesGenerator()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateMalodyHoldPerfect();
            runSessionAndGeneratorParity(score, beatmap, environment);
        }

        [Test]
        public void TestMalodyHoldEarlyReleaseSessionMatchesGenerator()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateMalodyHoldEarlyRelease();
            runSessionAndGeneratorParity(score, beatmap, environment);
        }

        [Test]
        public void TestEz2AcHoldHeadSessionMatchesGenerator()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateEz2AcHoldHeadPerfect();

            var sessionEvents = ManiaReplaySession.RunHitEvents(score, beatmap, environment);
            var generatorEvents = new ManiaReplaySessionService().RunHitEventsAsync(score, beatmap).GetAwaiter().GetResult();

            Assert.That(ManiaReplayParityHelper.AreJudgementsEquivalent(generatorEvents, sessionEvents), Is.True,
                () => $"generator=[{ManiaReplayParityHelper.DescribeJudgements(generatorEvents)}] session=[{ManiaReplayParityHelper.DescribeJudgements(sessionEvents)}]");
            Assert.That(sessionEvents.Single(e => e.HitObject is HeadNote).Result, Is.EqualTo(Ez2AcJudgeModeJudgement.MapTo(Ez2AcJudge.Kool)));
        }

        [Test]
        public void TestEz2AcHoldThroughEndTicksIncreaseComboWithoutBasicStats()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateEz2AcHoldThroughEnd();
            var hold = (HoldNote)beatmap.HitObjects[0];

            Assert.That(hold.Ticks, Is.Not.Null.And.Not.Empty);

            var resultScore = ManiaReplaySession.Run(score, beatmap, environment);
            var events = resultScore.ScoreInfo.HitEvents;

            Assert.That(events.Count(e => e.HitObject is HoldNoteTick && e.Result == HitResult.SliderTailHit), Is.EqualTo(hold.Ticks!.Count));
            Assert.That(resultScore.ScoreInfo.Statistics.GetValueOrDefault(HitResult.Perfect), Is.EqualTo(1), "only head Kool should count as Perfect");
            Assert.That(resultScore.ScoreInfo.Statistics.GetValueOrDefault(HitResult.SliderTailHit), Is.EqualTo(hold.Ticks.Count));
            Assert.That(resultScore.ScoreInfo.Statistics.GetValueOrDefault(HitResult.ComboBreak), Is.EqualTo(0));
            Assert.That(resultScore.ScoreInfo.MaxCombo, Is.GreaterThanOrEqualTo(1 + hold.Ticks.Count));
        }

        /// <summary>
        /// stable classic 的单键在 <c>EndTime + HitWindow100</c> 就到点落 Miss：
        /// 晚于该边界（但仍在本档 50 窗内）的按下只能看到已被动判过的 Miss，不能再拿 50。
        /// </summary>
        [Test]
        public void TestStableClassicTapNotePastWindow100IsPassiveMiss()
        {
            var (score, beatmap, _) = LazerTapReplayFixtures.CreateSingleNoteTap(lateMs: 120);

            var stableClassicEvent = ManiaReplaySession
                                     .RunHitEvents(score, beatmap, ReplayJudgeTestConfig.Create(EzEnumJudgeMode.StableClassic, EzEnumHealthMode.Lazer))
                                     .Single(e => e.HitObject is Note);

            var lazerEvent = ManiaReplaySession
                             .RunHitEvents(score, beatmap, ReplayJudgeTestConfig.Create(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer))
                             .Single(e => e.HitObject is Note);

            Assert.That(stableClassicEvent.Result, Is.EqualTo(HitResult.Miss));
            Assert.That(lazerEvent.Result, Is.EqualTo(HitResult.Meh));
        }

        [Test]
        public void TestEz2AcHoldEarlyReleaseDoesNotComboBreak()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateEz2AcHoldEarlyReleaseNoComboBreak();
            var resultScore = ManiaReplaySession.Run(score, beatmap, environment);
            var events = resultScore.ScoreInfo.HitEvents;

            Assert.That(resultScore.ScoreInfo.Statistics.GetValueOrDefault(HitResult.ComboBreak), Is.EqualTo(0));
            Assert.That(events.Any(e => e.HitObject is HoldNoteTick && e.Result == HitResult.IgnoreMiss), Is.True);
            Assert.That(events.Single(e => e.HitObject is HeadNote).Result, Is.EqualTo(HitResult.Perfect));
        }

        [Test]
        public void TestEz2AcTimelineTotalScoreMonotonicAndScalesFromZero()
        {
            const int note_count = 20;
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateEz2AcManyNoteTap(note_count);
            var timeline = ManiaReplaySession.RunTimeline(score, beatmap, environment);

            Assert.That(timeline.QueryAtTime(0).TotalScore, Is.EqualTo(0));
            Assert.That(timeline.FinalTotalScore, Is.GreaterThan(0));

            long firstJudgementScore = timeline.QueryAtTime(1000).TotalScore;
            Assert.That(firstJudgementScore, Is.GreaterThan(0));
            Assert.That(firstJudgementScore, Is.LessThan(timeline.FinalTotalScore * 0.2));

            long previousScore = 0;

            for (int i = 0; i < note_count; i++)
            {
                double time = 1000 + i * 500;
                long scoreAtTime = timeline.QueryAtTime(time).TotalScore;
                Assert.That(scoreAtTime, Is.GreaterThanOrEqualTo(previousScore), $"TotalScore decreased at t={time}");
                previousScore = scoreAtTime;
            }

            Assert.That(timeline.QueryAtTime(1000 + (note_count - 1) * 500).TotalScore, Is.EqualTo(timeline.FinalTotalScore));
        }

        [Test]
        public void TestRunTimelineFinalTotalScoreMatchesRunTotalScore()
        {
            var (score, beatmap, environment) = JudgeModeReplayFixtures.CreateEz2AcManyNoteTap();
            long sessionTotal = ManiaReplaySession.Run(score, beatmap, environment).ScoreInfo.TotalScore;
            var timeline = ManiaReplaySession.RunTimeline(score, beatmap, environment);

            Assert.That(timeline.FinalTotalScore, Is.EqualTo(sessionTotal));
        }

        /// <summary>
        /// EZ2AC 的 16 分 LN tick 集合必须由「绑定的 JudgeMode」决定，而不是由「转换当时全局设置是不是 EZ2AC」决定：
        /// 全局为 Lazer 时按 EZ2AC 环境跑，tick 判定必须与「转换时全局就是 EZ2AC」完全一致，
        /// 否则同一份 EZ2AC 成绩在不同全局设置下会算出不同的 combo / 分数。
        /// </summary>
        [Test]
        public void TestEz2AcTicksFollowBoundJudgeModeNotConversionGlobalSetting()
        {
            // 转换前全局显式设为非 EZ2AC：旧实现下转换期不生成 tick，只有 EZ2AC 环境这一侧才能暴露差异。
            ReplayJudgeTestConfig.ApplyToGlobalConfig(ReplayJudgeTestConfig.Create(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer));

            var (scoreUnderLazer, beatmapUnderLazer, environment) = JudgeModeReplayFixtures.CreateEz2AcHoldHeadPerfect(applyGlobalConfig: false);
            var tickResultsUnderLazer = tickResults(ManiaReplaySession.RunHitEvents(scoreUnderLazer, beatmapUnderLazer, environment));

            ReplayJudgeTestConfig.ApplyToGlobalConfig(environment);

            var (scoreUnderEz2Ac, beatmapUnderEz2Ac, environment2) = JudgeModeReplayFixtures.CreateEz2AcHoldHeadPerfect(applyGlobalConfig: false);
            var tickResultsUnderEz2Ac = tickResults(ManiaReplaySession.RunHitEvents(scoreUnderEz2Ac, beatmapUnderEz2Ac, environment2));

            Assert.That(tickResultsUnderEz2Ac, Is.Not.Empty, "EZ2AC 环境本身必须产生 tick 判定");
            Assert.That(tickResultsUnderLazer, Is.EqualTo(tickResultsUnderEz2Ac));
        }

        private static List<HitResult> tickResults(IReadOnlyList<HitEvent> events)
            => events.Where(e => e.HitObject is HoldNoteTick).Select(e => e.Result).ToList();
    }
}
