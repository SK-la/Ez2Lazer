// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.Objects.Legacy;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Decoder for BMS/BME/BML/PMS file formats.
    /// </summary>
    /// <remarks>
    /// Mirrors the decoding semantics of lr2oraja's jbms-parser (<c>BMSDecoder</c> / <c>Section</c> / <c>TimeLine</c>):
    /// <list type="bullet">
    /// <item><description>#RANDOM / #IF / #ENDIF / #ENDRANDOM control flow.</description></item>
    /// <item><description>Section (measure) based timelines with BPM, STOP and SCROLL changes, including measure rate (#02).</description></item>
    /// <item><description>Mode inference from note channels (5K/7K/10K/14K/POPN 9K) and channel assignment tables.</description></item>
    /// <item><description>Long notes (LN channels and #LNOBJ), invisible notes, mine notes and BGA references.</description></item>
    /// </list>
    /// Some decoded outputs (BGA, SCROLL, mines, invisible notes) currently have no gameplay consumer; they are exposed on
    /// <see cref="BMSBeatmap"/> for parity and future use.
    /// </remarks>
    public class BMSBeatmapDecoder : Decoder<Beatmap>
    {
        private const int lane_autoplay = 1;
        private const int section_rate = 2;
        private const int bpm_change = 3;
        private const int bga_play = 4;
        private const int poor_play = 6;
        private const int layer_play = 7;
        private const int bpm_change_extend = 8;
        private const int stop_play = 9;
        private const int scroll_play = 28 * 36 + 12;

        // Note channel bases, as base-36 channel values: 11, 21, 31, 41, 51, 61, D1, E1.
        private const int p1_key_base = 1 * 36 + 1;
        private const int p2_key_base = 2 * 36 + 1;
        private const int p1_invisible_key_base = 3 * 36 + 1;
        private const int p2_invisible_key_base = 4 * 36 + 1;
        private const int p1_long_key_base = 5 * 36 + 1;
        private const int p2_long_key_base = 6 * 36 + 1;
        private const int p1_mine_key_base = 13 * 36 + 1;
        private const int p2_mine_key_base = 14 * 36 + 1;

        private static readonly int[] note_channel_bases =
        {
            p1_key_base, p2_key_base, p1_invisible_key_base, p2_invisible_key_base,
            p1_long_key_base, p2_long_key_base, p1_mine_key_base, p2_mine_key_base,
        };

        private static readonly int[] channel_assign_beat5 = { 0, 1, 2, 3, 4, 5, -1, -1, -1, 6, 7, 8, 9, 10, 11, -1, -1, -1 };
        private static readonly int[] channel_assign_beat7 = { 0, 1, 2, 3, 4, 7, -1, 5, 6, 8, 9, 10, 11, 12, 15, -1, 13, 14 };
        private static readonly int[] channel_assign_popn = { 0, 1, 2, 3, 4, -1, -1, -1, -1, -1, 5, 6, 7, 8, -1, -1, -1, -1 };

        private static readonly string[] header_commands =
        {
            "PLAYER", "GENRE", "TITLE", "SUBTITLE", "ARTIST", "SUBARTIST", "PLAYLEVEL", "RANK", "DEFEXRANK",
            "TOTAL", "VOLWAV", "STAGEFILE", "BACKBMP", "PREVIEW", "LNOBJ", "LNMODE", "DIFFICULTY", "BANNER", "COMMENT", "BASE",
        };

        private readonly Dictionary<int, double> bpm_table = new Dictionary<int, double>();
        private readonly Dictionary<int, double> stop_table = new Dictionary<int, double>();
        private readonly Dictionary<int, double> scroll_table = new Dictionary<int, double>();

        private readonly List<string> wav_list = new List<string>();
        private readonly int[] wm = new int[62 * 62];
        private readonly List<string> bga_list = new List<string>();
        private readonly int[] bm = new int[62 * 62];

        private readonly List<string>?[] measure_lines = new List<string>?[1000];
        private int max_measure;

        private readonly Stack<int> crandom = new Stack<int>();
        private readonly Stack<bool> skip = new Stack<bool>();
        private int random_occurrence;

        private int base_value = 36;
        private double initial_bpm = 130;
        private int lnobj = -1;
        private bool chart_has_scroll_directive;

        private string title = string.Empty;
        private string subtitle = string.Empty;
        private string artist = string.Empty;
        private string genre = string.Empty;
        private string stage_file = string.Empty;
        private string back_bmp = string.Empty;
        private int play_level;
        private int difficulty;
        private int rank = 2;

        private BmsMode current_mode = BmsMode.Beat5K;
        private int lane_count;

        private readonly SortedList<double, TimelineCache> timelines = new SortedList<double, TimelineCache>();
        private List<TimelineNote>?[]? ln_lists;
        private TimelineNote?[]? start_lns;

        private readonly List<BmsBgaEvent> bga_events = new List<BmsBgaEvent>();
        private readonly List<BmsScrollEvent> scroll_events = new List<BmsScrollEvent>();
        private readonly List<BmsStopEvent> stop_events = new List<BmsStopEvent>();
        private readonly List<(long TimeMicro, double Bpm)> bpm_timeline_changes = new List<(long TimeMicro, double Bpm)>();

        /// <summary>
        /// Whether the chart is a PMS file (defaults to POPN 9K mode, mirroring jbms-parser's extension check).
        /// </summary>
        public bool IsPms { get; set; }

        /// <summary>
        /// Optional per-#RANDOM choices (in directive order, 1-based) for deterministic decoding.
        /// When <c>null</c>, a random value in [1, n] is chosen like lr2oraja.
        /// </summary>
        public IReadOnlyList<int>? SelectedRandoms { get; set; }

        public BMSBeatmapDecoder()
        {
        }

        public BMSBeatmapDecoder(bool isPms, IReadOnlyList<int>? selectedRandoms = null)
        {
            IsPms = isPms;
            SelectedRandoms = selectedRandoms;
        }

        public override Beatmap CreateTemplateObject() => new BMSBeatmap();

        public static void Register()
        {
            // Register for various BMS file magic strings
            AddDecoder<Beatmap>("*----------------------", _ => new BMSBeatmapDecoder());
            AddDecoder<Beatmap>("#PLAYER", _ => new BMSBeatmapDecoder());
            AddDecoder<Beatmap>("#GENRE", _ => new BMSBeatmapDecoder());
            AddDecoder<Beatmap>("#TITLE", _ => new BMSBeatmapDecoder());
            AddDecoder<Beatmap>("#ARTIST", _ => new BMSBeatmapDecoder());
            AddDecoder<Beatmap>("#BPM", _ => new BMSBeatmapDecoder());
            AddDecoder<Beatmap>("#PLAYLEVEL", _ => new BMSBeatmapDecoder());
        }

        protected override void ParseStreamInto(LineBufferedReader stream, bool isPrimaryStream, Beatmap beatmap)
            => ParseLines(BmsChartTextEncoding.ReadLines(stream), beatmap);

        /// <summary>
        /// Parses already-decoded chart lines.
        /// </summary>
        /// <remarks>
        /// <see cref="LineBufferedReader"/> always decodes as UTF-8, which corrupts Shift-JIS/GBK charts and
        /// with them the <c>#WAV</c>/<c>#BMP</c> filenames that must match the files on disk. Decoding is
        /// therefore resolved before parsing; callers holding correct text can use this directly.
        /// </remarks>
        public void ParseLines(IEnumerable<string> lines, Beatmap beatmap)
        {
            resetState();

            var scanCancellation = BmsAnalyticsScanContext.ActiveCancellation;

            foreach (string rawLine in lines)
            {
                if (scanCancellation.IsCancellationRequested)
                    throw new OperationCanceledException(scanCancellation);

                string line = rawLine.Trim();

                if (line.Length < 2 || line[0] != '#')
                    continue;

                scanLine(line);
            }

            buildBeatmap(beatmap);
        }

        private void resetState()
        {
            wav_list.Clear();
            bga_list.Clear();
            Array.Fill(wm, -2);
            Array.Fill(bm, -2);
            bpm_table.Clear();
            stop_table.Clear();
            scroll_table.Clear();
            Array.Clear(measure_lines, 0, measure_lines.Length);
            max_measure = 0;
            crandom.Clear();
            skip.Clear();
            random_occurrence = 0;
            base_value = 36;
            initial_bpm = 130;
            lnobj = -1;
            chart_has_scroll_directive = false;
            title = string.Empty;
            subtitle = string.Empty;
            artist = string.Empty;
            genre = string.Empty;
            stage_file = string.Empty;
            back_bmp = string.Empty;
            play_level = 0;
            difficulty = 0;
            rank = 2;
            current_mode = IsPms ? BmsMode.Popn9K : BmsMode.Beat5K;
            lane_count = 0;
            timelines.Clear();
            ln_lists = null;
            start_lns = null;
            bga_events.Clear();
            scroll_events.Clear();
            stop_events.Clear();
            bpm_timeline_changes.Clear();
        }

        private void scanLine(string line)
        {
            if (line.StartsWith("#SCROLL", StringComparison.OrdinalIgnoreCase))
                chart_has_scroll_directive = true;

            if (matchesReserveWord(line, "RANDOM"))
            {
                handleRandom(line);
                return;
            }

            if (matchesReserveWord(line, "IF"))
            {
                handleIf(line);
                return;
            }

            if (matchesReserveWord(line, "ENDIF"))
            {
                if (skip.Count > 0)
                    skip.Pop();

                return;
            }

            if (matchesReserveWord(line, "ENDRANDOM"))
            {
                if (crandom.Count > 0)
                    crandom.Pop();

                return;
            }

            if (skip.Count > 0 && skip.Peek())
                return;

            char c = line[1];

            if (c >= '0' && c <= '9' && line.Length > 6)
            {
                char c2 = line[2];
                char c3 = line[3];

                if (c2 >= '0' && c2 <= '9' && c3 >= '0' && c3 <= '9')
                {
                    int measure = (c - '0') * 100 + (c2 - '0') * 10 + (c3 - '0');
                    List<string> list = measure_lines[measure] ??= new List<string>();
                    list.Add(line);

                    if (measure > max_measure)
                        max_measure = measure;
                }

                return;
            }

            if (matchesReserveWord(line, "BPM"))
            {
                handleBpm(line);
                return;
            }

            if (matchesReserveWord(line, "WAV"))
            {
                handleWav(line);
                return;
            }

            if (matchesReserveWord(line, "BMP"))
            {
                handleBmp(line);
                return;
            }

            if (matchesReserveWord(line, "STOP"))
            {
                handleStop(line);
                return;
            }

            if (matchesReserveWord(line, "SCROLL"))
            {
                handleScroll(line);
                return;
            }

            foreach (string command in header_commands)
            {
                if (line.Length > command.Length + 2 && matchesReserveWord(line, command))
                {
                    applyHeaderCommand(command, line.Substring(command.Length + 2).Trim());
                    return;
                }
            }
        }

        private static bool matchesReserveWord(string line, string word)
        {
            int len = word.Length;

            if (line.Length <= len)
                return false;

            for (int i = 0; i < len; i++)
            {
                char c = line[i + 1];
                char c2 = word[i];

                if (c != c2 && c != c2 + 32)
                    return false;
            }

            return true;
        }

        private void handleRandom(string line)
        {
            if (line.Length <= 8)
                return;

            if (!int.TryParse(line.Substring(8).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int r))
                return;

            random_occurrence++;

            int chosen;

            if (SelectedRandoms != null)
            {
                int index = random_occurrence - 1;
                chosen = index < SelectedRandoms.Count ? SelectedRandoms[index] : 1;
            }
            else
            {
                chosen = r < 1 ? 1 : Random.Shared.Next(1, r + 1);
            }

            crandom.Push(chosen);
        }

        private void handleIf(string line)
        {
            if (crandom.Count == 0 || line.Length <= 4)
                return;

            if (int.TryParse(line.Substring(4).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            {
                bool parentSkipped = skip.Count > 0 && skip.Peek();
                skip.Push(parentSkipped || crandom.Peek() != value);
            }
        }

        private void handleBpm(string line)
        {
            if (line.Length > 4 && line[4] == ' ')
            {
                if (line.Length > 5
                    && double.TryParse(line.Substring(5).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm)
                    && bpm > 0)
                {
                    initial_bpm = bpm;
                }

                return;
            }

            if (line.Length < 7)
                return;

            int id = parsePair(line, 4, base_value);

            if (id < 0)
                return;

            if (double.TryParse(line.Substring(7).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double extendedBpm) && extendedBpm > 0)
                bpm_table[id] = extendedBpm;
        }

        private void handleWav(string line)
        {
            if (line.Length < 8)
                return;

            int id = parsePair(line, 4, base_value);

            if (id < 0)
                return;

            string file = line.Substring(7).Trim().Replace('\\', '/');
            wm[id] = wav_list.Count;
            wav_list.Add(file);
        }

        private void handleBmp(string line)
        {
            if (line.Length < 8)
                return;

            int id = parsePair(line, 4, base_value);

            if (id < 0)
                return;

            string file = line.Substring(7).Trim().Replace('\\', '/');
            bm[id] = bga_list.Count;
            bga_list.Add(file);
        }

        private void handleStop(string line)
        {
            if (line.Length < 9)
                return;

            int id = parsePair(line, 5, base_value);

            if (id < 0)
                return;

            if (!double.TryParse(line.Substring(8).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                return;

            double stop = value / 192.0;

            if (stop < 0)
                stop = Math.Abs(stop);

            stop_table[id] = stop;
        }

        private void handleScroll(string line)
        {
            if (line.Length < 11)
                return;

            int id = parsePair(line, 7, base_value);

            if (id < 0)
                return;

            if (double.TryParse(line.Substring(10).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double scroll))
                scroll_table[id] = scroll;
        }

        private void applyHeaderCommand(string command, string value)
        {
            switch (command)
            {
                case "GENRE":
                    genre = value;
                    break;

                case "TITLE":
                    title = value;
                    break;

                case "SUBTITLE":
                    subtitle = value;
                    break;

                case "ARTIST":
                    artist = value;
                    break;

                case "PLAYLEVEL":
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out play_level);
                    break;

                case "RANK":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedRank) && parsedRank >= 0 && parsedRank < 5)
                        rank = parsedRank;
                    break;

                case "STAGEFILE":
                    stage_file = value.Replace('\\', '/');
                    break;

                case "BACKBMP":
                    back_bmp = value.Replace('\\', '/');
                    break;

                case "LNOBJ":
                    if (value.Length >= 2)
                    {
                        int parsedLnObj = parsePair(value, 0, base_value);

                        if (parsedLnObj >= 0)
                            lnobj = parsedLnObj;
                    }

                    break;

                case "DIFFICULTY":
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out difficulty);
                    break;

                case "BASE":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedBase) && parsedBase == 62)
                        base_value = 62;
                    break;

                // PLAYER / DEFEXRANK / TOTAL / VOLWAV / PREVIEW / SUBARTIST / LNMODE / BANNER / COMMENT:
                // parsed for compatibility but not retained (jbms-parser only uses them for display/warnings,
                // and LR2oraja suppresses LNMODE).
            }
        }

        private void processDataPositive(string line, Action<double, int> processor)
        {
            int baseVal = base_value;
            int colon = line.IndexOf(':');

            if (colon < 0)
                return;

            int findex = colon + 1;
            int split = (line.Length - findex) / 2;

            for (int i = 0; i < split; i++)
            {
                int result = parsePair(line, findex + i * 2, baseVal);

                if (result > 0)
                    processor(split == 0 ? 0 : (double)i / split, result);
            }
        }

        private static int parsePair(string s, int index, int baseValue)
        {
            if (index < 0 || index + 1 >= s.Length)
                return -1;

            return baseValue == 62
                ? parseInt62(s[index], s[index + 1])
                : parseInt36(s[index], s[index + 1]);
        }

        private static int parseInt36(char c1, char c2)
        {
            int high = parseDigit36(c1);
            int low = parseDigit36(c2);

            if (high < 0 || low < 0)
                return -1;

            return high * 36 + low;
        }

        private static int parseDigit36(char c)
        {
            if (c >= '0' && c <= '9')
                return c - '0';

            if (c >= 'a' && c <= 'z')
                return c - 'a' + 10;

            if (c >= 'A' && c <= 'Z')
                return c - 'A' + 10;

            return -1;
        }

        private static int parseInt62(char c1, char c2)
        {
            int high = parseDigit62(c1);
            int low = parseDigit62(c2);

            if (high < 0 || low < 0)
                return -1;

            return high * 62 + low;
        }

        private static int parseDigit62(char c)
        {
            if (c >= '0' && c <= '9')
                return c - '0';

            if (c >= 'A' && c <= 'Z')
                return c - 'A' + 10;

            if (c >= 'a' && c <= 'z')
                return c - 'a' + 36;

            return -1;
        }

        private static string toBase62(int decimalValue)
        {
            char[] chars = new char[2];

            for (int i = 0; i < 2; i++)
            {
                int mod = decimalValue % 62;

                if (mod < 10)
                    chars[i] = (char)('0' + mod);
                else if (mod < 36)
                    chars[i] = (char)('A' + (mod - 10));
                else
                    chars[i] = (char)('a' + (mod - 36));

                decimalValue /= 62;
            }

            Array.Reverse(chars);
            return new string(chars);
        }

        private void buildBeatmap(Beatmap beatmap)
        {
            List<SectionData> sections = buildSections();
            lane_count = getKeyCount(current_mode);
            ln_lists = new List<TimelineNote>?[lane_count];
            start_lns = new TimelineNote?[lane_count];

            var baseTimeline = new Timeline(0, 0, lane_count)
            {
                Bpm = initial_bpm,
                Scroll = 1.0,
            };
            timelines.Add(0.0, new TimelineCache(0.0, baseTimeline));

            foreach (SectionData section in sections)
                makeTimeLines(section, current_mode);

            // Unpaired LN starts are discarded at chart end (same as jbms-parser's lnendstatus cleanup).
            for (int lane = 0; lane < lane_count; lane++)
            {
                TimelineNote? start = start_lns![lane];

                if (start == null || start.Section == double.Epsilon)
                    continue;

                if (tryGetTimeline(start.Section, out Timeline? timeline))
                    timeline!.Notes[lane] = null;
            }

            var hitObjects = new List<BMSHitObject>();
            var backgroundEvents = new List<BmsBackgroundSoundEvent>();
            var mineNotes = new List<BmsMineNote>();
            var hiddenNotes = new List<BmsHiddenNote>();

            foreach (KeyValuePair<double, TimelineCache> entry in timelines)
            {
                Timeline timeline = entry.Value.Timeline;
                double time = timeline.TimeMicro / 1000.0;

                for (int lane = 0; lane < lane_count; lane++)
                {
                    TimelineNote? note = timeline.Notes[lane];
                    int column = keyToColumn(lane, current_mode);
                    bool isScratch = isScratchKey(lane, current_mode);

                    if (note != null)
                    {
                        switch (note.Kind)
                        {
                            case TimelineNoteKind.Normal:
                                hitObjects.Add(new BMSNote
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
                                    hitObjects.Add(new BMSHoldNote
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
                                mineNotes.Add(new BmsMineNote(time, column, note.Damage, isScratch));
                                break;
                        }
                    }

                    TimelineNote? hidden = timeline.HiddenNotes[lane];

                    if (hidden != null)
                        hiddenNotes.Add(new BmsHiddenNote(time, column, resolveWavFilename(hidden.WavIndex), isScratch));
                }

                foreach (TimelineNote background in timeline.BackgroundNotes)
                {
                    string? filename = resolveWavFilename(background.WavIndex);

                    if (string.IsNullOrEmpty(filename))
                        continue;

                    backgroundEvents.Add(new BmsBackgroundSoundEvent(time, filename, background.IsPrimaryBgm));
                }
            }

            backgroundEvents = backgroundEvents.OrderBy(e => e.Time).ToList();

            // Metadata
            beatmap.BeatmapInfo.Metadata.Title = title;
            beatmap.BeatmapInfo.Metadata.TitleUnicode = title;
            beatmap.BeatmapInfo.Metadata.Artist = artist;
            beatmap.BeatmapInfo.Metadata.ArtistUnicode = artist;
            beatmap.BeatmapInfo.Metadata.Author.Username = "Ez2Lazer BMSDecoder";
            beatmap.BeatmapInfo.Metadata.Source = "BMS Import";
            beatmap.BeatmapInfo.Ruleset = new BMSRuleset().RulesetInfo;
            beatmap.BeatmapInfo.DifficultyName = getDifficultyName();

            string backgroundFile = !string.IsNullOrEmpty(stage_file) ? stage_file : back_bmp;

            if (!string.IsNullOrEmpty(backgroundFile))
                beatmap.BeatmapInfo.Metadata.BackgroundFile = backgroundFile;

            // Timing points: initial BPM plus every effective BPM change from the decoded timelines.
            // Changes landing on the same time collapse to the last one, and changes that repeat the
            // current BPM are omitted (matching jbms-parser's per-timeline BPM values).
            var bpmByTime = new SortedDictionary<double, double>();
            bpmByTime[0] = initial_bpm;

            foreach ((long timeMicro, double bpm) in bpm_timeline_changes)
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

            beatmap.HitObjects.AddRange(hitObjects);
            beatmap.BeatmapInfo.Metadata.Tags = buildFeatureTags(hitObjects);

            if (beatmap is BMSBeatmap bmsBeatmap)
            {
                bmsBeatmap.TotalColumns = lane_count;
                bmsBeatmap.BackgroundSoundEvents.AddRange(backgroundEvents);
                bmsBeatmap.BgaEvents.AddRange(bga_events.OrderBy(e => e.Time));
                bmsBeatmap.ScrollEvents.AddRange(buildEffectiveScrollEvents());
                bmsBeatmap.StopEvents.AddRange(stop_events.OrderBy(e => e.Time));
                bmsBeatmap.MineNotes.AddRange(mineNotes);
                bmsBeatmap.HiddenNotes.AddRange(hiddenNotes);

                if (backgroundEvents.Count > 0)
                {
                    beatmap.BeatmapInfo.Metadata.AudioFile = backgroundEvents[0].Filename;
                    beatmap.BeatmapInfo.Metadata.PreviewTime = (int)Math.Max(0, backgroundEvents[0].Time);
                }
                else if (wav_list.Count > 0)
                {
                    string first = wav_list.FirstOrDefault(f => !string.IsNullOrEmpty(f)) ?? string.Empty;

                    if (!string.IsNullOrEmpty(first))
                        beatmap.BeatmapInfo.Metadata.AudioFile = first;
                }
            }

            beatmap.Difficulty.CircleSize = lane_count;
            beatmap.Difficulty.OverallDifficulty = mapRankToOD(rank);
            beatmap.Difficulty.DrainRate = 7;
        }

        private List<SectionData> buildSections()
        {
            var sections = new List<SectionData>(max_measure + 1);
            SectionData? prev = null;

            for (int i = 0; i <= max_measure; i++)
            {
                List<string> lines = measure_lines[i] ?? new List<string>();
                var section = new SectionData(this, prev, lines);
                sections.Add(section);
                prev = section;
            }

            return sections;
        }

        private void makeTimeLines(SectionData section, BmsMode mode)
        {
            Timeline baseTimeline = getTimeLine(section.SectionNum);
            baseTimeline.SectionLine = true;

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
                    bga_events.Add(new BmsBgaEvent(time, BmsBgaLayer.Poor, id, resolveBgaFilename(id)));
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
                    scroll_events.Add(new BmsScrollEvent(tl.TimeMicro / 1000.0, value));
                    hasScroll = scrollEnum.MoveNext();
                }
                else if (bc <= st)
                {
                    double bpm = bpmEnum.Current.Value;
                    Timeline tl = getTimeLine(section.SectionNum + bc * section.Rate);
                    tl.Bpm = bpm;
                    bpm_timeline_changes.Add((tl.TimeMicro, bpm));
                    hasBpm = bpmEnum.MoveNext();
                }
                else if (st <= 1)
                {
                    double stopValue = stopEnum.Current.Value;
                    Timeline tl = getTimeLine(section.SectionNum + st * section.Rate);
                    long stopMicro = (long)(1000.0 * 1000 * 60 * 4 * stopValue / tl.Bpm);
                    tl.StopMicro = stopMicro;
                    stop_events.Add(new BmsStopEvent(tl.TimeMicro / 1000.0, stopMicro / 1000.0));
                    hasStop = stopEnum.MoveNext();
                }
                else
                {
                    // Out-of-range stop position (> 1 measure): skip rather than looping forever like jbms-parser.
                    hasStop = stopEnum.MoveNext();
                }
            }

            int[] cassign = getChannelAssign(mode);

            foreach (string line in section.ChannelLines)
            {
                if (line.Length < 6)
                    continue;

                int channel = parseInt36(line[4], line[5]);
                int tmpkey = 0;

                if (channel >= p1_key_base && channel < p1_key_base + 9)
                {
                    tmpkey = cassign[channel - p1_key_base];
                    channel = p1_key_base;
                }
                else if (channel >= p2_key_base && channel < p2_key_base + 9)
                {
                    tmpkey = cassign[channel - p2_key_base + 9];
                    channel = p1_key_base;
                }
                else if (channel >= p1_invisible_key_base && channel < p1_invisible_key_base + 9)
                {
                    tmpkey = cassign[channel - p1_invisible_key_base];
                    channel = p1_invisible_key_base;
                }
                else if (channel >= p2_invisible_key_base && channel < p2_invisible_key_base + 9)
                {
                    tmpkey = cassign[channel - p2_invisible_key_base + 9];
                    channel = p1_invisible_key_base;
                }
                else if (channel >= p1_long_key_base && channel < p1_long_key_base + 9)
                {
                    tmpkey = cassign[channel - p1_long_key_base];
                    channel = p1_long_key_base;
                }
                else if (channel >= p2_long_key_base && channel < p2_long_key_base + 9)
                {
                    tmpkey = cassign[channel - p2_long_key_base + 9];
                    channel = p1_long_key_base;
                }
                else if (channel >= p1_mine_key_base && channel < p1_mine_key_base + 9)
                {
                    tmpkey = cassign[channel - p1_mine_key_base];
                    channel = p1_mine_key_base;
                }
                else if (channel >= p2_mine_key_base && channel < p2_mine_key_base + 9)
                {
                    tmpkey = cassign[channel - p2_mine_key_base + 9];
                    channel = p1_mine_key_base;
                }

                int key = tmpkey;

                if (key == -1)
                    continue;

                switch (channel)
                {
                    case p1_key_base:
                        processNormalChannel(line, section, key);
                        break;

                    case p1_invisible_key_base:
                        processInvisibleChannel(line, section, key);
                        break;

                    case p1_long_key_base:
                        processLongChannel(line, section, key);
                        break;

                    case p1_mine_key_base:
                        processMineChannel(line, section, key);
                        break;

                    case lane_autoplay:
                        processBgmChannel(line, section);
                        break;

                    case bga_play:
                        processBgaChannel(line, section, BmsBgaLayer.Base);
                        break;

                    case layer_play:
                        processBgaChannel(line, section, BmsBgaLayer.Layer);
                        break;
                }
            }
        }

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
                bga_events.Add(new BmsBgaEvent(tl.TimeMicro / 1000.0, layer, data, resolveBgaFilename(data)));
            });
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
            var timeline = new Timeline(section, (long)time, lane_count)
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

        private static int getKeyCount(BmsMode mode) => mode switch
        {
            BmsMode.Beat5K => 6,
            BmsMode.Beat7K => 8,
            BmsMode.Beat10K => 12,
            BmsMode.Beat14K => 16,
            BmsMode.Popn9K => 9,
            _ => 8,
        };

        private static int[] getChannelAssign(BmsMode mode) => mode == BmsMode.Popn9K
            ? channel_assign_popn
            : mode is BmsMode.Beat7K or BmsMode.Beat14K
                ? channel_assign_beat7
                : channel_assign_beat5;

        /// <summary>
        /// Maps a jbms-parser lane index to the osu gameplay column, matching <see cref="BmsLaneMapping"/>'s
        /// layout (scratch lanes sit at the edges, key lanes stay in reading order).
        /// </summary>
        private static int keyToColumn(int key, BmsMode mode) => mode switch
        {
            BmsMode.Beat5K => key == 5 ? 0 : key + 1,
            BmsMode.Beat7K => key == 7 ? 0 : key + 1,
            BmsMode.Beat10K => key < 6 ? (key == 5 ? 0 : key + 1) : key,
            BmsMode.Beat14K => key < 8 ? (key == 7 ? 0 : key + 1) : key,
            BmsMode.Popn9K => key,
            _ => key,
        };

        private static bool isScratchKey(int key, BmsMode mode) => mode switch
        {
            BmsMode.Beat5K => key == 5,
            BmsMode.Beat7K => key == 7,
            BmsMode.Beat10K => key == 5 || key == 11,
            BmsMode.Beat14K => key == 7 || key == 15,
            _ => false,
        };

        /// <summary>
        /// Collapses the raw SCROLL channel events into effective scroll transitions (the default scroll is 1.0;
        /// events that repeat the current value or land on the same time are folded like jbms-parser timelines).
        /// </summary>
        private IEnumerable<BmsScrollEvent> buildEffectiveScrollEvents()
        {
            var byTime = new SortedDictionary<double, double>();

            foreach (BmsScrollEvent scrollEvent in scroll_events)
                byTime[scrollEvent.Time] = scrollEvent.Value;

            double previousValue = 1.0;

            foreach (KeyValuePair<double, double> point in byTime)
            {
                if (point.Value == previousValue)
                    continue;

                previousValue = point.Value;
                yield return new BmsScrollEvent(point.Key, point.Value);
            }
        }

        private string buildFeatureTags(List<BMSHitObject> notes)
        {
            var tags = new List<string> { "bms" };

            if (!string.IsNullOrWhiteSpace(genre))
                tags.Add(genre.Trim());

            if (notes.Exists(static n => n is BMSHoldNote))
                tags.Add("ln");

            if (stop_events.Count > 0)
                tags.Add("stop");

            if (chart_has_scroll_directive || scroll_events.Count > 0)
                tags.Add("scroll");

            if (bga_events.Count > 0)
                tags.Add("bga");

            return string.Join(' ', tags);
        }

        private string getDifficultyName()
        {
            string name = difficulty switch
            {
                1 => "Beginner",
                2 => "Normal",
                3 => "Hyper",
                4 => "Another",
                5 => "Insane",
                _ => $"Level {play_level}",
            };

            if (!string.IsNullOrEmpty(subtitle))
                name = $"{subtitle} [{name}]";

            return name;
        }

        private static float mapRankToOD(int bmsRank)
        {
            // BMS RANK: 0=very hard, 1=hard, 2=normal, 3=easy
            // Map to OD: higher OD = tighter windows
            return bmsRank switch
            {
                0 => 9f,
                1 => 8f,
                2 => 7f,
                3 => 5f,
                _ => 7f,
            };
        }

        private enum BmsMode
        {
            Beat5K,
            Beat7K,
            Beat10K,
            Beat14K,
            Popn9K,
        }

        private enum TimelineNoteKind
        {
            Normal,
            Long,
            Hidden,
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

                    int channel = parseInt36(line[4], line[5]);

                    switch (channel)
                    {
                        case lane_autoplay:
                        case bga_play:
                        case layer_play:
                            ChannelLines.Add(line);
                            break;

                        case section_rate:
                        {
                            int colon = line.IndexOf(':');

                            if (colon >= 0 && colon + 1 < line.Length
                                && double.TryParse(line.Substring(colon + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double rate))
                            {
                                Rate = rate;
                            }

                            break;
                        }

                        case bpm_change:
                            owner.processDataPositive(line, (pos, data) =>
                            {
                                int value = data;

                                if (owner.base_value == 62)
                                {
                                    int converted = parsePair(toBase62(value), 0, 36);

                                    if (converted >= 0)
                                        value = converted;
                                }

                                BpmChange[pos] = (double)(value / 36) * 16 + (value % 36);
                            });
                            break;

                        case poor_play:
                            Poor = buildPoor(line);
                            break;

                        case bpm_change_extend:
                            owner.processDataPositive(line, (pos, data) =>
                            {
                                if (owner.bpm_table.TryGetValue(data, out double bpm))
                                    BpmChange[pos] = bpm;
                            });
                            break;

                        case stop_play:
                            owner.processDataPositive(line, (pos, data) =>
                            {
                                if (owner.stop_table.TryGetValue(data, out double stopValue))
                                    Stop[pos] = stopValue;
                            });
                            break;

                        case scroll_play:
                            owner.processDataPositive(line, (pos, data) =>
                            {
                                if (owner.scroll_table.TryGetValue(data, out double scrollValue))
                                    Scroll[pos] = scrollValue;
                            });
                            break;
                    }

                    int baseChannel = 0;
                    int offset = -1;

                    foreach (int ch in note_channel_bases)
                    {
                        if (channel >= ch && channel <= ch + 8)
                        {
                            baseChannel = ch;
                            offset = channel - ch;
                            ChannelLines.Add(line);
                            break;
                        }
                    }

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
                    if (baseChannel == p2_key_base || baseChannel == p2_invisible_key_base
                        || baseChannel == p2_long_key_base || baseChannel == p2_mine_key_base)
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

                if (singleId != -1)
                    return new[] { singleId };

                return result;
            }
        }
    }
}
