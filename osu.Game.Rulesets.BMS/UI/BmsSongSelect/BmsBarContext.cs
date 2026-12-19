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
        private readonly Lock backbeatCatalogLock = new Lock();
        private Dictionary<string, BmsBackbeatChartProjection>? backbeatProjectionBySha256;
        private Dictionary<string, BmsBackbeatChartProjection>? backbeatProjectionByMd5;
        private BmsBackbeatCatalog? backbeatCatalog;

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

        internal BmsBackbeatCatalog GetBackbeatCatalog()
        {
            if (BackbeatContentSource == null)
                throw new InvalidOperationException("Backbeat content source is not enabled.");

            lock (backbeatCatalogLock)
                return backbeatCatalog ??= new BmsBackbeatCatalog(BackbeatContentSource, BackbeatKeyCountLookup, BackbeatContentSource as IBackbeatChartMetadataSource);
        }

        /// <summary>
        /// Drops the shared Backbeat snapshot so the next access re-reads the store and projected key counts.
        /// </summary>
        internal void InvalidateBackbeatCatalog()
        {
            lock (backbeatCatalogLock)
                backbeatCatalog = null;
        }

        /// <summary>
        /// Builds the hash lookup using already-synchronised Realm projections. Call from a background thread.
        /// </summary>
        public void BuildBackbeatHashIndex()
        {
            if (BackbeatContentSource == null)
            {
                setBackbeatProjections(Array.Empty<BmsBackbeatChartProjection>());
                return;
            }

            IReadOnlyList<BackbeatBundleEntry> bundles = GetBackbeatCatalog()
                                                        .GetBundles()
                                                        .Where(bundle => !string.IsNullOrWhiteSpace(bundle.BundleId))
                                                        .GroupBy(bundle => bundle.BundleId, StringComparer.Ordinal)
                                                        .Select(group => group.Last())
                                                        .OrderBy(bundle => bundle.BundleId, StringComparer.Ordinal)
                                                        .ToArray();

            if (bundles.Count == 0)
            {
                setBackbeatProjections(Array.Empty<BmsBackbeatChartProjection>());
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

            setBackbeatProjections(projections.Select(projection => new BmsBackbeatChartProjection(
                projection.Bundle,
                projection.Sha256,
                projection.Md5,
                projection.KeyCount)));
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
            => setBackbeatProjections(projections);

        private void setBackbeatProjections(IEnumerable<BmsBackbeatChartProjection> projections)
        {
            var bySha256 = new Dictionary<string, BmsBackbeatChartProjection>(StringComparer.OrdinalIgnoreCase);
            var byMd5 = new Dictionary<string, BmsBackbeatChartProjection>(StringComparer.OrdinalIgnoreCase);

            foreach (BmsBackbeatChartProjection projection in projections.OrderBy(p => p.Bundle.BundleId, StringComparer.Ordinal))
            {
                if (BmsContentHash.LooksLikeSha256(projection.Sha256))
                    bySha256.TryAdd(projection.Sha256, projection);

                if (BmsContentHash.LooksLikeMd5(projection.Md5))
                    byMd5.TryAdd(projection.Md5, projection);
            }

            lock (backbeatHashLock)
            {
                backbeatProjectionBySha256 = bySha256;
                backbeatProjectionByMd5 = byMd5;
            }
        }

        /// <summary>
        /// Text typed into the search box while a list is open. Sources that filter before paging apply it themselves.
        /// </summary>
        public string ListFilterText { get; set; } = string.Empty;

        public BmsRajaKeyModeFilter KeyModeFilter { get; } = new BmsRajaKeyModeFilter();

        public BmsSortPolicy SortPolicy { get; } = new BmsSortPolicy();

        public bool ShowInvisibleCharts { get; set; }

        public IReadOnlyList<BmsRajaSearchEntry> SearchHistory { get; internal set; } = Array.Empty<BmsRajaSearchEntry>();
    }

    internal readonly record struct BmsBackbeatChartProjection(BackbeatBundleEntry Bundle, string Sha256, string Md5, int KeyCount);

    public readonly record struct BmsRajaSearchEntry(string Query, DateTime AddedAt);
}
