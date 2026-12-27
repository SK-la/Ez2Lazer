// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania.EzMania.Helper;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Objects.EzCurrentHitObject;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Rulesets.Mania.Tests.EzMania.ReplayJudge
{
    [TestFixture]
    public class ManiaJudgementFacadeTest
    {
        [Test]
        public void TestRegisteredModeAppliesThroughFacade()
        {
            var round = ManiaJudgementRound.Create(new GameplayEnvironment
            {
                JudgeMode = EzEnumJudgeMode.Malody_E,
                HealthMode = EzEnumHealthMode.Lazer,
            });
            var windows = new ManiaHitWindows(EzEnumJudgeMode.Malody_E);
            windows.SetDifficulty(5);

            var resolution = ManiaJudgementFacade.EvaluateNote(round, new ManiaJudgementNoteRequest
            {
                HitWindows = windows,
                TimeOffset = 0,
                UserTriggered = true,
            });

            Assert.That(resolution.Kind, Is.EqualTo(ManiaJudgementResolutionKind.ApplyFinal));
            Assert.That(resolution.Result, Is.EqualTo(HitResult.Perfect));
        }

        [Test]
        public void TestBmsKPoorIsDispatchedThroughFacade()
        {
            var round = createBmsRound();
            var windows = createBmsWindows();
            windows.PoorEnabled = true;
            var routeState = new BmsJudgeModeJudgement.BmsRouteState();

            var resolution = ManiaJudgementFacade.EvaluateNote(round, new ManiaJudgementNoteRequest
            {
                HitWindows = windows,
                TimeOffset = -windows.WindowFor(HitResult.Poor, true),
                UserTriggered = true,
                BmsState = routeState,
            });

            Assert.That(resolution.Kind, Is.EqualTo(ManiaJudgementResolutionKind.DispatchExtra));
            Assert.That(resolution.Result, Is.EqualTo(HitResult.Poor));
        }

        [Test]
        public void TestBmsAutoMissUsesSameFacade()
        {
            var round = createBmsRound();
            var windows = createBmsWindows();
            var routeState = new BmsJudgeModeJudgement.BmsRouteState();

            var resolution = ManiaJudgementFacade.EvaluateNote(round, new ManiaJudgementNoteRequest
            {
                HitWindows = windows,
                TimeOffset = windows.WindowFor(HitResult.Meh, false) + 1,
                UserTriggered = false,
                BmsState = routeState,
            });

            Assert.That(resolution.Kind, Is.EqualTo(ManiaJudgementResolutionKind.ApplyFinal));
            Assert.That(resolution.Result, Is.EqualTo(HitResult.Miss));
        }

        [Test]
        public void TestBmsHoldTailUsesSameFacade()
        {
            var round = createBmsRound();
            var windows = createBmsWindows();
            var routeState = new BmsJudgeModeJudgement.BmsRouteState();

            var resolution = ManiaJudgementFacade.EvaluateHoldTail(round, new ManiaJudgementTailRequest
            {
                HitWindows = windows,
                TimeOffset = 0,
                RawOffset = 0,
                UserTriggered = true,
                HeadHit = true,
                WasHolding = true,
                BmsState = routeState,
            });

            Assert.That(resolution.Kind, Is.EqualTo(ManiaJudgementResolutionKind.ApplyFinal));
            Assert.That(resolution.Result, Is.EqualTo(HitResult.Perfect));
        }

        [Test]
        public void TestPostBadKPoorRoutesThroughSharedFacade()
        {
            var round = createBmsRound();
            Assert.That(round.PoorEnabled, Is.True);
            var windows = createBmsWindows();
            var target = new Note { StartTime = 1000, HitWindows = windows };
            var routeState = new BmsJudgeModeJudgement.BmsRouteState { CanRouteToKPoor = true };
            var helper = new JudgeModeHelper(round.Environment.JudgeMode)
            {
                OverallDifficulty = 5,
                BPM = 180,
            };
            double baseMissLate = helper.WindowFor(HitResult.Miss, false);
            double expandedMissEarly = helper.WindowFor(HitResult.Miss, true);
            double expandedMissLate = baseMissLate;
            BmsJudgeModeJudgement.ExpandMissCollectionWindows(helper, 1, ref expandedMissEarly, ref expandedMissLate);
            Assert.That(expandedMissLate, Is.GreaterThan(baseMissLate));
            double inputTime = target.StartTime + baseMissLate + 1;
            double routedOffset = double.NaN;

            bool routed = ManiaJudgementFacade.TryRoutePostBadKPoor(
                round,
                new[] { new ManiaJudgementLaneTarget(target, true, routeState) },
                inputTime,
                5,
                180,
                (_, offset) => routedOffset = offset);

            Assert.That(routed, Is.True);
            Assert.That(routeState.CanRouteToKPoor, Is.False);
            Assert.That(routeState.HasLateKPoor, Is.True);
            Assert.That(routedOffset, Is.EqualTo(inputTime - target.StartTime).Within(1e-10));
        }

        private static ManiaJudgementRound createBmsRound()
        {
            var beatmap = new TestBeatmap(new RulesetInfo("bms", "BMS", string.Empty, -1), withHitObjects: false);

            return ManiaJudgementRound.Create(new GameplayEnvironment
            {
                JudgeMode = EzEnumJudgeMode.IIDX_HD,
                HealthMode = EzEnumHealthMode.Lazer,
                BmsPoorHitResultEnable = true,
            }, beatmap);
        }

        private static ManiaHitWindows createBmsWindows()
        {
            var windows = new ManiaHitWindows(EzEnumJudgeMode.IIDX_HD);
            windows.SetDifficulty(5);
            return windows;
        }
    }
}
