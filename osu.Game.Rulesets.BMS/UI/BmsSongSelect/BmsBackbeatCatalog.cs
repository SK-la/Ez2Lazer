// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Logging;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Shared, lazily populated snapshot of the Backbeat store for one navigator session.
    /// Rebuilding the root source or paging through the list reuses the same enumeration, sort and key-count caches.
    /// </summary>
    internal sealed class BmsBackbeatCatalog
    {
        private readonly IBackbeatContentSource source;
        private readonly Func<IReadOnlyCollection<string>, IReadOnlyDictionary<string, int>>? keyCountLookup;
        private readonly IBackbeatChartMetadataSource? metadataSource;
        private readonly object gate = new object();

        private IReadOnlyList<BackbeatBundleEntry>? bundles;
        private bool enumerationFailed;

        private readonly Dictionary<BmsSortMode, IReadOnlyList<BackbeatBundleEntry>> orderedBundles = new Dictionary<BmsSortMode, IReadOnlyList<BackbeatBundleEntry>>();
        private readonly Dictionary<BackbeatCatalogQuery, IReadOnlyList<BackbeatBundleEntry>> matchedBundles = new Dictionary<BackbeatCatalogQuery, IReadOnlyList<BackbeatBundleEntry>>();
        private readonly Dictionary<string, int> keyCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> keyCountsLookedUp = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, BmsChartMetadata> metadata = new Dictionary<string, BmsChartMetadata>(StringComparer.Ordinal);
        private readonly HashSet<string> metadataLookedUp = new HashSet<string>(StringComparer.Ordinal);

        public BmsBackbeatCatalog(
            IBackbeatContentSource source,
            Func<IReadOnlyCollection<string>, IReadOnlyDictionary<string, int>>? keyCountLookup,
            IBackbeatChartMetadataSource? metadataSource = null)
        {
            this.source = source;
            this.keyCountLookup = keyCountLookup;
            this.metadataSource = metadataSource;
        }

        public IReadOnlyList<BackbeatBundleEntry> GetBundles()
        {
            lock (gate)
                return getBundlesCore();
        }

        public IReadOnlyList<BackbeatBundleEntry> GetMatched(BmsSortMode sortMode, string filter, IReadOnlyCollection<int>? keyMode)
        {
            string keyModeKey = keyMode == null ? string.Empty : string.Join(",", keyMode.OrderBy(count => count));
            var query = new BackbeatCatalogQuery(sortMode, filter, keyModeKey);

            lock (gate)
            {
                if (matchedBundles.TryGetValue(query, out IReadOnlyList<BackbeatBundleEntry>? cached))
                    return cached;

                IReadOnlyList<BackbeatBundleEntry> all = getBundlesCore();

                if (!orderedBundles.TryGetValue(sortMode, out IReadOnlyList<BackbeatBundleEntry>? ordered))
                {
                    ordered = orderBundles(all, sortMode).ToArray();
                    orderedBundles.Add(sortMode, ordered);
                }

                IEnumerable<BackbeatBundleEntry> results = ordered;

                if (!string.IsNullOrEmpty(filter))
                {
                    results = results.Where(bundle => bundle.Description.Contains(filter, StringComparison.OrdinalIgnoreCase)
                                                      || bundle.BundleId.Contains(filter, StringComparison.OrdinalIgnoreCase)
                                                      || bundle.Extension.Contains(filter, StringComparison.OrdinalIgnoreCase));
                }

                if (keyMode != null)
                {
                    ensureKeyCountsCore(all);
                    results = results.Where(bundle => keyCounts.TryGetValue(bundle.BundleId, out int count) && keyMode.Contains(count));
                }

                IReadOnlyList<BackbeatBundleEntry> matched = results.ToArray();
                matchedBundles.Add(query, matched);
                return matched;
            }
        }

        public void EnsureKeyCounts(IReadOnlyCollection<BackbeatBundleEntry> targets)
        {
            lock (gate)
                ensureKeyCountsCore(targets);
        }

        public int GetKeyCount(string bundleId)
        {
            lock (gate)
                return keyCounts.TryGetValue(bundleId, out int count) ? count : BmsChartKeyCounter.FALLBACK_KEY_COUNT;
        }

        public void EnsureMetadata(IReadOnlyCollection<BackbeatBundleEntry> targets)
        {
            lock (gate)
                ensureMetadataCore(targets);
        }

        public BmsChartMetadata? GetMetadata(string bundleId)
        {
            lock (gate)
                return metadata.TryGetValue(bundleId, out BmsChartMetadata? value) ? value : null;
        }

        private void ensureMetadataCore(IReadOnlyCollection<BackbeatBundleEntry> targets)
        {
            if (metadataSource == null)
                return;

            string[] missing = targets.Select(bundle => bundle.BundleId)
                                      .Where(id => !metadataLookedUp.Contains(id))
                                      .Distinct(StringComparer.Ordinal)
                                      .ToArray();

            if (missing.Length == 0)
                return;

            IReadOnlyDictionary<string, BmsChartMetadata>? found = null;

            try
            {
                found = metadataSource.ReadChartMetadata(missing);
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Backbeat metadata read failed: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
            }

            foreach (string id in missing)
            {
                metadataLookedUp.Add(id);

                if (found != null && found.TryGetValue(id, out BmsChartMetadata? value))
                    metadata[id] = value;
            }
        }

        private IReadOnlyList<BackbeatBundleEntry> getBundlesCore()
        {
            if (bundles != null)
                return bundles;

            if (enumerationFailed)
                return Array.Empty<BackbeatBundleEntry>();

            try
            {
                bundles = source.EnumerateBmsBundles();
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Backbeat library enumeration failed: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                enumerationFailed = true;
                bundles = Array.Empty<BackbeatBundleEntry>();
            }

            return bundles;
        }

        private void ensureKeyCountsCore(IReadOnlyCollection<BackbeatBundleEntry> targets)
        {
            string[] missing = targets.Select(bundle => bundle.BundleId)
                                      .Where(id => !keyCountsLookedUp.Contains(id))
                                      .Distinct(StringComparer.Ordinal)
                                      .ToArray();

            if (missing.Length == 0)
                return;

            IReadOnlyDictionary<string, int>? found = null;

            try
            {
                found = keyCountLookup?.Invoke(missing);
            }
            catch (Exception ex)
            {
                // Key counts only decorate rows; a failing lookup must not take the song select down.
                Logger.Log($"[BMS] Backbeat key count lookup failed: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
            }

            foreach (string id in missing)
            {
                keyCountsLookedUp.Add(id);
                if (found != null && found.TryGetValue(id, out int count))
                    keyCounts[id] = toLocalKeyCount(count);
            }
        }

        // Realm projections store jbms-parser lane counts (7K = 8 lanes including scratch);
        // the local library index and its key-mode filter use key counts (7K = 7).
        private static int toLocalKeyCount(int count) => count switch
        {
            6 => 5,
            8 => 7,
            12 => 10,
            16 => 14,
            _ => count,
        };

        private readonly record struct BackbeatCatalogQuery(BmsSortMode SortMode, string Filter, string KeyMode);

        internal static IEnumerable<BackbeatBundleEntry> orderBundles(IReadOnlyList<BackbeatBundleEntry> source, BmsSortMode mode)
        {
            IOrderedEnumerable<BackbeatBundleEntry> ordered = mode == BmsSortMode.Level
                ? source.OrderBy(bundle => BmsBackbeatLibraryBar.ParseLevel(bundle.Description)).ThenBy(bundle => bundle.Description, StringComparer.OrdinalIgnoreCase)
                : source.OrderBy(bundle => bundle.Description, StringComparer.OrdinalIgnoreCase);

            return ordered.ThenBy(bundle => bundle.BundleId, StringComparer.Ordinal);
        }
    }
}
