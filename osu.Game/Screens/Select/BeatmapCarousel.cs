// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

// ReSharper disable RedundantUsingDirective

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Pooling;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.API;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Select.Filter;
using Realms;

namespace osu.Game.Screens.Select
{
    [Cached]
    public partial class BeatmapCarousel : Carousel<BeatmapInfo>
    {
        public Action<BeatmapInfo>? RequestPresentBeatmap { private get; init; }

        /// <summary>
        /// From the provided beatmaps, select the most appropriate one for the user's skill.
        /// </summary>
        public required Action<IEnumerable<GroupedBeatmap>> RequestRecommendedSelection { private get; init; }

        /// <summary>
        /// Selection requested for the provided beatmap.
        /// </summary>
        public required Action<GroupedBeatmap> RequestSelection { private get; init; }

        public const float SPACING = 3f;
        internal int InitialPanelCreationBudgetPerUpdate { get; set; } = int.MaxValue;
        protected override int MaximumNewPanelsPerUpdate => InitialPanelCreationBudgetPerUpdate;
        private bool deferOffscreenPreloadUntilInitialPanelsReady;
        private bool restoreOffscreenPreloadDistance;

        private const float default_distance_offscreen_to_preload = 100;
        private const float offscreen_preload_distance_ramp_per_update = 20;

        private IBindableList<BeatmapSetInfo> detachedBeatmaps = null!;
        private Bindable<bool> ezAnalysisFilter = null!;
        private Bindable<string> analysisSystemSelection = null!;
        private Bindable<bool> ezAnalysisSqliteEnabled = null!; // PP 等 sqlite 消费端；不 gate SunnySR
        private Bindable<EzMaterialUiMode> materialUiMode = null!;
        private IBindable<int> activeSongsBranchVersion = null!;
        private readonly AsyncLocal<Dictionary<Guid, double>?> operationDifficultyCache = new AsyncLocal<Dictionary<Guid, double>?>();
        private readonly AsyncLocal<Dictionary<Guid, double>?> operationPpCache = new AsyncLocal<Dictionary<Guid, double>?>();
        private static readonly IReadOnlyDictionary<BeatmapInfo, double> empty_operation_difficulties = new Dictionary<BeatmapInfo, double>();
        private static readonly IReadOnlyDictionary<Guid, double> empty_operation_values = new Dictionary<Guid, double>();

        private readonly LoadingLayer loading;

        private readonly BeatmapCarouselFilterGrouping grouping;
        internal int? InitialFilterDebounceDelayOverride { get; set; }
        internal double MaxDependencyLoaderMsForTest { get; private set; }
        internal double MaxPoolRegistrationMsForTest { get; private set; }
        internal double MaxBeatmapSnapshotMsForTest { get; private set; }
        internal double MaxSampleLoadMsForTest { get; private set; }
        internal double MaxConfigurationBindingMsForTest { get; private set; }
        internal double MaxLoadCompleteMsForTest { get; private set; }
        internal double MaxUpdateSubtreeMsForTest { get; private set; }
        internal long MaxUpdateSubtreeAtTimestampForTest { get; private set; }

        public override bool UpdateSubTree()
        {
            long updateStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            bool updated = base.UpdateSubTree();

            if (updateStart == 0)
                return updated;

            long updateEnd = Stopwatch.GetTimestamp();
            double updateMs = Stopwatch.GetElapsedTime(updateStart, updateEnd).TotalMilliseconds;

            if (updateMs > MaxUpdateSubtreeMsForTest)
            {
                MaxUpdateSubtreeMsForTest = updateMs;
                MaxUpdateSubtreeAtTimestampForTest = updateEnd;
            }

            return updated;
        }

        /// <summary>
        /// Total number of beatmap difficulties displayed with the filter.
        /// </summary>
        public int MatchedBeatmapsCount => Filters.Last().BeatmapItemsCount;

        public IReadOnlyList<BeatmapInfo> GetFilteredBeatmaps()
        {
            var filteredBeatmaps = new HashSet<BeatmapInfo>();
            var carouselItems = GetCarouselItems();

            if (carouselItems == null)
                return filteredBeatmaps.ToList();

            foreach (var item in carouselItems)
            {
                if (item.Model is not GroupedBeatmap groupedBeatmap)
                    continue;

                filteredBeatmaps.Add(groupedBeatmap.Beatmap);
            }

            return filteredBeatmaps.ToList();
        }

        protected override float GetSpacingBetweenPanels(CarouselItem top, CarouselItem bottom)
        {
            // Group panels do not overlap with any other panel but should overlap with themselves.
            if ((top.Model is GroupDefinition) ^ (bottom.Model is GroupDefinition))
                return SPACING * 2;

            if (grouping.BeatmapSetsGroupedTogether)
            {
                // Give some space around the expanded beatmap set, at the top..
                if (bottom.Model is GroupedBeatmapSet && bottom.IsExpanded)
                    return SPACING * 2;

                // ..and the bottom.
                if (top.Model is GroupedBeatmap && bottom.Model is GroupedBeatmapSet)
                    return SPACING * 2;

                // Beatmap difficulty panels do not overlap with themselves or any other panel.
                if (top.Model is GroupedBeatmap || bottom.Model is GroupedBeatmap)
                    return SPACING;
            }
            else
            {
                if (CurrentSelection != null && (top == CurrentSelectionItem || bottom == CurrentSelectionItem))
                    return SPACING * 2;
            }

            // Ez: acrylic uses a hairline gap; classic overlapping -SPACING when acrylic is off.
            return EzMaterialOverlayAlpha.IsEnabled(materialUiMode.Value) ? 1f : -SPACING;
        }

        public BeatmapCarousel()
        {
            DebounceDelay = 100;
            DistanceOffscreenToPreload = 100;

            // Account for the osu! logo being in the way.
            Scroll.ScrollbarPaddingBottom = 70;

            Filters = new ICarouselFilter[]
            {
                new BeatmapCarouselFilterMatching(() => Criteria!, getDifficultiesForOperationsAsync, getPpValuesForOperationsAsync, getSkillTagsForOperationsAsync),
                new BeatmapCarouselFilterSorting(() => Criteria!, getDifficultiesForOperationsAsync, getPpValuesForOperationsAsync, getSkillAxisForOperationsAsync),
                grouping = new BeatmapCarouselFilterGrouping
                {
                    GetCriteria = () => Criteria!,
                    GetCollections = GetAllCollections,
                    GetLocalUserTopRanks = GetBeatmapInfoGuidToTopRankMapping,
                    GetFavouriteBeatmapSets = GetFavouriteBeatmapSets,
                    GetDifficultiesForOperationsAsync = getDifficultiesForOperationsAsync,
                    GetPpForOperationsAsync = getPpValuesForOperationsAsync,
                    GetSkillAxisForOperationsAsync = getSkillAxisForOperationsAsync,
                }
            };

            AddInternal(loading = new LoadingLayer());

#if DEBUG
            // 调试用，显示过滤耗时
            var debugText = new OsuSpriteText
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Colour = Colour4.White,
                Alpha = 0.8f,
                Margin = new MarginPadding { Left = 10, Top = 6 }
            };

            AddInternal(debugText);

            (double ms, int items, int panels, int runs) lastDebug = (-1, -1, -1, -1);

            Scheduler.AddDelayed(() =>
            {
                // Formatting the string on every idle tick is pure churn; only rebuild when the numbers move.
                var current = (LastFilterMs, LastFilterItems, LastFilterPanels, FilterRuns);

                if (current == lastDebug)
                    return;

                lastDebug = current;
                debugText.Text = $"filter: {current.LastFilterMs:F1}ms items: {current.LastFilterItems} panels: {current.LastFilterPanels} runs: {current.FilterRuns}";
            }, 250, true);
#endif
        }

        [BackgroundDependencyLoader]
        private void load(BeatmapStore beatmapStore, AudioManager audio, OsuConfigManager config, Ez2ConfigManager ezConfig, CancellationToken? cancellationToken)
        {
            long dependencyLoadStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            long phaseStart = dependencyLoadStart;

            setupPools();

            if (phaseStart != 0)
            {
                MaxPoolRegistrationMsForTest = Stopwatch.GetElapsedTime(phaseStart).TotalMilliseconds;
                phaseStart = Stopwatch.GetTimestamp();
            }

            detachedBeatmaps = beatmapStore.GetBeatmapSets(cancellationToken);

            if (phaseStart != 0)
            {
                MaxBeatmapSnapshotMsForTest = Stopwatch.GetElapsedTime(phaseStart).TotalMilliseconds;
                phaseStart = Stopwatch.GetTimestamp();
            }

            loadSamples(audio);

            if (phaseStart != 0)
            {
                MaxSampleLoadMsForTest = Stopwatch.GetElapsedTime(phaseStart).TotalMilliseconds;
                phaseStart = Stopwatch.GetTimestamp();
            }

            ezAnalysisFilter = ezConfig.GetBindable<bool>(Ez2Setting.EzAnalysisFilter);
            analysisSystemSelection = ezConfig.GetBindable<string>(Ez2Setting.AnalysisSystemSelection);
            analysisSystemSelection.BindValueChanged(_ => Scheduler.AddOnce(refilterForAnalysisSystemChange));
            ezAnalysisSqliteEnabled = ezConfig.GetBindable<bool>(Ez2Setting.EzAnalysisSqliteEnabled);
            materialUiMode = ezConfig.GetBindable<EzMaterialUiMode>(Ez2Setting.MaterialUiMode);
            config.BindWith(OsuSetting.RandomSelectAlgorithm, randomAlgorithm);

            if (phaseStart != 0)
                MaxConfigurationBindingMsForTest = Stopwatch.GetElapsedTime(phaseStart).TotalMilliseconds;

            if (dependencyLoadStart != 0)
                MaxDependencyLoaderMsForTest = Stopwatch.GetElapsedTime(dependencyLoadStart).TotalMilliseconds;
        }

        private bool useActiveSongsBranchAsBeatmapSource => ezAnalysisCache.IsActiveSongsBranchFor(ruleset.Value, Criteria?.Mods);

        /// <summary>
        /// The songs-branch snapshot stores the SSR star for the active mods. It answers difficulty
        /// operations only while the selected readout's rating is that system.
        /// </summary>
        private bool usesBranchStarOperations => useActiveSongsBranchAsBeatmapSource
                                                 && ezAnalysisFilter.Value
                                                 && EzRulesetReadout.Selected(ruleset.Value?.OnlineID ?? -1)?.Rating == EzAnalysisSystem.SSR;

        private Task<IReadOnlyDictionary<BeatmapInfo, double>> getDifficultiesForOperationsAsync(IEnumerable<BeatmapInfo> beatmaps, CancellationToken cancellationToken)
        {
            if (Criteria == null)
                return Task.FromResult(empty_operation_difficulties);

            if (usesBranchStarOperations)
                return getStrictActiveBranchDifficultiesAsync(beatmaps.Distinct().ToList(), Criteria.Mods, cancellationToken);

            return Task.FromResult(empty_operation_difficulties);
        }

        private Task<IReadOnlyDictionary<BeatmapInfo, double>> getSkillAxisForOperationsAsync(
            IEnumerable<BeatmapInfo> beatmaps,
            EzAnalysisSystem system,
            string axisId,
            CancellationToken cancellationToken)
        {
            var beatmapList = beatmaps.Distinct().ToList();

            if (beatmapList.Count == 0 || system == EzAnalysisSystem.None || string.IsNullOrEmpty(axisId))
                return Task.FromResult(empty_operation_difficulties);

            return Task.Run(() =>
            {
                int rulesetOnlineId = ruleset.Value?.OnlineID ?? -1;
                var byHash = ezAnalysisCache.GetBeatmapSkillAxisForHashes(
                    beatmapList.Select(static b => b.Hash),
                    system,
                    axisId,
                    rulesetOnlineId);

                var resolved = new Dictionary<BeatmapInfo, double>(beatmapList.Count);

                foreach (var beatmap in beatmapList)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (byHash.TryGetValue(beatmap.Hash, out double value))
                        resolved[beatmap] = value;
                }

                return (IReadOnlyDictionary<BeatmapInfo, double>)resolved;
            }, cancellationToken);
        }

        private Task<IReadOnlyDictionary<BeatmapInfo, string[]>> getSkillTagsForOperationsAsync(
            IEnumerable<BeatmapInfo> beatmaps,
            FilterCriteria criteria,
            CancellationToken cancellationToken)
        {
            return Task.Run(() => ezAnalysisCache.GetProminentSkillTagsForBeatmaps(beatmaps, cancellationToken, criteria.SkillTagRadarMode), cancellationToken);
        }

        private Task<IReadOnlyDictionary<BeatmapInfo, double>> getPpValuesForOperationsAsync(IEnumerable<BeatmapInfo> beatmaps, CancellationToken cancellationToken)
        {
            var beatmapList = beatmaps.Distinct().ToList();

            if (beatmapList.Count == 0)
                return Task.FromResult(empty_operation_difficulties);

            var currentMods = Criteria?.Mods;

            if (ezAnalysisCache.IsActiveSongsBranchFor(ruleset.Value, currentMods))
            {
                if (!ezAnalysisSqliteEnabled.Value)
                    return Task.FromResult(empty_operation_difficulties);

                var branchValues = ezAnalysisCache.GetActiveSongsBranchPpValues(beatmapList, ruleset.Value, currentMods);
                var branchResolved = new Dictionary<BeatmapInfo, double>(beatmapList.Count);

                foreach (var beatmap in beatmapList)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (branchValues.TryGetValue(beatmap.ID, out double pp))
                        branchResolved[beatmap] = pp;
                }

                return Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(branchResolved);
            }

            if ((currentMods?.Count ?? 0) > 0)
                return Task.FromResult(empty_operation_difficulties);

            var resolvedValues = new Dictionary<BeatmapInfo, double>(beatmapList.Count);

            foreach (var beatmap in beatmapList)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // NoMod PP of whichever system this beatmap's ruleset reads out under.
                if (EzRulesetReadout.SelectedValues(beatmap).PerformancePoints is double pp)
                    resolvedValues[beatmap] = pp;
            }

            return Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(resolvedValues);
        }

        private Task<IReadOnlyDictionary<BeatmapInfo, double>> getStrictActiveBranchDifficultiesAsync(IReadOnlyList<BeatmapInfo> beatmaps,
                                                                                                      IReadOnlyList<Mod>? mods,
                                                                                                      CancellationToken cancellationToken)
        {
            var cachedDifficulties = operationDifficultyCache.Value ??= new Dictionary<Guid, double>();
            var uncachedBeatmaps = beatmaps.Where(b => !cachedDifficulties.ContainsKey(b.ID)).ToList();

            if (uncachedBeatmaps.Count > 0)
            {
                var activeSongsBranchValues = ezAnalysisCache.GetActiveSongsBranchValues(uncachedBeatmaps, ruleset.Value, mods);

                foreach (var beatmap in uncachedBeatmaps)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (activeSongsBranchValues.TryGetValue(beatmap.ID, out double star))
                        cachedDifficulties[beatmap.ID] = star;
                }
            }

            var resolvedValues = new Dictionary<BeatmapInfo, double>(beatmaps.Count);

            foreach (var beatmap in beatmaps)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (cachedDifficulties.TryGetValue(beatmap.ID, out double star))
                    resolvedValues[beatmap] = star;
            }

            return Task.FromResult<IReadOnlyDictionary<BeatmapInfo, double>>(resolvedValues);
        }

        protected override void LoadComplete()
        {
            long loadCompleteStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            base.LoadComplete();
            detachedBeatmaps.BindCollectionChanged(beatmapSetsChanged, true);

            if (skillProvider != null)
                skillProvider.SongSelectSkillFiltersInvalidated += songSelectSkillFiltersInvalidated;

            materialUiMode.BindValueChanged(_ => InvalidateSelectionLayout());

            activeSongsBranchVersion = ezAnalysisCache.ActiveSongsBranchVersion.GetBoundCopy();
            activeSongsBranchVersion.BindValueChanged(_ =>
            {
                Schedule(() =>
                {
                    operationDifficultyCache.Value = null;
                    operationPpCache.Value = null;

                    if (Criteria == null)
                        return;

                    // Avoid redundant filters when branch metadata changes but the carousel is not reading the
                    // branch, which is the case unless the active system needs it.
                    if (!useActiveSongsBranchAsBeatmapSource && !usesBranchStarOperations)
                        return;

                    Filter(Criteria, true);
                });
            }, false);

            if (loadCompleteStart != 0)
                MaxLoadCompleteMsForTest = Stopwatch.GetElapsedTime(loadCompleteStart).TotalMilliseconds;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing && skillProvider != null)
                skillProvider.SongSelectSkillFiltersInvalidated -= songSelectSkillFiltersInvalidated;

            base.Dispose(isDisposing);
        }

        #region Beatmap source hookup

        private void beatmapSetsChanged(object? beatmaps, NotifyCollectionChangedEventArgs changed) => Schedule(() =>
        {
            // This callback is scheduled to ensure there's no added overhead during gameplay.
            // If this ever becomes an issue, it's important to note that the actual carousel filtering is already
            // implemented in a way it will only run when at song select.
            //
            // The overhead we are avoiding here is that of this method directly – things like Items.IndexOf calls
            // that can be slow for very large beatmap libraries. There are definitely ways to optimise this further.

            // TODO: moving management of BeatmapInfo tracking to BeatmapStore might be something we want to consider.
            // right now we are managing this locally which is a bit of added overhead.
            IEnumerable<BeatmapSetInfo>? newItems = changed.NewItems?.Cast<BeatmapSetInfo>();
            IEnumerable<BeatmapSetInfo>? oldItems = changed.OldItems?.Cast<BeatmapSetInfo>();

            switch (changed.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    if (!newItems!.Any())
                        return;

                    Items.AddRange(newItems!.SelectMany(s => s.Beatmaps));
                    break;

                case NotifyCollectionChangedAction.Remove:
                    bool selectedSetDeleted = false;

                    foreach (var set in oldItems!)
                    {
                        foreach (var beatmap in set.Beatmaps)
                        {
                            Items.RemoveAll(i => i is BeatmapInfo bi && beatmap.Equals(bi));
                            selectedSetDeleted |= CheckModelEquality((CurrentSelection as GroupedBeatmap)?.Beatmap, beatmap);
                        }
                    }

                    // After removing all items in this batch, we want to make an immediate reselection
                    // based on adjacency to the previous selection if it was deleted.
                    //
                    // This needs to be done immediately to avoid song select making a random selection.
                    // This needs to be done in this class because we need to know final display order.
                    // This needs to be done with attention to detail of which beatmaps have not been deleted.
                    if (selectedSetDeleted && CurrentSelectionIndex != null)
                    {
                        var items = GetCarouselItems()!;
                        if (items.Count == 0)
                            break;

                        bool success = false;

                        // Try selecting forwards first
                        for (int i = CurrentSelectionIndex.Value + 1; i < items.Count; i++)
                        {
                            if (attemptSelection(items[i]))
                            {
                                success = true;
                                break;
                            }
                        }

                        if (success)
                            break;

                        // Then try backwards (we might be at the end of available items).
                        for (int i = Math.Min(items.Count - 1, CurrentSelectionIndex.Value); i >= 0; i--)
                        {
                            if (attemptSelection(items[i]))
                                break;
                        }

                        bool attemptSelection(CarouselItem item)
                        {
                            if (CheckValidForSetSelection(item))
                            {
                                if (item.Model is GroupedBeatmap groupedBeatmap)
                                {
                                    // check the new selection wasn't deleted above
                                    if (!Items.Contains(groupedBeatmap.Beatmap))
                                        return false;

                                    RequestSelection(groupedBeatmap);
                                    return true;
                                }

                                if (item.Model is GroupedBeatmapSet groupedSet)
                                {
                                    if (oldItems.Contains(groupedSet.BeatmapSet))
                                        return false;

                                    selectRecommendedDifficultyForBeatmapSet(groupedSet);
                                    return true;
                                }
                            }

                            return false;
                        }
                    }

                    break;

                case NotifyCollectionChangedAction.Move:
                    // We can ignore move operations as we are applying our own sort in all cases.
                    break;

                case NotifyCollectionChangedAction.Replace:
                    var oldSetBeatmaps = oldItems!.Single().Beatmaps;
                    var newSetBeatmaps = newItems!.Single().Beatmaps.ToList();

                    // Handling replace operations is a touch manual, as we need to locally diff the beatmaps of each version of the beatmap set.
                    // Matching is done based on online IDs, then difficulty names as these are the most stable thing between updates (which are usually triggered
                    // by users editing the beatmap or by difficulty/metadata recomputation).
                    //
                    // In the case of difficulty reprocessing, this will trigger multiple times per beatmap as it's always triggering a set update.
                    // We may want to look to improve this in the future either here or at the source (only trigger an update after all difficulties
                    // have been processed) if it becomes an issue for animation or performance reasons.
                    foreach (var beatmap in oldSetBeatmaps)
                    {
                        int previousIndex = Items.IndexOf(beatmap);
                        Debug.Assert(previousIndex >= 0);

                        // we're intentionally being lenient with there being two difficulties with equal online ID or difficulty name.
                        // this can be the case when the user modifies the beatmap using the editor's "external edit" feature.
                        BeatmapInfo? matchingNewBeatmap =
                            newSetBeatmaps.FirstOrDefault(b => b.OnlineID > 0 && b.OnlineID == beatmap.OnlineID) ??
                            newSetBeatmaps.FirstOrDefault(b => b.DifficultyName == beatmap.DifficultyName && b.Ruleset.Equals(beatmap.Ruleset));

                        if (matchingNewBeatmap != null)
                        {
                            // TODO: should this exist in song select instead of here?
                            // we need to ensure the global beatmap is also updated alongside changes.
                            if (CurrentBeatmap != null && beatmap.Equals(CurrentBeatmap))
                            {
                                var id = matchingNewBeatmap.ID;

                                // The matching beatmap may have been deleted or invalidated in some way since this event was fired.
                                // Let's make sure we have the most up-to-date realm state of the current beatmap.
                                var refreshedNewBeatmap = realm.Run(r => r.FindWithRefresh<BeatmapInfo>(id)?.Detach());

                                if (refreshedNewBeatmap != null)
                                {
                                    matchingNewBeatmap = refreshedNewBeatmap;

                                    // we don't know in which group the matching new beatmap is, but that's fine - we can keep the previous one for now.
                                    // we are about to modify `Items`, which - if required - will trigger a re-filter,
                                    // which will pick a correct group - if one is present - via `HandleFilterCompleted()`.
                                    RequestSelection(new GroupedBeatmap(CurrentGroupedBeatmap?.Group, matchingNewBeatmap));
                                }
                            }

                            Items.ReplaceRange(previousIndex, 1, [matchingNewBeatmap]);
                            newSetBeatmaps.Remove(matchingNewBeatmap);
                        }
                        else
                        {
                            Items.RemoveAt(previousIndex);
                        }
                    }

                    // Add any items which weren't found in the previous pass (difficulty names didn't match).
                    foreach (var beatmap in newSetBeatmaps)
                        Items.Add(beatmap);

                    break;

                case NotifyCollectionChangedAction.Reset:
                    Items.Clear();
                    break;
            }
        });

        #endregion

        #region Selection handling

        protected GroupDefinition? ExpandedGroup { get; private set; }

        protected GroupedBeatmapSet? ExpandedBeatmapSet { get; private set; }

        protected override bool ShouldActivateOnKeyboardSelection(CarouselItem item) => grouping.BeatmapSetsGroupedTogether && item.Model is GroupedBeatmap;

        /// <summary>
        /// The currently selected <see cref="GroupedBeatmap"/>.
        /// </summary>
        /// <remarks>
        /// The selection is never reset due to not existing. It can be set to anything.
        /// If no matching carousel item exists, there will be no visually selected item while waiting for potential new item which matches.
        /// </remarks>
        public GroupedBeatmap? CurrentGroupedBeatmap
        {
            get => CurrentSelection as GroupedBeatmap;
            set => CurrentSelection = value;
        }

        /// <summary>
        /// The currently selected <see cref="BeatmapInfo"/>.
        /// </summary>
        /// <remarks>
        /// This is a property mostly dedicated to external consumers who only care about showing some particular copy of a beatmap
        /// (there could be multiple panels for one beatmap due to grouping).
        /// Through this property, the carousel basically figures out what group to use internally.
        /// </remarks>
        public BeatmapInfo? CurrentBeatmap
        {
            get => CurrentGroupedBeatmap?.Beatmap;
            set
            {
                if (value == null)
                {
                    CurrentGroupedBeatmap = null;
                    return;
                }

                if (CurrentGroupedBeatmap != null && value.Equals(CurrentGroupedBeatmap.Beatmap))
                    return;

                // it is not universally guaranteed that the carousel items will be materialised at the time this is set.
                // therefore, in cases where it is known that they will not be, default to a null group.
                // even if grouping is active, this will be rectified to a correct group on the next invocation of `HandleFilterCompleted()`.
                CurrentGroupedBeatmap = IsLoaded && !IsFiltering
                    ? grouping.GetFirstGroupedBeatmap(value)
                    : new GroupedBeatmap(null, value);
            }
        }

        protected override void HandleItemActivated(CarouselItem item)
        {
            try
            {
                switch (item.Model)
                {
                    case GroupDefinition group:
                        // Special case – collapsing an open group.
                        if (ExpandedGroup == group)
                        {
                            setExpansionStateOfGroup(ExpandedGroup, false);
                            ExpandedGroup = null;
                            return;
                        }

                        setExpandedGroup(group);

                        // If the active selection is within this group, it should get keyboard focus immediately.
                        if (CurrentSelectionItem?.IsVisible == true && CurrentSelection is GroupedBeatmap gb)
                            RequestSelection(gb);

                        return;

                    case GroupedBeatmapSet groupedSet:
                        selectRecommendedDifficultyForBeatmapSet(groupedSet);
                        return;

                    case GroupedBeatmap groupedBeatmap:
                        if (CurrentSelection != null && CheckModelEquality(CurrentSelection, groupedBeatmap))
                        {
                            RequestPresentBeatmap?.Invoke(groupedBeatmap.Beatmap);
                            return;
                        }

                        RequestSelection(groupedBeatmap);
                        return;
                }
            }
            finally
            {
                playActivationSound(item);
            }
        }

        protected override void HandleItemSelected(object? model)
        {
            base.HandleItemSelected(model);

            switch (model)
            {
                case GroupedBeatmapSet:
                case GroupDefinition:
                    throw new InvalidOperationException("Groups should never become selected");

                case GroupedBeatmap groupedBeatmap:
                    setExpandedGroup(groupedBeatmap.Group);

                    setExpandedSet(new GroupedBeatmapSet(groupedBeatmap.Group, groupedBeatmap.Beatmap.BeatmapSet!));
                    break;
            }
        }

        protected override bool HandleItemsChanged(NotifyCollectionChangedEventArgs args)
        {
            switch (args.Action)
            {
                case NotifyCollectionChangedAction.Add:
                case NotifyCollectionChangedAction.Remove:
                case NotifyCollectionChangedAction.Move:
                case NotifyCollectionChangedAction.Reset:
                    return true;

                case NotifyCollectionChangedAction.Replace:
                    var oldBeatmaps = args.OldItems!.OfType<BeatmapInfo>().ToList();
                    var newBeatmaps = args.NewItems!.OfType<BeatmapInfo>().ToList();

                    for (int i = 0; i < oldBeatmaps.Count; i++)
                    {
                        var oldBeatmap = oldBeatmaps[i];
                        var newBeatmap = newBeatmaps[i];

                        // Ignore changes which don't concern us.
                        //
                        // Here are some examples of things that can go wrong:
                        // - Background difficulty calculation runs and causes a realm update.
                        //   We use `BeatmapDifficultyCache` and don't want to know about these.
                        // - Background user tag population runs and causes a realm update.
                        //   We don't display user tags so want to ignore this.
                        bool equalForDisplayPurposes =
                            // covers import-as-update flows, such as updating the beatmap with the latest online versions, or external editing inside editor
                            oldBeatmap.ID == newBeatmap.ID &&
                            // covers metadata changes
                            oldBeatmap.Hash == newBeatmap.Hash &&
                            // sanity check
                            oldBeatmap.OnlineID == newBeatmap.OnlineID &&
                            // displayed on panel
                            oldBeatmap.Status == newBeatmap.Status &&
                            // displayed on panel
                            oldBeatmap.DifficultyName == newBeatmap.DifficultyName &&
                            // hidden changed, needs re-filter
                            oldBeatmap.Hidden == newBeatmap.Hidden &&
                            // might be used for grouping, returning from gameplay
                            oldBeatmap.LastPlayed == newBeatmap.LastPlayed;

                        if (equalForDisplayPurposes)
                            return false;
                    }

                    return true;

                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        protected override void FindCarouselItemsForSelection(ref Selection keyboardSelection, ref Selection selection, IList<CarouselItem> items)
        {
            if (keyboardSelection.Model != null && grouping.ItemMap.TryGetValue(keyboardSelection.Model, out var keyboardSelectionItem))
                keyboardSelection = keyboardSelection with { CarouselItem = keyboardSelectionItem.item, Index = keyboardSelectionItem.index };

            if (selection.Model != null && grouping.ItemMap.TryGetValue(selection.Model, out var selectionItem))
                selection = selection with { CarouselItem = selectionItem.item, Index = selectionItem.index };
        }

        protected override void HandleFilterCompleted()
        {
            if (GetCarouselItems() is { } items)
                grouping.ActivateResult(items);

            base.HandleFilterCompleted();

            attemptSelectSingleFilteredResult();

            if (CurrentSelection is GroupedBeatmap selection)
            {
                // Check whether the selection-group mapping is still valid post-filter.
                if (!grouping.ItemMap.ContainsKey(selection))
                {
                    // If the group no longer exists (or the item no longer exists in the previous group), grab an arbitrary other instance of the beatmap under the first group encountered.
                    var newSelection = GetCarouselItems()?
                                       .Select(i => i.Model)
                                       .OfType<GroupedBeatmap>()
                                       .FirstOrDefault(gb => CheckModelEquality(gb.Beatmap, selection.Beatmap));

                    // Only change the selection if we actually got a positive hit.
                    // This is necessary so that selection isn't lost if the panel reappears later due to e.g. unapplying some filter criteria that made it disappear in the first place.
                    if (newSelection != null)
                        CurrentSelection = newSelection;
                }
            }

            // Transfer the previous flag states across to the new models.
            if (ExpandedBeatmapSet != null) setExpandedSet(ExpandedBeatmapSet);
            if (ExpandedGroup != null) setExpandedGroup(ExpandedGroup);

            foreach (var item in Scroll.Panels.OfType<PanelBeatmapSet>().Where(p => p.Item != null))
                updateVisibleBeatmaps((GroupedBeatmapSet)item.Item!.Model, item);
        }

        private void selectRecommendedDifficultyForBeatmapSet(GroupedBeatmapSet set)
        {
            // Selecting a set isn't valid – let's re-select the first visible difficulty.
            if (grouping.SetItems.TryGetValue(set, out var items))
            {
                var beatmaps = items.Select(i => i.Model).OfType<GroupedBeatmap>();
                RequestRecommendedSelection(beatmaps);
            }
        }

        /// <summary>
        /// If we don't have a selection and there's a single beatmap set returned, select it for the user.
        /// </summary>
        private void attemptSelectSingleFilteredResult()
        {
            var items = GetCarouselItems();

            if (items == null || items.Count == 0) return;

            BeatmapSetInfo? beatmapSetInfo = null;

            foreach (var item in items)
            {
                if (item.Model is GroupedBeatmap groupedBeatmap)
                {
                    var beatmapInfo = groupedBeatmap.Beatmap;

                    if (beatmapSetInfo == null)
                    {
                        beatmapSetInfo = beatmapInfo.BeatmapSet!;
                        continue;
                    }

                    // Found a beatmap with a different beatmap set, abort.
                    if (!beatmapSetInfo.Equals(beatmapInfo.BeatmapSet))
                        return;
                }
            }

            var beatmaps = items.Select(i => i.Model).OfType<GroupedBeatmap>();

            // do not request recommended selection if the user already had selected a difficulty within the single filtered beatmap set,
            // as it could change the difficulty that will be selected
            var preexistingSelection = beatmaps.FirstOrDefault(b => b.Equals(CurrentSelection as GroupedBeatmap));

            if (preexistingSelection != null)
            {
                // the selection might not have an item associated with it, if it was fully filtered away previously
                // in this case, request to reselect it
                if (CurrentSelectionItem == null)
                    RequestSelection(preexistingSelection);

                return;
            }

            RequestRecommendedSelection(beatmaps);
        }

        protected override bool CheckValidForGroupSelection(CarouselItem item) => item.Model is GroupDefinition;

        protected override bool CheckValidForSetSelection(CarouselItem item)
        {
            switch (item.Model)
            {
                case GroupedBeatmapSet:
                    return true;

                case GroupedBeatmap:
                    return !grouping.BeatmapSetsGroupedTogether;

                case GroupDefinition:
                    return false;

                default:
                    throw new ArgumentException($"Unsupported model type {item.Model}");
            }
        }

        private void setExpandedGroup(GroupDefinition? group)
        {
            if (ExpandedGroup != null)
                setExpansionStateOfGroup(ExpandedGroup, false);

            ExpandedGroup = group;

            if (ExpandedGroup != null)
                setExpansionStateOfGroup(ExpandedGroup, true);
        }

        private void setExpansionStateOfGroup(GroupDefinition group, bool expanded)
        {
            if (grouping.GroupItems.TryGetValue(group, out var items))
            {
                if (expanded)
                {
                    foreach (var i in items)
                    {
                        switch (i.Model)
                        {
                            case GroupDefinition:
                                i.IsExpanded = true;
                                break;

                            case GroupedBeatmapSet groupedSet:
                                // Case where there are set headers, header should be visible
                                // and items should use the set's expanded state.
                                i.IsVisible = true;
                                setExpansionStateOfSetItems(groupedSet, i.IsExpanded);
                                break;

                            default:
                                // Case where there are no set headers, all items should be visible.
                                if (!grouping.BeatmapSetsGroupedTogether)
                                    i.IsVisible = true;
                                break;
                        }
                    }
                }
                else
                {
                    foreach (var i in items)
                    {
                        switch (i.Model)
                        {
                            case GroupDefinition:
                                i.IsExpanded = false;
                                break;

                            default:
                                i.IsVisible = false;
                                break;
                        }
                    }
                }
            }
        }

        private void setExpandedSet(GroupedBeatmapSet set)
        {
            GroupedBeatmapSet? lastExpandedSet = ExpandedBeatmapSet;

            // It's important that we update the stored ExpandedBeatmapSet even when
            // sets are not grouped together.
            //
            // This is stored when selection is changed and used later to ensure correct
            // visual states are achieved (see call of this method in `HandleFilterCompleted`
            // for an important case).
            ExpandedBeatmapSet = set;

            if (!grouping.BeatmapSetsGroupedTogether)
                return;

            setExpansionStateOfSetItems(lastExpandedSet, false);
            setExpansionStateOfSetItems(ExpandedBeatmapSet, true);
        }

        private void setExpansionStateOfSetItems(GroupedBeatmapSet? set, bool expanded)
        {
            if (set == null)
                return;

            bool canMakeVisible = !grouping.GroupItems.Any() || ExpandedGroup == set.Group;

            if (grouping.SetItems.TryGetValue(set, out var items))
            {
                foreach (var i in items)
                {
                    if (i.Model is GroupedBeatmapSet)
                        i.IsExpanded = expanded;
                    else
                        i.IsVisible = canMakeVisible && expanded;
                }
            }
        }

        protected override double? GetScrollTarget()
        {
            double? target = base.GetScrollTarget();

            // if the base implementation returned null, it means that the keyboard selection has been filtered out and is no longer visible
            // attempt a fallback to other possibly expanded panels (set first, then group)
            if (target == null)
            {
                CarouselItem? targetItem = null;

                if (ExpandedBeatmapSet != null && grouping.ItemMap.TryGetValue(ExpandedBeatmapSet, out var setItem))
                    targetItem = setItem.item;

                if (targetItem == null && ExpandedGroup != null && grouping.ItemMap.TryGetValue(ExpandedGroup, out var groupItem))
                    targetItem = groupItem.item;

                target = targetItem?.CarouselYPosition;
            }

            return target;
        }

        #endregion

        #region Audio

        private Sample? sampleChangeDifficulty;
        private Sample? sampleChangeSet;
        private Sample? sampleToggleGroup;

        private double audioFeedbackLastPlaybackTime;

        private void loadSamples(AudioManager audio)
        {
            sampleChangeDifficulty = audio.Samples.Get(@"SongSelect/select-difficulty");
            sampleChangeSet = audio.Samples.Get(@"SongSelect/select-expand");
            sampleToggleGroup = audio.Samples.Get(@"SongSelect/select-group");

            spinSample = audio.Samples.Get("SongSelect/random-spin");
            randomSelectSample = audio.Samples.Get(@"SongSelect/select-random");
        }

        private void playActivationSound(CarouselItem item)
        {
            if (Time.Current - audioFeedbackLastPlaybackTime >= OsuGameBase.SAMPLE_DEBOUNCE_TIME)
            {
                switch (item.Model)
                {
                    case GroupDefinition:
                        sampleToggleGroup?.Play();
                        return;

                    case GroupedBeatmapSet:
                        sampleChangeSet?.Play();
                        return;

                    case GroupedBeatmap:
                        sampleChangeDifficulty?.Play();
                        return;
                }

                audioFeedbackLastPlaybackTime = Time.Current;
            }
        }

        #endregion

        #region Animation

        /// <summary>
        /// Moves non-selected beatmaps to the right, hiding off-screen.
        /// </summary>
        public bool VisuallyFocusSelected { get; set; }

        private float selectionFocusOffset;

        protected override void Update()
        {
            base.Update();

            updateOffscreenPreloadDistance();

            selectionFocusOffset = (float)Interpolation.DampContinuously(selectionFocusOffset, VisuallyFocusSelected ? 300 : 0, 100, Time.Elapsed);
        }

        internal void DeferOffscreenPreloadForInitialEntry()
        {
            DistanceOffscreenToPreload = 0;
            deferOffscreenPreloadUntilInitialPanelsReady = true;
        }

        internal void CompleteInitialPanelCreationBudget() => base.EndInitialPanelCreationBudget();

        internal bool AreVisibleSetSpreadsReady()
        {
            if (!IsLoaded)
                return false;

            var carouselBounds = ScreenSpaceDrawQuad.AABBFloat;
            int visibleCount = 0;

            foreach (var panel in Scroll.Panels)
            {
                if (panel is not Panel osuPanel)
                    continue;

                if (!osuPanel.IsPresent
                    || !osuPanel.IsLoaded
                    || osuPanel.Alpha <= 0
                    || osuPanel.Item is not { IsVisible: true })
                    continue;

                var panelBounds = osuPanel.ScreenSpaceDrawQuad.AABBFloat;
                if (panelBounds.Width <= 0
                    || panelBounds.Height <= 0
                    || !panelBounds.IntersectsWith(carouselBounds))
                    continue;

                visibleCount++;

                if (osuPanel is PanelBeatmapSet setPanel && !setPanel.SpreadDisplayForTest.IsInitialSpreadContentReady)
                    return false;
            }

            return visibleCount > 0;
        }

        private void updateOffscreenPreloadDistance()
        {
            if (deferOffscreenPreloadUntilInitialPanelsReady)
            {
                if (IsFiltering
                    || PendingPanelCountForTest > 0
                    || !AreVisibleSetSpreadsReady())
                    return;

                deferOffscreenPreloadUntilInitialPanelsReady = false;
                restoreOffscreenPreloadDistance = true;
            }

            if (!restoreOffscreenPreloadDistance)
                return;

            DistanceOffscreenToPreload = Math.Min(default_distance_offscreen_to_preload, DistanceOffscreenToPreload + offscreen_preload_distance_ramp_per_update);
            restoreOffscreenPreloadDistance = DistanceOffscreenToPreload < default_distance_offscreen_to_preload;
        }

        protected override float GetPanelXOffset(Drawable panel)
        {
            return base.GetPanelXOffset(panel) + (((ICarouselPanel)panel).Selected.Value ? 0 : selectionFocusOffset);
        }

        #endregion

        #region Filtering

        public FilterCriteria? Criteria { get; private set; }

        private ScheduledDelegate? loadingDebounce;

        // Lightweight instrumentation for investigating filter performance regressions.
        private int filterRuns;

        public double LastFilterMs { get; private set; }

        public int LastFilterItems { get; private set; }

        public int LastFilterPanels { get; private set; }

        public int FilterRuns => filterRuns;

        /// <summary>
        /// Re-runs the last filter after the per-ruleset analysis system changed, so difficulty / PP sorting,
        /// grouping and ranges immediately reflect the newly selected baseline.
        /// </summary>
        private void refilterForAnalysisSystemChange()
        {
            if (Criteria is not { } criteria)
                return;

            bool usesSystem = criteria.Sort is SortMode.Difficulty or SortMode.PP or SortMode.SkillAxis
                              || criteria.Group is GroupMode.Difficulty or GroupMode.PP or GroupMode.SkillAxis
                              || criteria.StarDifficulty.HasFilter
                              || criteria.Pp.HasFilter
                              || criteria.SkillTags.Count > 0;

            if (usesSystem)
                Filter(criteria);
        }

        private void songSelectSkillFiltersInvalidated() => Schedule(() =>
        {
            if (IsLoaded && Criteria is { SkillTags.Count: > 0 } criteria)
                Filter(criteria, true);
        });

        public void Filter(FilterCriteria criteria, bool showLoadingImmediately = false)
        {
            bool resetDisplay = grouping.BeatmapSetsGroupedTogether != BeatmapCarouselFilterGrouping.ShouldGroupBeatmapsTogether(criteria);
            int? debounceDelayOverride = InitialFilterDebounceDelayOverride;
            InitialFilterDebounceDelayOverride = null;

            operationDifficultyCache.Value = null;
            operationPpCache.Value = null;
            Criteria = criteria;

            loadingDebounce ??= Scheduler.AddDelayed(() =>
            {
                if (loading.State.Value == Visibility.Visible)
                    return;

                Scroll.FadeColour(OsuColour.Gray(0.5f), 1000, Easing.OutQuint);
                loading.Show();
            }, showLoadingImmediately ? 0 : 250);

            // Instrumented call: measure filter duration and record counts.
            Interlocked.Increment(ref filterRuns);
            var sw = Stopwatch.StartNew();

            FilterAsyncWithDebounceOverride(resetDisplay, debounceDelayOverride ?? DebounceDelay).ContinueWith(_ => Schedule(() =>
            {
                try
                {
                    sw.Stop();
                    LastFilterMs = sw.Elapsed.TotalMilliseconds;

                    var items = GetCarouselItems();
                    LastFilterItems = items?.Count ?? 0;
                    LastFilterPanels = Scroll.Panels.Count;
                }
                finally
                {
                    loadingDebounce?.Cancel();
                    loadingDebounce = null;

                    Scroll.FadeColour(OsuColour.Gray(1f), 500, Easing.OutQuint);
                    loading.Hide();
                }
            }));
        }

        protected override Task<IEnumerable<CarouselItem>> FilterAsync(bool clearExistingPanels = false)
        {
            if (Criteria == null)
                return Task.FromResult(Enumerable.Empty<CarouselItem>());

            return base.FilterAsync(clearExistingPanels);
        }

        #endregion

        #region Fetches for grouping support

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private EzAnalysisCache ezAnalysisCache { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private EzSkillProvider? skillProvider { get; set; }

        /// <remarks>
        /// FOOTGUN WARNING: this being sorted on the realm side before detaching is IMPORTANT.
        /// realm supports sorting as an internal operation, and realm's implementation of string sorting does NOT match dotnet's
        /// with respect to treatment of punctuation characters like <c>-</c> or <c>_</c>, among others.
        /// All other places that show lists of collections also use the realm-side sorting implementation,
        /// because they use the sorting operation inside subscription queries for efficient drawable management,
        /// so this usage kind of has to follow suit.
        /// </remarks>
        protected virtual List<BeatmapCollection> GetAllCollections() => realm.Run(r => r.All<BeatmapCollection>().OrderBy(c => c.Name).AsEnumerable().Detach());

        protected virtual Dictionary<Guid, ScoreRank> GetBeatmapInfoGuidToTopRankMapping(FilterCriteria criteria) => realm.Run(r =>
        {
            var topRankMapping = new Dictionary<Guid, ScoreRank>();

            var allLocalScores = r.GetAllLocalScoresForUser(criteria.LocalUserId)
                                  .Filter($@"{nameof(ScoreInfo.Ruleset)}.{nameof(RulesetInfo.ShortName)} == $0", criteria.Ruleset?.ShortName)
                                  .OrderByDescending(s => s.TotalScore)
                                  .ThenBy(s => s.Date);

            foreach (var score in allLocalScores)
            {
                Debug.Assert(score.BeatmapInfo != null);

                if (topRankMapping.ContainsKey(score.BeatmapInfo.ID))
                    continue;

                topRankMapping[score.BeatmapInfo.ID] = score.Rank;
            }

            return topRankMapping;
        });

        /// <remarks>
        /// Note that calling <c>.ToHashSet()</c> below has two purposes:
        /// one being performance of contain checks in filtering code,
        /// another being slightly better thread safety (as <see cref="ILocalUserState.FavouriteBeatmapSets"/> could be mutated during async filtering).
        /// </remarks>
        protected HashSet<int> GetFavouriteBeatmapSets() => api.LocalUserState.FavouriteBeatmapSets.ToHashSet();

        #endregion

        #region Drawable pooling

        internal static bool UseMasterPoolSizesForTest { get; set; }

        internal static string InitialPoolSizesForTest => string.Join(',', new[]
        {
            getInitialPoolSize(8, 100),
            getInitialPoolSize(1, 250),
            getInitialPoolSize(8, 100),
            getInitialPoolSize(1, 100),
            getInitialPoolSize(11, 11),
            getInitialPoolSize(9, 9),
            getInitialPoolSize(8, 8),
        });

        private static int getInitialPoolSize(int candidateSize, int masterSize) =>
            UseMasterPoolSizesForTest ? masterSize : candidateSize;

        private readonly DrawablePool<PanelBeatmap> beatmapPanelPool = new DrawablePool<PanelBeatmap>(getInitialPoolSize(8, 100));
        private readonly DrawablePool<PanelBeatmapStandalone> standalonePanelPool = new DrawablePool<PanelBeatmapStandalone>(getInitialPoolSize(1, 250));
        private readonly DrawablePool<PanelBeatmapSet> setPanelPool = new DrawablePool<PanelBeatmapSet>(getInitialPoolSize(8, 100));
        private readonly DrawablePool<PanelGroup> groupPanelPool = new DrawablePool<PanelGroup>(getInitialPoolSize(1, 100));
        private readonly DrawablePool<PanelGroupStarDifficulty> starsGroupPanelPool = new DrawablePool<PanelGroupStarDifficulty>(getInitialPoolSize(11, 11));
        private readonly DrawablePool<PanelGroupRankDisplay> ranksGroupPanelPool = new DrawablePool<PanelGroupRankDisplay>(getInitialPoolSize(9, 9));
        private readonly DrawablePool<PanelGroupRankedStatus> statusGroupPanelPool = new DrawablePool<PanelGroupRankedStatus>(getInitialPoolSize(8, 8));

        private void setupPools()
        {
            AddInternal(statusGroupPanelPool);
            AddInternal(ranksGroupPanelPool);
            AddInternal(starsGroupPanelPool);
            AddInternal(groupPanelPool);
            AddInternal(beatmapPanelPool);
            AddInternal(standalonePanelPool);
            AddInternal(setPanelPool);
        }

        protected override bool CheckModelEquality(object? x, object? y)
        {
            // In the confines of the carousel logic, we assume that CurrentSelection (and all items) are using non-stale
            // BeatmapInfo reference, and that we can match based on beatmap / beatmapset (GU)IDs.
            //
            // If there's a case where updates don't come in as expected, diagnosis should start from BeatmapStore, ensuring
            // it is doing a Replace operation on the list. If it is, then check the local handling in beatmapSetsChanged
            // before changing matching requirements here.

            if (x is GroupedBeatmapSet groupedSetX && y is GroupedBeatmapSet groupedSetY)
                return groupedSetX.Equals(groupedSetY);

            if (x is GroupedBeatmap groupedBeatmapX && y is GroupedBeatmap groupedBeatmapY)
                return groupedBeatmapX.Equals(groupedBeatmapY);

            // `BeatmapInfo` is no longer used directly in carousel items, but in rare circumstances still is used for model equality comparisons
            // (see `beatmapSetsChanged()` deletion handling logic, which aims to find a beatmap close to the just-deleted one, disregarding grouping concerns)
            if (x is BeatmapInfo beatmapInfoX && y is BeatmapInfo beatmapInfoY)
                return beatmapInfoX.Equals(beatmapInfoY);

            if (x is StarDifficultyGroupDefinition starX && y is StarDifficultyGroupDefinition starY)
                return starX.Equals(starY);

            if (x is RankDisplayGroupDefinition rankX && y is RankDisplayGroupDefinition rankY)
                return rankX.Equals(rankY);

            if (x is RankedStatusGroupDefinition statusX && y is RankedStatusGroupDefinition statusY)
                return statusX.Equals(statusY);

            // NOTE: this branch must be AFTER all branches that compare `GroupDefinition` subtypes!
            // this is an optimisation measure. any subclass of `GroupDefinition` will pass the `is GroupDefinition` check,
            // and testing a subclass of `GroupDefinition` against any other `GroupDefinition` (or subclass thereof)
            // will result in a casting cascade of `Equals(GroupDefinition) -> Equals(object) -> Equals(GroupDefinitionSubClass)`
            // (that last one only if the type check passes)
            if (x is GroupDefinition groupX && y is GroupDefinition groupY)
                return groupX.Equals(groupY);

            return base.CheckModelEquality(x, y);
        }

        protected override Drawable GetDrawableForDisplay(CarouselItem item)
        {
            switch (item.Model)
            {
                case RankedStatusGroupDefinition:
                    return statusGroupPanelPool.Get();

                case StarDifficultyGroupDefinition:
                    return starsGroupPanelPool.Get();

                case RankDisplayGroupDefinition:
                    return ranksGroupPanelPool.Get();

                case GroupDefinition:
                    return groupPanelPool.Get();

                case GroupedBeatmap:
                    if (!grouping.BeatmapSetsGroupedTogether)
                        return standalonePanelPool.Get();

                    return beatmapPanelPool.Get();

                case GroupedBeatmapSet groupedBeatmapSet:
                    var setPanel = setPanelPool.Get();
                    updateVisibleBeatmaps(groupedBeatmapSet, setPanel);
                    return setPanel;
            }

            throw new InvalidOperationException();
        }

        private void updateVisibleBeatmaps(GroupedBeatmapSet groupedBeatmapSet, PanelBeatmapSet setPanel)
        {
            HashSet<BeatmapInfo> visibleBeatmaps = [];
            if (grouping.SetItems.TryGetValue(groupedBeatmapSet, out var visibleItems))
                visibleBeatmaps = visibleItems.Where(i => i.Model is GroupedBeatmap).Select(i => ((GroupedBeatmap)i.Model).Beatmap).ToHashSet();

            setPanel.VisibleBeatmaps.Value = visibleBeatmaps;
        }

        #endregion

        #region Random selection handling

        private readonly Bindable<RandomSelectAlgorithm> randomAlgorithm = new Bindable<RandomSelectAlgorithm>();
        private readonly HashSet<BeatmapInfo> previouslyVisitedRandomBeatmaps = new HashSet<BeatmapInfo>();
        private readonly List<GroupedBeatmap> randomHistory = new List<GroupedBeatmap>();

        private Sample? spinSample;
        private Sample? randomSelectSample;

        public bool NextRandom()
        {
            var carouselItems = GetCarouselItems();

            if (carouselItems?.Any() != true)
                return false;

            var selectionBefore = CurrentSelectionItem;
            var beatmapBefore = selectionBefore?.Model as GroupedBeatmap;

            bool success;

            if (beatmapBefore != null)
            {
                // keep track of visited beatmaps and sets for rewind
                randomHistory.Add(beatmapBefore);
                // keep track of visited beatmaps for "RandomPermutation" random tracking.
                // note that this is reset when we run out of beatmaps, while `randomHistory` is not.
                previouslyVisitedRandomBeatmaps.Add(beatmapBefore.Beatmap);
            }

            if (grouping.BeatmapSetsGroupedTogether)
                success = nextRandomSet();
            else
                success = nextRandomBeatmap();

            if (!success)
            {
                if (beatmapBefore != null)
                    randomHistory.RemoveAt(randomHistory.Count - 1);
                return false;
            }

            // CurrentSelectionItem won't be valid until UpdateAfterChildren.
            // We probably want to fix this at some point since a few places are working-around this quirk.
            ScheduleAfterChildren(() =>
            {
                if (selectionBefore != null && CurrentSelectionItem != null)
                    playSpinSample(visiblePanelCountBetweenItems(selectionBefore, CurrentSelectionItem));
            });

            return true;
        }

        private bool nextRandomBeatmap()
        {
            bool randomPermutation = randomAlgorithm.Value == RandomSelectAlgorithm.RandomPermutation;

            if (ExpandedGroup == null)
                return nextRandomBeatmap(randomPermutation ? grouping.UniqueBeatmapsInFilterOrder : grouping.BeatmapsInFilterOrder);

            if (!grouping.GroupItems.TryGetValue(ExpandedGroup, out var visibleItems))
                return nextRandomBeatmap(randomPermutation ? grouping.UniqueBeatmapsInFilterOrder : grouping.BeatmapsInFilterOrder);

            GroupedBeatmap beatmap;

            switch (randomAlgorithm.Value)
            {
                case RandomSelectAlgorithm.RandomPermutation:
                {
                    HashSet<Guid> seenBeatmapIds = new HashSet<Guid>();
                    int notYetVisitedBeatmapCount = countRandomBeatmaps(visibleItems, seenBeatmapIds, unvisitedOnly: true);

                    GroupedBeatmap? excludedBeatmap = null;

                    if (notYetVisitedBeatmapCount == 0)
                    {
                        resetVisitedRandomBeatmaps(visibleItems);
                        excludedBeatmap = CurrentSelection as GroupedBeatmap;
                        seenBeatmapIds.Clear();
                        notYetVisitedBeatmapCount = countRandomBeatmaps(visibleItems, seenBeatmapIds, excluded: excludedBeatmap);
                    }

                    if (notYetVisitedBeatmapCount == 0)
                        return false;

                    seenBeatmapIds.Clear();
                    beatmap = selectRandomBeatmap(visibleItems, notYetVisitedBeatmapCount, seenBeatmapIds, unvisitedOnly: true, excluded: excludedBeatmap);
                    break;
                }

                case RandomSelectAlgorithm.Random:
                    int visibleBeatmapCount = countRandomBeatmaps(visibleItems);
                    if (visibleBeatmapCount == 0)
                        return false;

                    beatmap = selectRandomBeatmap(visibleItems, visibleBeatmapCount);
                    break;

                default:
                    throw new ArgumentOutOfRangeException();
            }

            RequestSelection(beatmap);
            return true;
        }

        private bool nextRandomBeatmap(IReadOnlyList<GroupedBeatmap> visibleBeatmaps)
        {
            GroupedBeatmap beatmap;

            switch (randomAlgorithm.Value)
            {
                case RandomSelectAlgorithm.Random:
                    if (visibleBeatmaps.Count == 0)
                        return false;

                    beatmap = visibleBeatmaps[RNG.Next(visibleBeatmaps.Count)];
                    break;

                case RandomSelectAlgorithm.RandomPermutation:
                    int unvisitedCount = countUnvisitedRandomBeatmaps(visibleBeatmaps);
                    GroupedBeatmap? excludedBeatmap = null;

                    if (unvisitedCount == 0)
                    {
                        foreach (var visibleBeatmap in visibleBeatmaps)
                            previouslyVisitedRandomBeatmaps.Remove(visibleBeatmap.Beatmap);

                        excludedBeatmap = CurrentSelection as GroupedBeatmap;
                        unvisitedCount = countUnvisitedRandomBeatmaps(visibleBeatmaps, excludedBeatmap);
                    }

                    if (unvisitedCount == 0)
                        return false;

                    int selectedIndex = RNG.Next(unvisitedCount);
                    GroupedBeatmap? selectedBeatmap = null;

                    foreach (var item in visibleBeatmaps)
                    {
                        if (previouslyVisitedRandomBeatmaps.Contains(item.Beatmap)
                            || excludedBeatmap != null && item.Equals(excludedBeatmap))
                            continue;

                        if (selectedIndex-- == 0)
                        {
                            selectedBeatmap = item;
                            break;
                        }
                    }

                    beatmap = selectedBeatmap
                              ?? throw new InvalidOperationException("Random beatmap selection count no longer matches the carousel contents.");
                    break;

                default:
                    throw new ArgumentOutOfRangeException();
            }

            RequestSelection(beatmap);
            return true;
        }

        private int countUnvisitedRandomBeatmaps(IReadOnlyList<GroupedBeatmap> visibleBeatmaps, GroupedBeatmap? excluded = null)
        {
            int count = 0;

            foreach (var item in visibleBeatmaps)
            {
                if (previouslyVisitedRandomBeatmaps.Contains(item.Beatmap)
                    || excluded != null && item.Equals(excluded))
                    continue;

                count++;
            }

            return count;
        }

        private int countRandomBeatmaps(IList<CarouselItem> items, HashSet<Guid>? seenBeatmapIds = null, bool unvisitedOnly = false, GroupedBeatmap? excluded = null)
        {
            int count = 0;

            foreach (var item in items)
            {
                if (item.Model is not GroupedBeatmap beatmap)
                    continue;

                if (seenBeatmapIds != null && !seenBeatmapIds.Add(beatmap.Beatmap.ID))
                    continue;

                if (excluded != null && beatmap.Equals(excluded)
                    || unvisitedOnly && previouslyVisitedRandomBeatmaps.Contains(beatmap.Beatmap))
                    continue;

                count++;
            }

            return count;
        }

        private void resetVisitedRandomBeatmaps(IList<CarouselItem> items)
        {
            foreach (var item in items)
            {
                if (item.Model is GroupedBeatmap beatmap)
                    previouslyVisitedRandomBeatmaps.Remove(beatmap.Beatmap);
            }
        }

        private GroupedBeatmap selectRandomBeatmap(IList<CarouselItem> items, int count, HashSet<Guid>? seenBeatmapIds = null, bool unvisitedOnly = false, GroupedBeatmap? excluded = null)
        {
            int selectedIndex = RNG.Next(count);

            foreach (var item in items)
            {
                if (item.Model is not GroupedBeatmap beatmap)
                    continue;

                if (seenBeatmapIds != null && !seenBeatmapIds.Add(beatmap.Beatmap.ID))
                    continue;

                if (excluded != null && beatmap.Equals(excluded)
                    || unvisitedOnly && previouslyVisitedRandomBeatmaps.Contains(beatmap.Beatmap))
                    continue;

                if (selectedIndex-- == 0)
                    return beatmap;
            }

            throw new InvalidOperationException("Random beatmap selection count no longer matches the carousel contents.");
        }

        private bool nextRandomSet()
        {
            ICollection<GroupedBeatmapSet> visibleGroupedSets = ExpandedGroup != null && grouping.GroupItems.TryGetValue(ExpandedGroup, out var groupItems)
                // In the case of grouping, users expect random to only operate on the expanded group.
                // This is going to incur some overhead as we don't have a group-beatmapset mapping currently.
                //
                // If this becomes an issue, we could either store a mapping, or run the random algorithm many times
                // using the `SetItems` method until we get a group HIT.
                ? groupItems.Select(i => i.Model).OfType<GroupedBeatmapSet>().ToArray()
                // This is the fastest way to retrieve sets for randomisation.
                : grouping.SetItems.Keys;

            GroupedBeatmapSet set;

            switch (randomAlgorithm.Value)
            {
                case RandomSelectAlgorithm.RandomPermutation:
                {
                    ICollection<GroupedBeatmapSet> notYetVisitedSets =
                        visibleGroupedSets.ExceptBy(previouslyVisitedRandomBeatmaps.Select(b => b.BeatmapSet!), groupedSet => groupedSet.BeatmapSet).ToList();

                    if (!notYetVisitedSets.Any())
                    {
                        previouslyVisitedRandomBeatmaps.ExceptWith(visibleGroupedSets.SelectMany(setUnderGrouping => setUnderGrouping.BeatmapSet.Beatmaps));
                        notYetVisitedSets = visibleGroupedSets;
                        if (CurrentSelection is GroupedBeatmap groupedBeatmap)
                            notYetVisitedSets = notYetVisitedSets.ExceptBy([groupedBeatmap.Beatmap.BeatmapSet!], groupedSet => groupedSet.BeatmapSet).ToList();
                    }

                    if (notYetVisitedSets.Count == 0)
                        return false;

                    set = notYetVisitedSets.ElementAt(RNG.Next(notYetVisitedSets.Count));
                    break;
                }

                case RandomSelectAlgorithm.Random:
                    set = visibleGroupedSets.ElementAt(RNG.Next(visibleGroupedSets.Count));
                    break;

                default:
                    throw new ArgumentOutOfRangeException();
            }

            selectRecommendedDifficultyForBeatmapSet(set);
            return true;
        }

        public bool PreviousRandom()
        {
            var carouselItems = GetCarouselItems();

            if (carouselItems?.Any() != true)
                return false;

            while (randomHistory.Any())
            {
                var previousBeatmap = randomHistory[^1];
                randomHistory.RemoveAt(randomHistory.Count - 1);

                // when going back through rewind history, we may no longer be in the same grouping mode.
                // the user wants to go back to the beatmap first and foremost, so the most important thing is to find a panel that corresponds to the beatmap.
                // going back to the same group is a nice-to-have, but a secondary concern.
                var previousBeatmapItem = carouselItems.Where(i => i.Model is GroupedBeatmap gb && gb.Beatmap.Equals(previousBeatmap.Beatmap))
                                                       .MaxBy(i => ((GroupedBeatmap)i.Model).Group == previousBeatmap.Group);

                if (previousBeatmapItem == null)
                    return false;

                if (CurrentSelection is GroupedBeatmap groupedBeatmap)
                {
                    if (randomAlgorithm.Value == RandomSelectAlgorithm.RandomPermutation)
                        previouslyVisitedRandomBeatmaps.Remove(groupedBeatmap.Beatmap);

                    if (CurrentSelectionItem == null)
                        playSpinSample(0);
                    else
                        playSpinSample(visiblePanelCountBetweenItems(previousBeatmapItem, CurrentSelectionItem));
                }

                RequestSelection((GroupedBeatmap)previousBeatmapItem.Model);
                return true;
            }

            return false;
        }

        private double visiblePanelCountBetweenItems(CarouselItem item1, CarouselItem item2) => Math.Ceiling(Math.Abs(item1.CarouselYPosition - item2.CarouselYPosition) / PanelBeatmapSet.HEIGHT);

        private void playSpinSample(double distance)
        {
            var chan = spinSample?.GetChannel();

            if (chan != null)
            {
                chan.Frequency.Value = 1f + Math.Clamp(distance / 200, 0, 1);
                chan.Play();
            }

            randomSelectSample?.Play();
        }

        #endregion
    }

    /// <summary>
    /// Defines a grouping header for a set of carousel items.
    /// </summary>
    public record GroupDefinition
    {
        /// <summary>
        /// The order of this group in the carousel, sorted using ascending order.
        /// </summary>
        public int Order { get; }

        /// <summary>
        /// The title of this group.
        /// </summary>
        public LocalisableString Title { get; }

        private readonly string uncasedTitle;

        public GroupDefinition(int order, LocalisableString title)
        {
            Order = order;
            Title = title;
            uncasedTitle = title.ToLower().GetLocalised(LocalisationParameters.DEFAULT);
        }

        public virtual bool Equals(GroupDefinition? other) => uncasedTitle == other?.uncasedTitle;

        public override int GetHashCode() => HashCode.Combine(uncasedTitle);
    }

    /// <summary>
    /// Defines a grouping header for a set of carousel items grouped by star difficulty.
    /// </summary>
    public record StarDifficultyGroupDefinition(int Order, LocalisableString Title, StarDifficulty Difficulty)
        : GroupDefinition(Order, Title);

    /// <summary>
    /// Defines a grouping header for a set of carousel items grouped by achieved rank.
    /// </summary>
    public record RankDisplayGroupDefinition(ScoreRank Rank)
        : GroupDefinition(-(int)Rank, Rank.GetLocalisableDescription());

    /// <summary>
    /// Defines a grouping header for a set of carousel items grouped by ranked status.
    /// </summary>
    public record RankedStatusGroupDefinition(int Order, BeatmapOnlineStatus Status)
        : GroupDefinition(Order, Status.GetLocalisableDescription());

    /// <summary>
    /// Used to represent a portion of a <see cref="BeatmapSetInfo"/> under a <see cref="GroupDefinition"/>.
    /// The purpose of this model is to support splitting beatmap sets apart when the active grouping mode demands it.
    /// </summary>
    public record GroupedBeatmapSet([UsedImplicitly] GroupDefinition? Group, BeatmapSetInfo BeatmapSet);

    /// <summary>
    /// Used to represent a <see cref="Beatmap"/> under a <see cref="GroupDefinition"/>.
    /// The purpose of this model is to support showing multiple copies of a beatmap, which can occur if a beatmap appears in multiple groups
    /// (most prominently, collections group mode).
    /// </summary>
    public record GroupedBeatmap(GroupDefinition? Group, BeatmapInfo Beatmap);
}
