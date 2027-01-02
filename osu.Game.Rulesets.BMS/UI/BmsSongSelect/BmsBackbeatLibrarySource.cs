// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using System.Text.Json;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets.BMS.Audio;
using osu.Framework.Logging;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;
using osu.Game.Rulesets.BMS.UI.SongSelect;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Backbeat BMS library source backed exclusively by <see cref="BmsBackbeatIndexRepository"/>
    /// (<c>EzBMS/index-Backbeat.sqlite</c>) and read-only <see cref="IBackbeatContentSource"/>.
    /// Never queries or falls back to the local <see cref="BMSBeatmapManager"/> library.
    /// </summary>
    public sealed class BmsBackbeatLibrarySource : IBmsLibrarySource
    {
        private readonly IBackbeatContentSource? contentSource;
        private readonly Filtering.BmsBackbeatCommandQuery commandQuery = new Filtering.BmsBackbeatCommandQuery();
        private readonly BMSBeatmapManager beatmapManager;
        private readonly Lock projectionLock = new Lock();
        private Dictionary<string, BmsBackbeatChartProjection>? fallbackProjectionBySha256;
        private Dictionary<string, BmsBackbeatChartProjection>? fallbackProjectionByMd5;

        public BmsBackbeatLibrarySource(
            BMSBeatmapManager beatmapManager,
            BmsBackbeatIndexRepository? indexRepository,
            IBackbeatContentSource? contentSource,
            bool isEnabled,
            string? unavailableReason = null)
        {
            this.beatmapManager = beatmapManager ?? throw new ArgumentNullException(nameof(beatmapManager));
            IndexRepository = indexRepository;
            this.contentSource = isEnabled ? contentSource : null;
            IsAvailable = isEnabled && contentSource != null && string.IsNullOrWhiteSpace(unavailableReason);
            UnavailableReason = IsAvailable
                ? null
                : !isEnabled
                    ? "Backbeat 曲库未启用（可在设置中开启）"
                    : !string.IsNullOrWhiteSpace(unavailableReason)
                        ? unavailableReason
                        : "未找到可用的 Backbeat 曲库";
        }

        public BmsLibrarySource Kind => BmsLibrarySource.Backbeat;

        public bool IsAvailable { get; }

        public string? UnavailableReason { get; }

        public BmsBackbeatIndexRepository? IndexRepository { get; }

        public IBackbeatContentSource? ContentSource => IsAvailable ? contentSource : null;

        public IReadOnlyList<BmsBar> BuildRootSourceBars(BmsBarContext context)
        {
            var bars = new List<BmsBar>
            {
                new BmsSectionLabelBar("── Backbeat ──"),
            };

            if (!IsAvailable)
            {
                bars.Add(new BmsPlaceholderHintBar(UnavailableReason ?? "Backbeat 曲库当前不可用"));
                bars.Add(new BmsSwitchLibrarySourceBar(BmsLibrarySource.Local, "Backbeat 不可用时不会静默回退，点击切回本地曲库"));
                return bars;
            }

            bars.Add(new BmsBackbeatLibraryBar());
            return bars;
        }

        public BmsBarPage Search(BmsBarContext context, string query, BmsBarPageCursor? after, int limit)
        {
            if (!IsAvailable)
                return new BmsBarPage(Array.Empty<BmsBar>(), null);

            int offset = after is { FilterCursor: string cursorText } && int.TryParse(cursorText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed >= 0
                ? parsed
                : 0;

            if (IndexRepository is { BundleCount: > 0 })
            {
                var (items, nextOffset) = IndexRepository.QueryPage(
                    query,
                    context.KeyModeFilter.ToKeyCounts(),
                    context.SortPolicy.IndexSort,
                    offset,
                    limit);

                return new BmsBarPage(
                    items.Select(bundle => (BmsBar)new BmsSongBar(bundle.ToChartSummary(), bundle.BundleId)).ToList(),
                    nextOffset.HasValue ? new BmsBarPageCursor(null, nextOffset.Value.ToString(CultureInfo.InvariantCulture)) : null);
            }

            return new BmsBackbeatLibraryBar(query).GetPage(context, after, limit);
        }

        public BmsChartSummary? GetRandomSearch(BmsBarContext context, string query, IReadOnlyDictionary<string, JsonElement>? filter)
        {
            if (!IsAvailable)
                return null;

            IReadOnlyCollection<int>? keyCounts = context.KeyModeFilter.ToKeyCounts();

            if (IndexRepository is { BundleCount: > 0 })
                return IndexRepository.GetRandom(query, keyCounts)?.ToChartSummary();

            return pickRandomFromContentSource(context, query, keyCounts);
        }

        public BmsBarPage ExecuteCommand(BmsBarContext context, string sql, bool showInvisible, BmsBarPageCursor? after, int limit)
        {
            IReadOnlyList<BmsBackbeatIndexedBundle> matched = queryCommands(context, sql, showInvisible);
            int offset = after is { FilterCursor: string cursorText } && int.TryParse(cursorText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed >= 0
                ? parsed
                : 0;
            offset = Math.Clamp(offset, 0, matched.Count);
            int end = Math.Min(matched.Count, offset + Math.Max(1, limit));

            var bars = new List<BmsBar>(end - offset);

            for (int i = offset; i < end; i++)
                bars.Add(new BmsSongBar(matched[i].ToChartSummary(), matched[i].BundleId));

            return new BmsBarPage(bars, end < matched.Count ? new BmsBarPageCursor(null, end.ToString(CultureInfo.InvariantCulture)) : null);
        }

        public BmsChartSummary? GetRandomCommand(BmsBarContext context, string sql, bool showInvisible, IReadOnlyDictionary<string, JsonElement>? filter)
        {
            IReadOnlyList<BmsBackbeatIndexedBundle> matched = queryCommands(context, sql, showInvisible);
            return matched.Count == 0 ? null : matched[Random.Shared.Next(matched.Count)].ToChartSummary();
        }

        /// <summary>Number of Backbeat charts matching a filter/favourite command.</summary>
        public int CountCommandMatches(BmsBarContext context, string sql, bool showInvisible)
            => queryCommands(context, sql, showInvisible).Count;

        internal IReadOnlyList<BmsBackbeatIndexedBundle>? ListBundlesForMerge() => listBundles();

        internal IReadOnlyList<BmsBackbeatIndexedBundle> QueryCommandsForMerge(BmsBarContext context, string sql, bool showInvisible)
            => queryCommands(context, sql, showInvisible);

        /// <summary>Number of Backbeat charts in the active pool, honouring the key-mode filter.</summary>
        public int CountCharts(BmsBarContext context, bool applyKeyModeFilter = true)
            => TryCountCharts(context, applyKeyModeFilter, out int count) ? count : 0;

        // Enumeration failure returns false so the root list can stay visible without inventing a chart count.
        internal bool TryCountCharts(BmsBarContext context, bool applyKeyModeFilter, out int count)
        {
            count = 0;
            bool lookupFailed = false;

            if (!IsAvailable)
                return true;

            IReadOnlyList<BmsBackbeatIndexedBundle>? bundles = listBundles();

            if (bundles == null)
                return false;

            IReadOnlyCollection<int>? keyCounts = applyKeyModeFilter ? context.KeyModeFilter.ToKeyCounts() : null;

            if (keyCounts == null)
            {
                count = bundles.Count;
                return true;
            }

            // Without the index, key counts come from the projected beatmaps, as the chart list itself does.
            IReadOnlyDictionary<string, int>? projected = IndexRepository is { BundleCount: > 0 }
                ? null
                : projectedKeyCounts(context, bundles, out lookupFailed);

            // A failed key-count lookup would count these bundles with the fallback key count.
            if (lookupFailed)
                return false;

            count = bundles.Count(bundle =>
            {
                int keyCount = projected != null && projected.TryGetValue(bundle.BundleId, out int found) ? found : bundle.KeyCount;
                return keyCounts.Contains(keyCount);
            });
            return true;
        }

        private readonly Dictionary<string, int> projectedKeyCountCache = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> projectedKeyCountsLookedUp = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Projected key counts for bundles that are not in the index, looked up once per bundle.</summary>
        private IReadOnlyDictionary<string, int>? projectedKeyCounts(BmsBarContext context, IReadOnlyList<BmsBackbeatIndexedBundle> bundles, out bool lookupFailed)
        {
            lookupFailed = false;

            if (context.BackbeatKeyCountLookup == null)
                return null;

            string[] missing = bundles.Select(bundle => bundle.BundleId).Where(id => !projectedKeyCountsLookedUp.Contains(id)).Distinct(StringComparer.Ordinal).ToArray();

            if (missing.Length > 0)
            {
                IReadOnlyDictionary<string, int>? found;

                try
                {
                    found = context.BackbeatKeyCountLookup(missing);
                }
                catch (Exception ex)
                {
                    Logger.Log($"[BMS] Backbeat key count lookup failed: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                    found = null;
                    lookupFailed = true;
                }

                if (found != null)
                {
                    foreach (string id in missing)
                    {
                        projectedKeyCountsLookedUp.Add(id);

                        if (found.TryGetValue(id, out int count))
                            projectedKeyCountCache[id] = count;
                    }
                }
            }

            return projectedKeyCountCache;
        }

        private IReadOnlyList<BmsBackbeatIndexedBundle> queryCommands(BmsBarContext context, string sql, bool showInvisible)
        {
            if (!IsAvailable)
                return Array.Empty<BmsBackbeatIndexedBundle>();

            IReadOnlyCollection<int>? keyCounts = showInvisible ? null : context.KeyModeFilter.ToKeyCounts();
            IReadOnlyList<BmsBackbeatIndexedBundle>? bundles = listBundles();
            return bundles == null ? Array.Empty<BmsBackbeatIndexedBundle>() : commandQuery.Execute(bundles, sql, keyCounts, context);
        }

        private IReadOnlyList<BmsBackbeatIndexedBundle>? listBundles()
        {
            if (IndexRepository is { BundleCount: > 0 })
                return IndexRepository.GetAll();

            if (contentSource == null)
                return Array.Empty<BmsBackbeatIndexedBundle>();

            try
            {
                return contentSource.EnumerateBmsBundles()
                                    .Where(bundle => !string.IsNullOrWhiteSpace(bundle.BundleId))
                                    .GroupBy(bundle => bundle.BundleId, StringComparer.Ordinal)
                                    .Select(group => group.Last())
                                    .Select(bundle => new BmsBackbeatIndexedBundle(
                                        bundle.BundleId,
                                        string.Empty,
                                        bundle.Description,
                                        string.Empty,
                                        bundle.Description,
                                        bundle.Extension,
                                        BmsChartKeyCounter.FALLBACK_KEY_COUNT,
                                        0,
                                        string.Empty,
                                        string.Empty,
                                        string.Empty,
                                        0))
                                    .ToList();
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Backbeat library enumeration failed: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                return null;
            }
        }

        public bool TryResolveDifficultyTableEntry(BmsTableEntry entry, out BmsSongBar? songBar)
        {
            songBar = null;

            if (!IsAvailable)
                return false;

            if (tryLookupIndexedBundle(entry, out BmsBackbeatIndexedBundle? indexed) && indexed != null)
            {
                songBar = new BmsSongBar(indexed.ToChartSummary(), indexed.BundleId);
                return true;
            }

            if (tryLookupFallbackProjection(entry, out BmsBackbeatChartProjection projection))
            {
                songBar = BmsBackbeatLibraryBar.CreateSongBarForDifficultyTable(projection);
                return true;
            }

            return false;
        }

        public bool HasChartForTableEntry(BmsTableEntry entry, out BmsChartSummary? summary)
        {
            summary = null;

            if (!IsAvailable)
                return false;

            if (tryLookupIndexedBundle(entry, out BmsBackbeatIndexedBundle? indexed) && indexed != null)
            {
                summary = indexed.ToChartSummary();
                return true;
            }

            if (tryLookupFallbackProjection(entry, out BmsBackbeatChartProjection projection))
            {
                summary = BmsBackbeatLibraryBar.CreateSongBarForDifficultyTable(projection).Summary;
                return true;
            }

            return false;
        }

        public BmsChartSummary? GetRandomChart(BmsBarContext context)
        {
            if (!IsAvailable)
                return null;

            IReadOnlyCollection<int>? keyCounts = context.KeyModeFilter.ToKeyCounts();

            if (IndexRepository is { BundleCount: > 0 })
                return IndexRepository.GetRandom(null, keyCounts)?.ToChartSummary();

            return pickRandomFromContentSource(context, null, keyCounts);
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
            beatmapInfo = null;
            chartPath = string.Empty;
            chartCache = null;
            resourceProvider = null;

            // Backbeat source strictly rejects non-Backbeat songs and refuses playback when unavailable.
            if (!IsAvailable || contentSource == null || song.BackbeatBundleId is not string bundleId)
                return false;

            return BmsSongSelectPlayHelper.TryResolveBackbeatSource(
                bundleId,
                realm,
                beatmapManager,
                bmsRulesetInfo,
                song.Summary.Title,
                contentSource,
                out beatmapInfo,
                out chartPath,
                out resourceProvider);
        }

        internal void SetFallbackProjectionsForTesting(IEnumerable<BmsBackbeatChartProjection> projections)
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

            lock (projectionLock)
            {
                fallbackProjectionBySha256 = bySha256;
                fallbackProjectionByMd5 = byMd5;
            }
        }

        private bool tryLookupIndexedBundle(BmsTableEntry entry, out BmsBackbeatIndexedBundle? bundle)
        {
            bundle = null;

            if (IndexRepository == null)
                return false;

            if (!string.IsNullOrEmpty(entry.Sha256) && IndexRepository.TryGetByContentHash(entry.Sha256, out BmsBackbeatIndexedBundle bySha))
            {
                bundle = bySha;
                return true;
            }

            if (!string.IsNullOrEmpty(entry.Md5) && IndexRepository.TryGetByContentHash(entry.Md5, out BmsBackbeatIndexedBundle byMd5))
            {
                bundle = byMd5;
                return true;
            }

            return false;
        }

        private bool tryLookupFallbackProjection(BmsTableEntry entry, out BmsBackbeatChartProjection projection)
        {
            projection = default;

            lock (projectionLock)
            {
                if (!string.IsNullOrEmpty(entry.Sha256)
                    && BmsContentHash.LooksLikeSha256(entry.Sha256)
                    && fallbackProjectionBySha256?.TryGetValue(entry.Sha256, out projection) == true)
                    return true;

                if (!string.IsNullOrEmpty(entry.Md5)
                    && BmsContentHash.LooksLikeMd5(entry.Md5)
                    && fallbackProjectionByMd5?.TryGetValue(entry.Md5, out projection) == true)
                    return true;
            }

            return false;
        }

        private BmsChartSummary? pickRandomFromContentSource(BmsBarContext context, string? filter, IReadOnlyCollection<int>? keyCounts)
        {
            if (contentSource == null)
                return null;

            BmsBarPage page = new BmsBackbeatLibraryBar(filter).GetPage(context, null, int.MaxValue);
            BmsSongBar[] songs = page.Bars.OfType<BmsSongBar>().ToArray();

            if (songs.Length == 0)
                return null;

            return songs[Random.Shared.Next(songs.Length)].Summary;
        }
    }
}
