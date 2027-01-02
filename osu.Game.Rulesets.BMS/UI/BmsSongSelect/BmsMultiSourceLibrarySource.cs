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
    /// Multi-source query entry point: local plain BMS and Backbeat remain independent libraries and are never
    /// merged into a combined catalogue table. Browsing folders queries one source at a time; difficulty-table
    /// matching and filter/favourite results query per chart with local plain BMS preferred and Backbeat as fallback.
    /// Scores and lamps are keyed by content SHA-256 on both sides, so records carry over between sources.
    /// </summary>
    public sealed class BmsMultiSourceLibrarySource : IBmsLibrarySource
    {
        private readonly BmsLocalLibrarySource local;
        private readonly BmsBackbeatLibrarySource backbeat;
        private readonly Lock hashLock = new Lock();
        private HashSet<string>? localContentHashes;

        public BmsMultiSourceLibrarySource(BmsLocalLibrarySource local, BmsBackbeatLibrarySource backbeat)
        {
            this.local = local ?? throw new ArgumentNullException(nameof(local));
            this.backbeat = backbeat ?? throw new ArgumentNullException(nameof(backbeat));
        }

        public BmsLibrarySource Kind => BmsLibrarySource.MultiSource;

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

            if (HasBackbeat && backbeat.CountCharts(context) > 0)
                bars.Add(new BmsBackbeatFolderBar(this));

            return bars;
        }

        public BmsBarPage Search(BmsBarContext context, string query, BmsBarPageCursor? after, int limit)
        {
            var combined = new List<BmsBar>();

            foreach (BmsChartSummary summary in local.GetAllSearchMatches(context, query))
                combined.Add(new BmsSongBar(summary));

            // Per-chart fallback: a Backbeat hit is only used when local plain BMS does not have that chart.
            foreach (BmsBackbeatIndexedBundle bundle in backbeatSearchMatches(context, query))
            {
                if (!existsLocally(bundle, context))
                    combined.Add(new BmsSongBar(bundle.ToChartSummary(), bundle.BundleId));
            }

            return pageOf(combined, after, limit);
        }

        public BmsChartSummary? GetRandomSearch(BmsBarContext context, string query, IReadOnlyDictionary<string, JsonElement>? filter)
        {
            var candidates = new List<BmsChartSummary>();

            foreach (BmsChartSummary summary in local.GetAllSearchMatches(context, query))
                candidates.Add(summary);

            foreach (BmsBackbeatIndexedBundle bundle in backbeatSearchMatches(context, query))
            {
                if (!existsLocally(bundle, context))
                    candidates.Add(bundle.ToChartSummary());
            }

            return candidates.Count == 0 ? null : candidates[Random.Shared.Next(candidates.Count)];
        }

        public BmsBarPage ExecuteCommand(BmsBarContext context, string sql, bool showInvisible, BmsBarPageCursor? after, int limit)
        {
            var combined = new List<BmsBar>();

            foreach (BmsChartSummary summary in local.GetAllCommandMatches(context, sql, showInvisible))
                combined.Add(new BmsSongBar(summary));

            // Per-chart fallback for filters/favourites: local plain BMS rows take part in filtering and display;
            // a Backbeat row is only used when that chart is absent from local plain BMS.
            foreach (BmsBackbeatIndexedBundle bundle in backbeatCommandMatches(context, sql, showInvisible))
            {
                if (!existsLocally(bundle, context))
                    combined.Add(new BmsSongBar(bundle.ToChartSummary(), bundle.BundleId));
            }

            return pageOf(combined, after, limit);
        }

        public int CountCommandMatches(BmsBarContext context, string sql, bool showInvisible)
        {
            int count = local.GetAllCommandMatches(context, sql, showInvisible).Count;

            foreach (BmsBackbeatIndexedBundle bundle in backbeatCommandMatches(context, sql, showInvisible))
            {
                if (!existsLocally(bundle, context))
                    count++;
            }

            return count;
        }

        public BmsChartSummary? GetRandomCommand(BmsBarContext context, string sql, bool showInvisible, IReadOnlyDictionary<string, JsonElement>? filter)
        {
            var candidates = new List<BmsChartSummary>();

            foreach (BmsChartSummary summary in local.GetAllCommandMatches(context, sql, showInvisible))
                candidates.Add(summary);

            foreach (BmsBackbeatIndexedBundle bundle in backbeatCommandMatches(context, sql, showInvisible))
            {
                if (!existsLocally(bundle, context))
                    candidates.Add(bundle.ToChartSummary());
            }

            return candidates.Count == 0 ? null : candidates[Random.Shared.Next(candidates.Count)];
        }

        public bool TryResolveDifficultyTableEntry(BmsTableEntry entry, out BmsSongBar? songBar)
        {
            // Multi-source lookup: query local plain BMS first, then fall back to Backbeat.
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

            // Favour local plain BMS when present, otherwise fall back to Backbeat's full list.
            for (int attempt = 0; attempt < 8; attempt++)
            {
                if (Random.Shared.Next(3) > 0)
                {
                    BmsChartSummary? localPick = local.GetRandomChart(context);
                    if (localPick != null)
                        return localPick;
                }

                List<BmsBackbeatIndexedBundle> allBackbeat = getAllBackbeatBundles(context);
                if (allBackbeat.Count > 0)
                    return allBackbeat[Random.Shared.Next(allBackbeat.Count)].ToChartSummary();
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

        private List<BmsBackbeatIndexedBundle> backbeatCommandMatches(BmsBarContext context, string sql, bool showInvisible)
            => HasBackbeat
                ? backbeat.QueryCommandsForMerge(context, sql, showInvisible).ToList()
                : new List<BmsBackbeatIndexedBundle>();

        private List<BmsBackbeatIndexedBundle> backbeatSearchMatches(BmsBarContext context, string query)
        {
            if (!HasBackbeat)
                return new List<BmsBackbeatIndexedBundle>();

            IReadOnlyList<BmsBackbeatIndexedBundle>? bundles = backbeat.ListBundlesForMerge();
            return bundles == null
                ? new List<BmsBackbeatIndexedBundle>()
                : bundles.Where(bundle => matchesSearch(bundle, query)).ToList();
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

        // Backbeat folder content: pure Backbeat source only, never filtered against local hashes.
        private List<BmsBackbeatIndexedBundle> getAllBackbeatBundles(BmsBarContext context)
        {
            if (!HasBackbeat)
                return new List<BmsBackbeatIndexedBundle>();

            IReadOnlyList<BmsBackbeatIndexedBundle>? bundles = backbeat.ListBundlesForMerge();
            if (bundles == null)
                return new List<BmsBackbeatIndexedBundle>();

            IReadOnlyCollection<int>? keyCounts = context.KeyModeFilter.ToKeyCounts();
            IEnumerable<BmsBackbeatIndexedBundle> filtered = keyCounts != null
                ? bundles.Where(bundle => keyCounts.Contains(bundle.KeyCount))
                : bundles;

            return filtered.ToList();
        }

        internal BmsBarPage GetBackbeatFolderPage(BmsBarContext context, BmsBarPageCursor? after, int limit)
        {
            List<BmsBackbeatIndexedBundle> all = getAllBackbeatBundles(context);
            int offset = Math.Clamp(getOffset(after), 0, all.Count);
            int take = Math.Max(1, limit);
            var page = all.Skip(offset).Take(take)
                          .Select(bundle => (BmsBar)new BmsSongBar(bundle.ToChartSummary(), bundle.BundleId))
                          .ToList();
            int? nextOffset = offset + page.Count < all.Count ? offset + page.Count : null;

            return new BmsBarPage(page, nextOffset.HasValue ? new BmsBarPageCursor(null, nextOffset.Value.ToString(CultureInfo.InvariantCulture)) : null);
        }

        internal int CountBackbeatFolderCharts(BmsBarContext context) => getAllBackbeatBundles(context).Count;

        internal BmsChartSummary? GetRandomBackbeatFolderChart(BmsBarContext context)
        {
            List<BmsBackbeatIndexedBundle> all = getAllBackbeatBundles(context);
            return all.Count == 0 ? null : all[Random.Shared.Next(all.Count)].ToChartSummary();
        }

        // Per-chart lookup of whether local plain BMS has this chart (SHA-256 first, MD5 fallback point lookup).
        private bool existsLocally(BmsBackbeatIndexedBundle bundle, BmsBarContext context)
        {
            HashSet<string> hashes = getLocalContentHashes(context);

            if (!string.IsNullOrEmpty(bundle.Sha256) && hashes.Contains(bundle.Sha256))
                return true;

            if (!string.IsNullOrEmpty(bundle.Md5) && context.BeatmapManager.TryGetChartSummaryByContentHash(bundle.Md5, out _))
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

        private static BmsBarPage pageOf(List<BmsBar> all, BmsBarPageCursor? after, int limit)
        {
            int offset = Math.Clamp(getOffset(after), 0, all.Count);
            int take = Math.Max(1, limit);
            List<BmsBar> page = all.Skip(offset).Take(take).ToList();
            int? nextOffset = offset + page.Count < all.Count ? offset + page.Count : null;

            return new BmsBarPage(page, nextOffset.HasValue ? new BmsBarPageCursor(null, nextOffset.Value.ToString(CultureInfo.InvariantCulture)) : null);
        }

        private static int getOffset(BmsBarPageCursor? after)
            => after is { FilterCursor: string cursorText } && int.TryParse(cursorText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed >= 0
                ? parsed
                : 0;
    }

    /// <summary>Standalone root folder listing the complete Backbeat library straight from the Backbeat source.</summary>
    public sealed class BmsBackbeatFolderBar : BmsDirectoryBar
    {
        private readonly BmsMultiSourceLibrarySource owner;

        public BmsBackbeatFolderBar(BmsMultiSourceLibrarySource owner)
        {
            this.owner = owner;
            Title = "Backbeat";
        }

        public override string Title { get; }

        public override bool IsSortable => false;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
            => GetPage(context, null, 150).Bars;

        public override BmsBarPage GetPage(BmsBarContext context, BmsBarPageCursor? after, int limit)
            => owner.GetBackbeatFolderPage(context, after, limit);

        public override BmsChartSummary? GetRandom(BmsBarContext context, IReadOnlyDictionary<string, JsonElement>? filter)
            => owner.GetRandomBackbeatFolderChart(context);

        public int CountMatches(BmsBarContext context) => owner.CountBackbeatFolderCharts(context);
    }
}
