// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// One difficulty pad slot in the grade/lamp panel, representing one difficulty of the selected song pack
    /// with its stored clear lamps and selection state.
    /// </summary>
    internal readonly record struct BmsGradeLampSlot(
        int PlayLevel,
        BmsClearLamp Lr2Lamp,
        BmsClearLamp IidxLamp,
        string? DifficultyName = null,
        Guid BeatmapId = default,
        bool IsSelected = false,
        BmsScoreRank? Grade = null)
    {
        /// <summary>Display label for this difficulty pad button.</summary>
        public string Label => !string.IsNullOrEmpty(DifficultyName)
            ? (PlayLevel > 0 ? $"{DifficultyName} LV {PlayLevel}" : DifficultyName)
            : (PlayLevel > 0 ? $"LV {PlayLevel}" : "LV -");

        /// <summary>Highest clear lamp across judgement modes for indicator colouring.</summary>
        public BmsClearLamp BestLamp => (int)Lr2Lamp >= (int)IidxLamp ? Lr2Lamp : IidxLamp;
    }

    /// <summary>
    /// Figures displayed by <see cref="BmsGradeLampPanel"/>, built from the current list, local BMS scores and lamp store.
    /// </summary>
    internal readonly record struct BmsGradeLampSummary(
        bool HasChart,
        int SongsCount,
        BmsScoreRank? Grade,
        BmsClearLamp Lr2Lamp,
        BmsClearLamp IidxLamp,
        IReadOnlyList<BmsGradeLampSlot> Difficulties)
    {
        /// <summary>
        /// Up to this many difficulties are arranged in an adaptive single horizontal row.
        /// Above this count the panel switches to a scrollable list matching its aspect ratio.
        /// </summary>
        public const int ADAPTIVE_HORIZONTAL_THRESHOLD = 5;

        public static BmsGradeLampSummary NoChart(int songsCount)
            => new BmsGradeLampSummary(false, songsCount, null, BmsClearLamp.NoPlay, BmsClearLamp.NoPlay, Array.Empty<BmsGradeLampSlot>());

        /// <summary>
        /// Maps BMS #DIFFICULTY to a standard difficulty label.
        /// </summary>
        public static string? DifficultyNameFromHeader(int difficulty) => difficulty switch
        {
            1 => "BEGINNER",
            2 => "NORMAL",
            3 => "HYPER",
            4 => "ANOTHER",
            5 => "LEGGENDARIA",
            _ => null,
        };

        /// <summary>
        /// Display name of a clear lamp, derived from the enum member name.
        /// </summary>
        public static string GetLampDisplayName(BmsClearLamp lamp)
            => lamp.GetDisplayName();
    }
}
