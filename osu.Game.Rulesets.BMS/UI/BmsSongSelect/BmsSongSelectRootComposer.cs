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
                return context.ActiveSource.BuildRootSourceBars(context);

            var folders = context.FolderTree.GetRootBars();

            if (folders.Count == 0)
                return Array.Empty<BmsBar>();

            var bars = new List<BmsBar>
            {
                new BmsSectionLabelBar(BmsStrings.SONG_SELECT_ROOT_FOLDERS.ToString()),
            };
            bars.AddRange(folders);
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
            if (!context.IsFilterOrMiscGroupingActive || context.LibrarySourceKind != BmsLibrarySource.Local)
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
