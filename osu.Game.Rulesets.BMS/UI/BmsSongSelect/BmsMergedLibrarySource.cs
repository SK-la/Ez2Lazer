// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using System.Text.Json;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Automatic merged library: local BMS and Backbeat are presented together without a manual source switch.
    /// Whenever a chart's content hash (SHA-256) exists in the local BMS index, the local chart wins and the
    /// duplicate Backbeat copy is hidden. Playback of any Backbeat row also re-checks local content first.
    /// Scores and lamps are keyed by content SHA-256 on both sides, so records carry over between sources.
    /// </summary>
    public sealed class BmsMergedLibrarySource : IBmsLibrarySource
    {
        private readonly BmsLocalLibrarySource local;
        private readonly BmsBackbeatLibrarySource backbeat;
        private readonly Lock hashLock = new Lock();
        private HashSet<string>? localContentHashes;

        public BmsMergedLibrarySource(BmsLocalLibrarySource local, BmsBackbeatLibrarySource backbeat)
        {
            this.local = local ?? throw new ArgumentNullException(nameof(local));
            this.backbeat = backbeat ?? throw new ArgumentNullException(nameof(backbeat));
        }

        public BmsLibrarySource Kind => BmsLibrarySource.Merged;

        public bool IsAvailable => true;

        public string? UnavailableReason => null;

        internal BmsBackbeatLibrarySource BackbeatSource => backbeat;

        public bool HasBackbeat => backbeat.IsAvailable;

        public IReadOnlyList<BmsBar> BuildRootSourceBars(BmsBarContext context)
        {
            var bars = new List<BmsBar>();
            var folders = context.FolderTree.GetRootBars()
                                 .Where(folder => BmsSongSelectGroupCount.Count(folder, context) > 0)
                                 .ToList();

            bars.AddRange(folders);

            if (HasBackbeat && CountBackbeatOnlyCharts(context) > 0)
                bars.Add(new BmsMergedBackbeatOnlyBar(this));

            return bars;
        }

        public BmsBarPage Search(BmsBarContext context, string query, BmsBarPageCursor? after, int limit)
        {
            var localItems = local.GetAllSearchMatches(context, query);
            var combined = new List<BmsBar>(localItems.Count + 128);

            foreach (BmsChartSummary summary in localItems)
                combined.Add(new BmsSongBar(summary));

            foreach (BmsBackbeatIndexedBundle bundle in getBackbeatOnlyBundles(context))
            {
                if (matchesSearch(bundle, query))
                    combined.Add(new BmsSongBar(bundle.ToChartSummary(), bundle.BundleId));
            }

            int offset = Math.Clamp(getOffset(after), 0, combined.Count);
            int take = Math.Max(1, limit);
            var page = combined.Skip(offset).Take(take).ToList();
            int? nextOffset = offset + page.Count < combined.Count ? offset + page.Count : null;

            return new BmsBarPage(page, nextOffset.HasValue ? new BmsBarPageCursor(null, nextOffset.Value.ToString(CultureInfo.InvariantCulture)) : null);
        }

        private static bool matchesSearch(BmsBackbeatIndexedBundle bundle, string query)
        {
            string q = query?.Trim() ?? string.Empty;

            if (q.Length == 0)
                return true;

            return bundle.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                   || bundle.Artist.Contains(q, StringComparison.OrdinalIgnoreCase)
                   || bundle.SubTitle.Contains(q, StringComparison.OrdinalIgnoreCase)
                   || bundle.Genre.Contains(q, StringComparison.OrdinalIgnoreCase)
                   || bundle.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                   || bundle.BundleId.Contains(q, StringComparison.OrdinalIgnoreCase);
        }

        public BmsChartSummary? GetRandomSearch(BmsBarContext context, string query, IReadOnlyDictionary<string, JsonElement>? filter)
        {
            var summaries = local.GetAllSearchMatches(context, query)
                                 .Concat(getBackbeatOnlyBundles(context).Where(b => matchesSearch(b, query))
                                                        .Select(b => b.ToChartSummary()))
                                 .ToList();

            return summaries.Count == 0 ? null : summaries[Random.Shared.Next(summaries.Count)];
        }

        public BmsBarPage ExecuteCommand(BmsBarContext context, string sql, bool showInvisible, BmsBarPageCursor? after, int limit)
        {
            var localItems = local.GetAllCommandMatches(context, sql, showInvisible);
            var localBars = localItems.Select(summary => (BmsBar)new BmsSongBar(summary));
            var backbeatOnlyBars = getBackbeatOnlyCommandMatches(context, sql, showInvisible)
                                   .Select(bundle => (BmsBar)new BmsSongBar(bundle.ToChartSummary(), bundle.BundleId));

            List<BmsBar> combined = localBars.Concat(backbeatOnlyBars).ToList();
            int offset = Math.Clamp(getOffset(after), 0, combined.Count);
            int take = Math.Max(1, limit);
            var page = combined.Skip(offset).Take(take).ToList();
            int? nextOffset = offset + page.Count < combined.Count ? offset + page.Count : null;

            return new BmsBarPage(page, nextOffset.HasValue ? new BmsBarPageCursor(null, nextOffset.Value.ToString(CultureInfo.InvariantCulture)) : null);
        }

        public int CountCommandMatches(BmsBarContext context, string sql, bool showInvisible)
            => local.GetAllCommandMatches(context, sql, showInvisible).Count
               + getBackbeatOnlyCommandMatches(context, sql, showInvisible).Count;

        public BmsChartSummary? GetRandomCommand(BmsBarContext context, string sql, bool showInvisible, IReadOnlyDictionary<string, JsonElement>? filter)
        {
            var candidates = local.GetAllCommandMatches(context, sql, showInvisible)
                                  .Concat(getBackbeatOnlyCommandMatches(context, sql, showInvisible)
                                          .Select(bundle => bundle.ToChartSummary()))
                                  .ToList();

            return candidates.Count == 0 ? null : candidates[Random.Shared.Next(candidates.Count)];
        }

        public bool TryResolveDifficultyTableEntry(BmsTableEntry entry, out BmsSongBar? songBar)
        {
            // Local plain BMS is always preferred when both sides match the table entry.
            if (local.TryResolveDifficultyTableEntry(entry, out songBar) && songBar != null)
                return true;

            if (HasBackbeat && backbeat.TryResolveDifficultyTableEntry(entry, out songBar) && songBar != null)
                return true;

            songBar = null;
            return false;
        }

        public bool HasChartForTableEntry(BmsTableEntry entry, out BmsChartSummary? summary)
        {
            if (local.HasChartForTableEntry(entry, out summary) && summary != null)
                return true;

            if (HasBackbeat && backbeat.HasChartForTableEntry(entry, out summary) && summary != null)
                return true;

            summary = null;
            return false;
        }

        public BmsChartSummary? GetRandomChart(BmsBarContext context)
        {
            if (!HasBackbeat)
                return local.GetRandomChart(context);

            // Two thirds local (to favour local charts when a large Backbeat store is present), one third Backbeat.
            for (int attempt = 0; attempt < 8; attempt++)
            {
                if (Random.Shared.Next(3) > 0)
                {
                    BmsChartSummary? localPick = local.GetRandomChart(context);
                    if (localPick != null)
                        return localPick;
                }

                IReadOnlyList<BmsBackbeatIndexedBundle> backbeatOnly = getBackbeatOnlyBundles(context);

                if (backbeatOnly.Count > 0)
                    return backbeatOnly[Random.Shared.Next(backbeatOnly.Count)].ToChartSummary();
            }

            return local.GetRandomChart(context);
        }

        public bool TryResolvePlayback(
            BmsSongBar song,
            RealmAccess? realm,
            RulesetInfo bmsRulesetInfo,
            out BeatmapInfo? beatmapInfo,
            out string chartPath,
            out BMSChartCache? chartCache,
            out IBmsChartResourceProvider? resourceProvider)
        {
            if (song.BackbeatBundleId == null)
                return local.TryResolvePlayback(song, realm, bmsRulesetInfo, out beatmapInfo, out chartPath, out chartCache, out resourceProvider);

            // A Backbeat row that also exists locally is played from local plain BMS files.
            string? contentHash = song.Summary.ContentHash;
            BMSBeatmapManager manager = local.Manager;

            if (!string.IsNullOrWhiteSpace(contentHash)
                && manager.TryGetChartSummaryByContentHash(contentHash, out BmsChartSummary localSummary)
                && manager.TryGetChart(localSummary.BeatmapId, out BMSChartCache localChart))
            {
                beatmapInfo = null;
                chartPath = localChart.FullPath;
                chartCache = localChart;
                resourceProvider = null;
                return true;
            }

            return backbeat.TryResolvePlayback(song, realm, bmsRulesetInfo, out beatmapInfo, out chartPath, out chartCache, out resourceProvider);
        }

        private IReadOnlyList<BmsBackbeatIndexedBundle> getBackbeatOnlyCommandMatches(BmsBarContext context, string sql, bool showInvisible)
        {
            if (!HasBackbeat)
                return Array.Empty<BmsBackbeatIndexedBundle>();

            return backbeat.QueryCommandsForMerge(context, sql, showInvisible)
                           .Where(bundle => !existsLocally(bundle, context))
                           .ToList();
        }

        private List<BmsBackbeatIndexedBundle> getBackbeatOnlyBundles(BmsBarContext context)
        {
            if (!HasBackbeat)
                return new List<BmsBackbeatIndexedBundle>();

            IReadOnlyList<BmsBackbeatIndexedBundle>? bundles = backbeat.ListBundlesForMerge();

            if (bundles == null)
                return new List<BmsBackbeatIndexedBundle>();

            IReadOnlyCollection<int>? keyCounts = context.KeyModeFilter.ToKeyCounts();
            IEnumerable<BmsBackbeatIndexedBundle> filtered = bundles.Where(bundle => !existsLocally(bundle, context));

            if (keyCounts != null)
                filtered = filtered.Where(bundle => keyCounts.Contains(bundle.KeyCount));

            return filtered.ToList();
        }

        internal BmsBarPage GetBackbeatOnlyPage(BmsBarContext context, BmsBarPageCursor? after, int limit)
        {
            List<BmsBackbeatIndexedBundle> all = getBackbeatOnlyBundles(context);
            int offset = Math.Clamp(getOffset(after), 0, all.Count);
            int take = Math.Max(1, limit);
            var page = all.Skip(offset).Take(take)
                          .Select(bundle => (BmsBar)new BmsSongBar(bundle.ToChartSummary(), bundle.BundleId))
                          .ToList();
            int? nextOffset = offset + page.Count < all.Count ? offset + page.Count : null;

            return new BmsBarPage(page, nextOffset.HasValue ? new BmsBarPageCursor(null, nextOffset.Value.ToString(CultureInfo.InvariantCulture)) : null);
        }

        internal int CountBackbeatOnlyCharts(BmsBarContext context) => getBackbeatOnlyBundles(context).Count;

        internal BmsChartSummary? GetRandomBackbeatOnly(BmsBarContext context)
        {
            List<BmsBackbeatIndexedBundle> all = getBackbeatOnlyBundles(context);
            return all.Count == 0 ? null : all[Random.Shared.Next(all.Count)].ToChartSummary();
        }

        private bool existsLocally(BmsBackbeatIndexedBundle bundle, BmsBarContext context)
        {
            HashSet<string> hashes = getLocalContentHashes(context);

            if (!string.IsNullOrEmpty(bundle.Sha256) && hashes.Contains(bundle.Sha256))
                return true;

            if (string.IsNullOrEmpty(bundle.Sha256) && !string.IsNullOrEmpty(bundle.Md5)
                && context.BeatmapManager.TryGetChartSummaryByContentHash(bundle.Md5, out _))
                return true;

            return false;
        }

        private HashSet<string> getLocalContentHashes(BmsBarContext context)
        {
            lock (hashLock)
            {
                if (localContentHashes != null)
                    return localContentHashes;

                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                BmsChartPageCursor? cursor = null;

                while (true)
                {
                    BmsChartSummaryPage page = context.BeatmapManager.GetChartSummaryPage(new BmsChartQuery(), cursor, 200);

                    foreach (BmsChartSummary summary in page.Items)
                    {
                        if (!string.IsNullOrEmpty(summary.ContentHash))
                            set.Add(summary.ContentHash);
                    }

                    if (page.NextCursor == null || page.Items.Count == 0)
                        break;

                    cursor = page.NextCursor;
                }

                return localContentHashes = set;
            }
        }

        private static int getOffset(BmsBarPageCursor? after)
            => after is { FilterCursor: string cursorText } && int.TryParse(cursorText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed >= 0
                ? parsed
                : 0;
    }

    /// <summary>Root-list folder containing only Backbeat charts that are not already installed locally.</summary>
    public sealed class BmsMergedBackbeatOnlyBar : BmsDirectoryBar
    {
        private readonly BmsMergedLibrarySource owner;

        public BmsMergedBackbeatOnlyBar(BmsMergedLibrarySource owner)
        {
            this.owner = owner;
            Title = "Backbeat";
        }

        public override string Title { get; }

        public override bool IsSortable => false;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
            => GetPage(context, null, 150).Bars;

        public override BmsBarPage GetPage(BmsBarContext context, BmsBarPageCursor? after, int limit)
            => owner.GetBackbeatOnlyPage(context, after, limit);

        public override BmsChartSummary? GetRandom(BmsBarContext context, IReadOnlyDictionary<string, JsonElement>? filter)
            => owner.GetRandomBackbeatOnly(context);

        public int CountMatches(BmsBarContext context) => owner.CountBackbeatOnlyCharts(context);
    }
}
