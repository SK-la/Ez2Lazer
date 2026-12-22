// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Builds a running accuracy curve from hit events using the active ruleset and JudgeMode weights.
    /// </summary>
    public static class EzResultsAccuracySeries
    {
        public static IReadOnlyList<AccuracyValue> Compute(IReadOnlyList<HitEvent> hitEvents, ScoreInfo score, EzEnumJudgeMode? judgeMode)
        {
            if (hitEvents.Count == 0)
                return Array.Empty<AccuracyValue>();

            ScoreProcessor processor;

            try
            {
                processor = score.Ruleset.CreateInstance().CreateScoreProcessor();
                processor.ApplyJudgeModeOverride(ResolveJudgeMode(score, judgeMode));
            }
            catch
            {
                return Array.Empty<AccuracyValue>();
            }

            var ordered = hitEvents
                          .Where(e => e.HitObject != null && double.IsFinite(e.HitObject.GetEndTime()))
                          .OrderBy(e => e.HitObject.GetEndTime())
                          .ToList();

            if (ordered.Count == 0)
                return Array.Empty<AccuracyValue>();

            var values = new List<AccuracyValue>(ordered.Count);
            double currentBaseScore = 0;
            double currentMaximumBaseScore = 0;

            foreach (var hitEvent in ordered)
            {
                HitResult maxResult = hitEvent.HitObject.Judgement.MaxResult;

                if (maxResult.AffectsAccuracy())
                    currentMaximumBaseScore += processor.GetBaseScoreForResult(maxResult);

                if (hitEvent.Result.AffectsAccuracy())
                    currentBaseScore += processor.GetBaseScoreForResult(hitEvent.Result);

                if (currentMaximumBaseScore <= 0 && !hitEvent.Result.AffectsAccuracy() && !maxResult.AffectsAccuracy())
                    continue;

                double accuracy = currentMaximumBaseScore > 0 ? currentBaseScore / currentMaximumBaseScore : 1;
                values.Add(new AccuracyValue(hitEvent.HitObject.GetEndTime(), Math.Clamp(accuracy, 0, 1)));
            }

            return values;
        }

        public static IReadOnlyList<AccuracyValue> CreatePreview()
        {
            return
            [
                new AccuracyValue(0, 1),
                new AccuracyValue(1000, 0.96),
                new AccuracyValue(2000, 0.91),
                new AccuracyValue(3000, 0.94),
                new AccuracyValue(4000, 0.88),
                new AccuracyValue(5000, 0.93),
                new AccuracyValue(6000, 0.97),
            ];
        }

        public static IReadOnlyList<AccuracyValue> Sanitise(IReadOnlyList<AccuracyValue> source)
        {
            if (source.Count == 0)
                return Array.Empty<AccuracyValue>();

            var cleaned = new List<AccuracyValue>(source.Count);

            foreach (var point in source)
            {
                if (!double.IsFinite(point.Time) || !double.IsFinite(point.Accuracy))
                    continue;

                cleaned.Add(new AccuracyValue(point.Time, Math.Clamp(point.Accuracy, 0, 1)));
            }

            return cleaned;
        }

        public static EzEnumJudgeMode? ResolveJudgeMode(ScoreInfo score, EzEnumJudgeMode? snapshotMode)
        {
            if (snapshotMode != null)
                return snapshotMode;

            if (score.TryGetManiaGameplayModes(out int maniaMode, out _))
                return (EzEnumJudgeMode)maniaMode;

            if (score.TryGetStdGameplayMode(out int stdMode))
                return (EzEnumJudgeMode)stdMode;

            return null;
        }
    }

    /// <summary>
    /// A point-in-time running accuracy sample for Ez V2 results graphs.
    /// </summary>
    public readonly struct AccuracyValue
    {
        public double Time { get; }

        public double Accuracy { get; }

        public AccuracyValue(double time, double accuracy)
        {
            Time = time;
            Accuracy = accuracy;
        }
    }
}
