// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Extensions;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Graphics.Carousel;
using osu.Game.Localisation;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Select.Filter;
using osu.Game.Utils;

namespace osu.Game.Screens.Select
{
    public class BeatmapCarouselFilterGrouping : ICarouselFilter
    {
        public bool BeatmapSetsGroupedTogether { get; private set; }

        /// <summary>
        /// The total number of beatmap difficulties displayed post filter.
        /// </summary>
        public int BeatmapItemsCount { get; private set; }

        public IDictionary<object, (CarouselItem item, int index)> ItemMap => itemMap;

        /// <summary>
        /// Beatmap sets contain difficulties as related panels. This dictionary holds the relationships between set-difficulties to allow expanding them on selection.
        /// </summary>
        public IDictionary<GroupedBeatmapSet, List<CarouselItem>> SetItems => setMap;

        /// <summary>
        /// Groups contain children which are group-selectable. This dictionary holds the relationships between groups-panels to allow expanding them on selection.
        /// </summary>
        public IDictionary<GroupDefinition, List<CarouselItem>> GroupItems => groupMap;

        private Dictionary<object, (CarouselItem, int)> itemMap = new Dictionary<object, (CarouselItem, int)>();
        private Dictionary<Guid, GroupedBeatmap> beatmapMap = new Dictionary<Guid, GroupedBeatmap>();
        private List<GroupedBeatmap> beatmapsInFilterOrder = new List<GroupedBeatmap>();
        private List<GroupedBeatmap> uniqueBeatmapsInFilterOrder = new List<GroupedBeatmap>();
        private Dictionary<GroupedBeatmapSet, List<CarouselItem>> setMap = new Dictionary<GroupedBeatmapSet, List<CarouselItem>>();
        private Dictionary<GroupDefinition, List<CarouselItem>> groupMap = new Dictionary<GroupDefinition, List<CarouselItem>>();

        internal IReadOnlyList<GroupedBeatmap> BeatmapsInFilterOrder => beatmapsInFilterOrder;
        internal IReadOnlyList<GroupedBeatmap> UniqueBeatmapsInFilterOrder => uniqueBeatmapsInFilterOrder;

        internal GroupedBeatmap? GetFirstGroupedBeatmap(BeatmapInfo beatmap) =>
            beatmapMap.GetValueOrDefault(beatmap.ID);

        internal void ActivateResult(IList<CarouselItem> items)
        {
            if (items is not GroupingResult result)
                return;

            Interlocked.Exchange(ref itemMap, result.ItemMap);
            Interlocked.Exchange(ref beatmapMap, result.BeatmapMap);
            Interlocked.Exchange(ref beatmapsInFilterOrder, result.BeatmapsInFilterOrder);
            Interlocked.Exchange(ref uniqueBeatmapsInFilterOrder, result.UniqueBeatmapsInFilterOrder);
            Interlocked.Exchange(ref setMap, result.SetMap);
            Interlocked.Exchange(ref groupMap, result.GroupMap);
            BeatmapSetsGroupedTogether = result.BeatmapSetsGroupedTogether;
            BeatmapItemsCount = result.BeatmapItemsCount;
        }

        public required Func<FilterCriteria> GetCriteria { get; init; }
        public required Func<List<BeatmapCollection>> GetCollections { get; init; }
        public required Func<FilterCriteria, IReadOnlyDictionary<Guid, ScoreRank>> GetLocalUserTopRanks { get; init; }
        public required Func<HashSet<int>> GetFavouriteBeatmapSets { get; init; }
        public required Func<IEnumerable<BeatmapInfo>, CancellationToken, Task<IReadOnlyDictionary<BeatmapInfo, double>>> GetDifficultiesForOperationsAsync { get; init; }
        public required Func<IEnumerable<BeatmapInfo>, CancellationToken, Task<IReadOnlyDictionary<BeatmapInfo, double>>> GetPpForOperationsAsync { get; init; }
        public Func<IEnumerable<BeatmapInfo>, EzAnalysisSystem, string, CancellationToken, Task<IReadOnlyDictionary<BeatmapInfo, double>>>? GetSkillAxisForOperationsAsync { get; init; }

        public async Task<List<CarouselItem>> Run(IEnumerable<CarouselItem> items, CancellationToken cancellationToken)
        {
            return await Task.Run(() =>
            {
                // preallocate space for the new mappings using last known estimates
                var itemList = (List<CarouselItem>)items;
                var newItemMap = new Dictionary<object, (CarouselItem, int)>(itemMap.Count);
                var newBeatmapMap = new Dictionary<Guid, GroupedBeatmap>(itemList.Count);
                var newBeatmapsInFilterOrder = new List<GroupedBeatmap>(itemList.Count);
                List<GroupedBeatmap>? newUniqueBeatmapsInFilterOrder = null;
                var newSetMap = new Dictionary<GroupedBeatmapSet, List<CarouselItem>>(setMap.Count);
                var newGroupMap = new Dictionary<GroupDefinition, List<CarouselItem>>(groupMap.Count);

                var criteria = GetCriteria();
                bool beatmapSetsGroupedTogether = ShouldGroupBeatmapsTogether(criteria);
                var newItems = new GroupingResult(
                    itemList.Count,
                    newItemMap,
                    newBeatmapMap,
                    newBeatmapsInFilterOrder,
                    newSetMap,
                    newGroupMap);

                IReadOnlyDictionary<BeatmapInfo, double>? operationDifficulties = null;
                IReadOnlyDictionary<BeatmapInfo, double>? operationPpValues = null;

                // Difficulty and PP grouping read the analysis system the beatmap's ruleset is set to.
                bool useDifficultyGrouping = itemList.Count > 1
                                             && criteria.Group == GroupMode.Difficulty;
                bool usePpGrouping = criteria.Group == GroupMode.PP && itemList.Count > 0;
                bool useSkillAxisGrouping = criteria.Group == GroupMode.SkillAxis
                                            && !string.IsNullOrEmpty(criteria.SkillAxisGroupId)
                                            && criteria.SkillAxisGroupSystem != EzAnalysisSystem.None
                                            && itemList.Count > 0;

                IReadOnlyDictionary<BeatmapInfo, double>? operationSkillAxisValues = null;

                if (useDifficultyGrouping)
                {
                    var uniqueBeatmaps = itemList.Select(i => (BeatmapInfo)i.Model).Distinct().ToList();
                    operationDifficulties = GetDifficultiesForOperationsAsync(uniqueBeatmaps, cancellationToken)
                                            .GetAwaiter()
                                            .GetResult();
                }

                if (usePpGrouping)
                {
                    var uniqueBeatmaps = itemList.Select(i => (BeatmapInfo)i.Model).Distinct().ToList();
                    operationPpValues = GetPpForOperationsAsync(uniqueBeatmaps, cancellationToken)
                                        .GetAwaiter()
                                        .GetResult();
                }

                if (useSkillAxisGrouping && GetSkillAxisForOperationsAsync != null)
                {
                    var uniqueBeatmaps = itemList.Select(i => (BeatmapInfo)i.Model).Distinct().ToList();
                    operationSkillAxisValues = GetSkillAxisForOperationsAsync(
                                                   uniqueBeatmaps,
                                                   criteria.SkillAxisGroupSystem,
                                                   criteria.SkillAxisGroupId!,
                                                   cancellationToken)
                                               .GetAwaiter()
                                               .GetResult();
                }

                double getDifficulty(BeatmapInfo beatmap)
                {
                    if (operationDifficulties != null && operationDifficulties.TryGetValue(beatmap, out double difficulty))
                        return difficulty;

                    return EzRulesetReadout.SelectedValues(beatmap).Star ?? beatmap.StarRating;
                }

                double? getPp(BeatmapInfo beatmap)
                {
                    if (operationPpValues != null && operationPpValues.TryGetValue(beatmap, out double pp))
                        return pp;

                    return null;
                }

                double? getSkillAxis(BeatmapInfo beatmap)
                {
                    if (operationSkillAxisValues != null && operationSkillAxisValues.TryGetValue(beatmap, out double value))
                        return value;

                    return null;
                }

                var groups = orderMatchingGroupsBySortDirection(getGroups(itemList, criteria, getDifficulty, getPp, getSkillAxis), criteria);
                int displayedBeatmapsCount = 0;

                foreach (var (group, itemsInGroup) in groups)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    CarouselItem? groupItem = null;
                    List<CarouselItem>? currentGroupItems = null;
                    List<CarouselItem>? currentSetItems = null;
                    BeatmapInfo? lastBeatmap = null;

                    if (group != null)
                    {
                        newGroupMap[group] = currentGroupItems = [with(capacity: itemsInGroup.Count + 1)];

                        addItem(groupItem = new CarouselItem(group)
                        {
                            DrawHeight = PanelGroup.HEIGHT,
                            DepthLayer = -2,
                        });
                    }

                    foreach (var item in itemsInGroup)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var beatmap = (BeatmapInfo)item.Model;

                        bool newBeatmapSet = lastBeatmap?.BeatmapSet!.ID != beatmap.BeatmapSet!.ID;
                        GroupedBeatmapSet? groupedBeatmapSet = null;

                        if (newBeatmapSet)
                        {
                            groupedBeatmapSet = new GroupedBeatmapSet(group, beatmap.BeatmapSet!);
                            ref var setItems = ref newSetMap.GetValueRefOrAddDefault(groupedBeatmapSet, out bool exists);
                            if (!exists || setItems == null)
                                setItems = [];
                            currentSetItems = setItems;
                        }

                        if (beatmapSetsGroupedTogether)
                        {
                            if (newBeatmapSet)
                            {
                                if (groupItem != null)
                                    groupItem.NestedItemCount++;

                                addItem(new CarouselItem(groupedBeatmapSet!)
                                {
                                    DrawHeight = PanelBeatmapSet.HEIGHT,
                                    DepthLayer = -1
                                });
                            }
                        }
                        else
                        {
                            if (groupItem != null)
                                groupItem.NestedItemCount++;
                        }

                        var groupedBeatmap = new GroupedBeatmap(group, beatmap);
                        newBeatmapsInFilterOrder.Add(groupedBeatmap);
                        bool firstGroupedBeatmap = newBeatmapMap.TryAdd(beatmap.ID, groupedBeatmap);

                        if (!firstGroupedBeatmap && newUniqueBeatmapsInFilterOrder == null)
                        {
                            newUniqueBeatmapsInFilterOrder = new List<GroupedBeatmap>(newBeatmapMap.Count);

                            for (int i = 0; i < newBeatmapsInFilterOrder.Count - 1; i++)
                                newUniqueBeatmapsInFilterOrder.Add(newBeatmapsInFilterOrder[i]);
                        }
                        else if (firstGroupedBeatmap)
                            newUniqueBeatmapsInFilterOrder?.Add(groupedBeatmap);

                        addItem(new CarouselItem(groupedBeatmap)
                        {
                            DrawHeight = beatmapSetsGroupedTogether ? PanelBeatmap.HEIGHT : PanelBeatmapStandalone.HEIGHT,
                        });
                        lastBeatmap = beatmap;
                        displayedBeatmapsCount++;
                    }

                    void addItem(CarouselItem i)
                    {
                        newItems.Add(i);

                        newItemMap[i.Model] = (i, newItems.Count - 1);
                        currentGroupItems?.Add(i);
                        currentSetItems?.Add(i);

                        i.IsVisible = i.Model is GroupDefinition || (group == null && (i.Model is GroupedBeatmapSet || !beatmapSetsGroupedTogether));
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();

                newItems.SetMetadata(
                    beatmapSetsGroupedTogether,
                    displayedBeatmapsCount,
                    newUniqueBeatmapsInFilterOrder ?? newBeatmapsInFilterOrder);
                return newItems;
            }, cancellationToken).ConfigureAwait(false);
        }

        public static bool ShouldGroupBeatmapsTogether(FilterCriteria criteria)
        {
            // In certain cases, we intentionally split out difficulties
            // where it's more relevant or convenient to view them as individual items.
            if (criteria.Sort is SortMode.Difficulty or SortMode.SkillAxis
                || criteria.Group is GroupMode.Difficulty or GroupMode.PP or GroupMode.SkillAxis)
                return false;
            if (criteria.Sort == SortMode.LastPlayed && criteria.Group == GroupMode.LastPlayed)
                return false;
            if (criteria.Group == GroupMode.RankAchieved)
                return false;

            // In the majority case we group sets together for display.
            return true;
        }

        private static List<GroupMapping> orderMatchingGroupsBySortDirection(List<GroupMapping> groups, FilterCriteria criteria)
        {
            bool naturallyDescending;

            switch (criteria.Group)
            {
                case GroupMode.Artist when criteria.Sort == SortMode.Artist:
                case GroupMode.Author when criteria.Sort == SortMode.Author:
                case GroupMode.Title when criteria.Sort == SortMode.Title:
                case GroupMode.BPM when criteria.Sort == SortMode.BPM:
                case GroupMode.Difficulty when criteria.Sort == SortMode.Difficulty:
                case GroupMode.PP when criteria.Sort == SortMode.PP:
                case GroupMode.Length when criteria.Sort == SortMode.Length:
                    naturallyDescending = false;
                    break;

                case GroupMode.DateAdded when criteria.Sort == SortMode.DateAdded:
                case GroupMode.DateRanked when criteria.Sort == SortMode.DateRanked:
                case GroupMode.LastPlayed when criteria.Sort == SortMode.LastPlayed:
                    naturallyDescending = false;
                    break;

                case GroupMode.SkillAxis when criteria.Sort == SortMode.SkillAxis:
                    naturallyDescending = true;
                    break;

                default:
                    return groups;
            }

            bool requestedDescending = criteria.SortDirection == SortDirection.Descending;

            if (requestedDescending == naturallyDescending)
                return groups;

            bool isMissingGroup(GroupMapping group) => criteria.Group switch
            {
                GroupMode.DateRanked => group.Group!.Order == 0,
                GroupMode.LastPlayed or GroupMode.PP or GroupMode.SkillAxis => group.Group!.Order == int.MaxValue,
                _ => false,
            };

            List<GroupMapping> sortableGroups = groups.Where(g => !isMissingGroup(g)).Reverse().ToList();
            List<GroupMapping> missingGroups = groups.Where(isMissingGroup).ToList();
            sortableGroups.AddRange(missingGroups);
            return sortableGroups;
        }

        private List<GroupMapping> getGroups(List<CarouselItem> items,
                                             FilterCriteria criteria,
                                             Func<BeatmapInfo, double> getDifficulty,
                                             Func<BeatmapInfo, double?> getPp,
                                             Func<BeatmapInfo, double?> getSkillAxis)
        {
            switch (criteria.Group)
            {
                case GroupMode.None:
                    return new List<GroupMapping> { new GroupMapping(null, items) };

                case GroupMode.Artist:
                    return getGroupsBy(b => defineGroupAlphabetically(b.BeatmapSet!.Metadata.Artist), items);

                case GroupMode.Author:
                    return getGroupsBy(b => defineGroupAlphabetically(b.BeatmapSet!.Metadata.Author.Username), items);

                case GroupMode.Title:
                    return getGroupsBy(b => defineGroupAlphabetically(b.BeatmapSet!.Metadata.Title), items);

                case GroupMode.DateAdded:
                    return getGroupsBy(b => defineGroupByDate(b.BeatmapSet!.DateAdded), items);

                case GroupMode.DateRanked:
                    return getGroupsBy(b => defineGroupByRankedDate(b.BeatmapSet!.DateRanked), items);

                case GroupMode.LastPlayed:
                    return getGroupsBy(b =>
                    {
                        var date = b.LastPlayed;

                        if (date == null)
                            return new GroupDefinition(int.MaxValue, BeatmapCarouselFilterGroupingStrings.NeverPlayed).Yield();

                        return defineGroupByDate(date.Value);
                    }, items);

                case GroupMode.RankedStatus:
                    return getGroupsBy(b => defineGroupByStatus(b.BeatmapSet!.Status), items);

                case GroupMode.BPM:
                    return getGroupsBy(b => defineGroupByBPM(FormatUtils.RoundBPM(b.BPM)), items);

                case GroupMode.Difficulty:
                    return getGroupsBy(b => defineGroupByStars(getDifficulty(b)), items);

                case GroupMode.PP:
                    return getGroupsBy(b => defineGroupByPp(getPp(b)), items);

                case GroupMode.SkillAxis:
                    return getGroupsBy(b => defineGroupBySkillAxis(getSkillAxis(b), criteria.SkillAxisGroupSystem), items);

                case GroupMode.Length:
                    return getGroupsBy(b => defineGroupByLength(b.Length), items);

                case GroupMode.Source:
                    return getGroupsBy(defineGroupBySource, items);

                case GroupMode.Collections:
                {
                    var collections = GetCollections();
                    return defineGroupsByCollection(items, collections);
                }

                case GroupMode.MyMaps:
                    return getGroupsBy(b => defineGroupByOwnMaps(b, criteria.LocalUserId, criteria.LocalUserUsername), items);

                case GroupMode.RankAchieved:
                {
                    var topRankMapping = GetLocalUserTopRanks(criteria);
                    return getGroupsBy(b => defineGroupByRankAchieved(b, topRankMapping), items);
                }

                case GroupMode.Favourites:
                {
                    var favouriteBeatmapSets = GetFavouriteBeatmapSets();
                    return getGroupsBy(b => defineGroupByFavourites(b, favouriteBeatmapSets), items);
                }

                case GroupMode.Variant:
                {
                    var rulesetInstance = criteria.Ruleset?.CreateInstance();

                    if (rulesetInstance == null || rulesetInstance.GameplayVariants.Count() <= 1)
                        goto case GroupMode.None;

                    return getGroupsBy(b => defineGroupByVariant(rulesetInstance, b, criteria.Mods), items);
                }

                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        // Keep these lookup snapshots attached to the result until the carousel publishes that exact list.
        private sealed class GroupingResult : List<CarouselItem>
        {
            public Dictionary<object, (CarouselItem, int)> ItemMap { get; }
            public Dictionary<Guid, GroupedBeatmap> BeatmapMap { get; }
            public List<GroupedBeatmap> BeatmapsInFilterOrder { get; }
            public List<GroupedBeatmap> UniqueBeatmapsInFilterOrder { get; private set; } = null!;
            public Dictionary<GroupedBeatmapSet, List<CarouselItem>> SetMap { get; }
            public Dictionary<GroupDefinition, List<CarouselItem>> GroupMap { get; }
            public bool BeatmapSetsGroupedTogether { get; private set; }
            public int BeatmapItemsCount { get; private set; }

            public GroupingResult(
                int capacity,
                Dictionary<object, (CarouselItem, int)> itemMap,
                Dictionary<Guid, GroupedBeatmap> beatmapMap,
                List<GroupedBeatmap> beatmapsInFilterOrder,
                Dictionary<GroupedBeatmapSet, List<CarouselItem>> setMap,
                Dictionary<GroupDefinition, List<CarouselItem>> groupMap)
                : base(capacity)
            {
                ItemMap = itemMap;
                BeatmapMap = beatmapMap;
                BeatmapsInFilterOrder = beatmapsInFilterOrder;
                UniqueBeatmapsInFilterOrder = beatmapsInFilterOrder;
                SetMap = setMap;
                GroupMap = groupMap;
            }

            public void SetMetadata(bool beatmapSetsGroupedTogether, int beatmapItemsCount, List<GroupedBeatmap> beatmaps)
            {
                BeatmapSetsGroupedTogether = beatmapSetsGroupedTogether;
                BeatmapItemsCount = beatmapItemsCount;
                UniqueBeatmapsInFilterOrder = beatmaps;
            }
        }

        private List<GroupMapping> getGroupsBy(Func<BeatmapInfo, IEnumerable<GroupDefinition>> defineGroups, List<CarouselItem> items)
        {
            var groups = new Dictionary<GroupDefinition, GroupMapping>();

            foreach (var item in items)
            {
                foreach (var groupDefinition in defineGroups((BeatmapInfo)item.Model))
                {
                    if (!groups.TryGetValue(groupDefinition, out var group))
                        group = groups[groupDefinition] = new GroupMapping(groupDefinition, []);

                    group.ItemsInGroup.Add(item);
                }
            }

            return groups.Values
                         .OrderBy(g => g.Group!.Order)
                         .ThenBy(g => g.Group!.Title.ToString())
                         .ToList();
        }

        private IEnumerable<GroupDefinition> defineGroupAlphabetically(string name)
        {
            char firstChar = name.FirstOrDefault();

            if (char.IsAsciiDigit(firstChar))
                return new GroupDefinition(int.MinValue, "0-9").Yield();

            if (char.IsAsciiLetter(firstChar))
                return new GroupDefinition(char.ToUpperInvariant(firstChar) - 'A', char.ToUpperInvariant(firstChar).ToString()).Yield();

            if (EzSortComparer.TryGetPinyinGroupLetter(name, out char pinyinInitial))
                return new GroupDefinition(pinyinInitial - 'A', pinyinInitial.ToString()).Yield();

            return new GroupDefinition(int.MaxValue, BeatmapCarouselFilterGroupingStrings.OtherSymbols).Yield();
        }

        private IEnumerable<GroupDefinition> defineGroupByDate(DateTimeOffset date)
        {
            var now = DateTimeOffset.Now;
            var elapsed = now - date;

            if (elapsed.TotalDays < 1)
                return new GroupDefinition(0, BeatmapCarouselFilterGroupingStrings.Today).Yield();

            if (elapsed.TotalDays < 2)
                return new GroupDefinition(1, BeatmapCarouselFilterGroupingStrings.Yesterday).Yield();

            if (elapsed.TotalDays < 7)
                return new GroupDefinition(2, BeatmapCarouselFilterGroupingStrings.LastWeek).Yield();

            if (elapsed.TotalDays < 30)
                return new GroupDefinition(3, BeatmapCarouselFilterGroupingStrings.LastMonth).Yield();

            for (int i = 60; i <= 150; i += 30)
            {
                if (elapsed.TotalDays < i)
                    return new GroupDefinition(i, BeatmapCarouselFilterGroupingStrings.MonthsAgo(i / 30 - 1)).Yield();
            }

            return new GroupDefinition(151, BeatmapCarouselFilterGroupingStrings.OverMonthsAgo(5)).Yield();
        }

        private IEnumerable<GroupDefinition> defineGroupByRankedDate(DateTimeOffset? date)
        {
            if (date == null)
                return new GroupDefinition(0, BeatmapCarouselFilterGroupingStrings.Unranked).Yield();

            return new GroupDefinition(-date.Value.Year, $"{date.Value.Year}").Yield();
        }

        private IEnumerable<GroupDefinition> defineGroupByStatus(BeatmapOnlineStatus status)
        {
            switch (status)
            {
                case BeatmapOnlineStatus.Ranked:
                case BeatmapOnlineStatus.Approved:
                    return new RankedStatusGroupDefinition(0, BeatmapOnlineStatus.Ranked).Yield();

                case BeatmapOnlineStatus.Qualified:
                    return new RankedStatusGroupDefinition(1, status).Yield();

                case BeatmapOnlineStatus.WIP:
                    return new RankedStatusGroupDefinition(2, status).Yield();

                case BeatmapOnlineStatus.Pending:
                    return new RankedStatusGroupDefinition(3, status).Yield();

                case BeatmapOnlineStatus.Graveyard:
                    return new RankedStatusGroupDefinition(4, status).Yield();

                case BeatmapOnlineStatus.LocallyModified:
                    return new RankedStatusGroupDefinition(5, status).Yield();

                case BeatmapOnlineStatus.None:
                    return new RankedStatusGroupDefinition(6, status).Yield();

                case BeatmapOnlineStatus.Loved:
                    return new RankedStatusGroupDefinition(7, status).Yield();

                default:
                    throw new ArgumentOutOfRangeException(nameof(status), status, null);
            }
        }

        private IEnumerable<GroupDefinition> defineGroupByBPM(double bpm)
        {
            if (bpm < 60)
                return new GroupDefinition(60, BeatmapCarouselFilterGroupingStrings.UnderBPM(60)).Yield();

            for (int i = 70; i <= 300; i += 10)
            {
                if (bpm < i)
                    return new GroupDefinition(i, BeatmapCarouselFilterGroupingStrings.RangeBPM(i - 10, i)).Yield();
            }

            return new GroupDefinition(301, BeatmapCarouselFilterGroupingStrings.OverBPM(300)).Yield();
        }

        private IEnumerable<GroupDefinition> defineGroupByStars(double stars)
        {
            // truncation is intentional - compare `FormatUtils.FormatStarRating()`
            int starInt = (int)stars;
            var starDifficulty = new StarDifficulty(starInt, 0);

            if (starInt == 0)
                return new StarDifficultyGroupDefinition(0, BeatmapCarouselFilterGroupingStrings.BelowStars(1), starDifficulty).Yield();

            if (starInt < 15)
                return new StarDifficultyGroupDefinition(starInt, BeatmapCarouselFilterGroupingStrings.Stars(starInt), starDifficulty).Yield();

            return new StarDifficultyGroupDefinition(15, BeatmapCarouselFilterGroupingStrings.OverStars(15), new StarDifficulty(15, 0)).Yield();
        }

        private IEnumerable<GroupDefinition> defineGroupByLength(double length)
        {
            for (int i = 1; i < 6; i++)
            {
                if (length <= i * 60_000)
                    return new GroupDefinition(i, BeatmapCarouselFilterGroupingStrings.MinutesOrLess(i)).Yield();
            }

            if (length <= 10 * 60_000)
                return new GroupDefinition(10, BeatmapCarouselFilterGroupingStrings.MinutesOrLess(10)).Yield();

            return new GroupDefinition(11, BeatmapCarouselFilterGroupingStrings.OverMinutes(10)).Yield();
        }

        private IEnumerable<GroupDefinition> defineGroupByPp(double? pp)
        {
            if (pp is not double value || !double.IsFinite(value))
                return new GroupDefinition(int.MaxValue, "Unknown PP").Yield();

            int bucketStart = Math.Max(0, (int)Math.Floor(value / 100d) * 100);
            return new GroupDefinition(bucketStart, $"{bucketStart} - {bucketStart + 100} PP").Yield();
        }

        private IEnumerable<GroupDefinition> defineGroupBySkillAxis(double? axisValue, EzAnalysisSystem system)
        {
            if (axisValue is not double value || !double.IsFinite(value))
                return new GroupDefinition(int.MaxValue, "Unanalysed").Yield();

            // Mina MSD and CSI scores live near star-scale / 0-1; PPP axes are star-like. One-star buckets keep
            // the group headers readable without a per-system table.
            double step = system == EzAnalysisSystem.CSI ? 0.2 : 1.0;
            int bucket = (int)Math.Floor(Math.Max(0, value) / step);
            double bucketStart = bucket * step;
            double bucketEnd = bucketStart + step;

            string label = system == EzAnalysisSystem.CSI
                ? $"{bucketStart:0.0} - {bucketEnd:0.0}"
                : $"{bucketStart:0} - {bucketEnd:0}";

            return new GroupDefinition(-bucket, label).Yield();
        }

        private static readonly string[] touhou_needles =
        [
            "touhou", "東方", "东方", "touhou project", "東方Project", "東方プロジェクト", "동방프로젝트", "동방Project", "tohou",
            "瑶山百灵", "藤咲かりん", "小峠舞", "ZUN", "上海アリス幻樂団", "上海アリス", "Team Shanghai Alice", "IOSYS", "EastNewSound", "幽閉サテライト", "C-CLAYS", "Silver Forest", "Sound Holic", "Alstroemeria Records",
            "豚乙女", "Demetori", "SOUND HOLIC",
            "幽闭星光",
            "博麗", "霊夢", "霊夢", "魔理沙", "アリス", "咲夜", "レミリア", "フランドール", "チルノ", "パチュリー", "妖夢", "鈴仙", "早苗", "映姫", "幽々子", "蓮子", "メディスン", "妖怪",
            "地霊殿", "紅魔郷", "妖々夢", "永夜抄", "花映塚", "風神録", "神霊廟", "輝針城", "紺珠伝", "天空璋", "鬼形獣", "虹龍洞"
        ];

        private static readonly string[] vocaloid_needles =
        [
            "vocaloid", "ボーカロイド", "보컬로이드", "vocaloids", "vocaloid music", "diva",
            "miku", "hatsune", "kagamine", "gumi", "luka", "meiko", "kaito", "鏡音", "初音", "巡音", "巡音ルカ", "鏡音リン", "鏡音レン", "MEIKO", "KAITO", "GUMI"
        ];

        private static readonly string[] ez2_needles = ["ez2", "ez2ac", "ez2dj", "ez2on"];

        private static readonly string[] djmax_needles = ["djmax", "디제이맥스", "DJMAX"];

        private static readonly string[] bms_needles = ["bms", "bof"];

        private static readonly string[] bemani_needles =
        [
            "iidx", "beatmania iidx", "beatmania", "beatmaniaIIDX", "konami", "bemani", "sdvx", "sound voltex",
            "pop'n music", "pop'n", "popn", "guitarFreaks", "drummania", "DDR", "dance dance revolution", "DanceDanceRevolution", "jubeat", "reflec beat", "REFLEC BEAT",
            "あさき", "dj TAKA", "DJ YOSHITAKA", " 猫叉Master", "U1", "L.E.D.", "wac", "Qrispy Joybox", "PON", "DJ TOTTO", "PHQUASE", "村井圣夜"
        ];

        private static readonly string[] o2_needles = ["o2jam", "o2mania", "오투잼", "[荣誉]", "[木星灵魂]", "[木星]", "劲乐团"];

        private static readonly string[] acg_needles =
        [
            "tv", "tv-size", "tv size", "anime", "op", "ed", "tv_ver", "アニメ", "动画", "acg", "galgame", "dmm", "Douga", "Nico",
            "game"
        ];

        private static bool containsAny(string haystack, ReadOnlySpan<string> needles)
        {
            if (string.IsNullOrEmpty(haystack))
                return false;

            foreach (string n in needles)
            {
                if (!string.IsNullOrEmpty(n) && haystack.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        private IEnumerable<GroupDefinition> defineGroupBySource(BeatmapInfo beatmap)
        {
            var meta = beatmap.BeatmapSet!.Metadata;

            string source = meta.Source;
            string tags = meta.Tags;
            string title = meta.Title;
            string artist = meta.Artist;
            string diff = beatmap.DifficultyName;

            // combine fields for matching, but preserve whether source was provided
            bool hasSource = !string.IsNullOrWhiteSpace(source);
            string combined = string.Join(" ", source, tags, title, artist, diff).Trim();

            if (string.IsNullOrWhiteSpace(combined))
                return new GroupDefinition(200, "Unsourced").Yield();

            if (containsAny(combined, touhou_needles))
                return new GroupDefinition(2, "东方Project").Yield();

            if (containsAny(combined, vocaloid_needles))
                return new GroupDefinition(4, "VOCALOID").Yield();

            if (containsAny(combined, ez2_needles))
                return new GroupDefinition(1, "EZ2AC").Yield();

            if (containsAny(combined, djmax_needles))
                return new GroupDefinition(0, "DJMAX").Yield();

            if (containsAny(combined, bms_needles))
                return new GroupDefinition(0, "BMS").Yield();

            if (containsAny(combined, bemani_needles))
                return new GroupDefinition(0, "BEMANI SOUND").Yield();

            if (containsAny(combined, o2_needles))
                return new GroupDefinition(0, "O2").Yield();

            if (containsAny(combined, acg_needles))
                return new GroupDefinition(3, "ACG").Yield();

            // Ez: group beatmaps with storyboard or video that didn't match any game-specific group above.
            // Placed after game groups so that e.g. "vocaloid" beatmaps still go to VOCALOID group even if they also have media.
            if (beatmap.HasStoryboard == true || beatmap.HasVideo == true)
                return new GroupDefinition(5, "Has StoryBoard/Vedio").Yield();

            // If none of the special rules matched but the source field was provided, put into Others
            if (hasSource)
                return new GroupDefinition(50, "Others").Yield();

            // No source and no match -> Unsourced
            return new GroupDefinition(200, "Unsourced").Yield();
        }

        private List<GroupMapping> defineGroupsByCollection(List<CarouselItem> carouselItems, List<BeatmapCollection> allCollections)
        {
            Dictionary<GroupDefinition, GroupMapping> groupMappings = new Dictionary<GroupDefinition, GroupMapping>();
            // this is a pre-built mapping of MD5s to a list of collections in which this MD5 is found in.
            // the reason to pre-build this is that `BeatmapCollection.BeatmapMD5Hashes` is a list and therefore a naive implementation would be slow,
            // particularly in edge cases where most beatmaps are in more than one collection.
            Dictionary<string, List<GroupDefinition>> md5ToCollectionsMap = new Dictionary<string, List<GroupDefinition>>();

            for (int i = 0; i < allCollections.Count; i++)
            {
                var collection = allCollections[i];
                // NOTE: the ordering of the incoming collection list is significant and needs to be preserved.
                // the fallback to ordering by name cannot be relied on.
                // see xmldoc of `BeatmapCarousel.GetAllCollections()`.
                var groupDefinition = new GroupDefinition(i, collection.Name);
                groupMappings[groupDefinition] = new GroupMapping(groupDefinition, []);

                foreach (string md5 in collection.BeatmapMD5Hashes)
                {
                    ref var collections = ref md5ToCollectionsMap.GetValueRefOrAddDefault(md5, out bool exists);
                    if (!exists || collections == null)
                        collections = [];
                    collections.Add(groupDefinition);
                }
            }

            var notInCollection = new GroupDefinition(int.MaxValue, BeatmapCarouselFilterGroupingStrings.NotInCollection);
            groupMappings[notInCollection] = new GroupMapping(notInCollection, []);

            foreach (var item in carouselItems)
            {
                var beatmap = (BeatmapInfo)item.Model;

                if (string.IsNullOrEmpty(beatmap.MD5Hash))
                    continue;

                // as a side note, even reading the `MD5Hash` off a realm model is slow if done enough times,
                // so it definitely helps that thanks to the mapping it needs to only be retrieved once
                if (md5ToCollectionsMap.TryGetValue(beatmap.MD5Hash, out var collections))
                {
                    foreach (var collection in collections)
                        groupMappings[collection].ItemsInGroup.Add(item);
                }
                else
                    groupMappings[notInCollection].ItemsInGroup.Add(item);
            }

            return groupMappings.Values
                                // safety against potentially empty eagerly-initialised groups
                                // (could happen if user has a collection with MD5s of maps that aren't locally available)
                                .Where(mapping => mapping.ItemsInGroup.Count > 0)
                                .OrderBy(mapping => mapping.Group!.Order)
                                .ToList();
        }

        private IEnumerable<GroupDefinition> defineGroupByOwnMaps(BeatmapInfo beatmap, int? localUserId, string? localUserUsername)
        {
            var author = beatmap.BeatmapSet!.Metadata.Author;

            if (author.OnlineID == localUserId || (author.OnlineID <= 1 && author.Username == localUserUsername))
                return new GroupDefinition(0, BeatmapCarouselFilterGroupingStrings.MyMaps).Yield();

            // discard beatmaps not owned by the user.
            return [];
        }

        private IEnumerable<GroupDefinition> defineGroupByRankAchieved(BeatmapInfo beatmap, IReadOnlyDictionary<Guid, ScoreRank> topRankMapping)
        {
            if (topRankMapping.TryGetValue(beatmap.ID, out var rank))
                return new RankDisplayGroupDefinition(rank).Yield();

            return new GroupDefinition(int.MaxValue, BeatmapCarouselFilterGroupingStrings.Unplayed).Yield();
        }

        private IEnumerable<GroupDefinition> defineGroupByFavourites(BeatmapInfo beatmap, HashSet<int> favouriteBeatmapSets)
        {
            if (beatmap.BeatmapSet?.OnlineID > 0 && favouriteBeatmapSets.Contains(beatmap.BeatmapSet.OnlineID))
                return new GroupDefinition(0, BeatmapCarouselFilterGroupingStrings.Favourites).Yield();

            return [];
        }

        private IEnumerable<GroupDefinition> defineGroupByVariant(Ruleset rulesetInstance, BeatmapInfo beatmap, IReadOnlyList<Mod>? mods = null)
        {
            int variant = rulesetInstance.GetVariantForBeatmap(beatmap, mods);
            var name = rulesetInstance.GetVariantName(variant);
            return new GroupDefinition(variant, name).Yield();
        }

        private record GroupMapping(GroupDefinition? Group, List<CarouselItem> ItemsInGroup);
    }
}
