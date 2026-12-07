// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Ez2LazerSkillAnalyzer;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Skills.Mina;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.SSR;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using ManiaNoteAbi = Ez2LazerSkillAnalyzer.ManiaNote;

namespace osu.Game.EzOsuGame.Skills
{
    /// <summary>
    /// Host adapter over <see cref="SkillAnalyzer"/>. Stores, player history, and UI stay outside this type.
    /// </summary>
    internal static class EzNativeSkillAnalysis
    {
        private const int unrateable_status = -6;

        internal readonly record struct SrBreakdown(
            double StarRating,
            double Bracket,
            double Jack,
            double Burst,
            double LongNoteUsage,
            double LongNoteRelease,
            double Anchor,
            double? PerformancePoints = null);

        internal readonly record struct SystemPackResult(
            IReadOnlyDictionary<string, double> Axes,
            IReadOnlyDictionary<string, double> Tags,
            double? StarRating,
            double? PerformancePoints,
            bool Unrateable,
            bool NativeFailed = false);

        /// <summary>
        /// Sunny chart pack (axes + tags + SR/PP). Prefer this over composing note-array SR with host PP.
        /// </summary>
        public static SrBreakdown SunnySr(EzManiaChartInput chart, int keyCount, double overallDifficulty, double clockRate, EzSSRTuning tuning)
        {
            ArgumentNullException.ThrowIfNull(chart);
            _ = tuning;

            if (CrossMatrixProvider.GetMatrix(keyCount) == null)
                throw new NotSupportedException($"Key mode {keyCount}k is not supported by the SR algorithm.");

            if (chart.Notes.Count == 0)
                return default;

            try
            {
                using var notes = rentedAnalyzerNotes(chart.Notes);
                ChartSystemPack pack = SkillAnalyzer.Ssr(
                    notes.Span,
                    keyCount,
                    overallDifficulty,
                    normalizeRate(clockRate));
                return new SrBreakdown(
                    pack.StarRating ?? 0,
                    axisValue(pack, "bracket"),
                    axisValue(pack, "jack"),
                    axisValue(pack, "burst"),
                    axisValue(pack, "ln_hold"),
                    axisValue(pack, "ln_release"),
                    axisValue(pack, "anchor"),
                    pack.PerformancePoints);
            }
            catch (Exception e) when (isUnrateable(e))
            {
                return new SrBreakdown(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);
            }
            catch (Exception e) when (isNativeFailure(e))
            {
                return new SrBreakdown(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);
            }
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
            using var notes = rentedAnalyzerNotes(chart.Notes);
            Span<TimingPoint> timing = stackalloc TimingPoint[Math.Max(1, chart.TimingPoints.Count)];
            int timingCount = fillAnalyzerTiming(chart, bpm, timing);
            CsiAnalysis analysis = SkillAnalyzer.Csi(
                notes.Span,
                chart.KeyCount,
                bpm,
                timing[..timingCount],
                double.IsFinite(rate) && rate > 0 ? rate : 1);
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
        /// Chart-baseline Mina pack via typed MinaCalc rows (no `.osu` encode/parse).
        /// </summary>
        public static SystemPackResult MinaChartPack(ReadOnlySpan<EzCalcNote> notes, int keyCount, float rate)
        {
            try
            {
                // EzCalcNote (mask, seconds) matches MinaRow ABI layout.
                ReadOnlySpan<MinaRow> rows = MemoryMarshal.Cast<EzCalcNote, MinaRow>(notes);
                return fromPack(SkillAnalyzer.Mina(rows, keyCount, normalizeRate(rate)));
            }
            catch (Exception e) when (isUnrateable(e))
            {
                return new SystemPackResult(emptyAxes(), emptyAxes(), null, null, Unrateable: true);
            }
            catch (Exception e) when (isNativeFailure(e))
            {
                return new SystemPackResult(emptyAxes(), emptyAxes(), null, null, Unrateable: false, NativeFailed: true);
            }
        }

        public static EzMinaSkillAxisData MinaChart(ReadOnlySpan<EzCalcNote> notes, int keyCount, float rate)
        {
            SystemPackResult pack = MinaChartPack(notes, keyCount, rate);

            if (pack.Unrateable || pack.NativeFailed)
                return default;

            return new EzMinaSkillAxisData(
                pack.Axes.GetValueOrDefault("overall"),
                pack.Axes.GetValueOrDefault("stream"),
                pack.Axes.GetValueOrDefault("jumpstream"),
                pack.Axes.GetValueOrDefault("handstream"),
                pack.Axes.GetValueOrDefault("stamina"),
                pack.Axes.GetValueOrDefault("jack"),
                pack.Axes.GetValueOrDefault("chordjack"),
                pack.Axes.GetValueOrDefault("tech"));
        }

        public static SystemPackResult KeyPatternPack(EzManiaChartInput chart, double rate)
        {
            ArgumentNullException.ThrowIfNull(chart);

            try
            {
                using var notes = rentedAnalyzerNotes(chart.Notes);
                Span<TimingPoint> timing = stackalloc TimingPoint[Math.Max(1, chart.TimingPoints.Count)];
                int timingCount = fillAnalyzerTiming(chart, resolveBpm(chart), timing);
                return fromPack(SkillAnalyzer.KeyPattern(
                    notes.Span,
                    chart.KeyCount,
                    timing[..timingCount],
                    normalizeRate(rate)));
            }
            catch (Exception e) when (isUnrateable(e))
            {
                return new SystemPackResult(emptyAxes(), emptyAxes(), null, null, Unrateable: true);
            }
            catch (Exception e) when (isNativeFailure(e))
            {
                // Keep ComputeSsr / Sunny SR running when KeyPattern native assets are missing.
                return new SystemPackResult(emptyAxes(), emptyAxes(), null, null, Unrateable: false, NativeFailed: true);
            }
        }

        public static SystemPackResult PppPack(IBeatmap beatmap, double rate, int rulesetId)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            try
            {
                int targetRuleset = rulesetId >= 0 ? rulesetId : beatmap.BeatmapInfo.Ruleset.OnlineID;
                if (targetRuleset == 3 && tryRentManiaNotes(beatmap, out RentedBuffer<ManiaNoteAbi> notes, out int keyCount))
                {
                    using (notes)
                        return fromPack(SkillAnalyzer.PppMania(notes.Span, keyCount, normalizeRate(rate)));
                }

                return fromPack(SkillAnalyzer.Ppp(encodePlayable(beatmap), normalizeRate(rate), rulesetId));
            }
            catch (Exception e) when (isUnrateable(e))
            {
                return new SystemPackResult(emptyAxes(), emptyAxes(), null, null, Unrateable: true);
            }
            catch (Exception e) when (isNativeFailure(e))
            {
                return new SystemPackResult(emptyAxes(), emptyAxes(), null, null, Unrateable: false, NativeFailed: true);
            }
        }

        public static byte[] EncodePlayable(IBeatmap beatmap) => encodePlayable(beatmap);

        private readonly struct RentedBuffer<T> : IDisposable
        {
            private readonly T[] buffer;
            private readonly int length;

            public RentedBuffer(T[] buffer, int length)
            {
                this.buffer = buffer;
                this.length = length;
            }

            public ReadOnlySpan<T> Span => buffer.AsSpan(0, length);

            public void Dispose() => ArrayPool<T>.Shared.Return(buffer);
        }

        private static RentedBuffer<ManiaNoteAbi> rentedAnalyzerNotes(IReadOnlyList<EzManiaNote> notes)
        {
            ManiaNoteAbi[] result = ArrayPool<ManiaNoteAbi>.Shared.Rent(notes.Count);

            for (int i = 0; i < notes.Count; i++)
            {
                EzManiaNote note = notes[i];
                double end = note.IsHold ? note.EndTimeMs : note.TimeMs;
                result[i] = new ManiaNoteAbi(note.TimeMs, end, note.Column);
            }

            return new RentedBuffer<ManiaNoteAbi>(result, notes.Count);
        }

        private static int fillAnalyzerTiming(EzManiaChartInput chart, double bpm, Span<TimingPoint> destination)
        {
            int count = 0;

            for (int i = 0; i < chart.TimingPoints.Count; i++)
            {
                EzManiaTimingPoint point = chart.TimingPoints[i];

                if (point.BeatLengthMs <= 0)
                    continue;

                destination[count++] = new TimingPoint(point.TimeMs, point.BeatLengthMs);
            }

            if (count == 0)
                destination[count++] = new TimingPoint(0, 60000.0 / bpm);

            return count;
        }

        private static bool tryRentManiaNotes(IBeatmap beatmap, out RentedBuffer<ManiaNoteAbi> notes, out int keyCount)
        {
            notes = default;
            keyCount = EzHoldMetrics.ResolveKeyCount(beatmap);
            if (keyCount < 1 || beatmap.HitObjects.Count == 0)
                return false;

            ManiaNoteAbi[] buffer = ArrayPool<ManiaNoteAbi>.Shared.Rent(beatmap.HitObjects.Count);
            int count = 0;

            foreach (HitObject hitObject in beatmap.HitObjects)
            {
                if (hitObject is not IHasColumn columnObj)
                {
                    ArrayPool<ManiaNoteAbi>.Shared.Return(buffer);
                    return false;
                }

                double start = hitObject.StartTime;
                double end = hitObject is IHasDuration duration && duration.Duration > 0
                    ? duration.EndTime
                    : start;
                buffer[count++] = new ManiaNoteAbi(start, end, columnObj.Column);
            }

            notes = new RentedBuffer<ManiaNoteAbi>(buffer, count);
            return count > 0;
        }

        private static SystemPackResult fromPack(ChartSystemPack pack)
        {
            var axes = new Dictionary<string, double>(pack.Axes.Count, StringComparer.Ordinal);
            var tags = new Dictionary<string, double>(pack.Tags.Count, StringComparer.Ordinal);

            for (int i = 0; i < pack.Axes.Count; i++)
                axes[pack.Axes[i].SkillId] = pack.Axes[i].Value;

            for (int i = 0; i < pack.Tags.Count; i++)
                tags[pack.Tags[i].TagId] = pack.Tags[i].Value;

            return new SystemPackResult(axes, tags, pack.StarRating, pack.PerformancePoints, Unrateable: false);
        }

        private static IReadOnlyDictionary<string, double> emptyAxes()
            => new Dictionary<string, double>(StringComparer.Ordinal);

        private static double axisValue(ChartSystemPack pack, string skillId)
        {
            for (int i = 0; i < pack.Axes.Count; i++)
            {
                if (string.Equals(pack.Axes[i].SkillId, skillId, StringComparison.Ordinal))
                    return pack.Axes[i].Value;
            }

            return 0;
        }

        private static double normalizeRate(double rate)
            => double.IsFinite(rate) && rate > 0 ? rate : 1;

        private static bool isUnrateable(Exception e)
        {
            for (Exception? current = e; current != null; current = current.InnerException)
            {
                if (current is AnalyzerException analyzer && analyzer.StatusCode == unrateable_status)
                    return true;
            }

            return false;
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

        private static byte[] encodePlayable(IBeatmap beatmap)
        {
            using MemoryStream stream = BeatmapExportUtils.EncodeToStream(beatmap, null);
            return stream.ToArray();
        }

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

    }
}
