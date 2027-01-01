// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;

namespace osu.Game.EzOsuGame.Beatmaps
{
    /// <summary>
    /// A constant relative scroll-speed section. Times are already scaled to playback time.
    /// </summary>
    public readonly record struct EzScrollVelocitySegment(double StartTimeMs, double EndTimeMs, double Ratio);

    /// <summary>
    /// Builds a relative scroll-speed series from a beatmap's timing and difficulty control points.
    /// </summary>
    public static class EzScrollVelocitySeries
    {
        private const double fallback_ratio = 1;
        private const double max_mapped_ratio = 1e12;

        /// <summary>
        /// Maps a non-negative scroll-speed ratio onto a fixed [0, 1] axis so that 0, 1 and infinity land at 0, 0.5 and 1.
        /// </summary>
        public static double MapToNormalizedY(double ratio)
        {
            if (double.IsNaN(ratio) || ratio <= 0)
                return 0;

            if (double.IsPositiveInfinity(ratio) || ratio >= max_mapped_ratio)
                return 1;

            return ratio / (1 + ratio);
        }

        /// <summary>
        /// Builds step sections normalised to the beatmap's most common beat length. BPM changes and slider velocity changes both apply.
        /// </summary>
        /// <param name="beatmap">The beatmap whose timing applies.</param>
        /// <param name="durationMs">Total duration in playback time. Non-positive values fall back to the last object or timing point.</param>
        /// <param name="rate">Playback rate used to scale control point times into playback time.</param>
        public static IReadOnlyList<EzScrollVelocitySegment> Build(IBeatmap beatmap, double durationMs, double rate = 1, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var timingPoints = beatmap.ControlPointInfo.TimingPoints;

            if (timingPoints.Count == 0)
                return Array.Empty<EzScrollVelocitySegment>();

            if (!double.IsFinite(rate) || rate <= 0)
                rate = 1;

            double nativeEnd = double.IsFinite(durationMs) && durationMs > 0 ? durationMs * rate : getFallbackEnd(beatmap, timingPoints);

            if (!double.IsFinite(nativeEnd) || nativeEnd <= 0)
                return Array.Empty<EzScrollVelocitySegment>();

            double referenceBeatLength = beatmap.GetMostCommonBeatLength();

            if (!isValidBeatLength(referenceBeatLength))
                referenceBeatLength = TimingControlPoint.DEFAULT_BEAT_LENGTH;

            var difficultyPoints = beatmap.ControlPointInfo.AllControlPoints
                                                       .OfType<DifficultyControlPoint>()
                                                       .OrderBy(p => p.Time)
                                                       .ToArray();

            (double Time, double Value)[] svPoints = difficultyPoints.Length > 0
                ? difficultyPoints.Select(p => (p.Time, p.SliderVelocity)).ToArray()
                : beatmap.ControlPointInfo.EffectPoints.Select(p => (p.Time, p.ScrollSpeed)).ToArray();

            int timingIndex = 0;
            double currentBeatLength = timingPoints[0].BeatLength;
            double currentSv = 1;

            foreach (var timing in timingPoints)
            {
                if (timing.Time > 0)
                    break;

                currentBeatLength = timing.BeatLength;
                timingIndex++;
            }

            int svIndex = 0;

            foreach (var svPoint in svPoints)
            {
                if (svPoint.Time > 0)
                    break;

                currentSv = svPoint.Value;
                svIndex++;
            }

            var eventTimes = new SortedSet<double>();

            for (int i = timingIndex; i < timingPoints.Count; i++)
            {
                double time = timingPoints[i].Time;

                if (time >= nativeEnd)
                    break;

                eventTimes.Add(time);
            }

            for (int i = svIndex; i < svPoints.Length; i++)
            {
                double time = svPoints[i].Time;

                if (time >= nativeEnd)
                    break;

                eventTimes.Add(time);
            }

            var segments = new List<EzScrollVelocitySegment>();
            double currentTime = 0;
            double currentRatio = calculateRatio(currentSv, currentBeatLength, referenceBeatLength);

            foreach (double time in eventTimes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                appendSegment(segments, currentTime / rate, time / rate, currentRatio);

                while (timingIndex < timingPoints.Count && timingPoints[timingIndex].Time <= time)
                {
                    currentBeatLength = timingPoints[timingIndex].BeatLength;
                    timingIndex++;
                }

                while (svIndex < svPoints.Length && svPoints[svIndex].Time <= time)
                {
                    currentSv = svPoints[svIndex].Value;
                    svIndex++;
                }

                currentRatio = calculateRatio(currentSv, currentBeatLength, referenceBeatLength);
                currentTime = time;
            }

            appendSegment(segments, currentTime / rate, nativeEnd / rate, currentRatio);
            return segments;
        }

        private static double getFallbackEnd(IBeatmap beatmap, IReadOnlyList<TimingControlPoint> timingPoints)
        {
            double lastObjectTime = beatmap.HitObjects.Count > 0 ? beatmap.HitObjects[^1].StartTime : 0;

            if (double.IsFinite(lastObjectTime) && lastObjectTime > 0)
                return lastObjectTime;

            double lastTimingTime = timingPoints[^1].Time;
            return double.IsFinite(lastTimingTime) ? lastTimingTime : 0;
        }

        private static bool isValidBeatLength(double beatLength) => double.IsFinite(beatLength) && beatLength > 0;

        private static double sanitizeBeatLength(double beatLength, double referenceBeatLength)
            => isValidBeatLength(beatLength) ? beatLength : referenceBeatLength;

        private static double sanitizeSliderVelocity(double sliderVelocity)
            => double.IsFinite(sliderVelocity) && sliderVelocity > 0 ? sliderVelocity : 1;

        private static double calculateRatio(double sliderVelocity, double beatLength, double referenceBeatLength)
        {
            double ratio = sanitizeSliderVelocity(sliderVelocity) * (referenceBeatLength / sanitizeBeatLength(beatLength, referenceBeatLength));

            if (!double.IsFinite(ratio) || ratio < 0)
                return fallback_ratio;

            return ratio;
        }

        private static void appendSegment(List<EzScrollVelocitySegment> segments, double startTimeMs, double endTimeMs, double ratio)
        {
            if (!double.IsFinite(startTimeMs) || !double.IsFinite(endTimeMs) || endTimeMs <= startTimeMs)
                return;

            if (segments.Count > 0)
            {
                var last = segments[^1];

                if (Math.Abs(last.EndTimeMs - startTimeMs) < 1e-6 && Math.Abs(last.Ratio - ratio) < 1e-9)
                {
                    segments[^1] = last with { EndTimeMs = endTimeMs };
                    return;
                }
            }

            segments.Add(new EzScrollVelocitySegment(startTimeMs, endTimeMs, ratio));
        }
    }
}

