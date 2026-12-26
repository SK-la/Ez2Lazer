// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        private sealed class TimelineNote
        {
            public TimelineNoteKind Kind;
            public int WavIndex = -2;
            public double Damage;
            public double Section;
            public long TimeMicro;
            public TimelineNote? Pair;
            public bool IsPrimaryBgm;
        }

        private sealed class Timeline
        {
            public readonly double Section;
            public readonly long TimeMicro;
            public readonly TimelineNote?[] Notes;
            public readonly TimelineNote?[] HiddenNotes;
            public readonly List<TimelineNote> BackgroundNotes = new List<TimelineNote>();

            public double Bpm;
            public long StopMicro;
            public double Scroll = 1.0;

            public Timeline(double section, long timeMicro, int lanes)
            {
                Section = section;
                TimeMicro = timeMicro;
                Notes = new TimelineNote?[lanes];
                HiddenNotes = new TimelineNote?[lanes];
            }
        }

        private sealed class TimelineCache
        {
            public readonly double TimeRawUs;
            public readonly Timeline Timeline;

            public TimelineCache(double timeRawUs, Timeline timeline)
            {
                TimeRawUs = timeRawUs;
                Timeline = timeline;
            }
        }

        private sealed class SectionData
        {
            private readonly BMSBeatmapDecoder owner;

            public readonly double SectionNum;
            public double Rate = 1.0;
            public readonly List<string> ChannelLines = new List<string>();
            public readonly SortedDictionary<double, double> BpmChange = new SortedDictionary<double, double>();
            public readonly SortedDictionary<double, double> Stop = new SortedDictionary<double, double>();
            public readonly SortedDictionary<double, double> Scroll = new SortedDictionary<double, double>();
            public int[] Poor = Array.Empty<int>();

            public SectionData(BMSBeatmapDecoder owner, SectionData? prev, List<string> lines)
            {
                this.owner = owner;
                SectionNum = prev == null ? 0 : prev.SectionNum + prev.Rate;

                foreach (string line in lines)
                    processChannelLine(line);
            }

            private void processChannelLine(string line)
            {
                if (line.Length < 6)
                    return;

                int channelValue = parseInt36(line[4], line[5]);

                if (!TryDescribeChannel(channelValue, owner.currentMode, out BmsChannelInfo channelInfo))
                    return;

                switch (channelInfo.Kind)
                {
                    case BmsChannelKind.BackgroundSound:
                    case BmsChannelKind.BgaBase:
                    case BmsChannelKind.BgaLayer:
                        ChannelLines.Add(line);
                        return;

                    case BmsChannelKind.MeasureRate:
                        processMeasureRate(line);
                        return;

                    case BmsChannelKind.BpmChange:
                        processBpmChange(line);
                        return;

                    case BmsChannelKind.PoorBga:
                        Poor = buildPoor(line);
                        return;

                    case BmsChannelKind.ExtendedBpm:
                        processExtendedBpm(line);
                        return;

                    case BmsChannelKind.Stop:
                        processStop(line);
                        return;

                    case BmsChannelKind.Scroll:
                        processScroll(line);
                        return;

                    case BmsChannelKind.VisibleNote:
                    case BmsChannelKind.InvisibleNote:
                    case BmsChannelKind.LongNote:
                    case BmsChannelKind.Mine:
                        processNoteChannel(line, channelInfo);
                        return;

                    default:
                        return;
                }
            }

            private void processMeasureRate(string line)
            {
                int colon = line.IndexOf(':');

                if (colon < 0 || colon + 1 >= line.Length)
                    return;

                if (double.TryParse(line[(colon + 1)..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double rate))
                    Rate = rate;
            }

            private void processBpmChange(string line)
            {
                owner.processDataPositive(line, (pos, data) =>
                {
                    int value = data;

                    if (owner.objectRadix == BmsObjectRadix.Base62)
                    {
                        int converted = parsePair(toBase62(value), 0, BmsObjectRadix.Base36);

                        if (converted >= 0)
                            value = converted;
                    }

                    int highDigit = value / (int)BmsObjectRadix.Base36;
                    int lowDigit = value % (int)BmsObjectRadix.Base36;
                    double bpm = highDigit * base_16 + lowDigit;
                    BpmChange[pos] = bpm;
                    owner.bpmValues.Add(bpm);
                });
            }

            private void processExtendedBpm(string line)
            {
                owner.processDataPositive(line, (pos, data) =>
                {
                    if (owner.bpmTable.TryGetValue(data, out double bpm))
                    {
                        BpmChange[pos] = bpm;
                        owner.bpmValues.Add(bpm);
                    }
                });
            }

            private void processStop(string line)
            {
                owner.processDataPositive(line, (pos, data) =>
                {
                    if (owner.stopTable.TryGetValue(data, out double stopValue))
                        Stop[pos] = stopValue;
                });
            }

            private void processScroll(string line)
            {
                owner.processDataPositive(line, (pos, data) =>
                {
                    if (owner.scrollTable.TryGetValue(data, out double scrollValue))
                        Scroll[pos] = scrollValue;
                });
            }

            private void processNoteChannel(string line, BmsChannelInfo channelInfo)
            {
                ChannelLines.Add(line);

                if (channelInfo.LaneOffset is not (7 or 8) && channelInfo.PlayerSide != BmsPlayerSide.Player2)
                    return;

                owner.processDataPositive(line, (_, _) => owner.currentMode = inferMode(owner.currentMode, channelInfo));
            }

            // 这是参考项目的预期设计。不考虑 only P2 的情况，也不考虑 only 7/8 的情况。只要出现了 P2 或者 7/8，就认为是 DP 或者 7K/14K。
            private static BmsMode inferMode(BmsMode mode, BmsChannelInfo channelInfo)
            {
                // 5K -> 7K / 10K -> 14K when a 7th key channel carries an object.
                if (channelInfo.LaneOffset is 7 or 8)
                {
                    mode = mode switch
                    {
                        BmsMode.Beat5K => BmsMode.Beat7K,
                        BmsMode.Beat10K => BmsMode.Beat14K,
                        _ => mode,
                    };
                }

                // Single play -> double play when a 2P note channel carries an object.
                if (channelInfo.PlayerSide == BmsPlayerSide.Player2)
                {
                    mode = mode switch
                    {
                        BmsMode.Beat5K => BmsMode.Beat10K,
                        BmsMode.Beat7K => BmsMode.Beat14K,
                        _ => mode,
                    };
                }

                return mode;
            }

            private int[] buildPoor(string line)
            {
                int colon = line.IndexOf(':');

                if (colon < 0)
                    return Array.Empty<int>();

                int findex = colon + 1;
                int split = (line.Length - findex) / 2;
                int[] result = new int[split];

                for (int i = 0; i < split; i++)
                {
                    int value = parsePair(line, findex + i * 2, owner.objectRadix);
                    result[i] = value < 0 ? 0 : value;
                }

                // Collapse a single-image POOR channel to one frame (jbms-parser Section behaviour).
                int singleId = 0;

                foreach (int id in result)
                {
                    if (id == 0)
                        continue;

                    if (singleId != 0 && singleId != id)
                    {
                        singleId = -1;
                        break;
                    }

                    singleId = id;
                }

                return singleId != -1 ? new[] { singleId } : result;
            }
        }
    }
}
