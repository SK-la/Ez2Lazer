// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    public sealed class BmsBarContext
    {
        private readonly Lock backbeatHashLock = new Lock();
        private Dictionary<string, BmsBackbeatChartProjection>? backbeatProjectionBySha256;
        private Dictionary<string, BmsBackbeatChartProjection>? backbeatProjectionByMd5;
        private HashSet<string> localChartSha256 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> localChartMd5 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private IReadOnlyList<BmsBackbeatChartProjection> backbeatProjections = Array.Empty<BmsBackbeatChartProjection>();
        private readonly Lock localHashSync = new Lock();

        public required BMSBeatmapManager BeatmapManager { get; init; }

        public required BmsFolderTree FolderTree { get; init; }

        public required BmsSqlSongQuery SqlQuery { get; init; }

        public required string FilterDatabasePath { get; init; }

        public required BmsAnalyticsSqliteRepository Analytics { get; init; }

        public required BmsLampStore LampStore { get; init; }

        public required RealmAccess Realm { get; init; }

        /// <summary>
        /// Read-only Backbeat content. <see langword="null"/> hides the Backbeat source from the library.
        /// </summary>
        public IBackbeatContentSource? BackbeatContentSource { get; init; }

        /// <summary>
        /// Maps Backbeat bundle ids to the key count of their projected beatmap; ids without a projection are absent.
        /// </summary>
        public Func<IReadOnlyCollection<string>, IReadOnlyDictionary<string, int>>? BackbeatKeyCountLookup { get; init; }

        /// <summary>
        /// Builds the hash lookup using already-synchronised Realm projections. Call from a background thread.
        /// </summary>
        public void BuildBackbeatHashIndex()
        {
            HashSet<string> localSha256 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> localMd5 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int offset = 0; offset < BeatmapManager.ChartCount; offset += 500)
            {
                foreach (BMSChartCache chart in BeatmapManager.GetChartPage(offset, 500))
                {
                    if (BmsContentHash.LooksLikeSha256(chart.ContentSha256))
                        localSha256.Add(chart.ContentSha256);

                    if (BmsContentHash.LooksLikeMd5(chart.ContentMd5))
                        localMd5.Add(chart.ContentMd5);
                }
            }

            if (BackbeatContentSource == null)
            {
                lock (localHashSync)
                {
                    localChartSha256 = localSha256;
                    localChartMd5 = localMd5;
                }

                lock (backbeatHashLock)
                {
                    backbeatProjections = Array.Empty<BmsBackbeatChartProjection>();
                    backbeatProjectionBySha256 = new Dictionary<string, BmsBackbeatChartProjection>(StringComparer.OrdinalIgnoreCase);
                    backbeatProjectionByMd5 = new Dictionary<string, BmsBackbeatChartProjection>(StringComparer.OrdinalIgnoreCase);
                }
                return;
            }

            IReadOnlyList<BackbeatBundleEntry> bundles;

            try
            {
                bundles = BackbeatContentSource.EnumerateBmsBundles()
                                               .Where(bundle => !string.IsNullOrWhiteSpace(bundle.BundleId))
                                               .GroupBy(bundle => bundle.BundleId, StringComparer.Ordinal)
                                               .Select(group => group.Last())
                                               .OrderBy(bundle => bundle.BundleId, StringComparer.Ordinal)
                                               .ToArray();
            }
            catch
            {
                lock (backbeatHashLock)
                {
                    backbeatProjections = Array.Empty<BmsBackbeatChartProjection>();
                    rebuildBackbeatHashIndexes();
                }
                return;
            }

            List<(BackbeatBundleEntry Bundle, string Sha256, string Md5, int KeyCount)> projections = Realm.Run(realm =>
            {
                var result = new List<(BackbeatBundleEntry, string, string, int)>();

                foreach (BackbeatBundleEntry bundle in bundles)
                {
                    BeatmapInfo? beatmap = realm.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle.BundleId));
                    if (beatmap?.Metadata.Tags.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                               .Contains(BackbeatVirtualLibrary.SCORE_HASH_TAG_MARKER, StringComparer.Ordinal) != true)
                        continue;

                    string sha256 = BmsContentHash.LooksLikeSha256(beatmap.Hash) ? beatmap.Hash : string.Empty;
                    string md5 = BmsContentHash.LooksLikeMd5(beatmap.MD5Hash) ? beatmap.MD5Hash : string.Empty;

                    if (string.IsNullOrEmpty(sha256) && string.IsNullOrEmpty(md5))
                        continue;

                    result.Add((bundle, sha256, md5, (int)beatmap.Difficulty.CircleSize));
                }

                return result;
            });

            IReadOnlyDictionary<string, int> keyCounts;
            try
            {
                keyCounts = BackbeatKeyCountLookup?.Invoke(projections.Select(projection => projection.Bundle.BundleId).ToArray())
                            ?? new Dictionary<string, int>(StringComparer.Ordinal);
            }
            catch
            {
                keyCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            }

            lock (localHashSync)
            {
                localChartSha256 = localSha256;
                localChartMd5 = localMd5;
            }

            lock (backbeatHashLock)
            {
                backbeatProjections = projections.Select(projection => new BmsBackbeatChartProjection(
                    projection.Bundle,
                    projection.Sha256,
                    projection.Md5,
                    keyCounts.TryGetValue(projection.Bundle.BundleId, out int keyCount) ? keyCount : projection.KeyCount))
                                             .ToArray();
                rebuildBackbeatHashIndexes();
            }
        }

        internal bool IsBackbeatDuplicateOfLocal(string bundleId)
        {
            BmsBackbeatChartProjection match;
            lock (backbeatHashLock)
            {
                match = backbeatProjections.FirstOrDefault(projection => string.Equals(projection.Bundle.BundleId, bundleId, StringComparison.Ordinal));
                if (match.Bundle == null)
                    return false;
            }

            lock (localHashSync)
                return BmsContentHash.LooksLikeSha256(match.Sha256) && localChartSha256.Contains(match.Sha256)
                       || BmsContentHash.LooksLikeMd5(match.Md5) && localChartMd5.Contains(match.Md5);
        }

        internal bool TryGetBackbeatBundleByContentHash(string hash, out BmsBackbeatChartProjection projection)
        {
            projection = default;

            if (string.IsNullOrWhiteSpace(hash))
                return false;

            lock (backbeatHashLock)
            {
                if (BmsContentHash.LooksLikeSha256(hash))
                    return backbeatProjectionBySha256?.TryGetValue(hash, out projection) == true;

                if (BmsContentHash.LooksLikeMd5(hash))
                    return backbeatProjectionByMd5?.TryGetValue(hash, out projection) == true;
            }

            return false;
        }

        internal void SetBackbeatProjectionsForTesting(IEnumerable<BmsBackbeatChartProjection> projections)
        {
            lock (backbeatHashLock)
            {
                backbeatProjections = projections.ToArray();
                rebuildBackbeatHashIndexes();
            }
        }

        private void rebuildBackbeatHashIndexes()
        {
            var bySha256 = new Dictionary<string, BmsBackbeatChartProjection>(StringComparer.OrdinalIgnoreCase);
            var byMd5 = new Dictionary<string, BmsBackbeatChartProjection>(StringComparer.OrdinalIgnoreCase);

            HashSet<string> localSha256;
            HashSet<string> localMd5;
            lock (localHashSync)
            {
                localSha256 = new HashSet<string>(localChartSha256, StringComparer.OrdinalIgnoreCase);
                localMd5 = new HashSet<string>(localChartMd5, StringComparer.OrdinalIgnoreCase);
            }

            foreach (BmsBackbeatChartProjection projection in backbeatProjections.OrderBy(p => p.Bundle.BundleId, StringComparer.Ordinal))
            {
                if (BmsContentHash.LooksLikeSha256(projection.Sha256)
                    && !localSha256.Contains(projection.Sha256))
                    bySha256.TryAdd(projection.Sha256, projection);

                if (BmsContentHash.LooksLikeMd5(projection.Md5)
                    && !localMd5.Contains(projection.Md5))
                    byMd5.TryAdd(projection.Md5, projection);
            }

            backbeatProjectionBySha256 = bySha256;
            backbeatProjectionByMd5 = byMd5;
        }

        /// <summary>
        /// Text typed into the search box while a list is open. Sources that filter before paging apply it themselves.
        /// </summary>
        public string ListFilterText { get; set; } = string.Empty;

        public BmsKeyModeFilter KeyModeFilter { get; } = new BmsKeyModeFilter();

        public BmsSortPolicy SortPolicy { get; } = new BmsSortPolicy();

        public bool ShowInvisibleCharts { get; set; }

        public IReadOnlyList<BmsSearchEntry> SearchHistory { get; internal set; } = Array.Empty<BmsSearchEntry>();
    }

    internal readonly record struct BmsBackbeatChartProjection(BackbeatBundleEntry Bundle, string Sha256, string Md5, int KeyCount);

    public readonly record struct BmsSearchEntry(string Query, DateTime AddedAt);
}
