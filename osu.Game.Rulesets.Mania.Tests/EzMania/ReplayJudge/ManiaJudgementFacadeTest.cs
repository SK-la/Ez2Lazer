// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.Objects.EzCurrentHitObject;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Scoring;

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

        private static ManiaJudgementRound createBmsRound()
            => ManiaJudgementRound.Create(new GameplayEnvironment
            {
                JudgeMode = EzEnumJudgeMode.IIDX_HD,
                HealthMode = EzEnumHealthMode.IIDX_HD,
                BmsPoorHitResultEnable = true,
            });

        private static ManiaHitWindows createBmsWindows()
        {
            var windows = new ManiaHitWindows(EzEnumJudgeMode.IIDX_HD);
            windows.SetDifficulty(5);
            return windows;
        }
    }
}
