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
    public partial class BMSBeatmapDecoder : Decoder<Beatmap>
    {
        private const string bms_log_prefix = "[BMS]";

        private static readonly string[] header_commands =
        {
            "PLAYER", "GENRE", "TITLE", "SUBTITLE", "ARTIST", "SUBARTIST", "PLAYLEVEL", "RANK", "DEFEXRANK",
            "TOTAL", "VOLWAV", "STAGEFILE", "BACKBMP", "PREVIEW", "LNOBJ", "LNMODE", "LNTYPE", "DIFFICULTY", "BANNER", "COMMENT", "BASE",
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
        private double total = 100;
        private int ln_type = 1;
        private int ln_mode;
        private string preview_file = string.Empty;
        private string subartist = string.Empty;
        private readonly List<double> bpm_values = new List<double>();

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
            // Register for common header magic. A stream does not carry a filename, so callers should set ChartExtension when known.
            AddDecoder<Beatmap>("*----------------------", createRegisteredDecoder);
            AddDecoder<Beatmap>("#PLAYER", createRegisteredDecoder);
            AddDecoder<Beatmap>("#GENRE", createRegisteredDecoder);
            AddDecoder<Beatmap>("#TITLE", createRegisteredDecoder);
            AddDecoder<Beatmap>("#ARTIST", createRegisteredDecoder);
            AddDecoder<Beatmap>("#BPM", createRegisteredDecoder);
            AddDecoder<Beatmap>("#PLAYLEVEL", createRegisteredDecoder);
        }

        private static Decoder createRegisteredDecoder(string magic)
        {
            return new BMSBeatmapDecoder();
        }

        public BMSBeatmapDecoder ConfigureForPath(string chartPath)
        {
            IsPms = string.Equals(Path.GetExtension(chartPath), ".pms", StringComparison.OrdinalIgnoreCase);
            return this;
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
            subartist = string.Empty;
            preview_file = string.Empty;
            play_level = 0;
            difficulty = 0;
            rank = 2;
            total = 100;
            ln_type = 1;
            ln_mode = 0;
            bpm_values.Clear();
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

    }
}
