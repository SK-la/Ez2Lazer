// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        /// <summary>
        /// Key mode inferred from BMS note channels, including the POPN mode used by PMS charts.
        /// </summary>
        public enum BmsMode
        {
            /// <summary>Single-play 5-key mode with one scratch lane.</summary>
            Beat5K,
            /// <summary>Single-play 7-key mode with one scratch lane.</summary>
            Beat7K,
            /// <summary>Double-play 5-key mode with a scratch lane on each side.</summary>
            Beat10K,
            /// <summary>Double-play 7-key mode with a scratch lane on each side.</summary>
            Beat14K,
            /// <summary>POPN 9-key mode used by PMS charts.</summary>
            Popn9K,
        }

        /// <summary>
        /// Internal category for an object stored on a decoded timeline lane.
        /// </summary>
        private enum TimelineNoteKind
        {
            /// <summary>Ordinary playable note.</summary>
            Normal,
            /// <summary>Long-note start or end event.</summary>
            Long,
            /// <summary>Invisible note that does not become a playable hit object.</summary>
            Hidden,
            /// <summary>Mine event that is stored separately from playable hit objects.</summary>
            Mine,
        }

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

            public bool SectionLine;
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
                {
                    if (line.Length < 6)
                        continue;

                    int channelValue = parseInt36(line[4], line[5]);

                    if (!tryDescribeChannel(channelValue, owner.current_mode, out BmsChannelInfo channelInfo))
                        continue;

                    switch (channelInfo.Kind)
                    {
                        case BmsChannelKind.BackgroundSound:
                        case BmsChannelKind.BgaBase:
                        case BmsChannelKind.BgaLayer:
                            ChannelLines.Add(line);
                            break;

                        case BmsChannelKind.MeasureRate:
                        {
                            int colon = line.IndexOf(':');

                            if (colon >= 0 && colon + 1 < line.Length
                                && double.TryParse(line.Substring(colon + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double rate))
                            {
                                Rate = rate;
                            }

                            break;
                        }

                        case BmsChannelKind.BpmChange:
                            owner.processDataPositive(line, (pos, data) =>
                            {
                                int value = data;

                                if (owner.base_value == 62)
                                {
                                    int converted = parsePair(toBase62(value), 0, 36);

                                    if (converted >= 0)
                                        value = converted;
                                }

                                double bpm = (double)(value / 36) * 16 + (value % 36);
                                BpmChange[pos] = bpm;
                                owner.bpm_values.Add(bpm);
                            });
                            break;

                        case BmsChannelKind.PoorBga:
                            Poor = buildPoor(line);
                            break;

                        case BmsChannelKind.ExtendedBpm:
                            owner.processDataPositive(line, (pos, data) =>
                            {
                                if (owner.bpm_table.TryGetValue(data, out double bpm))
                                {
                                    BpmChange[pos] = bpm;
                                    owner.bpm_values.Add(bpm);
                                }
                            });
                            break;

                        case BmsChannelKind.Stop:
                            owner.processDataPositive(line, (pos, data) =>
                            {
                                if (owner.stop_table.TryGetValue(data, out double stopValue))
                                    Stop[pos] = stopValue;
                            });
                            break;

                        case BmsChannelKind.Scroll:
                            owner.processDataPositive(line, (pos, data) =>
                            {
                                if (owner.scroll_table.TryGetValue(data, out double scrollValue))
                                    Scroll[pos] = scrollValue;
                            });
                            break;
                    }

                    if (channelInfo.Kind is not BmsChannelKind.VisibleNote and not BmsChannelKind.InvisibleNote and not BmsChannelKind.LongNote and not BmsChannelKind.Mine)
                        continue;

                    int offset = channelInfo.LaneOffset;
                    ChannelLines.Add(line);

                    // 5K -> 7K / 10K -> 14K when a 7th key channel carries an object.
                    if (offset == 7 || offset == 8)
                    {
                        BmsMode? next = owner.current_mode == BmsMode.Beat5K
                            ? BmsMode.Beat7K
                            : owner.current_mode == BmsMode.Beat10K
                                ? BmsMode.Beat14K
                                : null;

                        if (next != null)
                            owner.processDataPositive(line, (_, _) => owner.current_mode = next.Value);
                    }

                    // Single play -> double play when a 2P note channel carries an object.
                    if (channelInfo.PlayerSide == 2)
                    {
                        BmsMode? next = owner.current_mode == BmsMode.Beat5K
                            ? BmsMode.Beat10K
                            : owner.current_mode == BmsMode.Beat7K
                                ? BmsMode.Beat14K
                                : null;

                        if (next != null)
                            owner.processDataPositive(line, (_, _) => owner.current_mode = next.Value);
                    }
                }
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
                    int value = parsePair(line, findex + i * 2, owner.base_value);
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
