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

        public BmsManiaBeatmap(StageDefinition defaultStage, double total, int totalNotes, bool hasExplicitTotal)
            : base(defaultStage)
        {
            Total = total;
            TotalNotes = totalNotes;
            HasExplicitTotal = hasExplicitTotal;
        }
    }
}
