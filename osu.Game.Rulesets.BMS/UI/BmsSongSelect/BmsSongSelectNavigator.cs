// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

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
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SOURCE_TABLES_ROOT))]
        TablesRoot,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SOURCE_TABLE))]
        Table,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SOURCE_TABLE_LEVEL))]
        TableLevel,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SOURCE_FOLDER_ROOT))]
        FolderRoot,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SOURCE_FOLDER))]
        Folder,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SOURCE_FILTER_ROOT))]
        FilterRoot,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SOURCE_FILTER))]
        Filter,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SOURCE_SEARCH))]
        Search,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SOURCE_BACKBEAT))]
        Backbeat,
    }

    /// <summary>
    /// BMS library navigation across tables, folders, filters, and chart lists.
    /// Tables are isolated from favorite SQL filters.
    /// </summary>
    public sealed class BmsSongSelectNavigator
    {
        private const int list_page_size = 150;

        private readonly BmsBarContext context;
        private readonly IBmsDifficultyTableProvider tableProvider;
        private readonly List<BmsSearchEntry> searchHistory = new List<BmsSearchEntry>();
        private readonly Stack<BmsBarPageCursor?> previousListPages = new Stack<BmsBarPageCursor?>();
        private readonly Stack<BmsDirectoryBar> directoryHistory = new Stack<BmsDirectoryBar>();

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

        public bool HasNextListPage => nextListPage != null;

        public bool HasPreviousListPage => previousListPages.Count > 0;

        public int SourceIndex { get; private set; }

        public int ListIndex { get; private set; }

        public int DifficultyIndex { get; private set; }

        public string Breadcrumb { get; private set; } = string.Empty;

        public BmsSongSelectSourceKind SourceKind { get; private set; } = BmsSongSelectSourceKind.TablesRoot;

        public BmsTableBar? ActiveTable { get; private set; }

        public BmsHashBar? ActiveLevel { get; private set; }

        public event Action? Changed;

        public event Action<BmsLibrarySource>? SwitchLibrarySourceRequested;

        public BmsSongSelectNavigator(BmsBarContext context, IBmsDifficultyTableProvider tableProvider)
        {
            this.context = context;
            this.tableProvider = tableProvider;
        }

        public void Reset()
        {
            directoryHistory.Clear();
            currentDirectory = null;
            ActiveTable = null;
            ActiveLevel = null;
            listFilterText = string.Empty;
            context.ListFilterText = string.Empty;
            clearListPaging();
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

        /// <summary>The open group, selection and focus of this navigator, so a rebuilt navigator can return to the same place.</summary>
        internal sealed class Location
        {
            internal BmsDirectoryBar? Directory;
            internal BmsTableBar? Table;
            internal BmsHashBar? Level;
            internal BmsSongSelectSourceKind Kind;
            internal BmsSongSelectFocusPane Focus;
            internal int SourceIndex;
            internal int ListIndex;
            internal BmsBar? SelectedListBar;
            internal Guid? SelectedSongId;
            internal string ListFilter = string.Empty;
        }

        internal Location CaptureLocation() => new Location
        {
            Directory = currentDirectory,
            Table = ActiveTable,
            Level = ActiveLevel,
            Kind = SourceKind,
            Focus = FocusPane,
            SourceIndex = SourceIndex,
            ListIndex = ListIndex,
            SelectedListBar = GetSelectedListBar(),
            SelectedSongId = GetSelectedSong()?.BeatmapId,
            ListFilter = listFilterText,
        };

        /// <summary>
        /// Opens the group stored in <paramref name="location"/> on this (fresh) navigator and restores its selection.
        /// </summary>
        internal void RestoreLocation(Location location)
        {
            Reset();

            if (location.Directory == null && location.Table == null && location.Level == null)
            {
                SourceIndex = findNearestSelectable(SourceBars, location.SourceIndex);
                FocusPane = BmsSongSelectFocusPane.Source;
                updateBreadcrumb();
                Changed?.Invoke();
                return;
            }

            if (location.Table != null && location.Level == null)
                openTable(findTable(location.Table) ?? location.Table);
            else if (location.Level != null)
            {
                ActiveTable = location.Table == null ? null : findTable(location.Table) ?? location.Table;
                openLevel(findLevel(location.Level) ?? location.Level);
            }
            else if (location.Directory != null)
                openDirectory(location.Directory, location.Kind);

            restoreSelection(location);
        }

        private void restoreSelection(Location location)
        {
            listFilterText = location.ListFilter;
            context.ListFilterText = location.ListFilter;

            if (location.ListFilter.Length > 0 && (ActiveLevel != null || currentDirectory != null))
                refreshList();

            SourceIndex = findNearestSelectable(SourceBars, location.SourceIndex);

            if (ListBars.Count > 0)
            {
                int restored = findListBar(location.SelectedListBar);
                ListIndex = restored >= 0 ? restored : findNearestSelectable(ListBars, location.ListIndex);
                rebuildDifficulties();
            }

            if (location.SelectedSongId is Guid songId)
            {
                int difficulty = DifficultyBars.ToList().FindIndex(d => d.BeatmapId == songId);
                if (difficulty >= 0)
                    DifficultyIndex = difficulty;
            }

            var focus = location.Focus;

            if (focus == BmsSongSelectFocusPane.List && ListBars.Count == 0)
                focus = BmsSongSelectFocusPane.Source;
            if (focus == BmsSongSelectFocusPane.Difficulty && DifficultyBars.Count == 0)
                focus = ListBars.Count > 0 ? BmsSongSelectFocusPane.List : BmsSongSelectFocusPane.Source;

            FocusPane = focus;
            updateBreadcrumb();
            Changed?.Invoke();
        }

        /// <summary>Returns the dedicated screen to the difficulty-table source list.</summary>
        public void ShowTablesRoot()
        {
            directoryHistory.Clear();
            currentDirectory = null;
            ActiveTable = null;
            ActiveLevel = null;
            clearListPaging();
            SourceKind = BmsSongSelectSourceKind.TablesRoot;
            rebuildSourceRoot();
            ListBars = Array.Empty<BmsBar>();
            ListIndex = 0;
            DifficultyBars = Array.Empty<BmsSongBar>();
            DifficultyIndex = 0;
            FocusPane = BmsSongSelectFocusPane.Source;
            SourceIndex = findNearestSelectable(SourceBars, 0);
            updateBreadcrumb();
            Changed?.Invoke();
        }

        /// <summary>
        /// Rebuilds the current source, folder or table level in place after a sort, key-mode or library change.
        /// Unlike <see cref="Reset"/>, the open group, the selection and the focus pane are kept, so the list does not
        /// jump back to the top level.
        /// </summary>
        public void ReloadPreservingLocation()
        {
            var focus = FocusPane;
            int sourceIndex = SourceIndex;
            int listIndex = ListIndex;
            BmsBar? selectedListBar = GetSelectedListBar();
            Guid? selectedSongId = GetSelectedSong()?.BeatmapId;
            string savedFilter = listFilterText;

            if (currentDirectory == null && ActiveTable == null && ActiveLevel == null)
            {
                rebuildSourceRoot();
                SourceIndex = findNearestSelectable(SourceBars, sourceIndex);
                updateBreadcrumb();
                Changed?.Invoke();
                return;
            }

            if (ActiveTable != null && ActiveLevel == null)
            {
                BmsTableBar table = findTable(ActiveTable) ?? ActiveTable;
                openTable(table);
            }
            else if (ActiveLevel != null)
            {
                ActiveTable = ActiveTable == null ? null : findTable(ActiveTable) ?? ActiveTable;
                BmsHashBar level = findLevel(ActiveLevel) ?? ActiveLevel;
                openLevel(level);
            }
            else if (currentDirectory != null)
            {
                openDirectory(currentDirectory, SourceKind);
            }

            listFilterText = savedFilter;
            context.ListFilterText = savedFilter;

            if (ActiveLevel != null || currentDirectory != null)
                refreshList();

            SourceIndex = findNearestSelectable(SourceBars, sourceIndex);

            if (ListBars.Count > 0)
            {
                int restored = findListBar(selectedListBar);
                ListIndex = restored >= 0 ? restored : findNearestSelectable(ListBars, listIndex);
                rebuildDifficulties();
            }

            if (selectedSongId is Guid songId)
            {
                int difficulty = DifficultyBars.ToList().FindIndex(d => d.BeatmapId == songId);
                if (difficulty >= 0)
                    DifficultyIndex = difficulty;
            }

            if (focus == BmsSongSelectFocusPane.List && ListBars.Count == 0)
                focus = BmsSongSelectFocusPane.Source;
            if (focus == BmsSongSelectFocusPane.Difficulty && DifficultyBars.Count == 0)
                focus = ListBars.Count > 0 ? BmsSongSelectFocusPane.List : BmsSongSelectFocusPane.Source;

            FocusPane = focus;
            updateBreadcrumb();
            Changed?.Invoke();
        }

        /// <summary>Selects a difficulty of the selected song by beatmap id. Returns false when it is not one of them.</summary>
        public bool SelectDifficulty(Guid beatmapId)
        {
            int index = DifficultyBars.ToList().FindIndex(d => d.BeatmapId == beatmapId);

            if (index < 0)
                return false;

            DifficultyIndex = index;
            Changed?.Invoke();
            return true;
        }

        private BmsTableBar? findTable(BmsTableBar table)
            => tableProvider.GetTables().FirstOrDefault(t => t.Title == table.Title && t.Subtitle == table.Subtitle);

        private BmsHashBar? findLevel(BmsHashBar level)
        {
            BmsTableBar? table = ActiveTable == null ? null : findTable(ActiveTable);

            return table?.GetChildren(context).OfType<BmsHashBar>().FirstOrDefault(l => l.Title == level.Title);
        }

        private int findListBar(BmsBar? previous)
        {
            if (previous == null)
                return -1;

            for (int i = 0; i < ListBars.Count; i++)
            {
                BmsBar bar = ListBars[i];

                if (previous is BmsSongBar previousSong && bar is BmsSongBar song && song.BeatmapId == previousSong.BeatmapId)
                    return i;

                if (previous is BmsSongPackBar previousPack && bar is BmsSongPackBar pack && pack.FolderPath == previousPack.FolderPath)
                    return i;

                if (bar.GetType() == previous.GetType() && bar.Title == previous.Title && previous is not BmsSongBar and not BmsSongPackBar)
                    return i;
            }

            return -1;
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
            searchHistory.Insert(0, new BmsSearchEntry(query, DateTime.UtcNow));

            if (searchHistory.Count > 8)
                searchHistory.RemoveRange(8, searchHistory.Count - 8);

            context.SearchHistory = searchHistory.ToList();

            openDirectory(new BmsSearchBar(query), BmsSongSelectSourceKind.Search);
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
            if (context.LibrarySourceKind != BmsLibrarySource.Backbeat)
                return;

            if (currentDirectory is BmsBackbeatLibraryBar open)
            {
                openDirectory(new BmsBackbeatLibraryBar(open.SearchText), BmsSongSelectSourceKind.Backbeat);
                return;
            }

            if (currentDirectory is BmsSearchBar search)
                openDirectory(new BmsSearchBar(search.Query), BmsSongSelectSourceKind.Search);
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
                case BmsTableBar table:
                    openTable(table);
                    break;

                case BmsHashBar level:
                    openLevel(level);
                    break;

                case BmsSwitchLibrarySourceBar switchSource:
                    SwitchLibrarySourceRequested?.Invoke(switchSource.TargetSource);
                    break;

                case BmsDirectoryBar dir:
                    directoryHistory.Clear();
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
                if (currentDirectory != null)
                    directoryHistory.Push(currentDirectory);

                openDirectory(dir, inferSourceKind(dir));
                return;
            }

            if (bar is BmsSongPackBar && DifficultyBars.Count > 1)
                FocusDifficulty();

            // Song / pack bars are played by the screen from the selected difficulty.
        }

        public bool CanNavigateBack =>
            FocusPane is BmsSongSelectFocusPane.List or BmsSongSelectFocusPane.Difficulty
            || ActiveLevel != null
            || ActiveTable != null
            || currentDirectory != null;

        public bool TryGoBack()
        {
            if (!CanNavigateBack)
                return false;

            GoBack();
            return true;
        }

        public void GoBack()
        {
            if (FocusPane == BmsSongSelectFocusPane.Difficulty)
            {
                FocusList();
                return;
            }

            if (FocusPane == BmsSongSelectFocusPane.List)
            {
                if (directoryHistory.Count > 0)
                {
                    BmsDirectoryBar? child = currentDirectory;
                    BmsDirectoryBar parent = directoryHistory.Pop();
                    openDirectory(parent, inferSourceKind(parent));

                    if (child != null)
                    {
                        int childIndex = findListBar(child);
                        if (childIndex >= 0)
                            SelectListIndex(childIndex);
                    }

                    return;
                }

                FocusSource();
                return;
            }

            if (ActiveLevel != null && ActiveTable != null)
            {
                openTable(ActiveTable);
                return;
            }

            if (ActiveTable != null || currentDirectory != null)
            {
                Reset();
            }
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

        private void openTable(BmsTableBar table)
        {
            directoryHistory.Clear();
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
            ActiveLevel = level;
            ActiveTable ??= new BmsTableBar(level.Table);
            currentDirectory = level;
            SourceKind = BmsSongSelectSourceKind.TableLevel;
            refreshList();
            FocusPane = BmsSongSelectFocusPane.List;
            updateBreadcrumb();
            Changed?.Invoke();
        }

        private void openDirectory(BmsDirectoryBar dir, BmsSongSelectSourceKind kind)
        {
            ActiveTable = null;
            ActiveLevel = null;
            currentDirectory = dir;
            SourceKind = kind;

            // Keep root sources for folders/filters on the left; push children into list.
            if (kind is BmsSongSelectSourceKind.Folder or BmsSongSelectSourceKind.Filter or BmsSongSelectSourceKind.Search or BmsSongSelectSourceKind.Backbeat)
            {
                rebuildSourceRoot();
                selectSourceMatching(dir);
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
            BmsBarPage? page = dir.GetPage(context, cursor, list_page_size);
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

            if (context.IsClassificationFilterActive)
                filtered = filtered.Where(bar => context.MultiFilter.MatchesBar(bar, context));

            var list = filtered.Where(b => b is BmsSongBar or BmsMissingChartBar or BmsDirectoryBar or BmsSongPackBar).ToList();

            if (dir.IsSortable)
                list = context.SortPolicy.Sort(list, context).ToList();

            if (context.GroupMode != BmsGroupMode.None)
                list = BmsBarGrouper.Group(list, context.GroupMode, context).ToList();

            ListBars = list;
            ListIndex = findNearestSelectable(ListBars, cursor == null ? ListIndex : 0);
            currentListPage = cursor;
            nextListPage = page?.NextCursor;
            ListPageIndex = previousListPages.Count;
            rebuildDifficulties();
        }

        /// <summary>Re-applies active multi-dimensional filters, sorting, and grouping to the current list.</summary>
        public void RefreshFilters()
        {
            listFilterText = context.ListFilterText.Trim();
            refreshList();
            updateBreadcrumb();
            Changed?.Invoke();
        }

        /// <summary>Computes ownership and clear-lamp progress for the currently open difficulty table or tier.</summary>
        public BmsTableProgressSummary? GetActiveTableProgress()
        {
            if (ActiveLevel != null)
                return BmsTableProgressSummary.ComputeForLevel(ActiveLevel.Level, context);

            if (ActiveTable != null)
                return BmsTableProgressSummary.ComputeForTable(ActiveTable.Table, context);

            return null;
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
            var bars = new List<BmsBar>
            {
                new BmsSectionLabelBar("── 难度表 ──"),
            };

            var tables = tableProvider.GetTables();

            if (tables.Count == 0)
                bars.Add(new BmsPlaceholderHintBar("将 .bmt/.json 放入 EzBMS/tables，或使用「添加表 URL」"));
            else
                bars.AddRange(tables);

            bars.AddRange(context.ActiveSource.BuildRootSourceBars(context));

            if (searchHistory.Count > 0)
            {
                bars.Add(new BmsSectionLabelBar("── 搜索历史 ──"));

                foreach (var search in searchHistory.OrderByDescending(s => s.AddedAt).Take(5))
                    bars.Add(new BmsSearchBar(search.Query));
            }

            SourceBars = bars;
            SourceIndex = findNearestSelectable(SourceBars, SourceIndex);
        }

        private void selectSourceMatching(BmsDirectoryBar dir)
        {
            for (int i = 0; i < SourceBars.Count; i++)
            {
                if (ReferenceEquals(SourceBars[i], dir) || SourceBars[i].Title == dir.Title)
                {
                    SourceIndex = i;
                    return;
                }
            }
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
            BmsFolderBar => BmsSongSelectSourceKind.Folder,
            _ => BmsSongSelectSourceKind.Filter,
        };

        private bool matchesMetricFilter(BmsBar bar)
            => MatchesMetricFilter(bar, path => context.Analytics.TryGet(path, out var record) ? (record.SunnySR, record.Pp) : null, context.MetricFilter);

        internal static bool MatchesMetricFilter(BmsBar bar, Func<string, (double? Star, double? Pp)?> lookup, EzChartMetricFilter filter)
        {
            if (!filter.IsActive)
                return true;

            switch (bar)
            {
                case BmsSongBar song:
                {
                    string pathKey = !string.IsNullOrEmpty(song.PathKey) ? song.PathKey : song.Summary.ChartPath;
                    return matchesMetricForPath(pathKey, lookup, filter);
                }

                case BmsSongPackBar pack:
                    return pack.Difficulties.Any(d => matchesMetricForPath(!string.IsNullOrEmpty(d.PathKey) ? d.PathKey : d.ChartPath, lookup, filter));

                default:
                    return true;
            }
        }

        private static bool matchesMetricForPath(string pathKey, Func<string, (double? Star, double? Pp)?> lookup, EzChartMetricFilter filter)
        {
            if (string.IsNullOrEmpty(pathKey))
                return false;

            var metrics = lookup(pathKey);
            return metrics is { } resolved && filter.Matches(resolved.Star, resolved.Pp);
        }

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

