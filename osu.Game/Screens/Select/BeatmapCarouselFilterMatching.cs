// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.Graphics.Carousel;
using osu.Game.Utils;

namespace osu.Game.Screens.Select
{
    public class BeatmapCarouselFilterMatching : ICarouselFilter
    {
        private readonly Func<FilterCriteria> getCriteria;
        private readonly Func<IEnumerable<BeatmapInfo>, CancellationToken, Task<IReadOnlyDictionary<BeatmapInfo, double>>> getDifficultiesForOperationsAsync;
        private readonly Func<IEnumerable<BeatmapInfo>, CancellationToken, Task<IReadOnlyDictionary<BeatmapInfo, double>>> getPpForOperationsAsync;
        private readonly Func<IEnumerable<BeatmapInfo>, FilterCriteria, CancellationToken, Task<IReadOnlyDictionary<BeatmapInfo, string[]>>> getSkillTagsForOperationsAsync;

        public int BeatmapItemsCount { get; private set; }

        public BeatmapCarouselFilterMatching(Func<FilterCriteria> getCriteria,
                                             Func<IEnumerable<BeatmapInfo>, CancellationToken, Task<IReadOnlyDictionary<BeatmapInfo, double>>> getDifficultiesForOperationsAsync,
                                             Func<IEnumerable<BeatmapInfo>, CancellationToken, Task<IReadOnlyDictionary<BeatmapInfo, double>>> getPpForOperationsAsync,
                                             Func<IEnumerable<BeatmapInfo>, FilterCriteria, CancellationToken, Task<IReadOnlyDictionary<BeatmapInfo, string[]>>>? getSkillTagsForOperationsAsync = null)
        {
            this.getCriteria = getCriteria;
            this.getDifficultiesForOperationsAsync = getDifficultiesForOperationsAsync;
            this.getPpForOperationsAsync = getPpForOperationsAsync;
            this.getSkillTagsForOperationsAsync = getSkillTagsForOperationsAsync
                                                  ?? ((_, _, _) => Task.FromResult<IReadOnlyDictionary<BeatmapInfo, string[]>>(new Dictionary<BeatmapInfo, string[]>()));
        }

        public async Task<List<CarouselItem>> Run(IEnumerable<CarouselItem> items, CancellationToken cancellationToken)
        {
            var criteria = getCriteria();
            var itemList = items as List<CarouselItem> ?? items.ToList();
            int countMatching = 0;
            bool reuseSnapshot = items is CarouselItemSnapshot;
            List<CarouselItem> matchedItems = reuseSnapshot ? itemList : new List<CarouselItem>(itemList.Count);

            bool requiresDifficultyForFiltering = criteria.StarDifficulty.HasFilter || criteria.UserStarDifficulty.HasFilter;
            bool requiresPpForFiltering = criteria.Pp.HasFilter;
            bool requiresSkillTags = criteria.SkillTags.Count > 0;

            IReadOnlyDictionary<BeatmapInfo, double>? operationDifficulties = null;
            IReadOnlyDictionary<BeatmapInfo, double>? operationPpValues = null;
            IReadOnlyDictionary<BeatmapInfo, string[]>? operationSkillTags = null;
            List<BeatmapInfo>? uniqueBeatmaps = null;

            List<BeatmapInfo> getUniqueBeatmaps() =>
                uniqueBeatmaps ??= itemList.Select(i => (BeatmapInfo)i.Model)
                                           .Where(b => !b.Hidden)
                                           .Distinct()
                                           .ToList();

            if (requiresDifficultyForFiltering)
                operationDifficulties = await getDifficultiesForOperationsAsync(getUniqueBeatmaps(), cancellationToken).ConfigureAwait(false);

            if (requiresPpForFiltering)
                operationPpValues = await getPpForOperationsAsync(getUniqueBeatmaps(), cancellationToken).ConfigureAwait(false);

            if (requiresSkillTags)
                operationSkillTags = await getSkillTagsForOperationsAsync(getUniqueBeatmaps(), criteria, cancellationToken).ConfigureAwait(false);

            for (int i = 0; i < itemList.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var item = itemList[i];
                var beatmap = (BeatmapInfo)item.Model;

                if (beatmap.Hidden)
                    continue;

                double operationDifficulty = 0;
                bool hasOperationDifficulty = operationDifficulties != null
                                              && operationDifficulties.TryGetValue(beatmap, out operationDifficulty);
                double operationPp = 0;
                bool hasOperationPp = operationPpValues != null
                                      && operationPpValues.TryGetValue(beatmap, out operationPp);

                // The star and pp ranges filter on the analysis system this beatmap's ruleset is set to. A system
                // whose baseline has not been written yet falls back to the official value so the range does not
                // silently hide the whole library. Unfiltered criteria do not need to read analysis values at all.
                bool needsSelectedReadout = requiresDifficultyForFiltering && !hasOperationDifficulty
                                            || requiresPpForFiltering && !hasOperationPp;
                var values = needsSelectedReadout ? EzRulesetReadout.SelectedValues(beatmap) : EzReadoutValues.Empty;

                double starDifficultyForFilter = beatmap.StarRating;
                if (requiresDifficultyForFiltering)
                    starDifficultyForFilter = hasOperationDifficulty ? operationDifficulty : values.Star ?? beatmap.StarRating;

                string[]? skillTags = null;
                operationSkillTags?.TryGetValue(beatmap, out skillTags);

                double? ppForFilter = requiresPpForFiltering
                    ? hasOperationPp ? operationPp : values.PerformancePoints
                    : null;

                if (!CheckCriteriaMatch(beatmap, criteria, starDifficultyForFilter, ppForFilter, skillTags))
                    continue;

                if (reuseSnapshot && countMatching < i)
                    itemList[countMatching] = item;
                else if (!reuseSnapshot)
                    matchedItems.Add(item);

                countMatching++;
            }

            BeatmapItemsCount = countMatching;

            if (reuseSnapshot)
            {
                if (countMatching < itemList.Count)
                    itemList.RemoveRange(countMatching, itemList.Count - countMatching);

                matchedItems = itemList;
            }

            return matchedItems;
        }

        public static bool CheckCriteriaMatch(BeatmapInfo beatmap,
                                              FilterCriteria criteria,
                                              double starDifficultyForFilter,
                                              double? ppForFilter = null,
                                              IReadOnlyList<string>? skillTags = null)
        {
            bool match = criteria.Ruleset == null || beatmap.AllowGameplayWithRuleset(criteria.Ruleset!, criteria.AllowConvertedBeatmaps);

            if (criteria.SelectedBeatmapSet != null)
            {
                // only check ruleset equality or convertability for selected beatmap
                return beatmap.BeatmapSet?.Equals(criteria.SelectedBeatmapSet) == true && match;
            }

            if (!match) return false;

            if (criteria.SearchTerms.Length > 0)
            {
                match = beatmap.Match(criteria.SearchTerms);

                // if a match wasn't found via text matching of terms, do a second catch-all check matching against online IDs.
                // this should be done after text matching so we can prioritise matching numbers in metadata.
                if (!match && criteria.SearchNumber.HasValue)
                {
                    match = (beatmap.OnlineID == criteria.SearchNumber.Value) ||
                            (beatmap.BeatmapSet?.OnlineID == criteria.SearchNumber.Value);
                }
            }

            if (!match) return false;

            // truncation is intentional - compare `FormatUtils.FormatStarRating()`
            match &= !criteria.StarDifficulty.HasFilter || criteria.StarDifficulty.IsInRange(starDifficultyForFilter.FloorToDecimalDigits(2));
            match &= !criteria.ApproachRate.HasFilter || criteria.ApproachRate.IsInRange(beatmap.Difficulty.ApproachRate);
            match &= !criteria.DrainRate.HasFilter || criteria.DrainRate.IsInRange(beatmap.Difficulty.DrainRate);
            match &= !criteria.CircleSize.HasFilter || criteria.CircleSize.IsInRange(beatmap.Difficulty.CircleSize);
            match &= !criteria.OverallDifficulty.HasFilter || criteria.OverallDifficulty.IsInRange(beatmap.Difficulty.OverallDifficulty);
            match &= !criteria.Length.HasFilter || criteria.Length.IsInRange(beatmap.Length);
            match &= !criteria.LastPlayed.HasFilter || criteria.LastPlayed.IsInRange(beatmap.LastPlayed ?? DateTimeOffset.MinValue);
            match &= !criteria.DateRanked.HasFilter || (beatmap.BeatmapSet?.DateRanked != null && criteria.DateRanked.IsInRange(beatmap.BeatmapSet.DateRanked.Value));
            match &= !criteria.DateSubmitted.HasFilter || (beatmap.BeatmapSet?.DateSubmitted != null && criteria.DateSubmitted.IsInRange(beatmap.BeatmapSet.DateSubmitted.Value));
            match &= !criteria.BPM.HasFilter || criteria.BPM.IsInRange(beatmap.BPM);
            match &= !criteria.Pp.HasFilter || (ppForFilter.HasValue && criteria.Pp.IsInRange(ppForFilter.Value));

            match &= !criteria.BeatDivisor.HasFilter || criteria.BeatDivisor.IsInRange(beatmap.BeatDivisor);
            match &= !criteria.OnlineStatus.HasFilter || criteria.OnlineStatus.IsInRange(beatmap.Status);

            if (!match) return false;

            match &= !criteria.Creator.HasFilter || criteria.Creator.Matches(beatmap.Metadata.Author.Username);

            if (criteria.Artist.HasFilter)
            {
                if (criteria.Artist.ExcludeTerm)
                    match &= criteria.Artist.Matches(beatmap.Metadata.Artist) && criteria.Artist.Matches(beatmap.Metadata.ArtistUnicode);
                else
                    match &= criteria.Artist.Matches(beatmap.Metadata.Artist) || criteria.Artist.Matches(beatmap.Metadata.ArtistUnicode);
            }

            if (criteria.Title.HasFilter)
            {
                if (criteria.Title.ExcludeTerm)
                    match &= criteria.Title.Matches(beatmap.Metadata.Title) && criteria.Title.Matches(beatmap.Metadata.TitleUnicode);
                else
                    match &= criteria.Title.Matches(beatmap.Metadata.Title) || criteria.Title.Matches(beatmap.Metadata.TitleUnicode);
            }

            match &= !criteria.DifficultyName.HasFilter || criteria.DifficultyName.Matches(beatmap.DifficultyName);
            match &= !criteria.Source.HasFilter || criteria.Source.Matches(beatmap.Metadata.Source);

            if (criteria.UserTags.Any())
            {
                foreach (var tagFilter in criteria.UserTags)
                {
                    if (tagFilter.ExcludeTerm)
                    {
                        // if `ExcludeTerm` is true, `Matches()` will return true if a user tag *doesn't match* the excluded term.
                        // thus, every user tag must pass this filter.
                        foreach (string tag in beatmap.Metadata.UserTags)
                            match &= tagFilter.Matches(tag);
                    }
                    else
                    {
                        // if `ExcludeTerm` is false, `Matches()` will return true if a user tag *matches* the expected term.
                        // the expected behaviour is that a beatmap should be displayed if at least one of the user tags passes the filter.
                        bool anyTagMatched = false;

                        foreach (string tag in beatmap.Metadata.UserTags)
                            anyTagMatched |= tagFilter.Matches(tag);

                        match &= anyTagMatched;
                    }
                }
            }

            match &= !criteria.UserStarDifficulty.HasFilter || criteria.UserStarDifficulty.IsInRange(starDifficultyForFilter);

            // Ez: filter by HasVideo / HasStoryboard
            if (criteria.HasVideo.HasValue)
                match &= beatmap.HasVideo == criteria.HasVideo.Value;
            if (criteria.HasStoryboard.HasValue)
                match &= beatmap.HasStoryboard == criteria.HasStoryboard.Value;

            if (criteria.SkillTags.Count > 0)
                match &= matchesSkillTags(skillTags, criteria.SkillTags);

            if (!match) return false;

            match &= criteria.CollectionBeatmapMD5Hashes?.Contains(beatmap.MD5Hash) ?? true;
            if (match && criteria.RulesetCriteria != null)
                match &= criteria.RulesetCriteria.Matches(beatmap, criteria);

            if (match && criteria.HasOnlineID == true)
                match &= beatmap.OnlineID >= 0;

            if (match && criteria.BeatmapSetId != null)
                match &= criteria.BeatmapSetId == beatmap.BeatmapSet?.OnlineID;

            return match;
        }

        /// <summary>
        /// Exact tag-id match (ordinal ignore-case). Substring matching would let <c>jack</c> hit <c>chordjack</c>.
        /// </summary>
        private static bool matchesSkillTags(IReadOnlyList<string>? tags, List<FilterCriteria.OptionalTextFilter> filters)
        {
            tags ??= Array.Empty<string>();

            foreach (var filter in filters)
            {
                if (!filter.HasFilter)
                    continue;

                bool anyMatched = false;

                foreach (string tag in tags)
                {
                    if (string.Equals(tag, filter.SearchTerm, StringComparison.OrdinalIgnoreCase))
                    {
                        anyMatched = true;
                        break;
                    }
                }

                if (filter.ExcludeTerm)
                {
                    if (anyMatched)
                        return false;
                }
                else if (!anyMatched)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
