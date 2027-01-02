// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Counts the charts a collapsed song-list group leads to, so a closed folder, table or filter group
    /// shows whether it has content without being opened.
    /// Difficulty tables count only charts that exist in the active pool, not the table's own entry count.
    /// </summary>
    public static class BmsSongSelectGroupCount
    {
        private const int page_size = 200;

        /// <summary>Returns the chart count for a group bar, or <c>null</c> when the bar is not a group.</summary>
        public static int? TryCount(BmsBar bar, BmsBarContext context)
        {
            switch (bar)
            {
                case BmsFolderBar:
                case BmsTableBar:
                case BmsHashBar:
                case BmsCommandBar:
                case BmsContainerBar:
                case BmsBackbeatLibraryBar:
                case BmsBackbeatFolderBar:
                case BmsSearchBar:
                    return Count(bar, context);

                default:
                    return null;
            }
        }

        public static int Count(BmsBar bar, BmsBarContext context)
        {
            switch (bar)
            {
                case BmsFolderBar folder:
                    return context.BeatmapManager.GetFolderSubtree(folder.FullPath, context.KeyModeFilter.ToKeyCounts()).Charts.Count;

                case BmsTableBar table:
                    return BmsTableProgressSummary.ComputeForTable(table.Table, context).OwnedCount;

                case BmsHashBar level:
                    return BmsTableProgressSummary.ComputeForLevel(level.Level, context).OwnedCount;

                case BmsBackbeatLibraryBar:
                    return context.ActiveSource switch
                    {
                        BmsBackbeatLibrarySource backbeat => backbeat.CountCharts(context),
                        BmsMultiSourceLibrarySource multi => multi.CountBackbeatFolderCharts(context),
                        _ => 0,
                    };

                case BmsBackbeatFolderBar backbeatFolder:
                    return backbeatFolder.CountMatches(context);

                case BmsContainerBar container:
                    return container.GetChildren(context).Sum(child => Count(child, context));

                case BmsCommandBar command:
                    return command.CountMatches(context);

                case BmsDirectoryBar directory:
                    return countPages(directory, context);

                default:
                    return 0;
            }
        }

        private static int countPages(BmsDirectoryBar directory, BmsBarContext context)
        {
            int count = 0;
            BmsBarPageCursor? cursor = null;

            for (int guard = 0; guard < 1000; guard++)
            {
                BmsBarPage page = directory.GetPage(context, cursor, page_size)
                                  ?? new BmsBarPage(cursor == null ? directory.GetChildren(context) : Array.Empty<BmsBar>(), null);
                count += page.Bars.Count(child => child is BmsSongBar or BmsSongPackBar or BmsMissingChartBar);
                count += page.Bars.Where(child => child is BmsDirectoryBar).Sum(child => Count(child, context));

                if (page.NextCursor == null)
                    break;

                cursor = page.NextCursor;
            }

            return count;
        }
    }
}
