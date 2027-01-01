// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text.Json;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars
{
    public sealed class BmsFolderBar : BmsDirectoryBar
    {
        private const int pack_chart_limit = 200;

        public string Crc { get; }
        public string FullPath { get; }

        public BmsFolderBar(string crc, string name, string fullPath)
        {
            Crc = crc;
            FullPath = fullPath;
            Title = string.IsNullOrEmpty(name) ? Path.GetFileName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) : name;
        }

        public override string Title { get; }

        public override bool IsSortable => true;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
            => GetPage(context, null, 150).Bars;

        public override BmsBarPage GetPage(BmsBarContext context, BmsBarPageCursor? after, int limit)
        {
            var result = new List<BmsBar>(limit);

            if (after == null)
            {
                IReadOnlyList<BmsFolderSummary> children = context.BeatmapManager.GetChildFolderPage(FullPath, null, limit);

                // One subtree snapshot replaces the per-child queries (direct charts, nested folders, recursive charts).
                var subtree = new FolderSubtreeLookup(context.BeatmapManager.GetFolderSubtree(FullPath, context.KeyModeFilter.ToKeyCounts()));

                foreach (BmsFolderSummary folder in children)
                {
                    BmsBar? child = createChildBar(subtree, folder);
                    if (child != null)
                        result.Add(child);
                }

                BmsChartSummaryPage loose = context.BeatmapManager.GetChartSummaryPage(
                    new BmsChartQuery(
                        FolderPath: FullPath,
                        KeyCounts: context.KeyModeFilter.ToKeyCounts(),
                        Sort: context.SortPolicy.IndexSort),
                    null,
                    Math.Max(1, limit - result.Count));

                if (loose.Items.Count > 0)
                    result.Add(new BmsSongPackBar(FullPath, Title, loose.Items));
            }

            return new BmsBarPage(result, null);
        }

        public override BmsChartSummary? GetRandom(BmsBarContext context, IReadOnlyDictionary<string, JsonElement>? filter)
        {
            if (filter is { Count: > 0 })
            {
                return context.SqlQuery.GetRandom(
                    "song.folder = $folder",
                    context.KeyModeFilter.ToKeyCounts(),
                    filter,
                    new Dictionary<string, object?> { ["$folder"] = FullPath });
            }

            return context.BeatmapManager.GetRandomChartSummary(new BmsChartQuery(
                FolderPath: FullPath,
                KeyCounts: context.KeyModeFilter.ToKeyCounts(),
                Sort: context.SortPolicy.IndexSort,
                FolderRecursive: true));
        }

        /// <summary>
        /// Packs (folders with charts, or leaf folders whose charts live in nested paths) become song rows.
        /// Intermediate grouping folders stay directories.
        /// </summary>
        private static BmsBar? createChildBar(FolderSubtreeLookup subtree, BmsFolderSummary folder)
        {
            bool hasDirectCharts = subtree.HasDirectCharts(folder.FolderPath);
            bool hasChildFolders = subtree.HasDescendantFolders(folder.FolderPath);
            bool treatAsPack = hasDirectCharts || !hasChildFolders;

            if (!treatAsPack)
                return new BmsFolderBar(BmsPathCrc.Compute(folder.FolderPath), folder.Name, folder.FolderPath);

            IReadOnlyList<BmsChartSummary> charts = subtree.GetRecursiveCharts(folder.FolderPath, pack_chart_limit);

            if (charts.Count == 0)
            {
                return hasChildFolders
                    ? new BmsFolderBar(BmsPathCrc.Compute(folder.FolderPath), folder.Name, folder.FolderPath)
                    : null;
            }

            return new BmsSongPackBar(folder.FolderPath, folder.Name, charts);
        }

        /// <summary>
        /// In-memory view of a <see cref="BmsFolderSubtreeSnapshot"/> answering the per-child-folder questions of a listing.
        /// </summary>
        private sealed class FolderSubtreeLookup
        {
            private readonly HashSet<string> foldersWithCharts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly List<string> folderPaths;
            private readonly List<(string Folder, BmsChartSummary Chart)> charts = new List<(string, BmsChartSummary)>();

            public FolderSubtreeLookup(BmsFolderSubtreeSnapshot snapshot)
            {
                folderPaths = snapshot.FolderPaths.Select(normalise).ToList();

                foreach (BmsChartSummary chart in snapshot.Charts)
                {
                    string folder = normalise(chart.FolderPath);
                    foldersWithCharts.Add(folder);
                    charts.Add((folder, chart));
                }
            }

            public bool HasDirectCharts(string folderPath) => foldersWithCharts.Contains(normalise(folderPath));

            public bool HasDescendantFolders(string folderPath)
            {
                string prefix = normalise(folderPath) + "/";
                return folderPaths.Any(path => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            }

            public IReadOnlyList<BmsChartSummary> GetRecursiveCharts(string folderPath, int limit)
            {
                string folder = normalise(folderPath);
                string prefix = folder + "/";

                return charts.Where(entry => entry.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase)
                                             || entry.Folder.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                             .Take(limit)
                             .Select(entry => entry.Chart)
                             .ToList();
            }

            private static string normalise(string path) => path.Replace('\\', '/').TrimEnd('/');
        }
    }
}
