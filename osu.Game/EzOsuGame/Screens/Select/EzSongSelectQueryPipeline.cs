// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace osu.Game.EzOsuGame.Screens.Select
{
    /// <summary>
    /// One grouped section emitted by <see cref="EzSongSelectQueryPipeline.Group{TItem}"/>.
    /// </summary>
    /// <typeparam name="TItem">The song-select item type.</typeparam>
    /// <param name="Label">Section header label.</param>
    /// <param name="Items">Items belonging to this section.</param>
    public readonly record struct EzSongSelectGroup<TItem>(string Label, IReadOnlyList<TItem> Items);

    /// <summary>
    /// Ruleset-agnostic song-select query pipeline for filtering, sorting, and grouping entries.
    /// </summary>
    public static class EzSongSelectQueryPipeline
    {
        /// <summary>Evaluates whether a single item matches <paramref name="state"/> and optional ruleset dimensions.</summary>
        public static bool Matches<TItem>(
            TItem item,
            EzSongSelectFilterState state,
            IEzSongSelectMetricsProvider<TItem>? metricsProvider = null,
            IEzSongSelectClearStatusProvider<TItem>? clearStatusProvider = null,
            IReadOnlyList<EzSongSelectFilterDimension<TItem>>? extraDimensions = null)
            where TItem : IEzSongSelectEntry
        {
            if (item.IsDirectory)
                return true;

            if (!string.IsNullOrWhiteSpace(state.Keyword))
            {
                string kw = state.Keyword.Trim();
                bool titleMatch = item.Title.Contains(kw, StringComparison.OrdinalIgnoreCase);
                bool artistMatch = item.Artist.Contains(kw, StringComparison.OrdinalIgnoreCase);

                if (!titleMatch && !artistMatch)
                    return false;
            }

            if (!item.IsOwned)
            {
                if (state.Ownership == EzSongSelectOwnershipFilter.OwnedOnly)
                    return false;

                if (state.MinClearRank != null || state.MaxClearRank != null || state.Metrics.IsActive)
                    return false;
            }
            else if (state.Ownership == EzSongSelectOwnershipFilter.UnownedOnly)
            {
                return false;
            }

            if (item.IsOwned && (state.MinClearRank != null || state.MaxClearRank != null))
            {
                int rank = clearStatusProvider?.GetClearStatus(item).Rank ?? 0;

                if (state.MinClearRank is int minRank && rank < minRank)
                    return false;

                if (state.MaxClearRank is int maxRank && rank > maxRank)
                    return false;
            }

            if (item.IsOwned && state.Metrics.IsActive)
            {
                EzSongSelectMetrics metrics = metricsProvider?.GetMetrics(item) ?? default;

                if (!state.Metrics.Matches(metrics.StarRating, metrics.Performance, metrics.Bpm, metrics.NoteCount, metrics.LengthMs))
                    return false;
            }

            if (extraDimensions != null)
            {
                for (int i = 0; i < extraDimensions.Count; i++)
                {
                    if (!extraDimensions[i].Predicate(item))
                        return false;
                }
            }

            return true;
        }

        /// <summary>Filters <paramref name="items"/> using <paramref name="state"/> and optional ruleset dimensions.</summary>
        public static IReadOnlyList<TItem> Filter<TItem>(
            IEnumerable<TItem> items,
            EzSongSelectFilterState state,
            IEzSongSelectMetricsProvider<TItem>? metricsProvider = null,
            IEzSongSelectClearStatusProvider<TItem>? clearStatusProvider = null,
            IReadOnlyList<EzSongSelectFilterDimension<TItem>>? extraDimensions = null)
            where TItem : IEzSongSelectEntry
        {
            if (!state.IsActive && (extraDimensions == null || extraDimensions.Count == 0))
                return items as IReadOnlyList<TItem> ?? items.ToList();

            var result = new List<TItem>();

            foreach (TItem item in items)
            {
                if (Matches(item, state, metricsProvider, clearStatusProvider, extraDimensions))
                    result.Add(item);
            }

            return result;
        }

        /// <summary>
        /// Sorts <paramref name="items"/> with directories kept ahead of chart entries,
        /// using <paramref name="sort"/> and case-insensitive title tie-breaking.
        /// </summary>
        public static IReadOnlyList<TItem> Sort<TItem>(IEnumerable<TItem> items, EzSongSelectSortDescriptor<TItem>? sort)
            where TItem : IEzSongSelectEntry
        {
            var list = items as IReadOnlyList<TItem> ?? items.ToList();
            var directories = list.Where(static i => i.IsDirectory).ToList();
            var entries = list.Where(static i => !i.IsDirectory).ToList();

            entries.Sort((a, b) =>
            {
                if (sort != null)
                {
                    int primary = sort.Comparison(a, b);
                    if (primary != 0)
                        return primary;
                }

                return StringComparer.OrdinalIgnoreCase.Compare(a.Title, b.Title);
            });

            directories.AddRange(entries);
            return directories;
        }

        /// <summary>Groups non-directory <paramref name="items"/> according to <paramref name="group"/>.</summary>
        public static IReadOnlyList<EzSongSelectGroup<TItem>> Group<TItem>(IEnumerable<TItem> items, EzSongSelectGroupDescriptor<TItem> group)
            where TItem : IEzSongSelectEntry
        {
            var groups = items
                .Where(static i => !i.IsDirectory)
                .GroupBy(group.GroupKeySelector)
                .OrderBy(static g => g.Key.Order)
                .ThenBy(static g => g.Key.Label, StringComparer.OrdinalIgnoreCase);

            var result = new List<EzSongSelectGroup<TItem>>();

            foreach (var g in groups)
                result.Add(new EzSongSelectGroup<TItem>(g.Key.Label, g.ToList()));

            return result;
        }
    }

    /// <summary>
    /// Ruleset-agnostic ownership and clear-progress summary for a collection or difficulty table.
    /// </summary>
    public sealed class EzCollectionProgressSummary
    {
        /// <summary>Total entries in the collection.</summary>
        public int TotalEntries { get; }

        /// <summary>Number of locally owned entries.</summary>
        public int OwnedCount { get; }

        /// <summary>Number of unowned entries.</summary>
        public int MissingCount => TotalEntries - OwnedCount;

        /// <summary>Number of unowned entries that expose a download source.</summary>
        public int DownloadableMissingCount { get; }

        /// <summary>Number of owned entries whose clear status counts as cleared.</summary>
        public int ClearedCount { get; }

        /// <summary>Histogram of owned entries keyed by clear-status rank.</summary>
        public IReadOnlyDictionary<int, int> ClearRankCounts { get; }

        /// <summary>Ratio of owned entries to total entries (0..1).</summary>
        public double OwnershipRatio => TotalEntries > 0 ? (double)OwnedCount / TotalEntries : 0;

        /// <summary>Ratio of cleared entries to owned entries (0..1).</summary>
        public double ClearRatio => OwnedCount > 0 ? (double)ClearedCount / OwnedCount : 0;

        /// <summary>Creates a collection progress summary.</summary>
        public EzCollectionProgressSummary(
            int totalEntries,
            int ownedCount,
            int downloadableMissingCount,
            int clearedCount,
            IReadOnlyDictionary<int, int> clearRankCounts)
        {
            TotalEntries = totalEntries;
            OwnedCount = ownedCount;
            DownloadableMissingCount = downloadableMissingCount;
            ClearedCount = clearedCount;
            ClearRankCounts = clearRankCounts;
        }

        /// <summary>Computes ownership and clear statistics across <paramref name="items"/>.</summary>
        public static EzCollectionProgressSummary Compute<TItem>(
            IEnumerable<TItem> items,
            IEzSongSelectClearStatusProvider<TItem>? clearStatusProvider = null)
            where TItem : IEzSongSelectEntry
        {
            int total = 0;
            int owned = 0;
            int downloadableMissing = 0;
            int cleared = 0;
            var rankCounts = new Dictionary<int, int>();

            foreach (TItem item in items)
            {
                if (item.IsDirectory)
                    continue;

                total++;

                if (item.IsOwned)
                {
                    owned++;
                    EzSongSelectClearStatus status = clearStatusProvider?.GetClearStatus(item) ?? EzSongSelectClearStatus.UNPLAYED;
                    rankCounts[status.Rank] = rankCounts.GetValueOrDefault(status.Rank) + 1;

                    if (status.IsCleared)
                        cleared++;
                }
                else if (item.HasDownloadSource)
                {
                    downloadableMissing++;
                }
            }

            return new EzCollectionProgressSummary(total, owned, downloadableMissing, cleared, rankCounts);
        }

        /// <summary>Formats a compact one-line ownership and clear-progress badge.</summary>
        public string FormatCompactBadge()
        {
            if (TotalEntries == 0)
                return "0 charts";

            int clearPct = (int)Math.Round(ClearRatio * 100);
            string baseText = $"{OwnedCount}/{TotalEntries} owned · {ClearedCount}/{OwnedCount} clear ({clearPct.ToString(CultureInfo.InvariantCulture)}%)";

            if (DownloadableMissingCount > 0)
                return $"{baseText} · {DownloadableMissingCount} dl";

            return baseText;
        }
    }
}
