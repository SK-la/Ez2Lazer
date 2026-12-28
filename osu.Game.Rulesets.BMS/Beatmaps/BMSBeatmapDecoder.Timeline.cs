// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.BMS.Objects;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        private void buildBeatmap(Beatmap beatmap)
        {
            buildTimelines();
            discardUnpairedLongNoteStarts();

            DecodedBeatmapObjects objects = collectBeatmapObjects();
            populateBeatmapMetadata(beatmap, objects);
            populateTimingPoints(beatmap);
            populateEffectPoints(beatmap);
            populateBeatmapObjects(beatmap, objects);
            populateBmsBeatmap(beatmap, objects);
            applyDifficulty(beatmap);
        }

        private sealed class DecodedBeatmapObjects
        {
            public readonly List<BMSHitObject> HitObjects = new List<BMSHitObject>();
            public List<BmsBackgroundSoundEvent> BackgroundEvents = new List<BmsBackgroundSoundEvent>();
            public readonly List<BmsMineNote> MineNotes = new List<BmsMineNote>();
            public readonly List<BmsHiddenNote> HiddenNotes = new List<BmsHiddenNote>();
        }

        private void buildTimelines()
        {
            List<SectionData> sections = buildSections();
            laneCount = getKeyCount(currentMode);
            lnLists = new List<TimelineNote>?[laneCount];
            startLns = new TimelineNote?[laneCount];

            var baseTimeline = new Timeline(0, 0, laneCount)
            {
                Bpm = initialBPM,
                Scroll = 1.0,
            };
            timelines.Add(0.0, new TimelineCache(0.0, baseTimeline));

            foreach (SectionData section in sections)
                makeTimeLines(section, currentMode);
        }

        private void discardUnpairedLongNoteStarts()
        {
            // Unpaired LN starts are discarded at chart end (same as jbms-parser's lnendstatus cleanup).
            for (int lane = 0; lane < laneCount; lane++)
            {
                TimelineNote? start = startLns![lane];

                if (start == null || start.Section == double.Epsilon)
                    continue;

                if (tryGetTimeline(start.Section, out Timeline? timeline))
                    timeline!.Notes[lane] = null;
            }
        }

        private DecodedBeatmapObjects collectBeatmapObjects()
        {
            var objects = new DecodedBeatmapObjects();

            foreach (KeyValuePair<double, TimelineCache> entry in timelines)
            {
                Timeline timeline = entry.Value.Timeline;
                double time = timeline.TimeMicro / 1000.0;

                collectTimelineObjects(timeline, time, objects);
            }

            objects.BackgroundEvents = objects.BackgroundEvents.OrderBy(e => e.Time).ToList();
            return objects;
        }

        private void collectTimelineObjects(Timeline timeline, double time, DecodedBeatmapObjects objects)
        {
            for (int lane = 0; lane < laneCount; lane++)
                collectLaneObjects(timeline, time, lane, objects);

            foreach (TimelineNote background in timeline.BackgroundNotes)
            {
                string? filename = resolveWavFilename(background.WavIndex);

                if (!string.IsNullOrEmpty(filename))
                    objects.BackgroundEvents.Add(new BmsBackgroundSoundEvent(time, filename, background.IsPrimaryBgm));
            }
        }

        private void collectLaneObjects(Timeline timeline, double time, int lane, DecodedBeatmapObjects objects)
        {
            int column = KeyToColumn(lane, currentMode);
            bool isScratch = IsScratchKey(lane, currentMode);
            TimelineNote? note = timeline.Notes[lane];

            if (note != null)
                appendNoteObject(note, time, column, isScratch, objects);

            TimelineNote? hidden = timeline.HiddenNotes[lane];

            if (hidden != null)
                objects.HiddenNotes.Add(new BmsHiddenNote(time, column, resolveWavFilename(hidden.WavIndex), isScratch));
        }

        private void appendNoteObject(TimelineNote note, double time, int column, bool isScratch, DecodedBeatmapObjects objects)
        {
            switch (note.Kind)
            {
                case TimelineNoteKind.Normal:
                    objects.HitObjects.Add(new BMSNote
                    {
                        Column = column,
                        IsScratch = isScratch,
                        StartTime = time,
                        Samples = createSamples(note.WavIndex),
                    });
                    break;

                case TimelineNoteKind.Long:
                    if (note.Pair != null && note.Section < note.Pair.Section)
                    {
                        double endTime = note.Pair.TimeMicro / 1000.0;
                        objects.HitObjects.Add(new BMSHoldNote
                        {
                            Column = column,
                            IsScratch = isScratch,
                            StartTime = time,
                            Duration = endTime - time,
                            Samples = createSamples(note.WavIndex),
                        });
                    }

                    break;

                case TimelineNoteKind.Mine:
                    objects.MineNotes.Add(new BmsMineNote(time, column, note.Damage, isScratch));
                    break;

                case TimelineNoteKind.Hidden:
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(note), note.Kind, null);
            }
        }

        private void populateBeatmapMetadata(Beatmap beatmap, DecodedBeatmapObjects objects)
        {
            beatmap.BeatmapInfo.Metadata.Title = title;
            beatmap.BeatmapInfo.Metadata.TitleUnicode = title;
            beatmap.BeatmapInfo.Metadata.Artist = artist;
            beatmap.BeatmapInfo.Metadata.ArtistUnicode = artist;
            beatmap.BeatmapInfo.Metadata.Author.Username = "Ez2Lazer BMSDecoder";

            if (beatmap is BMSBeatmap sourceBeatmap)
            {
                sourceBeatmap.HasScratch = objects.HitObjects.Any(hitObject => hitObject.IsScratch);
                sourceBeatmap.Subtitle = subtitle;
                sourceBeatmap.SubArtist = subArtist;
                sourceBeatmap.Genre = genre;
                sourceBeatmap.PlayLevel = playLevel;
                sourceBeatmap.Rank = rank;
                sourceBeatmap.JudgementRank = judgementRank;
                sourceBeatmap.DefExRank = defExRank;
                sourceBeatmap.JudgeRankSource = judgeRankSource;
                sourceBeatmap.Total = total;
                sourceBeatmap.HasExplicitTotal = hasExplicitTotal;
                sourceBeatmap.LnType = lnType;
                sourceBeatmap.LnMode = lnMode;
                sourceBeatmap.PreviewFile = previewFile;
                sourceBeatmap.MinBpm = bpmValues.Count > 0 ? bpmValues.Min() : initialBPM;
                sourceBeatmap.MaxBpm = bpmValues.Count > 0 ? bpmValues.Max() : initialBPM;
                sourceBeatmap.KeysoundFiles.AddRange(wavList);
                sourceBeatmap.HasStopSequence = stopEvents.Count > 0;
                sourceBeatmap.HasScrollChanges = chartHasScrollDirective || scrollEvents.Count > 0;
            }
            beatmap.BeatmapInfo.Metadata.Source = "BMS Import";
            beatmap.BeatmapInfo.Ruleset = new BMSRuleset().RulesetInfo;
            beatmap.BeatmapInfo.DifficultyName = getDifficultyName();

            string backgroundFile = !string.IsNullOrEmpty(stageFile) ? stageFile : backBmp;

            if (!string.IsNullOrEmpty(backgroundFile))
                beatmap.BeatmapInfo.Metadata.BackgroundFile = backgroundFile;
        }

        private void populateTimingPoints(Beatmap beatmap)
        {
            // Timing points: initial BPM plus every effective BPM change from the decoded timelines.
            // Changes landing on the same time collapse to the last one, and changes that repeat the
            // current BPM are omitted (matching jbms-parser's per-timeline BPM values).
            var bpmByTime = new SortedDictionary<double, double>
            {
                [0] = initialBPM,
            };

            foreach ((long timeMicro, double bpm) in bpmTimelineChanges)
            {
                double time = timeMicro / 1000.0;

                if (time < 0)
                    time = 0;

                bpmByTime[time] = bpm;
            }

            double previousBpm = double.NaN;

            foreach (KeyValuePair<double, double> bpmPoint in bpmByTime)
            {
                if (!double.IsNaN(previousBpm) && bpmPoint.Value == previousBpm)
                    continue;

                previousBpm = bpmPoint.Value;
                double beatLength = 60000.0 / bpmPoint.Value;
                beatmap.ControlPointInfo.Add(bpmPoint.Key, new TimingControlPoint
                {
                    BeatLength = beatLength,
                    ParsedBeatLength = beatLength,
                });
            }

            beatmap.BeatmapInfo.BPM = bpmByTime[0];
        }

        private void populateEffectPoints(Beatmap beatmap)
        {
            List<BmsScrollEvent> effectiveScrolls = buildEffectiveScrollEvents().ToList();
            List<BmsStopEvent> orderedStops = stopEvents.Where(s => s.DurationMs > 0).OrderBy(s => s.Time).ToList();

            if (effectiveScrolls.Count == 0 && orderedStops.Count == 0)
                return;

            const double min_scroll = 0.01;
            const double max_scroll = 10.0;

            var scrollByTime = new SortedDictionary<double, double>();
            foreach (BmsScrollEvent ev in effectiveScrolls)
                scrollByTime[Math.Max(0, ev.Time)] = Math.Clamp(ev.Value, min_scroll, max_scroll);

            // Build sorted event timestamps where either scroll changes or a stop starts/ends.
            var timestamps = new SortedSet<double>();
            foreach (double t in scrollByTime.Keys)
                timestamps.Add(t);

            foreach (BmsStopEvent stop in orderedStops)
            {
                double start = Math.Max(0, stop.Time);
                timestamps.Add(start);
                timestamps.Add(start + stop.DurationMs);
            }

            double activeScroll = 1.0;
            double lastEmitted = double.NaN;

            foreach (double t in timestamps)
            {
                if (scrollByTime.TryGetValue(t, out double newScroll))
                    activeScroll = newScroll;

                bool inStop = false;

                foreach (BmsStopEvent stop in orderedStops)
                {
                    double start = Math.Max(0, stop.Time);

                    if (t >= start && t < start + stop.DurationMs)
                    {
                        inStop = true;
                        break;
                    }
                }

                double effective = inStop ? min_scroll : activeScroll;

                if (!double.IsNaN(lastEmitted) && Math.Abs(effective - lastEmitted) < 1e-6)
                    continue;

                lastEmitted = effective;
                beatmap.ControlPointInfo.Add(t, new EffectControlPoint
                {
                    ScrollSpeed = effective,
                });
            }
        }

        private void populateBeatmapObjects(Beatmap beatmap, DecodedBeatmapObjects objects)
        {
            beatmap.HitObjects.AddRange(objects.HitObjects);
            beatmap.BeatmapInfo.Metadata.Tags = buildFeatureTags(objects.HitObjects);
        }

        private void populateBmsBeatmap(Beatmap beatmap, DecodedBeatmapObjects objects)
        {
            if (beatmap is BMSBeatmap bmsBeatmap)
            {
                bmsBeatmap.TotalColumns = laneCount;
                bmsBeatmap.BackgroundSoundEvents.AddRange(objects.BackgroundEvents);
                bmsBeatmap.BgaEvents.AddRange(bgaEvents.OrderBy(e => e.Time));
                bmsBeatmap.ScrollEvents.AddRange(buildEffectiveScrollEvents());
                bmsBeatmap.StopEvents.AddRange(stopEvents.OrderBy(e => e.Time));
                bmsBeatmap.MineNotes.AddRange(objects.MineNotes);
                bmsBeatmap.HiddenNotes.AddRange(objects.HiddenNotes);

                if (objects.BackgroundEvents.Count > 0)
                {
                    beatmap.BeatmapInfo.Metadata.AudioFile = objects.BackgroundEvents[0].Filename;
                    beatmap.BeatmapInfo.Metadata.PreviewTime = (int)Math.Max(0, objects.BackgroundEvents[0].Time);
                }
                else if (wavList.Count > 0)
                {
                    string first = wavList.FirstOrDefault(f => !string.IsNullOrEmpty(f)) ?? string.Empty;

                    if (!string.IsNullOrEmpty(first))
                        beatmap.BeatmapInfo.Metadata.AudioFile = first;
                }
            }
        }

        private void applyDifficulty(Beatmap beatmap)
        {
            beatmap.Difficulty.CircleSize = laneCount;
            beatmap.Difficulty.OverallDifficulty = mapRankToOD(rank);
            beatmap.Difficulty.DrainRate = 7;
        }

        private List<SectionData> buildSections()
        {
            var sections = new List<SectionData>(maxMeasure + 1);
            SectionData? prev = null;

            for (int i = 0; i <= maxMeasure; i++)
            {
                List<string> lines = measureLines[i] ?? new List<string>();
                var section = new SectionData(this, prev, lines);
                sections.Add(section);
                prev = section;
            }

            return sections;
        }

        private void makeTimeLines(SectionData section, BmsMode mode)
        {
            Timeline baseTimeline = getTimeLine(section.SectionNum);

            // Channel 06 is a POOR animation sequence placed at the measure start (500 ms total in lr2oraja).
            if (section.Poor.Length > 0)
            {
                double baseTime = baseTimeline.TimeMicro / 1000.0;

                for (int i = 0; i < section.Poor.Length; i++)
                {
                    int id = section.Poor[i];

                    if (id == 0)
                        continue;

                    double time = baseTime + i * 500.0 / section.Poor.Length;
                    bgaEvents.Add(new BmsBgaEvent(time, BmsBgaLayer.Poor, id, resolveBgaFilename(id)));
                }
            }

            SortedDictionary<double, double>.Enumerator bpmEnum = section.BpmChange.GetEnumerator();
            SortedDictionary<double, double>.Enumerator stopEnum = section.Stop.GetEnumerator();
            SortedDictionary<double, double>.Enumerator scrollEnum = section.Scroll.GetEnumerator();
            bool hasBpm = bpmEnum.MoveNext();
            bool hasStop = stopEnum.MoveNext();
            bool hasScroll = scrollEnum.MoveNext();

            while (hasBpm || hasStop || hasScroll)
            {
                double bc = hasBpm ? bpmEnum.Current.Key : 2;
                double st = hasStop ? stopEnum.Current.Key : 2;
                double sc = hasScroll ? scrollEnum.Current.Key : 2;

                if (sc <= st && sc <= bc)
                {
                    double value = scrollEnum.Current.Value;
                    Timeline tl = getTimeLine(section.SectionNum + sc * section.Rate);
                    tl.Scroll = value;
                    scrollEvents.Add(new BmsScrollEvent(tl.TimeMicro / 1000.0, value));
                    hasScroll = scrollEnum.MoveNext();
                }
                else if (bc <= st)
                {
                    double bpm = bpmEnum.Current.Value;
                    Timeline tl = getTimeLine(section.SectionNum + bc * section.Rate);
                    tl.Bpm = bpm;
                    bpmTimelineChanges.Add((tl.TimeMicro, bpm));
                    hasBpm = bpmEnum.MoveNext();
                }
                else if (st <= 1)
                {
                    double stopValue = stopEnum.Current.Value;
                    Timeline tl = getTimeLine(section.SectionNum + st * section.Rate);
                    long stopMicro = (long)(1000.0 * 1000 * 60 * 4 * stopValue / tl.Bpm);
                    tl.StopMicro = stopMicro;
                    stopEvents.Add(new BmsStopEvent(tl.TimeMicro / 1000.0, stopMicro / 1000.0));
                    hasStop = stopEnum.MoveNext();
                }
                else
                {
                    // Out-of-range stop position (> 1 measure): skip rather than looping forever like jbms-parser.
                    hasStop = stopEnum.MoveNext();
                }
            }

            foreach (string line in section.ChannelLines)
            {
                if (line.Length < 6)
                    continue;

                int channelValue = parseInt36(line[4], line[5]);

                if (!TryDescribeChannel(channelValue, mode, out BmsChannelInfo channelInfo))
                    continue;

                if (channelInfo.Kind is BmsChannelKind.VisibleNote or BmsChannelKind.InvisibleNote or BmsChannelKind.LongNote or BmsChannelKind.Mine)
                {
                    if (channelInfo.Lane < 0)
                        continue;

                    switch (channelInfo.Kind)
                    {
                        case BmsChannelKind.VisibleNote:
                            processNormalChannel(line, section, channelInfo.Lane);
                            break;

                        case BmsChannelKind.InvisibleNote:
                            processInvisibleChannel(line, section, channelInfo.Lane);
                            break;

                        case BmsChannelKind.LongNote:
                            processLongChannel(line, section, channelInfo.Lane);
                            break;

                        case BmsChannelKind.Mine:
                            processMineChannel(line, section, channelInfo.Lane);
                            break;

                        default:
                            continue;
                    }

                    continue;
                }

                switch (channelInfo.Kind)
                {
                    case BmsChannelKind.BackgroundSound:
                        processBgmChannel(line, section);
                        break;

                    case BmsChannelKind.BgaBase:
                        processBgaChannel(line, section, BmsBgaLayer.Base);
                        break;

                    case BmsChannelKind.BgaLayer:
                        processBgaChannel(line, section, BmsBgaLayer.Layer);
                        break;

                    default:
                        continue;
                }
            }
        }

        private Timeline getTimeLine(double section)
        {
            if (tryGetTimeline(section, out Timeline? existing))
                return existing!;

            int index = findLowerIndex(section);

            if (index < 0)
                throw new InvalidOperationException("BMS timeline lookup failed: no earlier timeline exists.");

            double lowerKey = timelines.Keys[index];
            TimelineCache lower = timelines.Values[index];
            double scroll = lower.Timeline.Scroll;
            double bpm = lower.Timeline.Bpm;
            double time = lower.TimeRawUs + lower.Timeline.StopMicro + (240000.0 * 1000 * (section - lowerKey)) / bpm;
            var timeline = new Timeline(section, (long)time, laneCount)
            {
                Bpm = bpm,
                Scroll = scroll,
            };
            timelines.Add(section, new TimelineCache(time, timeline));
            return timeline;
        }

        private bool tryGetTimeline(double section, out Timeline? timeline)
        {
            int lo = 0;
            int hi = timelines.Count - 1;

            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                double key = timelines.Keys[mid];

                if (key == section)
                {
                    timeline = timelines.Values[mid].Timeline;
                    return true;
                }

                if (key < section)
                    lo = mid + 1;
                else
                    hi = mid - 1;
            }

            timeline = null;
            return false;
        }

        private int findLowerIndex(double section)
        {
            int lo = 0;
            int hi = timelines.Count - 1;
            int answer = -1;

            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);

                if (timelines.Keys[mid] < section)
                {
                    answer = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            return answer;
        }
    }
}

