// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// BMS-specific beatmap container.
    /// </summary>
    public class BMSBeatmap : Beatmap
    {
        /// <summary>
        /// Total number of columns in this beatmap.
        /// </summary>
        public int TotalColumns { get; set; } = 8;

        /// <summary>
        /// Whether this beatmap includes a scratch lane.
        /// </summary>
        public bool HasScratch => TotalColumns == 6 || TotalColumns == 8 || TotalColumns == 12 || TotalColumns == 16;

        /// <summary>
        /// Whether this is a Double Play beatmap (14K).
        /// </summary>
        public bool IsDoublePlay => TotalColumns > 9;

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
        /// Decoded invisible notes (channels 31-39 / 41-49). Not playable hit objects.
        /// </summary>
        public List<BmsHiddenNote> HiddenNotes { get; } = new List<BmsHiddenNote>();
    }
}
