// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Rebuilds a health curve with the ruleset's real health processor.
    /// </summary>
    public static class EzResultsHealthSimulator
    {
        public static IReadOnlyList<HealthValue> Simulate(ScoreInfo score, IBeatmap beatmap, IReadOnlyList<HitEvent> hitEvents, EzEnumHealthMode healthMode)
        {
            if (hitEvents.Count == 0)
                return [];

            var ruleset = score.Ruleset.CreateInstance();
            double drainStartTime = beatmap.HitObjects.Count > 0 ? beatmap.HitObjects[0].StartTime : 0;
            var processor = ruleset.CreateHealthProcessor(drainStartTime);
            processor.ApplyHealthMode(healthMode);
            processor.ApplyBeatmap(beatmap);

            var ordered = hitEvents
                          .Where(e => e.Result.IsBasic() || e.Result == HitResult.Poor)
                          .OrderBy(e => e.HitObject.GetEndTime())
                          .ToList();

            var values = new List<HealthValue>(ordered.Count);

            foreach (var hitEvent in ordered)
            {
                var result = new JudgementResult(hitEvent.HitObject, hitEvent.HitObject.CreateJudgement())
                {
                    Type = hitEvent.Result,
                };

                processor.ApplyResult(result);
                values.Add(new HealthValue(hitEvent.HitObject.GetEndTime(), processor.Health.Value));
            }

            return values;
        }
    }
}
