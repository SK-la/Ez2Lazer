// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.EzOsuGame.Analysis
{
    /// <summary>
    /// Extensible multi-dimensional filter over unified chart metrics (independent star rating / performance).
    /// Song-select UIs combine this with ruleset-specific attribute filters.
    /// </summary>
    public sealed class EzChartMetricFilter
    {
        public double? MinStar { get; set; }

        public double? MaxStar { get; set; }

        public double? MinPerformance { get; set; }

        public double? MaxPerformance { get; set; }

        public bool IsActive =>
            MinStar != null || MaxStar != null || MinPerformance != null || MaxPerformance != null;

        public void Clear()
        {
            MinStar = null;
            MaxStar = null;
            MinPerformance = null;
            MaxPerformance = null;
        }

        public bool Matches(double? star, double? performance)
        {
            if (!IsActive)
                return true;

            if (!matchesRange(star, MinStar, MaxStar))
                return false;

            if (!matchesRange(performance, MinPerformance, MaxPerformance))
                return false;

            return true;
        }

        private static bool matchesRange(double? value, double? min, double? max)
        {
            if (min == null && max == null)
                return true;

            if (value is not double actual || !double.IsFinite(actual))
                return false;

            if (min is double lower && actual < lower)
                return false;

            if (max is double upper && actual > upper)
                return false;

            return true;
        }
    }
}
