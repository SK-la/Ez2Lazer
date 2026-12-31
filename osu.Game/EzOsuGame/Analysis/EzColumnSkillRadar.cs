// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.SSR;
using osu.Game.EzOsuGame.Skills.SSR.SR4Pattern;

namespace osu.Game.EzOsuGame.Analysis
{
    /// <summary>
    /// Builds the unified Sunny skill radar for any column-layout playable chart.
    /// </summary>
    public static class EzColumnSkillRadar
    {
        public readonly record struct Result(EzRadarChartData<string> Radar, double SunnySR);

        public static Result? TryFromPlayable(IBeatmap playable, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(playable);

            int keyCount = EzHoldMetrics.ResolveKeyCount(playable);

            if (!EzSSREngine.IsPatternSupported(keyCount) || playable.HitObjects.Count == 0)
                return null;

            var chart = EzCSIEngine.FromPlayable(playable, cancellationToken);
            var combined = EzSSREngine.CalculateSRWithPatternSnapshot(
                chart,
                keyCount,
                playable.Difficulty.OverallDifficulty);

            if (!double.IsFinite(combined.Sr) || combined.Sr < 0)
                return null;

            return new Result(EzManiaSR4PatternRadarBuilder.Create(combined.PatternSnapshot), combined.Sr);
        }
    }
}
