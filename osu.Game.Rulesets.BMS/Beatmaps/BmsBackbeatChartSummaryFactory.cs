// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Beatmaps.Persistence;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    internal static class BmsBackbeatChartSummaryFactory
    {
        public static BmsChartSummary FromBundle(BmsBackbeatBundle bundle, string? title = null, string? level = null)
        {
            BmsChartSourceReference source = BmsChartSourceReference.ForBackbeatBundle(bundle.Id, bundle.ChartSha256, bundle.FileName);
            string fileName = Path.GetFileName(bundle.FileName);
            string displayTitle = string.IsNullOrWhiteSpace(title)
                ? !string.IsNullOrWhiteSpace(bundle.Description) ? bundle.Description : fileName
                : title;

            int playLevel = int.TryParse(level, out int parsedLevel)
                ? parsedLevel
                : parseLevel(displayTitle);

            return new BmsChartSummary(
                source.BeatmapId,
                source.SetId,
                source.Key,
                string.Empty,
                $"Backbeat/{bundle.Id}",
                string.IsNullOrWhiteSpace(fileName) ? bundle.FileName : fileName,
                displayTitle,
                string.Empty,
                playLevel,
                0,
                0,
                0,
                -1,
                source);
        }

        private static int parseLevel(string title)
        {
            int marker = title.LastIndexOf("Lv.", StringComparison.OrdinalIgnoreCase);

            if (marker < 0)
                marker = title.LastIndexOf("level ", StringComparison.OrdinalIgnoreCase);

            if (marker < 0)
                return 0;

            string suffix = title[(marker + (title.AsSpan(marker).StartsWith("Lv.", StringComparison.OrdinalIgnoreCase) ? 3 : 6))..].Trim();
            int end = 0;

            while (end < suffix.Length && char.IsAsciiDigit(suffix[end]))
                end++;

            return end > 0 && int.TryParse(suffix[..end], out int level) ? level : 0;
        }
    }
}
