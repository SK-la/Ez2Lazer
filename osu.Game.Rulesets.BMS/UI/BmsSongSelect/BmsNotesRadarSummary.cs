// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// #417 step 6: six-axis notes radar values for the dedicated BMS song select, computed from a decoded <see cref="BMSBeatmap"/>.
    /// <para>
    /// Axes clockwise from top: NOTES, PEAK, SCRATCH, SOFLAN, CHARGE, CHORD.
    /// Display values use the IIDX-style 0.00..200.00 scale where 100.00 is the outer hexagon and values above 100 extend past it, capped at 200.00.
    /// </para>
    /// <para>
    /// Normalization follows the published IIDX 33 piecewise curve (SP vs DP breakpoints).
    /// NOTES (playable notes / s), PEAK (max note starts in any 4000 ms window) and SCRATCH (scratch notes / s) use direct chart units.
    /// SOFLAN, CHARGE and CHORD are documented BMS approximations rather than a verified copy of the IIDX internal metric:
    /// - SOFLAN: 200 * sum of speed-change and stop severities (BPM changes from TimingPoints via |log2(curr/prev)|,
    ///   ScrollEvents via |log2(|curr|/|prev|)| clamped to 4 plus +1 on sign flip or zero transition, and StopEvents via 1 + min(durationMs / 1000, 2)).
    /// - CHARGE: 100 * (holdCount + totalHoldSeconds) / durationSeconds over BMSHoldNote objects (including scratch holds, excluding non-hold scratch notes).
    /// - CHORD: 100 * sum(k - 1) / durationSeconds over simultaneous non-scratch note groups (k &gt;= 2 starts within 1.0 ms).
    /// </para>
    /// </summary>
    public sealed class BmsNotesRadarSummary
    {
        public const string DASH = "-";

        public const double OUTER_GRID_VALUE = 100.0;
        public const double MAX_DISPLAY_VALUE = 200.0;
        public const double MAX_VISUAL_RATIO = 2.0;

        private const double min_duration_seconds = 0.001;
        private const double peak_window_ms = 4000.0;
        private const double chord_tolerance_ms = 1.0;

        public readonly record struct AxisBreakpoints(double P0, double P1, double P2, double P3);

        public static readonly IReadOnlyList<string> AxisLabels = new[]
        {
            "NOTES",
            "PEAK",
            "SCRATCH",
            "SOFLAN",
            "CHARGE",
            "CHORD",
        };

        public static readonly IReadOnlyList<AxisBreakpoints> SpBreakpoints = new[]
        {
            new AxisBreakpoints(10.2, 15.3, 17.7, 20.5),
            new AxisBreakpoints(70, 108, 125, 136),
            new AxisBreakpoints(1.4, 2.6, 3.9, 6.2),
            new AxisBreakpoints(440, 1000, 2000, 3800),
            new AxisBreakpoints(160, 310, 440, 900),
            new AxisBreakpoints(500, 1010, 1200, 1450),
        };

        public static readonly IReadOnlyList<AxisBreakpoints> DpBreakpoints = new[]
        {
            new AxisBreakpoints(10.4, 15.4, 17.9, 20.0),
            new AxisBreakpoints(70, 113, 122, 170),
            new AxisBreakpoints(1.4, 2.6, 3.9, 7.0),
            new AxisBreakpoints(440, 1000, 2000, 4000),
            new AxisBreakpoints(145, 280, 400, 750),
            new AxisBreakpoints(500, 1000, 1200, 1500),
        };

        public bool HasChart { get; }

        public bool HasRadarData { get; }

        public bool IsDoublePlay { get; }

        public IReadOnlyList<double> RawMetrics { get; }

        public IReadOnlyList<double> DisplayValues { get; }

        /// <summary>
        /// Visual radius ratios in [0, 2], where 1.0 corresponds to the outer hexagon (100.00) and 2.0 is the 200.00 cap.
        /// </summary>
        public IReadOnlyList<float> VisualRatios { get; }

        public IReadOnlyList<string> AxisValues { get; }

        private BmsNotesRadarSummary(
            bool hasChart,
            bool hasRadarData,
            bool isDoublePlay,
            double[] rawMetrics,
            double[] displayValues,
            float[] visualRatios,
            string[] axisValues)
        {
            HasChart = hasChart;
            HasRadarData = hasRadarData;
            IsDoublePlay = isDoublePlay;
            RawMetrics = rawMetrics;
            DisplayValues = displayValues;
            VisualRatios = visualRatios;
            AxisValues = axisValues;
        }

        public static BmsNotesRadarSummary NoChart() => createEmpty(hasChart: false);

        public static BmsNotesRadarSummary Unavailable() => createEmpty(hasChart: true);

        public static BmsNotesRadarSummary FromChartPath(string? chartPath, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(chartPath))
                return Unavailable();

            BMSBeatmap? beatmap = BmsChartFileParser.TryParse(chartPath, cancellationToken);
            return beatmap == null ? Unavailable() : FromBeatmap(beatmap);
        }

        public static BmsNotesRadarSummary FromBeatmap(BMSBeatmap beatmap)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            double[] raw = computeRawMetrics(beatmap);
            IReadOnlyList<AxisBreakpoints> breakpoints = beatmap.IsDoublePlay ? DpBreakpoints : SpBreakpoints;

            var display = new double[AxisLabels.Count];
            var ratios = new float[AxisLabels.Count];
            var labels = new string[AxisLabels.Count];

            for (int i = 0; i < AxisLabels.Count; i++)
            {
                AxisBreakpoints bp = breakpoints[i];
                double ratio = NormalizeRatio(raw[i], bp.P0, bp.P1, bp.P2, bp.P3);
                double value = ratio * OUTER_GRID_VALUE;
                ratios[i] = (float)ratio;
                display[i] = value;
                labels[i] = value.ToString("0.00", CultureInfo.InvariantCulture);
            }

            return new BmsNotesRadarSummary(
                hasChart: true,
                hasRadarData: true,
                isDoublePlay: beatmap.IsDoublePlay,
                rawMetrics: raw,
                displayValues: display,
                visualRatios: ratios,
                axisValues: labels);
        }

        /// <summary>
        /// IIDX 33 piecewise normalization returning r in [0, 2] (display value = r * 100).
        /// </summary>
        public static double NormalizeRatio(double x, double p0, double p1, double p2, double p3)
        {
            if (double.IsNaN(x) || x <= 0)
                return 0;

            if (double.IsPositiveInfinity(x))
                return MAX_VISUAL_RATIO;

            if (x <= p0)
                return Math.Clamp(x / p0, 0, 1);

            if (x <= p1)
                return 1.0 + 0.5 * (x - p0) / (p1 - p0);

            if (x <= p2)
                return 1.5 + 0.25 * (x - p1) / (p2 - p1);

            return 1.75 + 0.25 * Math.Clamp((x - p2) / (p3 - p2), 0, 1);
        }

        public static double NormalizeDisplay(double x, double p0, double p1, double p2, double p3)
            => NormalizeRatio(x, p0, p1, p2, p3) * OUTER_GRID_VALUE;

        private static BmsNotesRadarSummary createEmpty(bool hasChart) =>
            new BmsNotesRadarSummary(
                hasChart: hasChart,
                hasRadarData: false,
                isDoublePlay: false,
                rawMetrics: new double[AxisLabels.Count],
                displayValues: new double[AxisLabels.Count],
                visualRatios: new float[AxisLabels.Count],
                axisValues: Enumerable.Repeat(DASH, AxisLabels.Count).ToArray());

        private static double[] computeRawMetrics(BMSBeatmap beatmap)
        {
            var allStarts = new List<double>();
            var nonScratchStarts = new List<double>();

            int playableCount = 0;
            int scratchCount = 0;
            int holdCount = 0;
            double totalHoldSeconds = 0;
            double firstStartMs = double.PositiveInfinity;
            double lastEndMs = double.NegativeInfinity;

            foreach (HitObject obj in beatmap.HitObjects)
            {
                if (obj is BMSHoldNote hold)
                {
                    double start = hold.StartTime;
                    double durationMs = Math.Max(0, hold.Duration);
                    double end = start + durationMs;

                    playableCount++;
                    holdCount++;
                    totalHoldSeconds += durationMs / 1000.0;

                    if (hold.IsScratch)
                        scratchCount++;
                    else
                        nonScratchStarts.Add(start);

                    allStarts.Add(start);

                    if (start < firstStartMs)
                        firstStartMs = start;
                    if (end > lastEndMs)
                        lastEndMs = end;
                }
                else if (obj is BMSNote note && note is not BMSHoldNoteHead && note is not BMSHoldNoteTail)
                {
                    double start = note.StartTime;

                    playableCount++;

                    if (note.IsScratch)
                        scratchCount++;
                    else
                        nonScratchStarts.Add(start);

                    allStarts.Add(start);

                    if (start < firstStartMs)
                        firstStartMs = start;
                    if (start > lastEndMs)
                        lastEndMs = start;
                }
            }

            if (playableCount == 0)
                return new double[AxisLabels.Count];

            double durationSeconds = Math.Max((lastEndMs - firstStartMs) / 1000.0, min_duration_seconds);

            double notes = playableCount / durationSeconds;
            double peak = computePeak(allStarts);
            double scratch = scratchCount / durationSeconds;
            double soflan = computeSoflanApproximation(beatmap);
            double charge = 100.0 * (holdCount + totalHoldSeconds) / durationSeconds;
            double chord = computeChordApproximation(nonScratchStarts, durationSeconds);

            return new[]
            {
                notes,
                peak,
                scratch,
                soflan,
                charge,
                chord,
            };
        }

        private static double computePeak(List<double> sortedStarts)
        {
            sortedStarts.Sort();

            int left = 0;
            int maxInWindow = 0;

            for (int right = 0; right < sortedStarts.Count; right++)
            {
                while (sortedStarts[right] - sortedStarts[left] > peak_window_ms)
                    left++;

                int count = right - left + 1;

                if (count > maxInWindow)
                    maxInWindow = count;
            }

            return maxInWindow;
        }

        /// <summary>
        /// Documented BMS approximation for SOFLAN (not a verified copy of the IIDX internal metric):
        /// sums relative BPM shift severities from TimingPoints, SCROLL shift severities from ScrollEvents,
        /// and STOP severities from StopEvents, scaled by 200 onto the SP/DP breakpoint range.
        /// </summary>
        private static double computeSoflanApproximation(BMSBeatmap beatmap)
        {
            double severity = 0;

            double previousBpm = double.NaN;

            foreach (TimingControlPoint tp in beatmap.ControlPointInfo.TimingPoints.OrderBy(p => p.Time))
            {
                if (tp.BPM <= 0)
                    continue;

                if (!double.IsNaN(previousBpm) && Math.Abs(tp.BPM - previousBpm) > 1e-6)
                    severity += Math.Abs(Math.Log2(tp.BPM / previousBpm));

                previousBpm = tp.BPM;
            }

            double previousScroll = 1.0;

            foreach (BmsScrollEvent ev in beatmap.ScrollEvents.OrderBy(e => e.Time))
            {
                if (Math.Abs(ev.Value - previousScroll) <= 1e-6)
                    continue;

                if (Math.Abs(ev.Value) > 1e-6 && Math.Abs(previousScroll) > 1e-6)
                {
                    double magnitudeShift = Math.Min(Math.Abs(Math.Log2(Math.Abs(ev.Value) / Math.Abs(previousScroll))), 4.0);
                    double signFlip = (ev.Value < 0) != (previousScroll < 0) ? 1.0 : 0.0;
                    severity += magnitudeShift + signFlip;
                }
                else
                {
                    severity += 1.0;
                }

                previousScroll = ev.Value;
            }

            foreach (BmsStopEvent ev in beatmap.StopEvents)
            {
                if (ev.DurationMs > 0)
                    severity += 1.0 + Math.Min(ev.DurationMs / 1000.0, 2.0);
            }

            return severity * 200.0;
        }

        /// <summary>
        /// Documented BMS approximation for CHORD (not a verified copy of the IIDX internal metric):
        /// groups simultaneous non-scratch note starts within 1.0 ms; each chord of k &gt;= 2 keys contributes (k - 1),
        /// normalized per second and scaled by 100 onto the SP/DP breakpoint range.
        /// </summary>
        private static double computeChordApproximation(List<double> nonScratchStarts, double durationSeconds)
        {
            if (nonScratchStarts.Count < 2)
                return 0;

            nonScratchStarts.Sort();

            int extraSimultaneousKeys = 0;
            int index = 0;

            while (index < nonScratchStarts.Count)
            {
                double anchor = nonScratchStarts[index];
                int groupEnd = index + 1;

                while (groupEnd < nonScratchStarts.Count && nonScratchStarts[groupEnd] - anchor <= chord_tolerance_ms)
                    groupEnd++;

                int groupSize = groupEnd - index;

                if (groupSize >= 2)
                    extraSimultaneousKeys += groupSize - 1;

                index = groupEnd;
            }

            return 100.0 * extraSimultaneousKeys / durationSeconds;
        }
    }
}
