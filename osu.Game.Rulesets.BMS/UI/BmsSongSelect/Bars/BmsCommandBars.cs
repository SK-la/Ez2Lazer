// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text.Json;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars
{
    public sealed class BmsContainerBar : BmsDirectoryBar
    {
        private readonly IReadOnlyList<BmsFolderDefinition> children;

        public BmsContainerBar(string title, IReadOnlyList<BmsFolderDefinition> children)
        {
            Title = title;
            this.children = children;
        }

        public override string Title { get; }

        public override bool IsSortable => false;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context) => BmsFolderConfigLoader.BuildBars(children, context);
    }

    public sealed class BmsCommandBar : BmsDirectoryBar
    {
        private readonly string sql;
        private readonly bool showInvisible;

        public BmsCommandBar(string title, string sql, bool showInvisible)
        {
            Title = title;
            this.sql = sql;
            this.showInvisible = showInvisible;
        }

        public override string Title { get; }

        public override bool IsSortable => true;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
            => GetPage(context, null, 150).Bars;

        public override BmsBarPage GetPage(BmsBarContext context, BmsBarPageCursor? after, int limit)
            => context.ActiveSource.ExecuteCommand(context, sql, showInvisible, after, limit);

        public int CountMatches(BmsBarContext context)
            => context.ActiveSource.CountCommandMatches(context, sql, showInvisible);

        public override BmsChartSummary? GetRandom(BmsBarContext context, IReadOnlyDictionary<string, JsonElement>? filter)
            => context.ActiveSource.GetRandomCommand(context, sql, showInvisible, filter);
    }

    public sealed class BmsSearchBar : BmsDirectoryBar
    {
        public string Query { get; }

        public BmsSearchBar(string query)
        {
            Query = query;
            Title = $"Search: {query}";
        }

        public override string Title { get; }

        public override bool IsSortable => true;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
            => GetPage(context, null, 150).Bars;

        public override BmsBarPage GetPage(BmsBarContext context, BmsBarPageCursor? after, int limit)
            => context.ActiveSource.Search(context, Query, after, limit);

        public override BmsChartSummary? GetRandom(BmsBarContext context, IReadOnlyDictionary<string, JsonElement>? filter)
            => context.ActiveSource.GetRandomSearch(context, Query, filter);
    }

    public sealed class BmsSameFolderBar : BmsDirectoryBar
    {
        private readonly string folderPath;

        public BmsSameFolderBar(string folderPath)
        {
            this.folderPath = folderPath;
            Title = BmsStrings.BMS_SELECT_SAME_FOLDER_FILTER_TITLE.ToString();
        }

        public override string Title { get; }

        public override bool IsSortable => true;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
            => GetPage(context, null, 150).Bars;

        public override BmsBarPage GetPage(BmsBarContext context, BmsBarPageCursor? after, int limit)
        {
            var query = new BmsChartQuery(
                FolderPath: folderPath,
                KeyCounts: context.KeyModeFilter.ToKeyCounts(),
                Sort: context.SortPolicy.IndexSort,
                FolderRecursive: true);
            BmsChartSummaryPage page = context.BeatmapManager.GetChartSummaryPage(query, after?.IndexCursor, limit);
            return new BmsBarPage(
                page.Items.Select(summary => (BmsBar)new BmsSongBar(summary)).ToList(),
                page.NextCursor == null ? null : new BmsBarPageCursor(page.NextCursor, null));
        }

        public override BmsChartSummary? GetRandom(BmsBarContext context, IReadOnlyDictionary<string, JsonElement>? filter)
        {
            if (filter is { Count: > 0 })
            {
                return context.SqlQuery.GetRandom(
                    "song.folder = $folder",
                    context.KeyModeFilter.ToKeyCounts(),
                    filter,
                    new Dictionary<string, object?> { ["$folder"] = folderPath });
            }

            return context.BeatmapManager.GetRandomChartSummary(new BmsChartQuery(
                FolderPath: folderPath,
                KeyCounts: context.KeyModeFilter.ToKeyCounts(),
                Sort: context.SortPolicy.IndexSort,
                FolderRecursive: true));
        }
    }

    public sealed class BmsRandomExecutableBar : BmsSelectableBar
    {
        public string RandomName { get; }
        public IReadOnlyDictionary<string, JsonElement>? Filter { get; }

        public BmsRandomExecutableBar(string randomName, IReadOnlyDictionary<string, JsonElement>? filter)
        {
            RandomName = randomName;
            Filter = filter;
            Title = $"[RANDOM] {randomName}";
        }

        public override string Title { get; }
    }
}
