// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    public sealed class BmsBarContext
    {
        private IBmsLibrarySource? activeSource;

        public required BMSBeatmapManager BeatmapManager { get; init; }

        public required BmsFolderTree FolderTree { get; init; }

        public required BmsSqlSongQuery SqlQuery { get; init; }

        public required string FilterDatabasePath { get; init; }

        public required BmsAnalyticsSqliteRepository Analytics { get; init; }

        public required BmsLampStore LampStore { get; init; }

        public required RealmAccess Realm { get; init; }

        /// <summary>
        /// Derived SQLite index for Backbeat (<c>EzBMS/index-Backbeat.sqlite</c>).
        /// Only populated when <see cref="ActiveSource"/> is <see cref="BmsLibrarySource.Backbeat"/>.
        /// </summary>
        public BmsBackbeatIndexRepository? BackbeatIndexRepository { get; init; }

        /// <summary>
        /// Read-only Backbeat content. <see langword="null"/> when Local is active or Backbeat is disabled/unavailable.
        /// </summary>
        public IBackbeatContentSource? BackbeatContentSource { get; init; }

        /// <summary>
        /// Maps Backbeat bundle ids to the key count of their projected beatmap; ids without a projection are absent.
        /// </summary>
        public Func<IReadOnlyCollection<string>, IReadOnlyDictionary<string, int>>? BackbeatKeyCountLookup { get; init; }

        /// <summary>
        /// The single active library source bound to this context at load time.
        /// Defaults to <see cref="BmsLocalLibrarySource"/> when not explicitly supplied.
        /// </summary>
        public IBmsLibrarySource ActiveSource
        {
            get => activeSource ??= new BmsLocalLibrarySource(BeatmapManager, FolderTree, SqlQuery);
            init => activeSource = value;
        }

        public BmsLibrarySource LibrarySourceKind => ActiveSource.Kind;

        /// <summary>
        /// Builds fallback in-memory hash projections from Realm when Backbeat is the active source
        /// and <see cref="BackbeatIndexRepository"/> is not populated yet. Call from a background thread.
        /// </summary>
        public void BuildBackbeatHashIndex()
        {
            BmsBackbeatLibrarySource? backbeatSource = ActiveSource as BmsBackbeatLibrarySource
                                                      ?? (ActiveSource as BmsMultiSourceLibrarySource)?.BackbeatSource;

            if (backbeatSource == null || !backbeatSource.IsAvailable || BackbeatContentSource == null)
                return;

            // When index-Backbeat.sqlite is already populated, table lookups read directly from SQLite.
            if (BackbeatIndexRepository is { BundleCount: > 0 })
                return;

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
                backbeatSource.SetFallbackProjectionsForTesting(Array.Empty<BmsBackbeatChartProjection>());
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

            IReadOnlyDictionary<string, int> keyCounts = BackbeatKeyCountLookup?.Invoke(projections.Select(projection => projection.Bundle.BundleId).ToArray())
                                                         ?? new Dictionary<string, int>(StringComparer.Ordinal);

            backbeatSource.SetFallbackProjectionsForTesting(projections.Select(projection => new BmsBackbeatChartProjection(
                projection.Bundle,
                projection.Sha256,
                projection.Md5,
                keyCounts.TryGetValue(projection.Bundle.BundleId, out int keyCount) ? keyCount : projection.KeyCount)));
        }

        internal void SetBackbeatProjectionsForTesting(IEnumerable<BmsBackbeatChartProjection> projections)
        {
            BmsBackbeatLibrarySource? backbeatSource = ActiveSource as BmsBackbeatLibrarySource
                                                      ?? (ActiveSource as BmsMultiSourceLibrarySource)?.BackbeatSource;
            backbeatSource?.SetFallbackProjectionsForTesting(projections);
        }

        /// <summary>
        /// Text typed into the search box while a list is open. Sources that filter before paging apply it themselves.
        /// </summary>
        public string ListFilterText { get; set; } = string.Empty;

        public BmsKeyModeFilter KeyModeFilter { get; } = new BmsKeyModeFilter();

        public BmsSortPolicy SortPolicy { get; } = new BmsSortPolicy();

        public BmsGroupMode GroupMode { get; set; } = BmsGroupMode.None;

        public EzChartMetricFilter MetricFilter { get; } = new EzChartMetricFilter();

        public BmsMultiDimensionalFilter MultiFilter { get; } = new BmsMultiDimensionalFilter();

        public BmsClassificationFilter ClassificationFilter { get; } = new BmsClassificationFilter();

        public BmsDifficultyTableGroupingState TableGrouping { get; } = new BmsDifficultyTableGroupingState();

        public BmsDifficultyTableStore? TableStore { get; init; }

        public string TableGroupingPath { get; init; } = string.Empty;

        /// <summary>Chart identifiers that belong to a Course collection.</summary>
        public HashSet<string> CourseChartKeys { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private BmsPlayStatsSnapshot? playStats;

        /// <summary>
        /// Play statistics snapshot shared by every table progress calculation in this context, instead of
        /// scanning Realm once per difficulty table.
        /// </summary>
        public BmsPlayStatsSnapshot GetPlayStats() => playStats ??= BmsPlayStatsSnapshot.Load(Realm);

        private bool courseChartKeysLoaded;

        /// <summary>Whether any classification, lamp, key-mode or range criterion is restricting the list.</summary>
        public bool IsClassificationFilterActive =>
            ClassificationFilter.IsActive
            || KeyModeFilter.IsRestrictive
            || MultiFilter.IsActive
            || MetricFilter.IsActive;

        /// <summary>
        /// Whether filter criteria or a non-default grouping is active.
        /// Later song-select surfaces can hide or restyle groups from this flag.
        /// </summary>
        public bool IsFilterOrMiscGroupingActive =>
            IsClassificationFilterActive
            || GroupMode != BmsGroupMode.None
            || !string.IsNullOrWhiteSpace(ListFilterText);

        /// <summary>Loads Course chart identifiers from the active Backbeat store when available.</summary>
        public void EnsureCourseChartKeys()
        {
            if (courseChartKeysLoaded)
                return;

            if (BackbeatContentSource is not BackbeatContentService service)
                return;

            if (!service.TryGetReader(out IBackbeatStoreReader? reader, out _) || reader == null)
                return;

            courseChartKeysLoaded = true;

            try
            {
                foreach (BackbeatCollectionSummary course in reader.ListCourses())
                {
                    BackbeatCourse? loaded = reader.GetCourse(course.Url);
                    if (loaded == null)
                        continue;

                    foreach (BackbeatChartEntry chart in loaded.Charts)
                    {
                        if (!string.IsNullOrEmpty(chart.ChartId))
                            CourseChartKeys.Add(chart.ChartId);
                    }
                }
            }
            catch (Exception)
            {
                // Course metadata is optional; classification continues with path heuristics.
            }
        }

        public string FilterPresetsPath { get; init; } = string.Empty;

        public bool ShowInvisibleCharts { get; set; }

        public IReadOnlyList<BmsSearchEntry> SearchHistory { get; set; } = Array.Empty<BmsSearchEntry>();
    }

    public readonly record struct BmsBackbeatChartProjection(BackbeatBundleEntry Bundle, string Sha256, string Md5, int KeyCount);

    public readonly record struct BmsSearchEntry(string Query, DateTime AddedAt);
}
