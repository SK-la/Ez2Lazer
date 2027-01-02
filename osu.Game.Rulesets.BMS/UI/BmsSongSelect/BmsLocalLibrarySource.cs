// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text.Json;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Local filesystem BMS library source backed exclusively by <see cref="BMSBeatmapManager"/>
    /// (<c>EzBMS/index.sqlite</c>) and <see cref="BmsSqlSongQuery"/>. Never queries Backbeat.
    /// </summary>
    public sealed class BmsLocalLibrarySource : IBmsLibrarySource
    {
        private readonly BMSBeatmapManager beatmapManager;
        private readonly BmsFolderTree folderTree;
        private readonly BmsSqlSongQuery sqlQuery;

        public BmsLocalLibrarySource(BMSBeatmapManager beatmapManager, BmsFolderTree folderTree, BmsSqlSongQuery sqlQuery)
        {
            this.beatmapManager = beatmapManager ?? throw new ArgumentNullException(nameof(beatmapManager));
            this.folderTree = folderTree ?? throw new ArgumentNullException(nameof(folderTree));
            this.sqlQuery = sqlQuery ?? throw new ArgumentNullException(nameof(sqlQuery));
        }

        public BmsLibrarySource Kind => BmsLibrarySource.Local;

        internal BMSBeatmapManager Manager => beatmapManager;

        public bool IsAvailable => true;

        public string? UnavailableReason => null;

        public IReadOnlyList<BmsBar> BuildRootSourceBars(BmsBarContext context)
        {
            var folders = folderTree.GetRootBars();

            if (folders.Count == 0)
                return Array.Empty<BmsBar>();

            var bars = new List<BmsBar>
            {
                new BmsSectionLabelBar(BmsStrings.SONG_SELECT_ROOT_FOLDERS.ToString()),
            };

            bars.AddRange(folders);
            return bars;
        }

        public BmsBarPage Search(BmsBarContext context, string query, BmsBarPageCursor? after, int limit)
        {
            BmsChartSummaryPage page = sqlQuery.SearchByText(
                query,
                after?.IndexCursor,
                limit,
                context.SortPolicy.IndexSort,
                context.KeyModeFilter.ToKeyCounts());

            return new BmsBarPage(
                page.Items.Select(summary => (BmsBar)new BmsSongBar(summary)).ToList(),
                page.NextCursor == null ? null : new BmsBarPageCursor(page.NextCursor, null));
        }

        public BmsChartSummary? GetRandomSearch(BmsBarContext context, string query, IReadOnlyDictionary<string, JsonElement>? filter)
        {
            if (filter is { Count: > 0 })
            {
                const string where = "rtrim(song.title||' '||song.subtitle||' '||song.artist||' '||song.subartist||' '||song.genre) LIKE $search";
                return sqlQuery.GetRandom(
                    where,
                    context.KeyModeFilter.ToKeyCounts(),
                    filter,
                    new Dictionary<string, object?> { ["$search"] = $"%{query}%" });
            }

            return beatmapManager.GetRandomChartSummary(new BmsChartQuery(
                SearchText: query,
                KeyCounts: context.KeyModeFilter.ToKeyCounts(),
                Sort: context.SortPolicy.IndexSort));
        }

        public BmsBarPage ExecuteCommand(BmsBarContext context, string sql, bool showInvisible, BmsBarPageCursor? after, int limit)
        {
            IReadOnlyCollection<int>? keyCounts = showInvisible ? null : context.KeyModeFilter.ToKeyCounts();
            IReadOnlyList<BmsChartSummary> summaries = sqlQuery.ExecutePage(sql, after?.FilterCursor, limit, keyCounts);
            var bars = summaries.Select(summary => (BmsBar)new BmsSongBar(summary)).ToList();
            BmsBarPageCursor? next = summaries.Count == limit
                ? new BmsBarPageCursor(null, summaries[^1].PathKey)
                : null;
            return new BmsBarPage(bars, next);
        }

        public int CountCommandMatches(BmsBarContext context, string sql, bool showInvisible)
            => sqlQuery.Count(sql, showInvisible ? null : context.KeyModeFilter.ToKeyCounts());

        /// <summary>All command matches (unpaged) for building the merged view.</summary>
        internal IReadOnlyList<BmsChartSummary> GetAllCommandMatches(BmsBarContext context, string sql, bool showInvisible)
        {
            IReadOnlyCollection<int>? keyCounts = showInvisible ? null : context.KeyModeFilter.ToKeyCounts();
            var all = new List<BmsChartSummary>();
            string? afterSha = null;

            while (true)
            {
                IReadOnlyList<BmsChartSummary> page = sqlQuery.ExecutePage(sql, afterSha, 200, keyCounts);

                if (page.Count == 0)
                    break;

                all.AddRange(page);
                string? nextSha = page[^1].ContentHash;

                if (string.IsNullOrEmpty(nextSha) || string.Equals(nextSha, afterSha, StringComparison.Ordinal) || page.Count < 200)
                    break;

                afterSha = nextSha;
            }

            return all;
        }

        /// <summary>All text-search matches (unpaged) for building the merged view.</summary>
        internal IReadOnlyList<BmsChartSummary> GetAllSearchMatches(BmsBarContext context, string query)
        {
            var all = new List<BmsChartSummary>();
            BmsChartPageCursor? cursor = null;

            while (true)
            {
                BmsChartSummaryPage page = sqlQuery.SearchByText(query, cursor, 200, context.SortPolicy.IndexSort, context.KeyModeFilter.ToKeyCounts());
                all.AddRange(page.Items);

                if (page.NextCursor == null || page.Items.Count == 0)
                    break;

                cursor = page.NextCursor;
            }

            return all;
        }

        public BmsChartSummary? GetRandomCommand(BmsBarContext context, string sql, bool showInvisible, IReadOnlyDictionary<string, JsonElement>? filter)
            => sqlQuery.GetRandom(sql, showInvisible ? null : context.KeyModeFilter.ToKeyCounts(), filter);

        public bool TryResolveDifficultyTableEntry(BmsTableEntry entry, out BmsSongBar? songBar)
        {
            if (HasChartForTableEntry(entry, out BmsChartSummary? summary) && summary != null)
            {
                songBar = new BmsSongBar(summary);
                return true;
            }

            songBar = null;
            return false;
        }

        public bool HasChartForTableEntry(BmsTableEntry entry, out BmsChartSummary? summary)
        {
            if (!string.IsNullOrEmpty(entry.Sha256)
                && beatmapManager.TryGetChartSummaryByContentHash(entry.Sha256, out BmsChartSummary shaSummary))
            {
                summary = shaSummary;
                return true;
            }

            if (!string.IsNullOrEmpty(entry.Md5)
                && beatmapManager.TryGetChartSummaryByContentHash(entry.Md5, out BmsChartSummary md5Summary))
            {
                summary = md5Summary;
                return true;
            }

            summary = null;
            return false;
        }

        public BmsChartSummary? GetRandomChart(BmsBarContext context)
            => beatmapManager.GetRandomChartSummary(new BmsChartQuery(
                KeyCounts: context.KeyModeFilter.ToKeyCounts(),
                Sort: context.SortPolicy.IndexSort));

        public bool TryResolvePlayback(
            BmsSongBar song,
            RealmAccess? realm,
            RulesetInfo bmsRulesetInfo,
            out BeatmapInfo? beatmapInfo,
            out string chartPath,
            out BMSChartCache? chartCache,
            out IBmsChartResourceProvider? resourceProvider)
        {
            beatmapInfo = null;
            chartPath = string.Empty;
            chartCache = null;
            resourceProvider = null;

            // Local source strictly rejects Backbeat entries instead of falling back across sources.
            if (song.BackbeatBundleId != null)
                return false;

            if (!beatmapManager.TryGetChart(song.BeatmapId, out BMSChartCache chart))
                return false;

            chartCache = chart;
            chartPath = chart.FullPath;
            return true;
        }
    }
}
