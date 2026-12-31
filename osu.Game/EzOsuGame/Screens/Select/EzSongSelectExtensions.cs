// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;

namespace osu.Game.EzOsuGame.Screens.Select
{
    /// <summary>
    /// Ruleset extension point supplying unified chart metrics for song-select items.
    /// </summary>
    /// <typeparam name="TItem">The song-select item type.</typeparam>
    public interface IEzSongSelectMetricsProvider<in TItem>
    {
        /// <summary>Returns the numeric metric snapshot for <paramref name="item"/>.</summary>
        EzSongSelectMetrics GetMetrics(TItem item);
    }

    /// <summary>
    /// Ruleset extension point supplying clear/completion status for song-select items.
    /// </summary>
    /// <typeparam name="TItem">The song-select item type.</typeparam>
    public interface IEzSongSelectClearStatusProvider<in TItem>
    {
        /// <summary>Returns the ordered clear status for <paramref name="item"/>.</summary>
        EzSongSelectClearStatus GetClearStatus(TItem item);
    }

    /// <summary>
    /// Ruleset extension point supplying external collections or difficulty tables and their entries.
    /// </summary>
    /// <typeparam name="TCollection">Collection or table descriptor type.</typeparam>
    /// <typeparam name="TEntry">Entry type inside a collection.</typeparam>
    public interface IEzSongSelectCollectionSource<TCollection, out TEntry>
    {
        /// <summary>Returns all available collections or tables.</summary>
        IReadOnlyList<TCollection> GetCollections();

        /// <summary>Resolves the entries belonging to <paramref name="collection"/>.</summary>
        IReadOnlyList<TEntry> GetEntries(TCollection collection);
    }

    /// <summary>
    /// Descriptor for one song-select sort order.
    /// </summary>
    /// <typeparam name="TItem">The song-select item type.</typeparam>
    public sealed class EzSongSelectSortDescriptor<TItem>
    {
        /// <summary>Stable identifier of this sort mode.</summary>
        public string Id { get; }

        /// <summary>Display label for UI.</summary>
        public string Label { get; }

        /// <summary>Primary comparison delegate for ordering two entries.</summary>
        public Comparison<TItem> Comparison { get; }

        /// <summary>Creates a new sort descriptor with an explicit comparison delegate.</summary>
        public EzSongSelectSortDescriptor(string id, string label, Comparison<TItem> comparison)
        {
            Id = id;
            Label = label;
            Comparison = comparison;
        }

        /// <summary>Creates a numeric sort descriptor.</summary>
        public static EzSongSelectSortDescriptor<TItem> ByNumber(string id, string label, Func<TItem, double> selector, bool descending = false)
            => new EzSongSelectSortDescriptor<TItem>(id, label, (a, b) =>
            {
                int cmp = selector(a).CompareTo(selector(b));
                return descending ? -cmp : cmp;
            });

        /// <summary>Creates a case-insensitive string sort descriptor.</summary>
        public static EzSongSelectSortDescriptor<TItem> ByString(string id, string label, Func<TItem, string> selector, bool descending = false)
            => new EzSongSelectSortDescriptor<TItem>(id, label, (a, b) =>
            {
                int cmp = StringComparer.OrdinalIgnoreCase.Compare(selector(a), selector(b));
                return descending ? -cmp : cmp;
            });
    }

    /// <summary>
    /// Descriptor for one song-select grouping mode.
    /// </summary>
    /// <typeparam name="TItem">The song-select item type.</typeparam>
    public sealed class EzSongSelectGroupDescriptor<TItem>
    {
        /// <summary>Stable identifier of this grouping mode.</summary>
        public string Id { get; }

        /// <summary>Display label for UI.</summary>
        public string Label { get; }

        /// <summary>Selector returning an ordering key and section header label for an item.</summary>
        public Func<TItem, (int Order, string Label)> GroupKeySelector { get; }

        /// <summary>Creates a new group descriptor.</summary>
        public EzSongSelectGroupDescriptor(string id, string label, Func<TItem, (int Order, string Label)> groupKeySelector)
        {
            Id = id;
            Label = label;
            GroupKeySelector = groupKeySelector;
        }
    }

    /// <summary>
    /// Ruleset-defined filter predicate plugged into the generic song-select query pipeline.
    /// </summary>
    /// <typeparam name="TItem">The song-select item type.</typeparam>
    public sealed class EzSongSelectFilterDimension<TItem>
    {
        /// <summary>Stable identifier of this filter dimension.</summary>
        public string Id { get; }

        /// <summary>Display label for UI.</summary>
        public string Label { get; }

        /// <summary>Predicate returning true when an item satisfies this dimension.</summary>
        public Func<TItem, bool> Predicate { get; }

        /// <summary>Creates a new filter dimension.</summary>
        public EzSongSelectFilterDimension(string id, string label, Func<TItem, bool> predicate)
        {
            Id = id;
            Label = label;
            Predicate = predicate;
        }
    }
}
