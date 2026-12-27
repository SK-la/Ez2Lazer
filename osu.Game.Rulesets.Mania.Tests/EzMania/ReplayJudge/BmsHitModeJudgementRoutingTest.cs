// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Mania.EzMania.Helper;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Mania.Tests.EzMania.ReplayJudge
{
    [TestFixture]
    public class BmsJudgeModeJudgementRoutingTest
    {
        [Test]
        public void TestTryRoutePostBadKPoorAppliesKPoorWhenCloserThanUnjudged()
        {
            var judgedNote = new Note { StartTime = 1000, Column = 0 };
            var laterNote = new Note { StartTime = 5000, Column = 0 };

            var laneStates = new List<LaneTargetState>
            {
                new LaneTargetState(judgedNote),
                new LaneTargetState(laterNote),
            };

            laneStates[0].Judged = true;
            laneStates[0].Result = BmsJudgeModeJudgement.MapTo(BmsJudge.Bad);
            laneStates[0].BmsRoute.CanRouteToKPoor = true;

            var helper = new JudgeModeHelper(EzEnumJudgeMode.IIDX_HD)
            {
                OverallDifficulty = 5,
                BPM = 120,
            };

            HitResult? routedResult = null;
            double routedOffset = double.NaN;

            bool routed = BmsJudgeModeJudgement.Instance.TryRoutePostBadKPoor(
                laneStates,
                new[] { laneStates[1] },
                inputTime: 1180,
                offsetPlusMania: 0,
                helper,
                (_, result, offset) =>
                {
                    routedResult = result;
                    routedOffset = offset;
                });

            Assert.That(routed, Is.True);
            Assert.That(routedResult, Is.EqualTo(BmsJudgeModeJudgement.MapTo(BmsJudge.KPoor)));
            Assert.That(routedOffset, Is.EqualTo(180));
            Assert.That(laneStates[0].BmsRoute.HasLateKPoor, Is.True);
            Assert.That(laneStates[0].BmsRoute.CanRouteToKPoor, Is.False);
        }
    }
}
