// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.EzOsuGame.Analysis
{
    /// <summary>
    /// Extensible multi-dimensional filter over unified chart metrics
    /// (independent star rating, performance, BPM, note count, and length).
    /// Song-select UIs combine this with ruleset-specific attribute filters.
    /// </summary>
    public sealed class EzChartMetricFilter
    {
        /// <summary>Minimum independent star rating (inclusive).</summary>
        public double? MinStar { get; set; }

        /// <summary>Maximum independent star rating (inclusive).</summary>
        public double? MaxStar { get; set; }

        /// <summary>Minimum baseline performance value (inclusive).</summary>
        public double? MinPerformance { get; set; }

        /// <summary>Maximum baseline performance value (inclusive).</summary>
        public double? MaxPerformance { get; set; }

        /// <summary>Minimum chart BPM (inclusive).</summary>
        public double? MinBpm { get; set; }

        /// <summary>Maximum chart BPM (inclusive).</summary>
        public double? MaxBpm { get; set; }

        /// <summary>Minimum total note count (inclusive).</summary>
        public int? MinNoteCount { get; set; }

        /// <summary>Maximum total note count (inclusive).</summary>
        public int? MaxNoteCount { get; set; }

        /// <summary>Minimum chart length in milliseconds (inclusive).</summary>
        public double? MinLengthMs { get; set; }

        /// <summary>Maximum chart length in milliseconds (inclusive).</summary>
        public double? MaxLengthMs { get; set; }

        /// <summary>Whether any metric range bound is currently active.</summary>
        public bool IsActive =>
            MinStar != null || MaxStar != null
            || MinPerformance != null || MaxPerformance != null
            || MinBpm != null || MaxBpm != null
            || MinNoteCount != null || MaxNoteCount != null
            || MinLengthMs != null || MaxLengthMs != null;

        /// <summary>Resets all metric bounds.</summary>
        public void Clear()
        {
            MinStar = null;
            MaxStar = null;
            MinPerformance = null;
            MaxPerformance = null;
            MinBpm = null;
            MaxBpm = null;
            MinNoteCount = null;
            MaxNoteCount = null;
            MinLengthMs = null;
            MaxLengthMs = null;
        }

        /// <summary>Returns a shallow copy of this filter.</summary>
        public EzChartMetricFilter Clone() => new EzChartMetricFilter
        {
            MinStar = MinStar,
            MaxStar = MaxStar,
            MinPerformance = MinPerformance,
            MaxPerformance = MaxPerformance,
            MinBpm = MinBpm,
            MaxBpm = MaxBpm,
            MinNoteCount = MinNoteCount,
            MaxNoteCount = MaxNoteCount,
            MinLengthMs = MinLengthMs,
            MaxLengthMs = MaxLengthMs,
        };

        /// <summary>Evaluates star and performance bounds against the given chart values.</summary>
        public bool Matches(double? star, double? performance)
            => matchesRange(star, MinStar, MaxStar) && matchesRange(performance, MinPerformance, MaxPerformance);

        /// <summary>Evaluates all active metric bounds against the given chart values.</summary>
        public bool Matches(double? star, double? performance, double? bpm, int? noteCount, double? lengthMs = null)
        {
            if (!IsActive)
                return true;

            if (!matchesRange(star, MinStar, MaxStar))
                return false;

            if (!matchesRange(performance, MinPerformance, MaxPerformance))
                return false;

            if (!matchesRange(bpm, MinBpm, MaxBpm))
                return false;

            if (!matchesIntRange(noteCount, MinNoteCount, MaxNoteCount))
                return false;

            if (!matchesRange(lengthMs, MinLengthMs, MaxLengthMs))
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

        private static bool matchesIntRange(int? value, int? min, int? max)
        {
            if (min == null && max == null)
                return true;

            if (value is not int actual)
                return false;

            if (min is int lower && actual < lower)
                return false;

            if (max is int upper && actual > upper)
                return false;

            return true;
        }
    }
}
