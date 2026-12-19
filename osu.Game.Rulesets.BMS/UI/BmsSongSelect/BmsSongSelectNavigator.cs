// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Collections;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    public enum BmsSongSelectFocusPane
    {
        Source,
        List,
        Difficulty,
    }

    public enum BmsSongSelectSourceKind
    {
        TablesRoot,
        RootCategory,
        Table,
        TableLevel,
        FolderRoot,
        Folder,
        FilterRoot,
        Filter,
        Collection,
        Search,
        Backbeat,
    }

    /// <summary>
    /// Qwilight-style navigation: left source (tables / folders / filters) + center chart list.
    /// Tables are isolated from favorite SQL filters.
    /// </summary>
    public sealed class BmsSongSelectNavigator
    {
        public static readonly IReadOnlyList<int> ListPageSizes = Array.AsReadOnly(new[] { 100, 500, 1000 });

        private readonly BmsBarContext context;
        private readonly IBmsDifficultyTableProvider tableProvider;
        private readonly List<BmsRajaSearchEntry> searchHistory = new List<BmsRajaSearchEntry>();
        private readonly Stack<BmsBarPageCursor?> previousListPages = new Stack<BmsBarPageCursor?>();
        private readonly Stack<NavigatorSnapshot> navigationHistory = new Stack<NavigatorSnapshot>();

        private BmsDirectoryBar? currentDirectory;
        private BmsBarPageCursor? currentListPage;
        private BmsBarPageCursor? nextListPage;
        private string listFilterText = string.Empty;

        public BmsSongSelectFocusPane FocusPane { get; private set; } = BmsSongSelectFocusPane.Source;

        public IReadOnlyList<BmsBar> SourceBars { get; private set; } = Array.Empty<BmsBar>();

        public IReadOnlyList<BmsBar> ListBars { get; private set; } = Array.Empty<BmsBar>();

        public IReadOnlyList<BmsSongBar> DifficultyBars { get; private set; } = Array.Empty<BmsSongBar>();

        /// <summary>
        /// Zero-based page index of <see cref="ListBars"/> when the open source pages its results.
        /// </summary>
        public int ListPageIndex { get; private set; }

        /// <summary>
        /// Number of rows requested per page. Only values in <see cref="ListPageSizes"/> are supported.
        /// </summary>
        public int ListPageSize { get; private set; } = ListPageSizes[0];

        public bool HasNextListPage => nextListPage != null;

        public bool HasPreviousListPage => previousListPages.Count > 0;

        public int SourceIndex { get; private set; }

        public int ListIndex { get; private set; }

        public int DifficultyIndex { get; private set; }

        public string Breadcrumb { get; private set; } = string.Empty;

        public BmsSongSelectSourceKind SourceKind { get; private set; } = BmsSongSelectSourceKind.TablesRoot;

        public BmsRajaRootCategory? ActiveRootCategory { get; private set; }

        public BmsTableBar? ActiveTable { get; private set; }

        public BmsHashBar? ActiveLevel { get; private set; }

        private IReadOnlyList<BmsBar> rawBrowseBars => BrowseUsesSource ? SourceBars : ListBars;

        public IReadOnlyList<BmsBar> BrowseBars
        {
            get
            {
                if (string.IsNullOrWhiteSpace(listFilterText))
                    return rawBrowseBars;

                return rawBrowseBars.Where(bar => barMatchesFilter(bar, listFilterText)).ToArray();
            }
        }

        public bool BrowseUsesSource
            => currentDirectory == null || currentDirectory is BmsRajaRootCategoryBar || SourceKind == BmsSongSelectSourceKind.Table;

        public int BrowseIndex
        {
            get
            {
                IReadOnlyList<BmsBar> raw = rawBrowseBars;
                if (raw.Count == 0)
                    return 0;

                int selectedIndex = BrowseUsesSource ? SourceIndex : ListIndex;
                BmsBar selected = raw[Math.Clamp(selectedIndex, 0, raw.Count - 1)];
                IReadOnlyList<BmsBar> visible = BrowseBars;
                for (int i = 0; i < visible.Count; i++)
                {
                    if (ReferenceEquals(visible[i], selected))
                        return i;
                }

                return 0;
            }
        }

        public bool HasNavigationHistory => navigationHistory.Count > 0;

        public event Action? Changed;

        public BmsSongSelectNavigator(BmsBarContext context, IBmsDifficultyTableProvider tableProvider)
        {
            this.context = context;
            this.tableProvider = tableProvider;
        }

        public void Reset()
        {
            navigationHistory.Clear();
            currentDirectory = null;
            ActiveTable = null;
            ActiveLevel = null;
            listFilterText = string.Empty;
            context.ListFilterText = string.Empty;
            clearListPaging();
            ActiveRootCategory = null;
            FocusPane = BmsSongSelectFocusPane.Source;
            SourceKind = BmsSongSelectSourceKind.TablesRoot;
            rebuildSourceRoot();
            ListBars = Array.Empty<BmsBar>();
            ListIndex = 0;
            DifficultyBars = Array.Empty<BmsSongBar>();
            DifficultyIndex = 0;
            SourceIndex = findNearestSelectable(SourceBars, 0);
            updateBreadcrumb();
            Changed?.Invoke();
        }

        public void SetListFilter(string text)
        {
            listFilterText = text.Trim();
            context.ListFilterText = listFilterText;

            if (ActiveLevel != null || currentDirectory != null)
                refreshList();

            Changed?.Invoke();
        }

        public void AddSearch(string query)
        {
            query = query.Trim();

            if (string.IsNullOrEmpty(query))
                return;

            searchHistory.RemoveAll(s => string.Equals(s.Query, query, StringComparison.OrdinalIgnoreCase));
            searchHistory.Insert(0, new BmsRajaSearchEntry(query, DateTime.UtcNow));

            if (searchHistory.Count > 8)
                searchHistory.RemoveRange(8, searchHistory.Count - 8);

            context.SearchHistory = searchHistory.ToList();

            // A search started from the Backbeat source stays inside Backbeat.
            if (SourceKind == BmsSongSelectSourceKind.Backbeat || GetSelectedSourceBar() is BmsBackbeatLibraryBar)
                openDirectory(new BmsBackbeatLibraryBar(query), BmsSongSelectSourceKind.Backbeat);
            else
                openDirectory(new BmsSearchBar(query), BmsSongSelectSourceKind.Search);
        }

        public void MoveBrowse(int delta)
        {
            IReadOnlyList<BmsBar> bars = BrowseBars;
            if (bars.Count == 0)
                return;

            SelectBrowseIndex((BrowseIndex + delta + bars.Count) % bars.Count);
        }

        public void SelectBrowseIndex(int index)
        {
            IReadOnlyList<BmsBar> visible = BrowseBars;
            if (visible.Count == 0)
                return;

            BmsBar selected = visible[Math.Clamp(index, 0, visible.Count - 1)];
            int rawIndex = indexOf(rawBrowseBars, selected);
            if (rawIndex < 0)
                return;

            if (BrowseUsesSource)
                SelectSourceIndex(rawIndex);
            else
                SelectListIndex(rawIndex);
        }

        public void ActivateBrowse()
        {
            if (BrowseUsesSource)
                ActivateSource();
            else
                ActivateList();
        }

        public void MoveToNextListPage()
        {
            if (currentDirectory == null || nextListPage == null)
                return;

            previousListPages.Push(currentListPage);
            showListPage(currentDirectory, nextListPage);
            FocusPane = BmsSongSelectFocusPane.List;
            Changed?.Invoke();
        }

        public void MoveToPreviousListPage()
        {
            if (currentDirectory == null || previousListPages.Count == 0)
                return;

            showListPage(currentDirectory, previousListPages.Pop());
            FocusPane = BmsSongSelectFocusPane.List;
            Changed?.Invoke();
        }

        public void SetListPageSize(int size)
        {
            if (size == ListPageSize || !ListPageSizes.Contains(size))
                return;

            ListPageSize = size;

            if (currentDirectory != null && !BrowseUsesSource)
                refreshList();

            Changed?.Invoke();
        }

        public void RefreshOpenTableLevel()
        {
            if (currentDirectory is not BmsHashBar)
                return;

            refreshList();
            Changed?.Invoke();
        }

        /// <summary>
        /// Re-opens the Backbeat source that is currently open so it re-reads the store and the projected key counts.
        /// </summary>
        public void RefreshOpenBackbeatSource()
        {
            if (currentDirectory is not BmsBackbeatLibraryBar open)
                return;

            var refreshed = new BmsBackbeatLibraryBar(open.SearchText);
            currentDirectory = refreshed;
            showListPage(refreshed, currentListPage);
            Changed?.Invoke();
        }

        /// <summary>
        /// Refreshes SQL-backed views after the filter database changed without resetting the current navigation state.
        /// </summary>
        public void RefreshAfterFilterSync()
        {
            if (currentDirectory == null)
                return;

            if (currentDirectory is BmsCommandBar or BmsSearchBar or BmsSameFolderBar)
            {
                refreshList();
                Changed?.Invoke();
            }
        }

        public void MoveSource(int delta)
        {
            if (SourceBars.Count == 0)
                return;

            SourceIndex = stepIndex(SourceBars, SourceIndex, delta);
            Changed?.Invoke();
        }

        public void SelectSourceIndex(int index)
        {
            if (SourceBars.Count == 0)
                return;

            SourceIndex = findNearestSelectable(SourceBars, index);
            Changed?.Invoke();
        }

        public void MoveList(int delta)
        {
            if (ListBars.Count == 0)
                return;

            ListIndex = stepIndex(ListBars, ListIndex, delta);
            rebuildDifficulties();
            Changed?.Invoke();
        }

        public void SelectListIndex(int index)
        {
            if (ListBars.Count == 0)
                return;

            ListIndex = findNearestSelectable(ListBars, index);
            rebuildDifficulties();
            Changed?.Invoke();
        }

        public void MoveDifficulty(int delta)
        {
            if (DifficultyBars.Count == 0)
                return;

            DifficultyIndex = stepIndex(DifficultyBars, DifficultyIndex, delta);
            Changed?.Invoke();
        }

        public void SelectDifficultyIndex(int index)
        {
            if (DifficultyBars.Count == 0)
                return;

            DifficultyIndex = Math.Clamp(index, 0, DifficultyBars.Count - 1);
            Changed?.Invoke();
        }

        public void FocusSource() => setFocus(BmsSongSelectFocusPane.Source);

        public void FocusList()
        {
            if (ListBars.Count == 0)
                return;

            setFocus(BmsSongSelectFocusPane.List);
        }

        public void FocusDifficulty()
        {
            if (DifficultyBars.Count == 0)
                return;

            setFocus(BmsSongSelectFocusPane.Difficulty);
        }

        public void ActivateSource()
        {
            var bar = GetSelectedSourceBar();

            if (bar == null || bar is BmsSectionLabelBar)
                return;

            switch (bar)
            {
                case BmsRajaRootCategoryBar category:
                    if (category.Category == BmsRajaRootCategory.Backbeat
                        && context.BackbeatContentSource != null
                        && category.GetChildren(context).OfType<BmsBackbeatLibraryBar>().FirstOrDefault() is BmsBackbeatLibraryBar backbeat)
                    {
                        pushNavigationSnapshot();
                        currentDirectory = backbeat;
                        ActiveTable = null;
                        ActiveLevel = null;
                        ActiveRootCategory = BmsRajaRootCategory.Backbeat;
                        SourceKind = BmsSongSelectSourceKind.Backbeat;
                        refreshListFromDirectory(backbeat);
                        FocusPane = BmsSongSelectFocusPane.List;
                        updateBreadcrumb();
                        Changed?.Invoke();
                    }
                    else
                    {
                        openRootCategory(category);
                    }
                    break;

                case BmsTableBar table:
                    openTable(table);
                    break;

                case BmsHashBar level:
                    openLevel(level);
                    break;

                case BmsDirectoryBar dir:
                    openDirectory(dir, inferSourceKind(dir));
                    break;
            }
        }

        public void ActivateList()
        {
            var bar = GetSelectedListBar();

            if (bar == null || bar is BmsSectionLabelBar or BmsMissingChartBar)
                return;

            if (bar is BmsDirectoryBar dir)
            {
                openDirectory(dir, inferSourceKind(dir));
                return;
            }

            if (bar is BmsSongPackBar && DifficultyBars.Count > 1)
                FocusDifficulty();

            // Song / pack bars are played by the screen from the selected difficulty.
        }

        public bool CanNavigateBack => navigationHistory.Count > 0;

        public bool TryGoBack()
        {
            if (FocusPane == BmsSongSelectFocusPane.Difficulty)
            {
                FocusList();
                return true;
            }

            if (!navigationHistory.TryPop(out NavigatorSnapshot? previous))
                return false;

            restore(previous);
            Changed?.Invoke();
            return true;
        }

        public void GoBack() => TryGoBack();

        /// <summary>
        /// Jumps to a root category from anywhere in the navigation stack.
        /// </summary>
        public void OpenRootCategory(BmsRajaRootCategory category)
        {
            Reset();

            int index = -1;
            for (int i = 0; i < SourceBars.Count; i++)
            {
                if (SourceBars[i] is BmsRajaRootCategoryBar root && root.Category == category)
                {
                    index = i;
                    break;
                }
            }

            if (index < 0)
                return;

            SelectSourceIndex(index);
            ActivateSource();
        }

        public BmsBar? GetSelectedSourceBar()
            => SourceBars.Count == 0 ? null : SourceBars[Math.Clamp(SourceIndex, 0, SourceBars.Count - 1)];

        public BmsBar? GetSelectedListBar()
            => ListBars.Count == 0 ? null : ListBars[Math.Clamp(ListIndex, 0, ListBars.Count - 1)];

        public BmsSongBar? GetSelectedSong()
        {
            if (DifficultyBars.Count > 0)
                return DifficultyBars[Math.Clamp(DifficultyIndex, 0, DifficultyBars.Count - 1)];

            if (GetSelectedListBar() is BmsSongBar song)
                return song;

            return null;
        }

        public BmsSongBar? GetSelectedDifficulty()
            => DifficultyBars.Count == 0 ? null : DifficultyBars[Math.Clamp(DifficultyIndex, 0, DifficultyBars.Count - 1)];

        public BmsMissingChartBar? GetSelectedMissingChart()
        {
            if (GetSelectedListBar() is BmsMissingChartBar missing)
                return missing;

            return null;
        }

        public BmsBar? GetDetailBar()
        {
            if (FocusPane is BmsSongSelectFocusPane.List or BmsSongSelectFocusPane.Difficulty)
                return GetSelectedListBar() ?? GetSelectedSourceBar();

            return GetSelectedSourceBar() ?? GetSelectedListBar();
        }

        private void openRootCategory(BmsRajaRootCategoryBar category)
        {
            pushNavigationSnapshot();
            currentDirectory = category;
            ActiveTable = null;
            ActiveLevel = null;
            ActiveRootCategory = category.Category;
            SourceKind = BmsSongSelectSourceKind.RootCategory;
            SourceBars = category.GetChildren(context).ToList();
            SourceIndex = findNearestSelectable(SourceBars, 0);
            ListBars = Array.Empty<BmsBar>();
            ListIndex = 0;
            clearListPaging();
            DifficultyBars = Array.Empty<BmsSongBar>();
            DifficultyIndex = 0;
            FocusPane = BmsSongSelectFocusPane.Source;
            updateBreadcrumb();
            Changed?.Invoke();
        }

        private void pushNavigationSnapshot()
        {
            navigationHistory.Push(new NavigatorSnapshot(
                currentDirectory,
                currentListPage,
                nextListPage,
                previousListPages.ToArray(),
                listFilterText,
                SourceBars,
                ListBars,
                DifficultyBars,
                FocusPane,
                SourceIndex,
                ListIndex,
                DifficultyIndex,
                ListPageIndex,
                Breadcrumb,
                SourceKind,
                ActiveRootCategory,
                ActiveTable,
                ActiveLevel));
        }

        private void restore(NavigatorSnapshot state)
        {
            currentDirectory = state.CurrentDirectory;
            currentListPage = state.CurrentListPage;
            nextListPage = state.NextListPage;
            previousListPages.Clear();
            foreach (BmsBarPageCursor? cursor in state.PreviousListPages.Reverse())
                previousListPages.Push(cursor);
            listFilterText = state.ListFilterText;
            context.ListFilterText = listFilterText;
            SourceBars = state.SourceBars;
            ListBars = state.ListBars;
            DifficultyBars = state.DifficultyBars;
            FocusPane = state.FocusPane;
            SourceIndex = state.SourceIndex;
            ListIndex = state.ListIndex;
            DifficultyIndex = state.DifficultyIndex;
            ListPageIndex = state.ListPageIndex;
            Breadcrumb = state.Breadcrumb;
            SourceKind = state.SourceKind;
            ActiveRootCategory = state.ActiveRootCategory;
            ActiveTable = state.ActiveTable;
            ActiveLevel = state.ActiveLevel;
        }

        private sealed record NavigatorSnapshot(
            BmsDirectoryBar? CurrentDirectory,
            BmsBarPageCursor? CurrentListPage,
            BmsBarPageCursor? NextListPage,
            BmsBarPageCursor?[] PreviousListPages,
            string ListFilterText,
            IReadOnlyList<BmsBar> SourceBars,
            IReadOnlyList<BmsBar> ListBars,
            IReadOnlyList<BmsSongBar> DifficultyBars,
            BmsSongSelectFocusPane FocusPane,
            int SourceIndex,
            int ListIndex,
            int DifficultyIndex,
            int ListPageIndex,
            string Breadcrumb,
            BmsSongSelectSourceKind SourceKind,
            BmsRajaRootCategory? ActiveRootCategory,
            BmsTableBar? ActiveTable,
            BmsHashBar? ActiveLevel);

        private void openTable(BmsTableBar table)
        {
            pushNavigationSnapshot();
            ActiveTable = table;
            ActiveLevel = null;
            currentDirectory = table;
            SourceKind = BmsSongSelectSourceKind.Table;
            SourceBars = table.GetChildren(context).ToList();
            SourceIndex = findNearestSelectable(SourceBars, 0);
            ListBars = Array.Empty<BmsBar>();
            ListIndex = 0;
            clearListPaging();
            DifficultyBars = Array.Empty<BmsSongBar>();
            DifficultyIndex = 0;
            FocusPane = BmsSongSelectFocusPane.Source;
            updateBreadcrumb();
            Changed?.Invoke();
        }

        private void openLevel(BmsHashBar level)
        {
            pushNavigationSnapshot();
            ActiveLevel = level;
            ActiveTable ??= new BmsTableBar(level.Table);
            currentDirectory = level;
            SourceKind = BmsSongSelectSourceKind.TableLevel;
            refreshList();
            FocusPane = BmsSongSelectFocusPane.List;
            updateBreadcrumb();
            Changed?.Invoke();
        }

        private void openDirectory(BmsDirectoryBar dir, BmsSongSelectSourceKind kind, bool pushHistory = true)
        {
            if (pushHistory)
                pushNavigationSnapshot();

            ActiveTable = null;
            ActiveLevel = null;
            currentDirectory = dir;
            SourceKind = kind;

            // Keep root sources for folders/filters on the left; push children into list.
            if (kind is BmsSongSelectSourceKind.Folder or BmsSongSelectSourceKind.Filter or BmsSongSelectSourceKind.Search or BmsSongSelectSourceKind.Backbeat or BmsSongSelectSourceKind.Collection)
            {
                rebuildSourceRoot();
                selectRootCategory(kind);
                refreshListFromDirectory(dir);
                FocusPane = BmsSongSelectFocusPane.List;
            }
            else
            {
                SourceBars = dir.GetChildren(context).ToList();
                SourceIndex = findNearestSelectable(SourceBars, 0);
                refreshListFromDirectory(dir);
                FocusPane = ListBars.Any(b => b is BmsSongBar or BmsMissingChartBar or BmsSongPackBar)
                    ? BmsSongSelectFocusPane.List
                    : BmsSongSelectFocusPane.Source;
            }

            updateBreadcrumb();
            Changed?.Invoke();
        }

        private void refreshList()
        {
            if (ActiveLevel != null)
            {
                refreshListFromDirectory(ActiveLevel);
                return;
            }

            if (currentDirectory != null)
                refreshListFromDirectory(currentDirectory);
        }

        private void refreshListFromDirectory(BmsDirectoryBar dir)
        {
            clearListPaging();
            showListPage(dir, null);
        }

        private void showListPage(BmsDirectoryBar dir, BmsBarPageCursor? cursor)
        {
            // Sources that page serve every window through GetPage; the rest expose a single window via GetChildren.
            BmsBarPage? page = dir.GetPage(context, cursor, ListPageSize);
            IReadOnlyList<BmsBar> children = page?.Bars ?? dir.GetChildren(context);
            IEnumerable<BmsBar> filtered = children;

            if (!string.IsNullOrEmpty(listFilterText)
                && (ActiveLevel != null || SourceKind == BmsSongSelectSourceKind.TableLevel))
            {
                filtered = children.Where(bar => barMatchesFilter(bar, listFilterText));
            }
            else if (!string.IsNullOrEmpty(listFilterText)
                     && SourceKind is BmsSongSelectSourceKind.Folder or BmsSongSelectSourceKind.Filter or BmsSongSelectSourceKind.Search)
            {
                filtered = children.Where(bar => barMatchesFilter(bar, listFilterText));
            }

            var list = filtered.Where(b => b is BmsSongBar or BmsMissingChartBar or BmsDirectoryBar or BmsSongPackBar).ToList();

            if (dir.IsSortable)
                list = context.SortPolicy.Sort(list).ToList();

            ListBars = list;
            ListIndex = findNearestSelectable(ListBars, cursor == null ? ListIndex : 0);
            currentListPage = cursor;
            nextListPage = page?.NextCursor;
            ListPageIndex = previousListPages.Count;
            rebuildDifficulties();
        }

        private void clearListPaging()
        {
            previousListPages.Clear();
            currentListPage = null;
            nextListPage = null;
            ListPageIndex = 0;
        }

        private void rebuildSourceRoot()
        {
            IReadOnlyList<BmsBar> libraryBars = context.FolderTree.GetRootBars();
            if (libraryBars.Count == 0)
                libraryBars = new BmsBar[] { new BmsPlaceholderHintBar(BmsStrings.RAJA_LIBRARY_PATHS_EMPTY.ToString()) };

            BmsBackbeatLibraryBar backbeatBar = new BmsBackbeatLibraryBar();
            backbeatBar.GetPage(context, null, 1);
            IReadOnlyList<BmsBar> backbeatBars = context.BackbeatContentSource == null
                ? new BmsBar[] { new BmsPlaceholderHintBar(BmsStrings.RAJA_BACKBEAT_DISABLED.ToString()) }
                : new BmsBar[] { backbeatBar };
            IReadOnlyList<BmsTableBar> tableBars = tableProvider.GetTables();
            IReadOnlyList<BmsBar> tables = tableBars.Count == 0
                ? new BmsBar[] { new BmsPlaceholderHintBar(BmsStrings.RAJA_TABLES_EMPTY.ToString()) }
                : tableBars.Cast<BmsBar>().ToArray();

            IReadOnlyList<BmsBar> collections = getCollections(true, out int collectionCount);

            SourceBars = new BmsBar[]
            {
                new BmsRajaRootCategoryBar(BmsRajaRootCategory.Library, BmsStrings.RAJA_ROOT_LIBRARY.ToString(), BmsStrings.RAJA_LOCAL_SONGS(context.BeatmapManager.SongCount).ToString(), libraryBars),
                new BmsRajaRootCategoryBar(BmsRajaRootCategory.Backbeat, BmsStrings.RAJA_ROOT_BACKBEAT.ToString(), context.BackbeatContentSource == null ? BmsStrings.RAJA_NOT_ENABLED.ToString() : BmsStrings.RAJA_CHART_COUNT(backbeatBar.TotalMatchedBundleCount).ToString(), backbeatBars),
                new BmsRajaRootCategoryBar(BmsRajaRootCategory.Tables, BmsStrings.RAJA_ROOT_TABLES.ToString(), BmsStrings.RAJA_TABLE_COUNT(tableBars.Count).ToString(), tables),
                new BmsRajaRootCategoryBar(BmsRajaRootCategory.Collections, BmsStrings.RAJA_ROOT_COLLECTIONS.ToString(), BmsStrings.RAJA_COLLECTION_COUNT(collectionCount).ToString(), collections),
            };
            SourceIndex = Math.Clamp(SourceIndex, 0, SourceBars.Count - 1);
        }

        private IReadOnlyList<BmsBar> getCollections(bool padEmpty, out int count)
        {
            if (context.Realm == null)
            {
                count = 0;
                return padEmpty ? new BmsBar[] { new BmsPlaceholderHintBar(BmsStrings.RAJA_COLLECTIONS_EMPTY.ToString()) } : Array.Empty<BmsBar>();
            }

            BmsBar[] collections = context.Realm.Run(r => r.All<BeatmapCollection>().ToArray()
                .Select(collection => (BmsBar)new BmsCollectionBar(collection.Name, collection.BeatmapMD5Hashes.ToArray()))
                .OrderBy(bar => bar.Title, StringComparer.OrdinalIgnoreCase)
                .ToArray());
            count = collections.Length;

            if (count == 0 && padEmpty)
                return new BmsBar[] { new BmsPlaceholderHintBar(BmsStrings.RAJA_COLLECTIONS_EMPTY.ToString()) };

            return collections;
        }

        private void selectRootCategory(BmsSongSelectSourceKind kind)
        {
            BmsRajaRootCategory target = kind switch
            {
                BmsSongSelectSourceKind.Backbeat => BmsRajaRootCategory.Backbeat,
                BmsSongSelectSourceKind.Filter or BmsSongSelectSourceKind.Collection => BmsRajaRootCategory.Collections,
                _ => BmsRajaRootCategory.Library,
            };

            int index = SourceBars.ToList().FindIndex(bar => bar is BmsRajaRootCategoryBar category && category.Category == target);
            SourceIndex = index >= 0 ? index : 0;
        }

        private void setFocus(BmsSongSelectFocusPane pane)
        {
            FocusPane = pane;
            Changed?.Invoke();
        }

        private void updateBreadcrumb()
        {
            if (ActiveLevel != null && ActiveTable != null)
            {
                Breadcrumb = $"{ActiveTable.Title} / {ActiveLevel.Title}";
                return;
            }

            if (ActiveTable != null)
            {
                Breadcrumb = ActiveTable.Title;
                return;
            }

            if (currentDirectory != null)
            {
                Breadcrumb = currentDirectory.Title;
                return;
            }

            Breadcrumb = "BMS";
        }

        private static BmsSongSelectSourceKind inferSourceKind(BmsDirectoryBar dir) => dir switch
        {
            BmsTableBar => BmsSongSelectSourceKind.Table,
            BmsHashBar => BmsSongSelectSourceKind.TableLevel,
            BmsSearchBar => BmsSongSelectSourceKind.Search,
            BmsBackbeatLibraryBar => BmsSongSelectSourceKind.Backbeat,
            BmsCollectionBar => BmsSongSelectSourceKind.Collection,
            BmsFolderBar => BmsSongSelectSourceKind.Folder,
            _ => BmsSongSelectSourceKind.Filter,
        };

        private static bool barMatchesFilter(BmsBar bar, string filter)
        {
            return bar.Title.Contains(filter, StringComparison.OrdinalIgnoreCase)
                   || bar.Subtitle.Contains(filter, StringComparison.OrdinalIgnoreCase)
                   || (bar is BmsSongBar song
                       && (song.Summary.Artist.Contains(filter, StringComparison.OrdinalIgnoreCase)
                           || song.Summary.FileName.Contains(filter, StringComparison.OrdinalIgnoreCase)))
                   || (bar is BmsMissingChartBar missing
                       && (missing.Entry.Artist.Contains(filter, StringComparison.OrdinalIgnoreCase)
                           || missing.Entry.PreferredHash.Contains(filter, StringComparison.OrdinalIgnoreCase)))
                   || (bar is BmsSongPackBar pack
                       && (pack.FolderPath.Contains(filter, StringComparison.OrdinalIgnoreCase)
                           || pack.Difficulties.Any(d =>
                               d.Title.Contains(filter, StringComparison.OrdinalIgnoreCase)
                               || d.Artist.Contains(filter, StringComparison.OrdinalIgnoreCase)
                               || d.FileName.Contains(filter, StringComparison.OrdinalIgnoreCase))));
        }

        private void rebuildDifficulties()
        {
            Guid? previousId = DifficultyBars.Count > 0
                ? DifficultyBars[Math.Clamp(DifficultyIndex, 0, DifficultyBars.Count - 1)].BeatmapId
                : null;

            IReadOnlyList<BmsSongBar> diffs = GetSelectedListBar() switch
            {
                BmsSongPackBar pack => pack.Difficulties.Select(summary => new BmsSongBar(summary)).ToList(),
                BmsSongBar song => loadSiblingDifficulties(song),
                _ => Array.Empty<BmsSongBar>(),
            };

            DifficultyBars = diffs;

            int kept = previousId == null ? -1 : diffs.ToList().FindIndex(d => d.BeatmapId == previousId);
            DifficultyIndex = kept >= 0 ? kept : 0;
        }

        private IReadOnlyList<BmsSongBar> loadSiblingDifficulties(BmsSongBar song)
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

            var bars = page.Items.Select(summary => new BmsSongBar(summary)).ToList();

            if (bars.All(bar => bar.BeatmapId != song.BeatmapId))
                bars.Insert(0, song);

            return bars;
        }

        private static int indexOf(IReadOnlyList<BmsBar> bars, BmsBar item)
        {
            for (int i = 0; i < bars.Count; i++)
            {
                if (ReferenceEquals(bars[i], item))
                    return i;
            }

            return -1;
        }

        private static int stepIndex(IReadOnlyList<BmsBar> bars, int start, int delta)
        {
            if (bars.Count == 0)
                return 0;

            int index = start;

            for (int step = 0; step < bars.Count; step++)
            {
                index = (index + delta + bars.Count) % bars.Count;

                if (bars[index] is not BmsSectionLabelBar)
                    break;
            }

            return index;
        }

        private static int findNearestSelectable(IReadOnlyList<BmsBar> bars, int start)
        {
            if (bars.Count == 0)
                return 0;

            start = Math.Clamp(start, 0, bars.Count - 1);

            if (bars[start] is not BmsSectionLabelBar)
                return start;

            for (int i = start + 1; i < bars.Count; i++)
            {
                if (bars[i] is not BmsSectionLabelBar)
                    return i;
            }

            for (int i = start - 1; i >= 0; i--)
            {
                if (bars[i] is not BmsSectionLabelBar)
                    return i;
            }

            return 0;
        }
    }

    internal sealed class BmsPlaceholderHintBar : BmsBar
    {
        public BmsPlaceholderHintBar(string title) => Title = title;

        public override string Title { get; }
    }
}
