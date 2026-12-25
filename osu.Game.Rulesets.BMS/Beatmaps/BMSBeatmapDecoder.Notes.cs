// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Audio;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Objects.Legacy;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        private void processNormalChannel(string line, SectionData section, int lane)
        {
            processDataPositive(line, (pos, data) =>
            {
                Timeline tl = getTimeLine(section.SectionNum + section.Rate * pos);

                if (data == lnobj)
                {
                    handleLnObj(tl, lane);
                    return;
                }

                tl.Notes[lane] = new TimelineNote
                {
                    Kind = TimelineNoteKind.Normal,
                    WavIndex = getWavIndex(data),
                    Section = tl.Section,
                    TimeMicro = tl.TimeMicro,
                };
            });
        }

        private void handleLnObj(Timeline tl, int lane)
        {
            for (int i = findLowerIndex(tl.Section); i >= 0; i--)
            {
                Timeline tl2 = timelines.Values[i].Timeline;
                TimelineNote? note = tl2.Notes[lane];

                if (note == null)
                    continue;

                if (note.Kind == TimelineNoteKind.Normal)
                {
                    var ln = new TimelineNote
                    {
                        Kind = TimelineNoteKind.Long,
                        WavIndex = note.WavIndex,
                        Section = tl2.Section,
                        TimeMicro = tl2.TimeMicro,
                    };
                    var lnEnd = new TimelineNote
                    {
                        Kind = TimelineNoteKind.Long,
                        WavIndex = -2,
                        Section = tl.Section,
                        TimeMicro = tl.TimeMicro,
                    };
                    ln.Pair = lnEnd;
                    lnEnd.Pair = ln;
                    tl2.Notes[lane] = ln;
                    tl.Notes[lane] = lnEnd;
                    addLnList(lane, ln);
                    break;
                }

                if (note.Kind == TimelineNoteKind.Long && note.Pair == null)
                {
                    var lnEnd = new TimelineNote
                    {
                        Kind = TimelineNoteKind.Long,
                        WavIndex = -2,
                        Section = tl.Section,
                        TimeMicro = tl.TimeMicro,
                    };
                    tl.Notes[lane] = lnEnd;
                    note.Pair = lnEnd;
                    lnEnd.Pair = note;
                    addLnList(lane, note);
                    start_lns![lane] = null;
                    break;
                }

                break;
            }
        }

        private void processInvisibleChannel(string line, SectionData section, int lane)
        {
            processDataPositive(line, (pos, data) =>
            {
                Timeline tl = getTimeLine(section.SectionNum + section.Rate * pos);
                tl.HiddenNotes[lane] = new TimelineNote
                {
                    Kind = TimelineNoteKind.Hidden,
                    WavIndex = getWavIndex(data),
                    Section = tl.Section,
                    TimeMicro = tl.TimeMicro,
                };
            });
        }

        private void processLongChannel(string line, SectionData section, int lane)
        {
            processDataPositive(line, (pos, data) =>
            {
                Timeline tl = getTimeLine(section.SectionNum + section.Rate * pos);
                bool insideLn = isInsideLongNote(lane, tl.Section);
                int wav = getWavIndex(data);

                if (!insideLn)
                {
                    TimelineNote? start = start_lns![lane];

                    if (start == null)
                    {
                        TimelineNote? existing = tl.Notes[lane];

                        if (existing != null && existing.Kind == TimelineNoteKind.Normal && existing.WavIndex != wav)
                        {
                            existing.IsPrimaryBgm = false;
                            tl.BackgroundNotes.Add(existing);
                        }

                        var ln = new TimelineNote
                        {
                            Kind = TimelineNoteKind.Long,
                            WavIndex = wav,
                            Section = tl.Section,
                            TimeMicro = tl.TimeMicro,
                        };
                        tl.Notes[lane] = ln;
                        start_lns[lane] = ln;
                    }
                    else if (start.Section == double.Epsilon)
                    {
                        start_lns[lane] = null;
                    }
                    else
                    {
                        for (int i = findLowerIndex(tl.Section); i >= 0; i--)
                        {
                            Timeline tl2 = timelines.Values[i].Timeline;

                            if (tl2.Section == start.Section)
                            {
                                int endWav = start.WavIndex != wav ? wav : -2;
                                var lnEnd = new TimelineNote
                                {
                                    Kind = TimelineNoteKind.Long,
                                    WavIndex = endWav,
                                    Section = tl.Section,
                                    TimeMicro = tl.TimeMicro,
                                };
                                tl.Notes[lane] = lnEnd;
                                start.Pair = lnEnd;
                                lnEnd.Pair = start;
                                addLnList(lane, start);
                                start_lns[lane] = null;
                                break;
                            }

                            TimelineNote? note = tl2.Notes[lane];

                            if (note != null)
                            {
                                tl2.Notes[lane] = null;

                                if (note.Kind == TimelineNoteKind.Normal)
                                {
                                    note.IsPrimaryBgm = false;
                                    tl2.BackgroundNotes.Add(note);
                                }
                            }
                        }
                    }
                }
                else
                {
                    TimelineNote? start = start_lns![lane];

                    if (start == null)
                    {
                        start_lns[lane] = new TimelineNote
                        {
                            Kind = TimelineNoteKind.Long,
                            WavIndex = wav,
                            Section = double.Epsilon,
                        };
                    }
                    else
                    {
                        if (start.Section != double.Epsilon && tryGetTimeline(start.Section, out Timeline? startTimeline))
                            startTimeline!.Notes[lane] = null;

                        start_lns[lane] = null;
                    }
                }
            });
        }

        private bool isInsideLongNote(int lane, double section)
        {
            List<TimelineNote>? list = ln_lists?[lane];

            if (list == null)
                return false;

            foreach (TimelineNote ln in list)
            {
                if (ln.Pair != null && ln.Section <= section && section <= ln.Pair.Section)
                    return true;
            }

            return false;
        }

        private void addLnList(int lane, TimelineNote ln)
        {
            List<TimelineNote>? list = ln_lists![lane];

            if (list == null)
            {
                list = new List<TimelineNote>();
                ln_lists[lane] = list;
            }

            list.Add(ln);
        }

        private void processMineChannel(string line, SectionData section, int lane)
        {
            processDataPositive(line, (pos, data) =>
            {
                Timeline tl = getTimeLine(section.SectionNum + section.Rate * pos);
                bool insideLn = tl.Notes[lane] != null || isInsideLongNote(lane, tl.Section);

                if (insideLn)
                    return;

                int damage = data;

                if (base_value == 62)
                {
                    int converted = parsePair(toBase62(damage), 0, 36);

                    if (converted >= 0)
                        damage = converted;
                }

                tl.Notes[lane] = new TimelineNote
                {
                    Kind = TimelineNoteKind.Mine,
                    WavIndex = getWavIndex(0),
                    Damage = damage,
                    Section = tl.Section,
                    TimeMicro = tl.TimeMicro,
                };
            });
        }

        private void processBgmChannel(string line, SectionData section)
        {
            processDataPositive(line, (pos, data) =>
            {
                Timeline tl = getTimeLine(section.SectionNum + section.Rate * pos);
                int wavIndex = getWavIndex(data);

                if (wavIndex < 0)
                    return;

                tl.BackgroundNotes.Add(new TimelineNote
                {
                    Kind = TimelineNoteKind.Normal,
                    WavIndex = wavIndex,
                    Section = tl.Section,
                    TimeMicro = tl.TimeMicro,
                    IsPrimaryBgm = true,
                });
            });
        }

        private void processBgaChannel(string line, SectionData section, BmsBgaLayer layer)
        {
            processDataPositive(line, (pos, data) =>
            {
                Timeline tl = getTimeLine(section.SectionNum + section.Rate * pos);
                int index = bga_events.FindLastIndex(evt => evt.Layer == layer && evt.Time == tl.TimeMicro / 1000.0);

                if (index >= 0)
                    bga_events[index] = new BmsBgaEvent(tl.TimeMicro / 1000.0, layer, data, resolveBgaFilename(data));
                else
                    bga_events.Add(new BmsBgaEvent(tl.TimeMicro / 1000.0, layer, data, resolveBgaFilename(data)));
            });
        }

        private int getWavIndex(int data) => data >= 0 && data < wm.Length ? wm[data] : -2;

        private string? resolveWavFilename(int wavIndex) => wavIndex >= 0 && wavIndex < wav_list.Count ? wav_list[wavIndex] : null;

        private string? resolveBgaFilename(int bmpId)
        {
            int index = bmpId >= 0 && bmpId < bm.Length ? bm[bmpId] : -2;
            return index >= 0 && index < bga_list.Count ? bga_list[index] : null;
        }

        private List<HitSampleInfo> createSamples(int wavIndex)
        {
            var samples = new List<HitSampleInfo>();
            string? filename = resolveWavFilename(wavIndex);

            if (!string.IsNullOrEmpty(filename))
                samples.Add(new ConvertHitObjectParser.FileHitSampleInfo(filename, 100));

            return samples;
        }

    }
}
