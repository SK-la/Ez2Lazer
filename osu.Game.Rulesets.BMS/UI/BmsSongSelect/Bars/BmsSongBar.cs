// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars
{
    public sealed class BmsSongBar : BmsSelectableBar
    {
        public BmsChartSummary Summary { get; }

        public Guid BeatmapId => Summary.BeatmapId;

        public string PathKey => Summary.PathKey;

        public BmsSongBar(BmsChartSummary summary)
        {
            Summary = summary;
            Title = string.IsNullOrWhiteSpace(summary.Title) ? summary.FileName : summary.Title;
            Subtitle = string.Join(" / ", new[]
            {
                summary.Artist,
                summary.PlayLevel > 0 ? $"Lv.{summary.PlayLevel}" : string.Empty,
                summary.KeyCount > 0 ? $"{summary.KeyCount}K" : string.Empty,
            }.Where(value => !string.IsNullOrWhiteSpace(value)));
        }

        public override string Title { get; }

        public override string Subtitle { get; }
    }
}
