// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Resolves a health curve for Ez V2 results HUD components.
    /// </summary>
    public static class EzResultsV2HealthSeries
    {
        public static IReadOnlyList<HealthValue> Resolve(ScoreInfo score)
        {
            if (score.HealthGraph.Count > 0)
                return score.HealthGraph;

            return Simulate(score.HitEvents);
        }

        public static IReadOnlyList<HealthValue> Simulate(IReadOnlyList<HitEvent> hitEvents)
        {
            if (hitEvents.Count == 0)
                return Array.Empty<HealthValue>();

            var ordered = hitEvents.OrderBy(e => e.HitObject.GetEndTime()).ToList();
            var values = new List<HealthValue>(ordered.Count);
            double health = 1;

            foreach (var hitEvent in ordered)
            {
                var judgement = hitEvent.HitObject.CreateJudgement();
                var result = new JudgementResult(hitEvent.HitObject, judgement) { Type = hitEvent.Result };
                health = Math.Clamp(health + judgement.HealthIncreaseFor(result), 0, 1);
                values.Add(new HealthValue(hitEvent.HitObject.GetEndTime(), health));
            }

            return values;
        }

        public static IReadOnlyList<HealthValue> CreatePreview()
        {
            return
            [
                new HealthValue(0, 1),
                new HealthValue(1000, 0.92),
                new HealthValue(2000, 0.84),
                new HealthValue(3000, 0.9),
                new HealthValue(4000, 0.78),
                new HealthValue(5000, 0.86),
                new HealthValue(6000, 0.95),
            ];
        }
    }
}
