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

        private readonly object backbeatHashLock = new object();
        private IReadOnlyList<BackbeatBundleEntry>? backbeatBundles;
        private Dictionary<string, BackbeatBundleEntry>? backbeatBundlesById;
        private Dictionary<string, string>? backbeatBundlesBySha256;
        private Dictionary<string, string>? backbeatBundlesByMd5;
        private readonly Dictionary<string, BmsContentHashes> loadedBackbeatHashes = new Dictionary<string, BmsContentHashes>(StringComparer.Ordinal);
        private readonly HashSet<string> attemptedBackbeatHashes = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Resolves a difficulty-table content hash to an installed Backbeat bundle, using the lazily built BMS-side hash index.
        /// </summary>
        public bool TryGetBackbeatBundleByContentHash(string hash, out BackbeatBundleEntry bundle)
        {
            bundle = null!;

            if (BackbeatContentSource == null || (!BmsContentHash.LooksLikeSha256(hash) && !BmsContentHash.LooksLikeMd5(hash)))
                return false;

            lock (backbeatHashLock)
            {
                if (!ensureBackbeatBundles())
                    return false;

                if (BmsContentHash.LooksLikeSha256(hash))
                {
                    ensureSha256Index();
                    if (!backbeatBundlesBySha256!.TryGetValue(hash.ToLowerInvariant(), out string? bundleId))
                        return false;

                    bundle = backbeatBundlesById![bundleId];
                    return true;
                }

                ensureMd5Index();
                if (!backbeatBundlesByMd5!.TryGetValue(hash.ToLowerInvariant(), out string? md5BundleId))
                    return false;

                bundle = backbeatBundlesById![md5BundleId];
                return true;
            }
        }

        private bool ensureBackbeatBundles()
        {
            if (backbeatBundles != null)
                return true;

            try
            {
                backbeatBundles = BackbeatContentSource!.EnumerateBmsBundles()
                                                         .Where(bundle => !string.IsNullOrWhiteSpace(bundle.BundleId))
                                                         .GroupBy(bundle => bundle.BundleId, StringComparer.Ordinal)
                                                         .Select(group => group.Last())
                                                         .OrderBy(bundle => bundle.BundleId, StringComparer.Ordinal)
                                                         .ToArray();
                backbeatBundlesById = backbeatBundles.ToDictionary(bundle => bundle.BundleId, bundle => bundle, StringComparer.Ordinal);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void ensureSha256Index()
        {
            if (backbeatBundlesBySha256 != null)
                return;

            backbeatBundlesBySha256 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> projectedHashes = getProjectedBackbeatHashes();

            foreach (BackbeatBundleEntry bundle in backbeatBundles!)
            {
                if (projectedHashes.TryGetValue(bundle.BundleId, out string? projectedHash))
                {
                    backbeatBundlesBySha256.TryAdd(projectedHash, bundle.BundleId);
                    continue;
                }

                if (tryLoadBackbeatHashes(bundle, out BmsContentHashes hashes))
                    backbeatBundlesBySha256.TryAdd(hashes.Sha256, bundle.BundleId);
            }
        }

        private void ensureMd5Index()
        {
            if (backbeatBundlesByMd5 != null)
                return;

            backbeatBundlesByMd5 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (BackbeatBundleEntry bundle in backbeatBundles!)
            {
                if (!loadedBackbeatHashes.TryGetValue(bundle.BundleId, out BmsContentHashes hashes)
                    && !tryLoadBackbeatHashes(bundle, out hashes))
                    continue;

                if (BmsContentHash.LooksLikeMd5(hashes.Md5))
                    backbeatBundlesByMd5.TryAdd(hashes.Md5, bundle.BundleId);
            }
        }

        private Dictionary<string, string> getProjectedBackbeatHashes()
        {
            if (Realm == null)
                return new Dictionary<string, string>(StringComparer.Ordinal);

            try
            {
                return Realm.Run(realm => backbeatBundles!
                                               .Select(bundle => (bundle.BundleId, Beatmap: realm.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle.BundleId))))
                                               .Where(entry => entry.Beatmap != null
                                                               && entry.Beatmap.Metadata.Tags?.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                                                                   .Contains(BackbeatVirtualLibrary.SCORE_HASH_TAG_MARKER, StringComparer.Ordinal) == true
                                                               && BmsContentHash.LooksLikeSha256(entry.Beatmap.Hash))
                                               .ToDictionary(entry => entry.BundleId, entry => entry.Beatmap!.Hash, StringComparer.Ordinal));
            }
            catch
            {
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }
        }

        private bool tryLoadBackbeatHashes(BackbeatBundleEntry bundle, out BmsContentHashes hashes)
        {
            hashes = default;

            if (!attemptedBackbeatHashes.Add(bundle.BundleId))
                return loadedBackbeatHashes.TryGetValue(bundle.BundleId, out hashes);

            try
            {
                BackbeatBmsChart? chart = BackbeatContentSource!.TryOpenChart(bundle.BundleId);
                if (chart == null || chart.ChartData.IsEmpty)
                    return false;

                hashes = BmsContentHash.ComputeBytes(chart.ChartData.Span);
                loadedBackbeatHashes[bundle.BundleId] = hashes;
                backbeatBundlesBySha256?.TryAdd(hashes.Sha256, bundle.BundleId);
                backbeatBundlesByMd5?.TryAdd(hashes.Md5, bundle.BundleId);
                return hashes.IsValid;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Maps Backbeat bundle ids to the key count of their projected beatmap; ids without a projection are absent.
        /// </summary>
        public Func<IReadOnlyCollection<string>, IReadOnlyDictionary<string, int>>? BackbeatKeyCountLookup { get; init; }

        /// <summary>
        /// Text typed into the search box while a list is open. Sources that filter before paging apply it themselves.
        /// </summary>
        public string ListFilterText { get; set; } = string.Empty;

        public BmsRajaKeyModeFilter KeyModeFilter { get; } = new BmsRajaKeyModeFilter();

        public BmsSortPolicy SortPolicy { get; } = new BmsSortPolicy();

        public bool ShowInvisibleCharts { get; set; }

        public IReadOnlyList<BmsRajaSearchEntry> SearchHistory { get; internal set; } = Array.Empty<BmsRajaSearchEntry>();
    }

    public readonly record struct BmsRajaSearchEntry(string Query, DateTime AddedAt);
}
