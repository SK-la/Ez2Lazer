// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;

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
        private enum BmsObjectRadix
        {
            Base36 = 36,
            Base62 = 62,
        }

        // ReSharper disable InconsistentNaming
        private enum BmsHeaderCommand
        {
            PLAYER,
            GENRE,
            TITLE,
            SUBTITLE,
            ARTIST,
            SUBARTIST,
            PLAYLEVEL,
            RANK,
            DEFEXRANK,
            TOTAL,
            VOLWAV,
            STAGEFILE,
            BACKBMP,
            PREVIEW,
            LNOBJ,
            LNMODE,
            LNTYPE,
            DIFFICULTY,
            BANNER,
            COMMENT,
            BASE,
        }

        private const string bms_log_prefix = "[BMS]";
        private const int base_16 = 16;

        private static readonly (string Name, BmsHeaderCommand Command)[] header_commands = Enum.GetValues<BmsHeaderCommand>()
                                                                                                .Select(command => (Enum.GetName(command)!, command))
                                                                                                .ToArray();

        private readonly Dictionary<int, double> bpmTable = new Dictionary<int, double>();
        private readonly Dictionary<int, double> stopTable = new Dictionary<int, double>();
        private readonly Dictionary<int, double> scrollTable = new Dictionary<int, double>();

        private readonly List<string> wavList = new List<string>();
        private readonly int[] wm = new int[(int)BmsObjectRadix.Base62 * (int)BmsObjectRadix.Base62];
        private readonly List<string> bgaList = new List<string>();
        private readonly int[] bm = new int[(int)BmsObjectRadix.Base62 * (int)BmsObjectRadix.Base62];

        private readonly List<string>?[] measureLines = new List<string>?[1000];
        private int maxMeasure;

        private readonly Stack<int> crandom = new Stack<int>();
        private readonly Stack<bool> skip = new Stack<bool>();
        private int randomOccurrence;
        private readonly List<int> resolvedRandoms = new List<int>();

        private BmsObjectRadix objectRadix = BmsObjectRadix.Base36;
        private double initialBPM = 130;
        private int lnObj = -1;
        private bool chartHasScrollDirective;

        private string title = string.Empty;
        private string subtitle = string.Empty;
        private string artist = string.Empty;
        private string genre = string.Empty;
        private string stageFile = string.Empty;
        private string backBmp = string.Empty;
        private int playLevel;
        private int difficulty;
        private int rank = 2;
        private int judgementRank = 2;
        private int? defExRank;
        private BmsJudgeRankSource judgeRankSource = BmsJudgeRankSource.Default;
        private double total = 100;
        private bool hasExplicitTotal;
        private int lnType = 1;
        private int lnMode;
        private string previewFile = string.Empty;
        private string subArtist = string.Empty;
        private readonly List<double> bpmValues = new List<double>();

        private BmsMode currentMode = BmsMode.Beat5K;
        private int laneCount;

        private readonly SortedList<double, TimelineCache> timelines = new SortedList<double, TimelineCache>();
        private List<TimelineNote>?[]? lnLists;
        private TimelineNote?[]? startLns;

        private readonly List<BmsBgaEvent> bgaEvents = new List<BmsBgaEvent>();
        private readonly List<BmsScrollEvent> scrollEvents = new List<BmsScrollEvent>();
        private readonly List<BmsStopEvent> stopEvents = new List<BmsStopEvent>();
        private readonly List<(long TimeMicro, double Bpm)> bpmTimelineChanges = new List<(long TimeMicro, double Bpm)>();

        /// <summary>
        /// Whether the chart is a PMS file (defaults to POPN 9K mode, mirroring jbms-parser's extension check).
        /// </summary>
        public bool IsPms { get; set; }

        /// <summary>
        /// Optional per-#RANDOM choices (in directive order, 1-based) for deterministic decoding.
        /// When <c>null</c>, a random value in [1, n] is chosen like lr2oraja.
        /// </summary>
        public IReadOnlyList<int>? SelectedRandoms { get; set; }

        /// <summary>The 1-based #RANDOM choices actually selected during the last decode.</summary>
        public IReadOnlyList<int> ResolvedRandoms => resolvedRandoms;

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
            // A stream has no filename, so use ConfigureForPath when the chart extension is known.
            AddDecoder<Beatmap>("*----------------------", createRegisteredDecoder);
            AddDecoder<Beatmap>("#" + nameof(BmsHeaderCommand.PLAYER), createRegisteredDecoder);
            AddDecoder<Beatmap>("#" + nameof(BmsHeaderCommand.GENRE), createRegisteredDecoder);
            AddDecoder<Beatmap>("#" + nameof(BmsHeaderCommand.TITLE), createRegisteredDecoder);
            AddDecoder<Beatmap>("#" + nameof(BmsHeaderCommand.ARTIST), createRegisteredDecoder);
            AddDecoder<Beatmap>("#BPM", createRegisteredDecoder);
            AddDecoder<Beatmap>("#" + nameof(BmsHeaderCommand.PLAYLEVEL), createRegisteredDecoder);
        }

        private static Decoder createRegisteredDecoder(string magic)
        {
            return new BMSBeatmapDecoder();
        }

        public BMSBeatmapDecoder ConfigureForPath(string chartPath)
        {
            IsPms = BmsFileExtensions.IsPmsPath(chartPath);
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
            wavList.Clear();
            bgaList.Clear();
            Array.Fill(wm, -2);
            Array.Fill(bm, -2);
            bpmTable.Clear();
            stopTable.Clear();
            scrollTable.Clear();
            Array.Clear(measureLines, 0, measureLines.Length);
            maxMeasure = 0;
            crandom.Clear();
            skip.Clear();
            randomOccurrence = 0;
            resolvedRandoms.Clear();
            objectRadix = BmsObjectRadix.Base36;
            initialBPM = 130;
            lnObj = -1;
            chartHasScrollDirective = false;
            title = string.Empty;
            subtitle = string.Empty;
            artist = string.Empty;
            genre = string.Empty;
            stageFile = string.Empty;
            backBmp = string.Empty;
            subArtist = string.Empty;
            previewFile = string.Empty;
            playLevel = 0;
            difficulty = 0;
            rank = 2;
            judgementRank = 2;
            defExRank = null;
            judgeRankSource = BmsJudgeRankSource.Default;
            total = 100;
            hasExplicitTotal = false;
            lnType = 1;
            lnMode = 0;
            bpmValues.Clear();
            currentMode = IsPms ? BmsMode.PMS : BmsMode.Beat5K;
            laneCount = 0;
            timelines.Clear();
            lnLists = null;
            startLns = null;
            bgaEvents.Clear();
            scrollEvents.Clear();
            stopEvents.Clear();
            bpmTimelineChanges.Clear();
        }
    }
}
