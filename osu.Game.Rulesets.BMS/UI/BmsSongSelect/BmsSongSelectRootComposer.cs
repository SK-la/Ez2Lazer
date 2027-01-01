// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Builds the dedicated song-select root list: local folders first, then visible difficulty tables,
    /// then misc/filter groups only when they are active and have content.
    /// </summary>
    public static class BmsSongSelectRootComposer
    {
        public static IReadOnlyList<BmsBar> Compose(
            BmsBarContext context,
            IBmsDifficultyTableProvider tableProvider,
            IReadOnlyList<BmsSearchEntry> searchHistory)
        {
            var bars = new List<BmsBar>();

            bars.AddRange(buildLibraryGroups(context));
            bars.AddRange(buildTableGroups(context, tableProvider));
            bars.AddRange(buildMiscGroups(context));

            if (searchHistory.Count > 0)
            {
                bars.Add(new BmsSectionLabelBar(BmsStrings.SONG_SELECT_ROOT_SEARCH_HISTORY.ToString()));

                foreach (var search in searchHistory.OrderByDescending(s => s.AddedAt).Take(5))
                    bars.Add(new BmsSearchBar(search.Query));
            }

            return bars;
        }

        public static bool HasContent(BmsBar bar, BmsBarContext context)
        {
            switch (bar)
            {
                case BmsContainerBar container:
                    return container.GetChildren(context).Any(child => HasContent(child, context));

                case BmsCommandBar command:
                    return command.GetPage(context, null, 1).Bars.Count > 0;

                case BmsSectionLabelBar:
                    return false;

                default:
                    return true;
            }
        }

        private static IReadOnlyList<BmsBar> buildLibraryGroups(BmsBarContext context)
        {
            if (context.LibrarySourceKind == BmsLibrarySource.Backbeat)
                return buildBackbeatLibraryGroups(context);

            // Only library roots that actually contain charts are listed.
            var folders = context.FolderTree.GetRootBars()
                                 .Where(folder => BmsSongSelectGroupCount.Count(folder, context) > 0)
                                 .ToList();

            if (folders.Count == 0)
                return Array.Empty<BmsBar>();

            var bars = new List<BmsBar>
            {
                new BmsSectionLabelBar(BmsStrings.SONG_SELECT_ROOT_FOLDERS.ToString()),
            };
            bars.AddRange(folders);
            return bars;
        }

        /// <summary>
        /// The Backbeat pool has no folder hierarchy, so its charts are listed through the pool's chart list,
        /// kept under the same library-folder section as the local pool. An unavailable pool keeps its hint
        /// and the explicit switch back to the local library.
        /// </summary>
        private static IReadOnlyList<BmsBar> buildBackbeatLibraryGroups(BmsBarContext context)
        {
            IReadOnlyList<BmsBar> sourceBars = context.ActiveSource.BuildRootSourceBars(context);
            var entries = sourceBars.Where(bar => bar is not BmsSectionLabelBar).ToList();

            if (context.ActiveSource.IsAvailable)
            {
                entries = entries.Where(bar =>
                {
                    if (bar is not BmsBackbeatLibraryBar || context.ActiveSource is not BmsBackbeatLibrarySource backbeat)
                        return true;

                    // Enumeration failure is not an empty pool; keep the entry so the list can be retried.
                    return !backbeat.TryCountCharts(context, applyKeyModeFilter: false, out int count) || count > 0;
                }).ToList();
            }

            if (entries.Count == 0)
                return Array.Empty<BmsBar>();

            var bars = new List<BmsBar>
            {
                new BmsSectionLabelBar(BmsStrings.SONG_SELECT_ROOT_FOLDERS.ToString()),
            };
            bars.AddRange(entries);
            return bars;
        }

        private static IReadOnlyList<BmsBar> buildTableGroups(BmsBarContext context, IBmsDifficultyTableProvider tableProvider)
        {
            var visible = context.TableGrouping.GetVisibleTableBars(tableProvider.GetTables());

            if (visible.Count == 0)
                return Array.Empty<BmsBar>();

            var bars = new List<BmsBar>
            {
                new BmsSectionLabelBar(BmsStrings.SONG_SELECT_ROOT_TABLES.ToString()),
            };
            bars.AddRange(visible);
            return bars;
        }

        private static IReadOnlyList<BmsBar> buildMiscGroups(BmsBarContext context)
        {
            // Filter/favourite groups follow the active pool; each pool evaluates the commands against its own charts.
            if (!context.IsFilterOrMiscGroupingActive)
                return Array.Empty<BmsBar>();

            var misc = BmsFolderConfigLoader.BuildRootCommandBars(context)
                                            .Where(bar => HasContent(bar, context))
                                            .ToList();

            if (misc.Count == 0)
                return Array.Empty<BmsBar>();

            var bars = new List<BmsBar>
            {
                new BmsSectionLabelBar(BmsStrings.SONG_SELECT_ROOT_MISC.ToString()),
            };
            bars.AddRange(misc);
            return bars;
        }
    }
}
