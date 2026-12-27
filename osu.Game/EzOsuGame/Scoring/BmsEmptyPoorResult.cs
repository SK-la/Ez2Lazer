// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.EzOsuGame.Scoring
{
    /// <summary>
    /// A score event for a BMS key press that did not match a chart object.
    /// </summary>
    public sealed class BmsEmptyPoorHitObject : HitObject
    {
        public BmsEmptyPoorHitObject(double time)
        {
            StartTime = time;
            SetJudgement(new BmsEmptyPoorJudgement());
        }

        private sealed class BmsEmptyPoorJudgement : Judgement
        {
            public override HitResult MaxResult => HitResult.IgnoreHit;
        }
    }

    /// <summary>
    /// Applies an empty-key Poor without adding a chart note or accuracy opportunity.
    /// </summary>
    public static class BmsEmptyPoorResult
    {
        public static JudgementResult Create(double time, double gameplayRate)
            => Create(time, 0, gameplayRate);

        public static JudgementResult Create(double time, double timeOffset, double gameplayRate)
        {
            var hitObject = new BmsEmptyPoorHitObject(time - timeOffset);
            var result = new JudgementResult(hitObject, hitObject.Judgement)
            {
                Type = HitResult.Poor,
                IsFinal = false,
            };

            JudgementResultTimingHelper.ApplyTiming(result, timeOffset, gameplayRate);
            return result;
        }

        public static void Apply(ScoreProcessor? scoreProcessor, HealthProcessor? healthProcessor, double time, double gameplayRate)
            => Apply(scoreProcessor, healthProcessor, time, 0, gameplayRate);

        public static void Apply(ScoreProcessor? scoreProcessor, HealthProcessor? healthProcessor, double time, double timeOffset, double gameplayRate)
        {
            var result = Create(time, timeOffset, gameplayRate);
            healthProcessor?.ApplyResult(result);
            scoreProcessor?.ApplyResult(result);
        }
    }
}
