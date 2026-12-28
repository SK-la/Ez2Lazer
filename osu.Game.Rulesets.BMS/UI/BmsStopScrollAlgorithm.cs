// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.UI.Scrolling;
using osu.Game.Rulesets.UI.Scrolling.Algorithms;
using osu.Game.Rulesets.Timing;

namespace osu.Game.Rulesets.BMS.UI
{
    /// <summary>
    /// Sequential scrolling that fully freezes during BMS <c>#STOP</c> intervals.
    /// </summary>
    /// <remarks>
    /// lr2oraja <c>LaneRenderer</c> keeps a note at the position it had when the stop began for the whole
    /// stop duration (<c>prevtl.getMicroTime() + prevtl.getMicroStop() &gt; microtime</c> adds the full section
    /// distance). <see cref="osu.Game.Beatmaps.ControlPoints.EffectControlPoint.ScrollSpeed"/> cannot express
    /// that, because it is clamped to a minimum of 0.01. This algorithm integrates the same multiplier control
    /// points as <see cref="SequentialScrollAlgorithm"/> and uses a multiplier of 0 while a stop is active.
    /// </remarks>
    internal sealed class BmsStopScrollAlgorithm : IScrollAlgorithm
    {
        private readonly IReadOnlyList<MultiplierControlPoint> controlPoints;
        private readonly List<(double Start, double End)> stops;
        private readonly List<Segment> segments = new List<Segment>();

        public BmsStopScrollAlgorithm(IReadOnlyList<MultiplierControlPoint> controlPoints, IReadOnlyList<BmsStopEvent> stopEvents)
        {
            this.controlPoints = controlPoints;
            stops = mergeStops(stopEvents);
        }

        public double GetDisplayStartTime(double originTime, float offset, double timeRange, float scrollLength)
            => TimeAt(-(scrollLength + offset), originTime, timeRange, scrollLength);

        public float GetLength(double startTime, double endTime, double timeRange, float scrollLength)
            => (float)((relativePositionAt(endTime, timeRange) - relativePositionAt(startTime, timeRange)) * scrollLength);

        public float PositionAt(double time, double currentTime, double timeRange, float scrollLength, double? originTime = null)
            => (float)((relativePositionAt(time, timeRange) - relativePositionAt(currentTime, timeRange)) * scrollLength);

        public double TimeAt(float position, double currentTime, double timeRange, float scrollLength)
        {
            ensureSegments(timeRange);

            if (segments.Count == 0)
                return position * timeRange;

            double target = relativePositionAt(currentTime, timeRange) + position / scrollLength;

            // Stop segments are flat, so any time inside them maps to the same position; the segment start is returned.
            int index = 0;

            for (int i = 0; i < segments.Count; i++)
            {
                Segment s = segments[i];
                double endPosition = i + 1 < segments.Count ? segments[i + 1].Position : (s.Multiplier >= 0 ? double.PositiveInfinity : double.NegativeInfinity);

                bool contains = s.Multiplier >= 0
                    ? target >= s.Position && target < endPosition
                    : target <= s.Position && target > endPosition;

                if (s.Multiplier == 0)
                    contains = target == s.Position;

                if (contains)
                {
                    index = i;
                    break;
                }
            }

            Segment segment = segments[index];

            // Before the first segment (for example a lead-in while a #STOP starts at time 0), extrapolate with
            // the base control-point multiplier, matching SequentialScrollAlgorithm, instead of segment 0.
            if (index == 0 && isBefore(target, segment.Position, baseMultiplier))
                return extrapolateBeforeFirstSegment(target, segment, timeRange);

            if (segment.Multiplier == 0)
                return segment.Time;

            return segment.Time + (target - segment.Position) * timeRange / segment.Multiplier;
        }

        public void Reset() => segments.Clear();

        private double relativePositionAt(double time, double timeRange)
        {
            ensureSegments(timeRange);

            if (segments.Count == 0)
                return time / timeRange;

            int index = 0;

            for (int i = 0; i < segments.Count; i++)
            {
                if (segments[i].Time <= time)
                    index = i;
                else
                    break;
            }

            Segment segment = segments[index];

            // Times before the first segment are not inside a stop (stops are clamped to start at 0 or later,
            // and every stop boundary is a segment), so use the base control-point multiplier.
            if (time < segment.Time)
                return segment.Position + (time - segment.Time) / timeRange * baseMultiplier;

            return segment.Position + (time - segment.Time) / timeRange * segment.Multiplier;
        }

        /// <summary>
        /// Multiplier in effect before the first segment, which is the earliest control point.
        /// </summary>
        private double baseMultiplier => controlPoints[0].Multiplier;

        private static bool isBefore(double target, double position, double multiplier)
            => multiplier < 0 ? target > position : target < position;

        private double extrapolateBeforeFirstSegment(double target, Segment first, double timeRange)
        {
            double multiplier = baseMultiplier;

            if (multiplier == 0)
                return first.Time;

            return first.Time + (target - first.Position) * timeRange / multiplier;
        }

        private void ensureSegments(double timeRange)
        {
            if (segments.Count > 0 || controlPoints.Count == 0)
                return;

            var times = new SortedSet<double>();

            foreach (MultiplierControlPoint point in controlPoints)
                times.Add(point.Time);

            foreach ((double start, double end) in stops)
            {
                times.Add(start);
                times.Add(end);
            }

            double position = 0;
            double? previousTime = null;
            double previousMultiplier = 0;

            foreach (double t in times)
            {
                if (previousTime != null)
                    position += (t - previousTime.Value) / timeRange * previousMultiplier;

                previousMultiplier = multiplierAt(t);
                segments.Add(new Segment(t, position, previousMultiplier));
                previousTime = t;
            }
        }

        private double multiplierAt(double time)
        {
            MultiplierControlPoint active = controlPoints[0];

            foreach (MultiplierControlPoint point in controlPoints)
            {
                if (point.Time <= time)
                    active = point;
                else
                    break;
            }

            foreach ((double start, double end) in stops)
            {
                if (time >= start && time < end)
                    return 0;
            }

            return active.Multiplier;
        }

        private static List<(double Start, double End)> mergeStops(IReadOnlyList<BmsStopEvent> stopEvents)
        {
            var ordered = new List<(double Start, double End)>();

            foreach (BmsStopEvent stop in stopEvents)
            {
                if (stop.DurationMs <= 0)
                    continue;

                double start = Math.Max(0, stop.Time);
                ordered.Add((start, start + stop.DurationMs));
            }

            ordered.Sort((a, b) => a.Start.CompareTo(b.Start));

            var merged = new List<(double Start, double End)>();

            foreach (var stop in ordered)
            {
                if (merged.Count > 0 && stop.Start <= merged[^1].End)
                    merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, stop.End));
                else
                    merged.Add(stop);
            }

            return merged;
        }

        private readonly record struct Segment(double Time, double Position, double Multiplier);
    }

    /// <summary>
    /// Installs <see cref="BmsStopScrollAlgorithm"/> on a scrolling drawable ruleset when the chart has stops.
    /// </summary>
    internal static class BmsStopScrollInstaller
    {
        public static void Ensure(IScrollingInfo scrollingInfo, IReadOnlyList<MultiplierControlPoint> controlPoints, IReadOnlyList<BmsStopEvent>? stops)
        {
            if (stops == null || stops.Count == 0)
                return;

            if (scrollingInfo.Algorithm.Value is BmsStopScrollAlgorithm)
                return;

            if (scrollingInfo.Algorithm is Bindable<IScrollAlgorithm> bindable)
                bindable.Value = new BmsStopScrollAlgorithm(controlPoints, stops);
        }
    }
}
