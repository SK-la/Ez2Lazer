// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Game.EzOsuGame.Skills.SkillTag;

namespace osu.Game.EzOsuGame.Skills.LeoBlack
{
    /// <summary>Hub <c>patterns/chart.js</c> note cell types.</summary>
    internal static class EzLeoBlackNoteType
    {
        public const int NOTHING = 0;
        public const int NORMAL = 1;
        public const int HOLDHEAD = 2;
        public const int HOLDBODY = 3;
        public const int HOLDTAIL = 4;
    }

    internal readonly struct EzLeoBlackBpm
    {
        public EzLeoBlackBpm(int meter, double msPerBeat)
        {
            Meter = meter;
            MsPerBeat = msPerBeat;
        }

        public int Meter { get; }
        public double MsPerBeat { get; }
    }

    internal sealed class EzLeoBlackTimeItem<T>
    {
        public EzLeoBlackTimeItem(double time, T data)
        {
            Time = time;
            Data = data;
        }

        public double Time { get; }
        public T Data { get; }
    }

    /// <summary>In-memory LeoBlack chart (hub <c>createChart</c>).</summary>
    internal sealed class EzLeoBlackChart
    {
        public EzLeoBlackChart(
            int keys,
            IReadOnlyList<EzLeoBlackTimeItem<int[]>> notes,
            IReadOnlyList<EzLeoBlackTimeItem<EzLeoBlackBpm>> bpm,
            IReadOnlyList<EzLeoBlackTimeItem<double>> sv)
        {
            Keys = keys;
            Notes = notes;
            BPM = bpm;
            SV = sv;
        }

        public int Keys { get; }
        public IReadOnlyList<EzLeoBlackTimeItem<int[]>> Notes { get; }
        public IReadOnlyList<EzLeoBlackTimeItem<EzLeoBlackBpm>> BPM { get; }
        public IReadOnlyList<EzLeoBlackTimeItem<double>> SV { get; }

        public double FirstNote => Notes[0].Time;
        public double LastNote => Notes[^1].Time;
    }

    /// <summary>
    /// Builds a LeoBlack chart from <see cref="EzManiaChartInput"/> (notes + uninherited timing),
    /// matching hub interlude/pattern row semantics without re-parsing .osu text.
    /// </summary>
    internal static class EzLeoBlackChartBuilder
    {
        public static EzLeoBlackChart? TryBuild(EzManiaChartInput input)
            => TryBuild(input, CancellationToken.None);

        public static EzLeoBlackChart? TryBuild(EzManiaChartInput input, CancellationToken cancellationToken)
        {
            if (input.KeyCount < 1 || input.Notes.Count == 0)
                return null;

            int keys = input.KeyCount;
            var rowMap = new Dictionary<double, int[]>();
            var holdSpans = new List<(int Column, double Start, double End)>();

            int noteIndex = 0;

            foreach (var note in input.Notes)
            {
                if ((noteIndex++ & 0xFF) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                if (note.Column < 0 || note.Column >= keys || !double.IsFinite(note.TimeMs))
                    continue;

                if (note.IsHold && double.IsFinite(note.EndTimeMs) && note.EndTimeMs > note.TimeMs)
                {
                    setNoteType(rowMap, keys, note.TimeMs, note.Column, EzLeoBlackNoteType.HOLDHEAD);
                    setNoteType(rowMap, keys, note.EndTimeMs, note.Column, EzLeoBlackNoteType.HOLDTAIL);
                    holdSpans.Add((note.Column, note.TimeMs, note.EndTimeMs));
                }
                else
                {
                    setNoteType(rowMap, keys, note.TimeMs, note.Column, EzLeoBlackNoteType.NORMAL);
                }
            }

            if (rowMap.Count == 0)
                return null;

            var sortedTimes = rowMap.Keys.OrderBy(t => t).ToList();
            int[][] rowData = new int[sortedTimes.Count][];

            for (int i = 0; i < sortedTimes.Count; i++)
                rowData[i] = rowMap[sortedTimes[i]];

            // Hold bodies are filled by one index sweep over head/tail events, so the cost is a single pass over the
            // rows instead of one row scan per long note (the latter was quadratic on hold-heavy charts).
            var bodyEvents = new List<(int Index, int Column, int Delta)>(holdSpans.Count * 2);

            foreach (var (column, start, end) in holdSpans)
            {
                int from = lowerBoundGreater(sortedTimes, start);
                int to = lowerBoundAtOrAbove(sortedTimes, end);

                if (to <= from)
                    continue;

                bodyEvents.Add((from, column, 1));
                bodyEvents.Add((to, column, -1));
            }

            if (bodyEvents.Count > 0)
            {
                bodyEvents.Sort(static (left, right) => left.Index.CompareTo(right.Index));

                int[] activeHolds = new int[keys];
                int eventIndex = 0;

                for (int i = 0; i < rowData.Length; i++)
                {
                    if ((i & 0xFF) == 0)
                        cancellationToken.ThrowIfCancellationRequested();

                    while (eventIndex < bodyEvents.Count && bodyEvents[eventIndex].Index <= i)
                    {
                        var evt = bodyEvents[eventIndex++];
                        activeHolds[evt.Column] += evt.Delta;
                    }

                    int[] row = rowData[i];

                    for (int column = 0; column < keys; column++)
                    {
                        if (activeHolds[column] <= 0 || row[column] != EzLeoBlackNoteType.NOTHING)
                            continue;

                        row[column] = EzLeoBlackNoteType.HOLDBODY;
                    }
                }
            }

            var notes = new List<EzLeoBlackTimeItem<int[]>>(sortedTimes.Count);

            for (int i = 0; i < rowData.Length; i++)
            {
                int[] data = rowData[i];

                if (isRowEmpty(data))
                    continue;

                notes.Add(new EzLeoBlackTimeItem<int[]>(sortedTimes[i], data));
            }

            if (notes.Count == 0)
                return null;

            var bpm = new List<EzLeoBlackTimeItem<EzLeoBlackBpm>>();

            if (input.TimingPoints.Count > 0)
            {
                foreach (var tp in input.TimingPoints)
                {
                    if (!double.IsFinite(tp.BeatLengthMs) || tp.BeatLengthMs <= 0)
                        continue;

                    bpm.Add(new EzLeoBlackTimeItem<EzLeoBlackBpm>(tp.TimeMs, new EzLeoBlackBpm(4, tp.BeatLengthMs)));
                }
            }

            if (bpm.Count == 0)
            {
                double mspb = double.IsFinite(input.Bpm) && input.Bpm > 0 ? 60000.0 / input.Bpm : 500.0;
                bpm.Add(new EzLeoBlackTimeItem<EzLeoBlackBpm>(0, new EzLeoBlackBpm(4, mspb)));
            }

            // Inherited SV points are not on EzManiaChartInput; empty SV => svTime 0 (categorise ignores it).
            return new EzLeoBlackChart(keys, notes, bpm, Array.Empty<EzLeoBlackTimeItem<double>>());
        }

        private static void setNoteType(Dictionary<double, int[]> rowMap, int keys, double time, int column, int noteType)
        {
            if (!rowMap.TryGetValue(time, out int[]? row))
            {
                row = new int[keys];
                rowMap[time] = row;
            }

            if (row[column] == EzLeoBlackNoteType.NOTHING)
                row[column] = noteType;
        }

        private static bool isRowEmpty(int[] row)
        {
            for (int i = 0; i < row.Length; i++)
            {
                int n = row[i];

                if (n != EzLeoBlackNoteType.NOTHING && n != EzLeoBlackNoteType.HOLDBODY)
                    return false;
            }

            return true;
        }

        private static int lowerBoundGreater(IReadOnlyList<double> sortedAsc, double target)
        {
            int lo = 0;
            int hi = sortedAsc.Count;

            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;

                if (sortedAsc[mid] <= target)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            return lo;
        }

        /// <summary>First index whose row time is at or after <paramref name="target"/>.</summary>
        private static int lowerBoundAtOrAbove(IReadOnlyList<double> sortedAsc, double target)
        {
            int lo = 0;
            int hi = sortedAsc.Count;

            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;

                if (sortedAsc[mid] < target)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            return lo;
        }
    }
}
