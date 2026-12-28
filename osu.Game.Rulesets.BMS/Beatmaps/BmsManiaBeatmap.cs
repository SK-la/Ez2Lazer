// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Mania.Beatmaps;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    internal class BmsManiaBeatmap : ManiaBeatmap
    {
        public double Total { get; }
        public int TotalNotes { get; }
        public bool HasExplicitTotal { get; }
        public int Rank { get; }
        public BmsMode Mode { get; }
        public int LnMode { get; }

        /// <summary>Resolved default long-note family: LN when #LNMODE is absent or invalid.</summary>
        public int DefaultLongNoteMode => LnMode is >= 1 and <= 3 ? LnMode : 1;

        /// <summary>
        /// STOP intervals copied from the BMS source chart. Gameplay scrolling freezes during these intervals.
        /// </summary>
        public List<BmsStopEvent> StopEvents { get; } = new List<BmsStopEvent>();

        public List<BmsBgaEvent> BgaEvents { get; } = new List<BmsBgaEvent>();

        public List<BmsMineNote> MineNotes { get; } = new List<BmsMineNote>();

        public List<BmsHiddenNote> HiddenNotes { get; } = new List<BmsHiddenNote>();

        public BmsManiaBeatmap(StageDefinition defaultStage, double total, int totalNotes, bool hasExplicitTotal, int rank, BmsMode mode, int lnMode = 0)
            : base(defaultStage)
        {
            Total = total;
            TotalNotes = totalNotes;
            HasExplicitTotal = hasExplicitTotal;
            Rank = rank;
            Mode = mode;
            LnMode = lnMode;
        }
    }
}
