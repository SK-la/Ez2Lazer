// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    public sealed record BmsBarStackEntry(Type BarType, string Title);

    public sealed class BmsBarLocation
    {
        public IReadOnlyList<BmsBarStackEntry> Stack { get; init; } = Array.Empty<BmsBarStackEntry>();
        public string ActiveRootTabKey { get; init; } = string.Empty;
        public Type? SelectedBarType { get; init; }
        public string SelectedTitle { get; init; } = string.Empty;
        public Guid? SelectedBeatmapId { get; init; }
        public string? SelectedFolderPath { get; init; }
        public int SelectedIndex { get; init; }
    }

    public sealed class BmsBarManager
    {
        public const int WINDOW_SIZE = 150;

        private readonly BmsBarContext context;
        private readonly IBmsDifficultyTableProvider tableProvider;
        private readonly IReadOnlyList<BmsRandomDefinition> randomDefinitions;
        private readonly Stack<BmsDirectoryBar> directoryStack = new Stack<BmsDirectoryBar>();
        private readonly Stack<BmsBar> sourceBars = new Stack<BmsBar>();
        private readonly List<BmsSearchEntry> searchHistory = new List<BmsSearchEntry>();
        private readonly Stack<BmsBarPageCursor?> previousPageCursors = new Stack<BmsBarPageCursor?>();
        private BmsDirectoryBar? pagedSource;
        private BmsBarPageCursor? currentPageCursor;
        private BmsBarPageCursor? nextPageCursor;

        public IReadOnlyList<BmsBar> CurrentBars { get; private set; } = Array.Empty<BmsBar>();
        public int SelectedIndex { get; private set; }
        public string Breadcrumb { get; private set; } = string.Empty;
        public IReadOnlyList<string> BreadcrumbSegments { get; private set; } = Array.Empty<string>();
        public bool IsAtRoot => directoryStack.Count == 0;
        public int PageIndex { get; private set; }
        public bool HasNextPage => pagedSource != null && nextPageCursor != null;
        public bool HasPreviousPage => pagedSource != null && previousPageCursors.Count > 0;
        public string ActiveRootTabKey { get; private set; } = string.Empty;

        public event Action? Changed;

        public BmsBarManager(BmsBarContext context, IBmsDifficultyTableProvider? tableProvider = null)
        {
            this.context = context;
            this.tableProvider = tableProvider ?? new BmsEmptyDifficultyTableProvider();
            randomDefinitions = BmsFolderConfigLoader.LoadRandomDefinitions();
        }

        public IReadOnlyList<BmsTableBar> GetTables() => tableProvider.GetTables();

        public int SearchHistoryCount => searchHistory.Count;

        public void ResetToRoot()
        {
            ActiveRootTabKey = string.Empty;
            UpdateBar(null);
        }

        public void UpdateBar(BmsDirectoryBar? bar)
        {
            if (bar == null)
            {
                directoryStack.Clear();
                sourceBars.Clear();
                ActiveRootTabKey = string.Empty;
                clearPaging();
                CurrentBars = buildRootBars();
            }
            else
            {
                if (directoryStack.Contains(bar))
                {
                    while (directoryStack.Count > 0 && directoryStack.Peek() != bar)
                    {
                        directoryStack.Pop();
                        if (sourceBars.Count > 0)
                            sourceBars.Pop();
                    }
                }
                else
                {
                    directoryStack.Push(bar);
                }

                BmsBarPage? page = bar.GetPage(context, null, WINDOW_SIZE);

                if (page != null)
                {
                    pagedSource = bar;
                    currentPageCursor = null;
                    nextPageCursor = page.NextCursor;
                    previousPageCursors.Clear();
                    PageIndex = 0;
                    CurrentBars = prependRandomBars(page.Bars.ToList());
                }
                else
                {
                    clearPaging();
                    CurrentBars = applyPipeline(bar.GetChildren(context));
                }
            }

            if (pagedSource == null)
                CurrentBars = applyPipeline(CurrentBars);

            SelectedIndex = findNearestSelectableIndex(SelectedIndex);
            updateBreadcrumb();
            Changed?.Invoke();
        }

        private int findNearestSelectableIndex(int start)
        {
            if (CurrentBars.Count == 0)
                return 0;

            start = Math.Clamp(start, 0, CurrentBars.Count - 1);
            if (CurrentBars[start] is not BmsSectionLabelBar)
                return start;

            for (int i = start + 1; i < CurrentBars.Count; i++)
            {
                if (CurrentBars[i] is not BmsSectionLabelBar)
                    return i;
            }

            for (int i = start - 1; i >= 0; i--)
            {
                if (CurrentBars[i] is not BmsSectionLabelBar)
                    return i;
            }

            return 0;
        }

        public void CloseFolder()
        {
            if (directoryStack.Count == 0)
            {
                context.SortPolicy.CycleNext();
                CurrentBars = applyPipeline(buildRootBars());
                Changed?.Invoke();
                return;
            }

            TryGoBack();
        }

        public bool TryGoBack()
        {
            if (directoryStack.Count == 0)
                return false;

            BmsDirectoryBar prevBar = directoryStack.Pop();
            if (sourceBars.Count > 0)
                sourceBars.Pop();

            if (directoryStack.Count == 0)
                ActiveRootTabKey = string.Empty;

            BmsDirectoryBar? parent = directoryStack.Count > 0 ? directoryStack.Peek() : null;
            updateBarSilent(parent);

            int restoredIndex = findBarIndexByTypeAndTitle(prevBar.GetType(), prevBar.Title);
            SelectedIndex = restoredIndex >= 0
                ? findNearestSelectableIndex(restoredIndex)
                : findNearestSelectableIndex(0);

            updateBreadcrumb();
            Changed?.Invoke();
            return true;
        }

        public void JumpToRootTab(string tabKey)
        {
            string normalized = (tabKey ?? string.Empty).Trim().ToLowerInvariant();
            if (normalized == "backbeat" && context.BackbeatContentSource == null)
                normalized = "tables";

            directoryStack.Clear();
            sourceBars.Clear();
            clearPaging();
            SelectedIndex = 0;

            BmsDirectoryBar? target = normalized switch
            {
                "tables" => new BmsRootSectionBar("TABLES", _ => tableProvider.GetTables().Cast<BmsBar>().ToList()),
                "commands" => new BmsRootSectionBar("FILTER", BmsFolderConfigLoader.BuildRootCommandBars),
                "folders" => new BmsRootSectionBar("FOLDER", ctx => ctx.FolderTree.GetRootBars()),
                "backbeat" => new BmsBackbeatLibraryBar(),
                "search" => new BmsRootSectionBar("SEARCH", _ => searchHistory.Take(20).Select(s => (BmsBar)new BmsSearchBar(s.Query)).ToList()),
                _ => null,
            };

            if (target == null)
            {
                ResetToRoot();
                return;
            }

            ActiveRootTabKey = normalized;
            UpdateBar(target);
        }

        public void MoveSelection(int delta)
        {
            if (CurrentBars.Count == 0)
                return;

            int index = SelectedIndex;

            for (int step = 0; step < CurrentBars.Count; step++)
            {
                index = (index + delta + CurrentBars.Count) % CurrentBars.Count;
                if (CurrentBars[index] is not BmsSectionLabelBar)
                    break;
            }

            SelectedIndex = index;
            Changed?.Invoke();
        }

        public void SelectIndex(int index)
        {
            if (CurrentBars.Count == 0)
                return;

            SelectedIndex = findNearestSelectableIndex(index);
            Changed?.Invoke();
        }

        public bool MoveToNextPage()
        {
            if (pagedSource == null || nextPageCursor == null)
                return false;

            previousPageCursors.Push(currentPageCursor);
            PageIndex++;
            loadPage(nextPageCursor);
            return true;
        }

        public bool MoveToPreviousPage()
        {
            if (pagedSource == null || previousPageCursors.Count == 0)
                return false;

            PageIndex = Math.Max(0, PageIndex - 1);
            loadPage(previousPageCursors.Pop());
            return true;
        }

        public BmsBar? GetSelectedBar() => CurrentBars.Count == 0 ? null : CurrentBars[Math.Clamp(SelectedIndex, 0, CurrentBars.Count - 1)];

        public void OpenSelected()
        {
            var bar = GetSelectedBar();
            if (bar == null || bar is BmsSectionLabelBar)
                return;

            if (bar is BmsDirectoryBar dir)
            {
                sourceBars.Push(bar);
                SelectedIndex = 0;
                UpdateBar(dir);
                return;
            }

            if (bar is BmsRandomExecutableBar randomBar)
            {
                BmsChartSummary? picked = pagedSource?.GetRandom(context, randomBar.Filter);

                if (picked == null)
                    return;

                var pick = new BmsSongBar(picked);
                var bars = CurrentBars.ToList();
                int replaceIndex = bars.FindIndex(item => item is BmsSongBar);

                if (replaceIndex < 0)
                    return;

                bars[replaceIndex] = pick;
                CurrentBars = bars;
                SelectedIndex = replaceIndex;
                Changed?.Invoke();
            }
        }

        public void ShowSameFolder()
        {
            BmsSongBar? song = GetSelectedBar() as BmsSongBar;
            string? folderPath = song?.Summary.FolderPath;

            if (string.IsNullOrEmpty(folderPath) && GetSelectedBar() is BmsSongPackBar pack)
                folderPath = pack.FolderPath;

            if (string.IsNullOrEmpty(folderPath))
                return;

            var sameFolder = new BmsSameFolderBar(folderPath);
            sourceBars.Push(sameFolder);
            SelectedIndex = 0;
            UpdateBar(sameFolder);
        }

        public void AddSearch(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
                return;

            searchHistory.Insert(0, new BmsSearchEntry(query.Trim(), DateTime.UtcNow));
            context.SearchHistory = searchHistory.Take(20).ToList();

            var searchBar = new BmsSearchBar(query.Trim());
            sourceBars.Push(searchBar);
            SelectedIndex = 0;
            UpdateBar(searchBar);
        }

        public BmsSongBar? GetSelectedSong()
        {
            if (GetSelectedBar() is BmsSongBar song)
                return song;

            if (GetSelectedBar() is BmsRandomExecutableBar)
            {
                OpenSelected();
                return GetSelectedBar() as BmsSongBar;
            }

            return null;
        }

        public IReadOnlyList<BmsSongBar> GetSiblingDifficulties(BmsSongBar song)
        {
            if (song.BackbeatBundleId != null || string.IsNullOrEmpty(song.Summary.FolderPath))
                return new[] { song };

            BmsChartSummaryPage page = context.BeatmapManager.GetChartSummaryPage(
                new BmsChartQuery(
                    FolderPath: song.Summary.FolderPath,
                    KeyCounts: context.KeyModeFilter.ToKeyCounts(),
                    Sort: BmsChartSort.Level,
                    FolderRecursive: true),
                null,
                200);

            if (page.Items.Count == 0)
                return new[] { song };

            var bars = page.Items
                           .OrderBy(s => s.PlayLevel)
                           .ThenBy(s => s.FileName, StringComparer.OrdinalIgnoreCase)
                           .Select(summary => new BmsSongBar(summary))
                           .ToList();

            if (bars.All(bar => bar.BeatmapId != song.BeatmapId))
                bars.Insert(0, song);

            return bars;
        }

        public BmsBarLocation CaptureLocation()
        {
            BmsBar? selected = GetSelectedBar();
            var stackEntries = directoryStack.Reverse()
                                             .Select(d => new BmsBarStackEntry(d.GetType(), d.Title))
                                             .ToList();

            return new BmsBarLocation
            {
                Stack = stackEntries,
                ActiveRootTabKey = ActiveRootTabKey,
                SelectedBarType = selected?.GetType(),
                SelectedTitle = selected?.Title ?? string.Empty,
                SelectedBeatmapId = (selected as BmsSongBar)?.BeatmapId,
                SelectedFolderPath = (selected as BmsSongPackBar)?.FolderPath,
                SelectedIndex = SelectedIndex,
            };
        }

        public void RestoreLocation(BmsBarLocation location)
        {
            directoryStack.Clear();
            sourceBars.Clear();
            clearPaging();
            ActiveRootTabKey = string.Empty;
            SelectedIndex = 0;

            int startDepth = 0;
            if (!string.IsNullOrEmpty(location.ActiveRootTabKey))
            {
                jumpToRootTabSilent(location.ActiveRootTabKey);
                startDepth = 1;
            }
            else
            {
                updateBarSilent(null);
            }

            for (int i = startDepth; i < location.Stack.Count; i++)
            {
                BmsBarStackEntry entry = location.Stack[i];
                BmsDirectoryBar? match = CurrentBars
                                         .OfType<BmsDirectoryBar>()
                                         .FirstOrDefault(d => d.GetType() == entry.BarType && string.Equals(d.Title, entry.Title, StringComparison.Ordinal));

                if (match == null)
                    break;

                sourceBars.Push(match);
                updateBarSilent(match);
            }

            int restored = findRestoredIndex(location);
            SelectedIndex = restored >= 0
                ? findNearestSelectableIndex(restored)
                : findNearestSelectableIndex(location.SelectedIndex);

            updateBreadcrumb();
            Changed?.Invoke();
        }

        public void ReloadPreservingLocation()
        {
            BmsBarLocation location = CaptureLocation();
            RestoreLocation(location);
        }

        private void jumpToRootTabSilent(string tabKey)
        {
            string normalized = (tabKey ?? string.Empty).Trim().ToLowerInvariant();
            if (normalized == "backbeat" && context.BackbeatContentSource == null)
                normalized = "tables";

            BmsDirectoryBar? target = normalized switch
            {
                "tables" => new BmsRootSectionBar("TABLES", _ => tableProvider.GetTables().Cast<BmsBar>().ToList()),
                "commands" => new BmsRootSectionBar("FILTER", BmsFolderConfigLoader.BuildRootCommandBars),
                "folders" => new BmsRootSectionBar("FOLDER", ctx => ctx.FolderTree.GetRootBars()),
                "backbeat" => new BmsBackbeatLibraryBar(),
                "search" => new BmsRootSectionBar("SEARCH", _ => searchHistory.Take(20).Select(s => (BmsBar)new BmsSearchBar(s.Query)).ToList()),
                _ => null,
            };

            if (target == null)
            {
                ActiveRootTabKey = string.Empty;
                updateBarSilent(null);
                return;
            }

            ActiveRootTabKey = normalized;
            updateBarSilent(target);
        }

        private void updateBarSilent(BmsDirectoryBar? bar)
        {
            if (bar == null)
            {
                directoryStack.Clear();
                sourceBars.Clear();
                ActiveRootTabKey = string.Empty;
                clearPaging();
                CurrentBars = buildRootBars();
            }
            else
            {
                if (directoryStack.Contains(bar))
                {
                    while (directoryStack.Count > 0 && directoryStack.Peek() != bar)
                    {
                        directoryStack.Pop();
                        if (sourceBars.Count > 0)
                            sourceBars.Pop();
                    }
                }
                else
                {
                    directoryStack.Push(bar);
                }

                BmsBarPage? page = bar.GetPage(context, null, WINDOW_SIZE);

                if (page != null)
                {
                    pagedSource = bar;
                    currentPageCursor = null;
                    nextPageCursor = page.NextCursor;
                    previousPageCursors.Clear();
                    PageIndex = 0;
                    CurrentBars = prependRandomBars(page.Bars.ToList());
                }
                else
                {
                    clearPaging();
                    CurrentBars = applyPipeline(bar.GetChildren(context));
                }
            }

            if (pagedSource == null)
                CurrentBars = applyPipeline(CurrentBars);
        }

        private int findRestoredIndex(BmsBarLocation location)
        {
            if (location.SelectedBeatmapId is Guid beatmapId && beatmapId != Guid.Empty)
            {
                for (int i = 0; i < CurrentBars.Count; i++)
                {
                    if (CurrentBars[i] is BmsSongBar song && song.BeatmapId == beatmapId)
                        return i;
                }
            }

            if (!string.IsNullOrEmpty(location.SelectedFolderPath))
            {
                for (int i = 0; i < CurrentBars.Count; i++)
                {
                    if (CurrentBars[i] is BmsSongPackBar pack && string.Equals(pack.FolderPath, location.SelectedFolderPath, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
            }

            if (location.SelectedBarType != null)
                return findBarIndexByTypeAndTitle(location.SelectedBarType, location.SelectedTitle);

            return -1;
        }

        private int findBarIndexByTypeAndTitle(Type type, string title)
        {
            for (int i = 0; i < CurrentBars.Count; i++)
            {
                BmsBar bar = CurrentBars[i];
                if (bar.GetType() == type && string.Equals(bar.Title, title, StringComparison.Ordinal))
                    return i;
            }

            return -1;
        }

        private IReadOnlyList<BmsBar> buildRootBars()
        {
            var bars = new List<BmsBar>();

            var roots = context.FolderTree.GetRootBars();

            if (roots.Count > 0)
            {
                bars.Add(new BmsSectionLabelBar("── 曲库文件夹 ──"));
                bars.AddRange(roots);
            }

            var commands = BmsFolderConfigLoader.BuildRootCommandBars(context);

            if (commands.Count > 0)
            {
                bars.Add(new BmsSectionLabelBar("── 过滤 / 收藏 / 等级 ──"));
                bars.AddRange(commands);
            }

            var tables = tableProvider.GetTables().Cast<BmsBar>().ToList();

            if (tables.Count > 0)
            {
                bars.Add(new BmsSectionLabelBar("── 难度表 ──"));
                bars.AddRange(tables);
            }

            if (context.BackbeatContentSource != null)
            {
                bars.Add(new BmsSectionLabelBar("── Backbeat ──"));
                bars.Add(new BmsBackbeatLibraryBar());
            }

            if (searchHistory.Count > 0)
            {
                bars.Add(new BmsSectionLabelBar("── 搜索历史 ──"));
                foreach (var search in searchHistory.Take(5))
                    bars.Add(new BmsSearchBar(search.Query));
            }

            return bars;
        }

        private IReadOnlyList<BmsBar> applyPipeline(IReadOnlyList<BmsBar> input)
        {
            bool hadSongs = input.Any(b => b is BmsSongBar);
            var bars = input.ToList();

            if (hadSongs)
            {
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    bars = input.Where(shouldShow).ToList();
                    if (bars.Any(b => b is BmsSongBar))
                        break;

                    context.KeyModeFilter.CycleNext();
                }
            }

            if (directoryStack.Count == 0 || directoryStack.Peek().IsSortable)
                bars = context.SortPolicy.Sort(bars).ToList();

            bars = prependRandomBars(bars);
            return bars;
        }

        private bool shouldShow(BmsBar bar)
        {
            if (bar is BmsSectionLabelBar)
                return true;

            if (bar is BmsSongBar song)
                return context.KeyModeFilter.Matches(song.Summary.KeyCount);

            return true;
        }

        private List<BmsBar> prependRandomBars(List<BmsBar> bars)
        {
            bool hasSongs = bars.Any(bar => bar is BmsSongBar);
            var randomBars = new List<BmsBar>();

            if (hasSongs)
            {
                foreach (var def in randomDefinitions)
                    randomBars.Add(new BmsRandomExecutableBar(def.Name, def.Filter));
            }

            randomBars.AddRange(bars);
            return randomBars;
        }

        private void loadPage(BmsBarPageCursor? cursor)
        {
            if (pagedSource?.GetPage(context, cursor, WINDOW_SIZE) is not BmsBarPage page)
                return;

            currentPageCursor = cursor;
            nextPageCursor = page.NextCursor;
            CurrentBars = prependRandomBars(page.Bars.ToList());
            SelectedIndex = findNearestSelectableIndex(0);
            Changed?.Invoke();
        }

        private void clearPaging()
        {
            pagedSource = null;
            currentPageCursor = null;
            nextPageCursor = null;
            PageIndex = 0;
            previousPageCursors.Clear();
        }

        public void SetSelectedIndex(int index)
        {
            if (CurrentBars.Count == 0)
                return;

            SelectedIndex = Math.Clamp(index, 0, CurrentBars.Count - 1);
            Changed?.Invoke();
        }

        private void updateBreadcrumb()
        {
            if (directoryStack.Count == 0)
            {
                Breadcrumb = "ROOT";
                BreadcrumbSegments = Array.Empty<string>();
                return;
            }

            var segments = directoryStack.Reverse().Select(d => d.Title).ToArray();
            BreadcrumbSegments = segments;
            Breadcrumb = string.Join(" > ", segments);
        }

        private sealed class BmsRootSectionBar : BmsDirectoryBar
        {
            private readonly Func<BmsBarContext, IReadOnlyList<BmsBar>> loader;

            public BmsRootSectionBar(string title, Func<BmsBarContext, IReadOnlyList<BmsBar>> loader)
            {
                Title = title;
                this.loader = loader;
            }

            public override string Title { get; }

            public override bool IsSortable => false;

            public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context) => loader(context);
        }
    }
}
