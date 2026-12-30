// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// BMS-specific beatmap container.
    /// </summary>
    public class BMSBeatmap : Beatmap
    {
        /// <summary>
        /// Total number of columns in the inferred chart mode.
        /// </summary>
        public int TotalColumns { get; set; } = 8;

        /// <summary>
        /// Key mode inferred by the decoder and used to select the matching LR2 gauge table.
        /// </summary>
        public BmsMode Mode { get; set; } = BmsMode.SP;

        /// <summary>
        /// Whether this beatmap includes a scratch object in the resolved hit objects.
        /// </summary>
        public bool HasScratch { get; set; }

        /// <summary>
        /// Whether this is a Double Play beatmap (10K or 14K).
        /// </summary>
        public bool IsDoublePlay => TotalColumns is 12 or 16;

        /// <summary>Whether this chart contains at least one STOP event.</summary>
        public bool HasStopSequence { get; set; }

        /// <summary>Whether this chart contains a SCROLL change.</summary>
        public bool HasScrollChanges { get; set; }

        /// <summary>Chart subtitle used as the difficulty label source.</summary>
        public string Subtitle { get; set; } = string.Empty;

        /// <summary>Chart subartist metadata.</summary>
        public string SubArtist { get; set; } = string.Empty;

        /// <summary>Chart genre metadata.</summary>
        public string Genre { get; set; } = string.Empty;

        /// <summary>Chart difficulty number from <c>#PLAYLEVEL</c>.</summary>
        public int PlayLevel { get; set; }

        /// <summary>Raw BMS judge rank from the last <c>#RANK</c>, including values below 0 and &gt;= 5. Default 2.</summary>
        public int Rank { get; set; } = 2;

        /// <summary>
        /// The last <c>#RANK</c> accepted by the reference parser (0..4). Out-of-range <c>#RANK</c> lines are ignored
        /// for judgement, as in jbms-parser. Default 2.
        /// </summary>
        public int JudgementRank { get; set; } = 2;

        /// <summary>The last accepted <c>#DEFEXRANK</c> percentage, or null when none was accepted.</summary>
        public int? DefExRank { get; set; }

        /// <summary>Which rank command was accepted last and therefore decides the judge rank.</summary>
        public BmsJudgeRankSource JudgeRankSource { get; set; } = BmsJudgeRankSource.Default;

        /// <summary>LR2-compatible judge percentage resolved from the chart's rank commands (EASY = 100).</summary>
        public int Lr2JudgePercent => BmsLr2RankResolver.ResolveJudgePercent(JudgementRank, DefExRank, JudgeRankSource);

        /// <summary>BMS gauge total from <c>#TOTAL</c>.</summary>
        public double Total { get; set; } = 100;

        /// <summary>Whether <see cref="Total"/> came from an explicit <c>#TOTAL</c> header.</summary>
        public bool HasExplicitTotal { get; set; }

        /// <summary>Long-note encoding from <c>#LNTYPE</c> when present.</summary>
        public int LnType { get; set; } = 1;

        /// <summary>LR2-compatible value for <c>#LNMODE</c>. LR2 ignores this header and keeps the value at 0.</summary>
        public int LnMode { get; set; }

        /// <summary>Optional preview audio path from <c>#PREVIEW</c>.</summary>
        public string? PreviewFile { get; set; }

        /// <summary>Minimum BPM observed in chart definitions and timing events.</summary>
        public double MinBpm { get; set; }

        /// <summary>Maximum BPM observed in chart definitions and timing events.</summary>
        public double MaxBpm { get; set; }

        /// <summary>All WAV files declared by the chart.</summary>
        public List<string> KeySoundFiles { get; } = new List<string>();

        /// <summary>
        /// Background sound events (non-note audio).
        /// </summary>
        public List<BmsBackgroundSoundEvent> BackgroundSoundEvents { get; } = new List<BmsBackgroundSoundEvent>();

        /// <summary>
        /// Decoded BGA references (channels 04 / 06 / 07). Decoded for parity; not consumed yet.
        /// </summary>
        public List<BmsBgaEvent> BgaEvents { get; } = new List<BmsBgaEvent>();

        /// <summary>
        /// Decoded SCROLL speed changes.
        /// </summary>
        public List<BmsScrollEvent> ScrollEvents { get; } = new List<BmsScrollEvent>();

        /// <summary>
        /// Decoded STOP sequences (channel 09).
        /// </summary>
        public List<BmsStopEvent> StopEvents { get; } = new List<BmsStopEvent>();

        /// <summary>
        /// Decoded mine notes (channels D1-D9 / E1-E9). Not playable hit objects.
        /// </summary>
        public List<BmsMineNote> MineNotes { get; } = new List<BmsMineNote>();

        /// <summary>
        /// The 1-based #RANDOM branch values chosen when this beatmap was decoded (in directive order).
        /// Re-passing these values to <see cref="BMSBeatmapDecoder.SelectedRandoms"/> reproduces the exact same branch.
        /// </summary>
        public List<int> ResolvedRandoms { get; } = new List<int>();

        /// <summary>
        /// Decoded invisible notes (channels 31-39 / 41-49). Not playable hit objects.
        /// </summary>
        public List<BmsHiddenNote> HiddenNotes { get; } = new List<BmsHiddenNote>();
    }
}
