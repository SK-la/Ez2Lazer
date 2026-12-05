// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Ez2LazerSkillAnalyzer;
using osu.Game.EzOsuGame.Skills.Mina;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.SSR;

namespace osu.Game.EzOsuGame.Skills
{
    /// <summary>
    /// Host adapter over <see cref="SkillAnalyzer"/>. Stores, player history, and UI stay outside this type.
    /// </summary>
    internal static class EzNativeSkillAnalysis
    {
        internal readonly record struct SrBreakdown(
            double StarRating,
            double Bracket,
            double Jack,
            double Burst,
            double LongNoteUsage,
            double LongNoteRelease,
            double Anchor);

        /// <summary>
        /// Sunny SR and the six persisted component stars. Note times are scaled by <paramref name="clockRate"/>
        /// before the native call, which has no clock-rate argument of its own.
        /// </summary>
        public static SrBreakdown SunnySr(EzManiaChartInput chart, int keyCount, double overallDifficulty, double clockRate, EzSSRTuning tuning)
        {
            ArgumentNullException.ThrowIfNull(chart);

            double[]? cross = CrossMatrixProvider.GetMatrix(keyCount);

            if (cross == null)
                throw new NotSupportedException($"Key mode {keyCount}k is not supported by the SR algorithm.");

            if (chart.Notes.Count == 0)
                return default;

            double scale = double.IsFinite(clockRate) && clockRate > 0 ? clockRate : 1;
            var notes = new SrNote[chart.Notes.Count];

            for (int i = 0; i < notes.Length; i++)
            {
                EzManiaNote note = chart.Notes[i];
                int column = Math.Clamp(note.Column, 0, keyCount - 1);
                int head = (int)Math.Round(note.TimeMs / scale);
                int tail = note.IsHold ? (int)Math.Round(note.EndTimeMs / scale) : -1;

                if (tail <= head)
                    tail = -1;

                notes[i] = new SrNote(column, head, tail);
            }

            SrResult result;

            try
            {
                result = SkillAnalyzer.SR(notes, keyCount, overallDifficulty, new SrConfig(tuning.RescaleThreshold, tuning.LnMultiplier), cross);
            }
            catch (Exception e) when (isNativeFailure(e))
            {
                return new SrBreakdown(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);
            }

            return new SrBreakdown(
                result.StarRating,
                component(result, 0),
                component(result, 1),
                component(result, 2),
                component(result, 3),
                component(result, 4),
                component(result, 5));
        }

        /// <summary>
        /// CSI metrics and pattern scores from the native analyzer. LeoBlack, motion, and jack demand stay in the host.
        /// </summary>
        public static void ReadCsi(
            EzManiaChartInput chart,
            double rate,
            CancellationToken cancellationToken,
            out EzChartFeatureExtraction features,
            out EzPatternAnalysis patterns)
        {
            ArgumentNullException.ThrowIfNull(chart);
            cancellationToken.ThrowIfCancellationRequested();

            if (chart.KeyCount < 1)
            {
                features = emptyFeatures(chart);
                patterns = emptyPatterns(chart.KeyCount, features.Metrics);
                return;
            }

            double bpm = resolveBpm(chart);
            byte[] beatmap = encodeChart(chart, bpm);
            CsiAnalysis analysis = SkillAnalyzer.Csi(beatmap, bpm, double.IsFinite(rate) && rate > 0 ? rate : 1);
            EzChartFeatureMetrics metrics = mapMetrics(analysis);

            features = new EzChartFeatureExtraction
            {
                Notes = chart.Notes,
                DurationMs = analysis.DurationMs,
                Metrics = metrics,
                Warnings = (analysis.WarningFlags & 1) != 0 ? new[] { "too little source-note data" } : Array.Empty<string>(),
            };
            patterns = mapPatterns(analysis, metrics);
        }

        /// <summary>
        /// Chart-baseline Mina axes. Rows are re-encoded as a mania chart because the package reads `.osu` bytes.
        /// </summary>
        public static EzMinaSkillAxisData MinaChart(ReadOnlySpan<EzCalcNote> notes, int keyCount, float rate)
        {
            byte[] beatmap = encodeRows(notes, keyCount);
            MinaAxes axes = SkillAnalyzer.MinaAxes(beatmap, rate);
            return new EzMinaSkillAxisData(axes.Overall, axes.Stream, axes.Jumpstream, axes.Handstream, axes.Stamina, axes.Jack, axes.Chordjack, axes.Technical);
        }

        private static bool isNativeFailure(Exception e)
        {
            for (Exception? current = e; current != null; current = current.InnerException)
            {
                if (current is AnalyzerException or DllNotFoundException or BadImageFormatException or PlatformNotSupportedException or TypeInitializationException or EntryPointNotFoundException)
                    return true;
            }

            return false;
        }

        private static double component(SrResult result, int index)
            => index < result.Components.Length ? result.Components[index] : 0;

        private static double resolveBpm(EzManiaChartInput chart)
        {
            if (double.IsFinite(chart.Bpm) && chart.Bpm > 0)
                return chart.Bpm;

            for (int i = 0; i < chart.TimingPoints.Count; i++)
            {
                double beatLength = chart.TimingPoints[i].BeatLengthMs;

                if (beatLength > 0)
                    return 60000.0 / beatLength;
            }

            // The native call rejects a non-positive BPM. Charts with no timing then use a 1 BPM grid.
            return 1;
        }

        private static EzChartFeatureExtraction emptyFeatures(EzManiaChartInput chart)
            => new EzChartFeatureExtraction
            {
                Notes = chart.Notes,
                Metrics = new EzChartFeatureMetrics { KeyCount = Math.Max(chart.KeyCount, 0) },
            };

        private static EzPatternAnalysis emptyPatterns(int keyCount, EzChartFeatureMetrics metrics)
            => new EzPatternAnalysis
            {
                KeyCount = keyCount,
                Metrics = metrics,
            };

        private static EzChartFeatureMetrics mapMetrics(CsiAnalysis analysis)
        {
            double[] values = analysis.Metrics;

            double at(CsiMetricIndex index) => values[(int)index];

            return new EzChartFeatureMetrics
            {
                KeyCount = (int)at(CsiMetricIndex.KeyCount),
                NoteCount = (int)at(CsiMetricIndex.NoteCount),
                DurationMs = at(CsiMetricIndex.DurationMs),
                HoldRatio = at(CsiMetricIndex.HoldRatio),
                ChordRatio = at(CsiMetricIndex.ChordRatio),
                TwoNoteChordRatio = at(CsiMetricIndex.TwoNoteChordRatio),
                PeakNps1s = at(CsiMetricIndex.PeakNps1S),
                PeakNps5s = at(CsiMetricIndex.PeakNps5S),
                Nps5sP50 = at(CsiMetricIndex.Nps5SP50),
                Nps5sP90 = at(CsiMetricIndex.Nps5SP90),
                Nps5sP95 = at(CsiMetricIndex.Nps5SP95),
                SustainedNps10s = at(CsiMetricIndex.SustainedNps10S),
                SustainedNps30s = at(CsiMetricIndex.SustainedNps30S),
                SustainedNps60s = at(CsiMetricIndex.SustainedNps60S),
                ActiveNps = at(CsiMetricIndex.ActiveNps),
                LongGapRatio = at(CsiMetricIndex.LongGapRatio),
                LongGapCount = (int)at(CsiMetricIndex.LongGapCount),
                JackPressure = at(CsiMetricIndex.JackPressure),
                StreamPressure = at(CsiMetricIndex.StreamPressure),
                JumpstreamPressure = at(CsiMetricIndex.JumpstreamPressure),
                ChordjackPressure = at(CsiMetricIndex.ChordjackPressure),
                ChordColumnOverlapRatio = at(CsiMetricIndex.ChordColumnOverlapRatio),
                AdjacentColumnRehitShare = at(CsiMetricIndex.AdjacentColumnRehitShare),
                TwoBackColumnRehitShare = at(CsiMetricIndex.TwoBackColumnRehitShare),
                TwoBackColumnRehitExcess = at(CsiMetricIndex.TwoBackColumnRehitExcess),
                TechPressure = at(CsiMetricIndex.TechnicalPressure),
                RowBurstPressure = at(CsiMetricIndex.RowBurstPressure),
                FastRowRatio = at(CsiMetricIndex.FastRowRatio),
                RowIntervalEntropy = at(CsiMetricIndex.RowIntervalEntropy),
                OffGridRowShare = at(CsiMetricIndex.OffGridRowShare),
                PatternVariety = at(CsiMetricIndex.PatternVariety),
                RowPatternEntropy = at(CsiMetricIndex.RowPatternEntropy),
                RowPatternVariety = at(CsiMetricIndex.RowPatternVariety),
                RepeatedRowPatternRatio = at(CsiMetricIndex.RepeatedRowPatternRatio),
                AlternatingRowPatternRatio = at(CsiMetricIndex.AlternatingRowPatternRatio),
                RowPatternChangeRate = at(CsiMetricIndex.RowPatternChangeRate),
                RowMotifRepeatRatio = at(CsiMetricIndex.RowMotifRepeatRatio),
                RhythmMotifRepeatRatio = at(CsiMetricIndex.RhythmMotifRepeatRatio),
                AdjacentMotifRepeatRatio = at(CsiMetricIndex.AdjacentMotifRepeatRatio),
                StrainSpikiness = at(CsiMetricIndex.StrainSpikiness),
                SustainedPressureRatio = at(CsiMetricIndex.SustainedPressureRatio),
                AnchorPressure = at(CsiMetricIndex.AnchorPressure),
                LnReleasePressure = at(CsiMetricIndex.LongNoteReleasePressure),
                LnDensity = at(CsiMetricIndex.LongNoteDensity),
                LnOverlapPressure = at(CsiMetricIndex.LongNoteOverlapPressure),
                LnChordPressure = at(CsiMetricIndex.LongNoteChordPressure),
                LnHoldDurationAvg = at(CsiMetricIndex.LongNoteHoldDurationAverage),
                LnHoldDurationP90 = at(CsiMetricIndex.LongNoteHoldDurationP90),
                ChordSizeChangeRate = at(CsiMetricIndex.ChordSizeChangeRate),
                DirectionChangeRate = at(CsiMetricIndex.DirectionChangeRate),
                StaminaPressure = at(CsiMetricIndex.StaminaPressure),
            };
        }

        private static EzPatternAnalysis mapPatterns(CsiAnalysis analysis, EzChartFeatureMetrics metrics)
        {
            CsiPatternId? primaryId = analysis.PrimaryPatternId;
            var all = collapsePatterns(analysis.AllPatterns, primaryId);
            EzPatternHit? primary = null;

            if (primaryId is CsiPatternId id && patternId(id) is string primaryKey)
                primary = all.Find(hit => hit.Id == primaryKey);

            return new EzPatternAnalysis
            {
                KeyCount = (int)analysis.KeyCount,
                Primary = primary,
                Patterns = collapsePatterns(analysis.SelectedPatterns, primaryId),
                AllPatterns = all,
                Metrics = metrics,
            };
        }

        /// <summary>
        /// RC long-note and the LN aggregate both use the host id <c>ln</c>. Keep one row: the native primary when
        /// it is one of them, otherwise the higher score.
        /// </summary>
        private static List<EzPatternHit> collapsePatterns(CsiPatternValue[] values, CsiPatternId? primaryId)
        {
            var listed = new List<EzPatternHit>(values.Length);
            var indexById = new Dictionary<string, int>(values.Length, StringComparer.Ordinal);
            var abiByIndex = new List<CsiPatternId>(values.Length);

            foreach (CsiPatternValue value in values)
            {
                string? id = patternId(value.PatternId);

                if (id == null)
                    continue;

                var hit = new EzPatternHit
                {
                    Id = id,
                    Label = id,
                    Score = value.Score,
                    Confidence = value.Confidence,
                };

                if (!indexById.TryGetValue(id, out int index))
                {
                    indexById[id] = listed.Count;
                    listed.Add(hit);
                    abiByIndex.Add(value.PatternId);
                    continue;
                }

                bool incomingIsPrimary = primaryId == value.PatternId;
                bool existingIsPrimary = primaryId == abiByIndex[index];

                if (incomingIsPrimary || (!existingIsPrimary && hit.Score > listed[index].Score))
                {
                    listed[index] = hit;
                    abiByIndex[index] = value.PatternId;
                }
            }

            return listed;
        }

        private static string? patternId(CsiPatternId id) => id switch
        {
            CsiPatternId.RcChordstream => EzManiaRCAxis.Chordstream.ToId(),
            CsiPatternId.RcBracket => EzManiaRCAxis.Bracket.ToId(),
            CsiPatternId.RcDelay => EzManiaRCAxis.Delay.ToId(),
            CsiPatternId.RcStream => EzManiaRCAxis.Stream.ToId(),
            CsiPatternId.RcJack => EzManiaRCAxis.Jack.ToId(),
            CsiPatternId.RcTechnical => EzManiaRCAxis.Tech.ToId(),
            CsiPatternId.RcLongNote => EzManiaRCAxis.Ln.ToId(),
            CsiPatternId.RcChordjack => EzManiaRCAxis.Chordjack.ToId(),
            CsiPatternId.RcSpeedjack => EzManiaRCAxis.Speedjack.ToId(),
            CsiPatternId.RcHandjack => EzManiaRCAxis.Handjack.ToId(),
            CsiPatternId.RcJumpstream => EzManiaRCAxis.Jumpstream.ToId(),
            CsiPatternId.RcHandstream => EzManiaRCAxis.Handstream.ToId(),
            CsiPatternId.RcDumpstream => EzManiaRCAxis.Dumpstream.ToId(),
            CsiPatternId.RcQuadstream => EzManiaRCAxis.Quadstream.ToId(),
            CsiPatternId.LongNoteDensity => EzManiaLNAxis.Density.ToId(),
            CsiPatternId.LongNoteOverlap => EzManiaLNAxis.Overlap.ToId(),
            CsiPatternId.LongNoteRelease => EzManiaLNAxis.Release.ToId(),
            CsiPatternId.LongNoteChord => EzManiaLNAxis.Chord.ToId(),
            CsiPatternId.LongNoteHoldP90 => EzManiaLNAxis.HoldP90.ToId(),
            CsiPatternId.LongNoteGeneral => EzManiaLNAxis.General.ToId(),
            CsiPatternId.LongNoteInverse => EzManiaLNAxis.Inverse.ToId(),
            CsiPatternId.LongNoteReleaseSubtype => EzManiaLNAxis.ReleaseSubtype.ToId(),
            CsiPatternId.LongNoteTechnical => EzManiaLNAxis.Tech.ToId(),
            CsiPatternId.LongNoteAggregate => EzManiaRCAxis.Ln.ToId(),
            _ => null,
        };

        private static byte[] encodeChart(EzManiaChartInput chart, double bpm)
        {
            var text = new StringBuilder(256 + chart.Notes.Count * 32);
            appendHeader(text, chart.KeyCount);
            text.Append("[TimingPoints]\n");

            bool wroteTiming = false;

            for (int i = 0; i < chart.TimingPoints.Count; i++)
            {
                EzManiaTimingPoint point = chart.TimingPoints[i];

                if (point.BeatLengthMs <= 0)
                    continue;

                appendTiming(text, point.TimeMs, point.BeatLengthMs);
                wroteTiming = true;
            }

            if (!wroteTiming)
                appendTiming(text, 0, 60000.0 / bpm);

            text.Append("[HitObjects]\n");

            for (int i = 0; i < chart.Notes.Count; i++)
                appendNote(text, chart.KeyCount, chart.Notes[i].Column, chart.Notes[i].TimeMs, chart.Notes[i].IsHold ? chart.Notes[i].EndTimeMs : chart.Notes[i].TimeMs, chart.Notes[i].IsHold);

            return Encoding.UTF8.GetBytes(text.ToString());
        }

        private static byte[] encodeRows(ReadOnlySpan<EzCalcNote> notes, int keyCount)
        {
            int objects = 0;

            for (int i = 0; i < notes.Length; i++)
                objects += BitOperationsCount(notes[i].Notes, keyCount);

            var text = new StringBuilder(128 + objects * 24);
            appendHeader(text, keyCount);
            text.Append("[HitObjects]\n");

            for (int i = 0; i < notes.Length; i++)
            {
                uint mask = notes[i].Notes;
                double timeMs = notes[i].RowTime * 1000.0;

                for (int column = 0; column < keyCount; column++)
                {
                    if ((mask & (1u << column)) == 0)
                        continue;

                    appendNote(text, keyCount, column, timeMs, timeMs, false);
                }
            }

            return Encoding.UTF8.GetBytes(text.ToString());
        }

        private static int BitOperationsCount(uint mask, int keyCount)
        {
            int count = 0;
            uint bits = keyCount >= 32 ? mask : mask & ((1u << keyCount) - 1u);

            while (bits != 0)
            {
                bits &= bits - 1;
                count++;
            }

            return count;
        }

        private static void appendHeader(StringBuilder text, int keyCount)
        {
            text.Append("osu file format v14\n[General]\nMode:3\n[Difficulty]\nCircleSize:");
            text.Append(keyCount.ToString(CultureInfo.InvariantCulture));
            text.Append('\n');
        }

        private static void appendTiming(StringBuilder text, double timeMs, double beatLengthMs)
        {
            text.Append(timeMs.ToString("0.#####", CultureInfo.InvariantCulture));
            text.Append(',');
            text.Append(beatLengthMs.ToString("0.#####", CultureInfo.InvariantCulture));
            text.Append(",4,1,0,100,1,0\n");
        }

        private static void appendNote(StringBuilder text, int keyCount, int column, double startMs, double endMs, bool hold)
        {
            if (column < 0 || column >= keyCount)
                return;

            int x = (int)Math.Round((column + 0.5) * 512.0 / keyCount);
            text.Append(x.ToString(CultureInfo.InvariantCulture));
            text.Append(",192,");
            text.Append(startMs.ToString("0.###", CultureInfo.InvariantCulture));

            if (!hold || endMs <= startMs)
            {
                text.Append(",1,0\n");
                return;
            }

            text.Append(",128,0,");
            text.Append(endMs.ToString("0.###", CultureInfo.InvariantCulture));
            text.Append(":0:0:0:0:\n");
        }
    }
}
