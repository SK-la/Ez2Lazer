// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    public enum BmsRajaRootCategory
    {
        Library,
        Backbeat,
        Tables,
        Collections,
    }

    public sealed class BmsRajaRootCategoryBar : BmsDirectoryBar
    {
        private readonly IReadOnlyList<BmsBar> children;

        public BmsRajaRootCategory Category { get; }

        public int ChildCount => children.Count;

        public override string Title { get; }

        public override string Subtitle { get; }

        public override bool IsSortable => false;

        public BmsRajaRootCategoryBar(BmsRajaRootCategory category, string title, string subtitle, IReadOnlyList<BmsBar> children)
        {
            Category = category;
            Title = title;
            Subtitle = subtitle;
            this.children = children;
        }

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context) => children;
    }

    public sealed class BmsCollectionBar : BmsDirectoryBar
    {
        private readonly string[] hashes;

        public BmsCollectionBar(string name, IEnumerable<string> hashes)
        {
            Title = name;
            this.hashes = hashes.Where(hash => !string.IsNullOrWhiteSpace(hash))
                                .Distinct(StringComparer.OrdinalIgnoreCase)
                                .ToArray();
        }

        public override string Title { get; }

        public override string Subtitle => $"{hashes.Length} charts";

        public override bool IsSortable => false;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context) => GetPage(context, null, 150).Bars;

        public override BmsBarPage GetPage(BmsBarContext context, BmsBarPageCursor? after, int limit)
        {
            int offset = int.TryParse(after?.FilterCursor, out int parsed) ? Math.Clamp(parsed, 0, hashes.Length) : 0;
            var bars = new List<BmsBar>(limit);
            int index = offset;

            while (index < hashes.Length && bars.Count < limit)
            {
                string hash = hashes[index++];

                if (context.BeatmapManager.TryGetChartSummaryByContentHash(hash, out BmsChartSummary summary)
                    || context.BeatmapManager.TryGetChartSummaryByPathKey(hash, out summary))
                {
                    bars.Add(new BmsSongBar(summary));
                    continue;
                }

                if (context.TryGetBackbeatBundleByContentHash(hash, out BmsBackbeatChartProjection projection))
                    bars.Add(BmsBackbeatLibraryBar.CreateSongBarForDifficultyTable(context, projection));
            }

            BmsBarPageCursor? next = index < hashes.Length
                ? new BmsBarPageCursor(null, index.ToString(System.Globalization.CultureInfo.InvariantCulture))
                : null;
            return new BmsBarPage(bars, next);
        }
    }
}
