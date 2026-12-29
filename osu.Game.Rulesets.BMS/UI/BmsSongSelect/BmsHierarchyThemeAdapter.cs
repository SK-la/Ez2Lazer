// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Bridges the BMS beatoraja-style <see cref="BmsBarManager"/> directory stack to the ruleset-agnostic
    /// <see cref="ISongSelectHierarchyHost"/> contract consumed by theme skins.
    /// </summary>
    public sealed class BmsHierarchyThemeAdapter : ISongSelectHierarchyHost, IDisposable
    {
        private readonly Action<Action> schedule;
        private readonly Action<bool> onTakeoverChanged;
        private readonly Action onEffectiveSongChanged;
        private readonly Action onStartSelectedChart;
        private readonly Action onOpenSelectedDownload;
        private readonly Action onRefreshLibrary;
        private readonly Action onSyncBuiltinTables;
        private readonly Action onPromptAddTableUrl;
        private readonly Action onOpenTablesFolder;
        private readonly Action<bool> onPreviewAudioSuppressedChanged;
        private readonly Action<bool> onExitScreen;
        private readonly Func<bool>? hasSkinSelectBgm;
        private readonly Action<string, string?, double>? requestThemeSongPreview;
        private readonly Action<bool>? cancelThemeSongPreview;

        private BmsBarContext context;
        private BmsBarManager barManager;
        private int takeoverCount;
        private bool isScreenActive;
        private bool previewAudioSuppressed;
        private Func<EzSongSelectHierarchyNode, ISongSelectPlayerLoaderTransition?>? playerLoaderTransitionProvider;

        private IReadOnlyList<EzSongSelectHierarchyNode> currentNodes = Array.Empty<EzSongSelectHierarchyNode>();
        private IReadOnlyList<EzSongSelectHierarchyRootTab> rootTabs = Array.Empty<EzSongSelectHierarchyRootTab>();
        private IReadOnlyList<BmsBar> lastSnapshotBars = Array.Empty<BmsBar>();
        private int lastSelectedIndex = -1;
        private string lastBreadcrumb = string.Empty;
        private string searchText = string.Empty;

        private BmsSongBar? activeSiblingOverride;
        private IReadOnlyList<BmsSongBar> currentSiblings = Array.Empty<BmsSongBar>();
        private EzSongSelectHierarchyChartDetail? selectedChartDetail;
        private CancellationTokenSource? detailCts;
        private readonly object detailCtsLock = new object();
        private long detailGeneration;
        private bool disposed;

        public BmsHierarchyThemeAdapter(
            BmsBarContext context,
            BmsBarManager barManager,
            Action<Action> schedule,
            Action<bool> onTakeoverChanged,
            Action onEffectiveSongChanged,
            Action onStartSelectedChart,
            Action onOpenSelectedDownload,
            Action onRefreshLibrary,
            Action onSyncBuiltinTables,
            Action onPromptAddTableUrl,
            Action onOpenTablesFolder,
            Action<bool> onPreviewAudioSuppressedChanged,
            Action<bool> onExitScreen,
            Func<bool>? hasSkinSelectBgm = null,
            Action<string, string?, double>? requestThemeSongPreview = null,
            Action<bool>? cancelThemeSongPreview = null)
        {
            this.context = context;
            this.barManager = barManager;
            this.schedule = schedule;
            this.onTakeoverChanged = onTakeoverChanged;
            this.onEffectiveSongChanged = onEffectiveSongChanged;
            this.onStartSelectedChart = onStartSelectedChart;
            this.onOpenSelectedDownload = onOpenSelectedDownload;
            this.onRefreshLibrary = onRefreshLibrary;
            this.onSyncBuiltinTables = onSyncBuiltinTables;
            this.onPromptAddTableUrl = onPromptAddTableUrl;
            this.onOpenTablesFolder = onOpenTablesFolder;
            this.onPreviewAudioSuppressedChanged = onPreviewAudioSuppressedChanged;
            this.onExitScreen = onExitScreen;
            this.hasSkinSelectBgm = hasSkinSelectBgm;
            this.requestThemeSongPreview = requestThemeSongPreview;
            this.cancelThemeSongPreview = cancelThemeSongPreview;

            this.barManager.Changed += onBarManagerChanged;
            rebuildSnapshot(forceNodesChanged: true);
        }

        public BmsBarManager BarManager => barManager;

        public bool IsThemeTakeoverActive => takeoverCount > 0;

        public bool IsScreenActive => isScreenActive;

        public bool IsPreviewAudioSuppressed => previewAudioSuppressed;

        public EzSongSelectArrival LastArrival { get; private set; }

        public event Action<EzSongSelectArrival>? Arrived;

        public event Action<bool>? ScreenActiveChanged;

        public event Action? NodesChanged;

        public event Action? SelectionChanged;

        public event Action? DetailChanged;

        public IReadOnlyList<EzSongSelectHierarchyNode> CurrentNodes => currentNodes;

        public int SelectedIndex => barManager.SelectedIndex;

        public EzSongSelectHierarchyNode? SelectedNode
        {
            get
            {
                if (currentNodes.Count == 0)
                    return null;

                return currentNodes[Math.Clamp(barManager.SelectedIndex, 0, currentNodes.Count - 1)];
            }
        }

        public EzSongSelectHierarchyChartDetail? SelectedChartDetail => selectedChartDetail;

        public int TotalChartsInCurrentView { get; private set; }

        public string Breadcrumb => barManager.Breadcrumb;

        public IReadOnlyList<string> BreadcrumbSegments => barManager.BreadcrumbSegments;

        public bool IsAtRoot => barManager.IsAtRoot;

        public IReadOnlyList<EzSongSelectHierarchyRootTab> RootTabs => rootTabs;

        public string ActiveRootTabKey => barManager.ActiveRootTabKey;

        public string CurrentSortLabel => context.SortPolicy.Mode switch
        {
            BmsSortMode.Title => "TITLE",
            BmsSortMode.Level => "LEVEL",
            BmsSortMode.Artist => "ARTIST",
            BmsSortMode.Folder => "FOLDER",
            _ => context.SortPolicy.Mode.ToString().ToUpperInvariant(),
        };

        public string CurrentModeFilterLabel => context.KeyModeFilter.Current switch
        {
            BmsKeyMode.Any => "ALL KEYS",
            BmsKeyMode.Keys5 => "5K",
            BmsKeyMode.Keys7 => "7K",
            BmsKeyMode.Keys10 => "10K",
            BmsKeyMode.Keys14 => "14K",
            _ => context.KeyModeFilter.Current.ToString().ToUpperInvariant(),
        };

        public string SearchText => searchText;

        public int PageIndex => barManager.PageIndex;

        public bool HasNextPage => barManager.HasNextPage;

        public bool HasPreviousPage => barManager.HasPreviousPage;

        /// <summary>
        /// Rebinds this adapter to a rebuilt <see cref="BmsBarContext"/> and <see cref="BmsBarManager"/>
        /// while preserving the current stack and cursor location.
        /// </summary>
        public void Rebind(BmsBarContext newContext, BmsBarManager newBarManager, BmsBarLocation? locationToRestore = null)
        {
            barManager.Changed -= onBarManagerChanged;
            context = newContext;
            barManager = newBarManager;
            barManager.Changed += onBarManagerChanged;

            activeSiblingOverride = null;
            currentSiblings = Array.Empty<BmsSongBar>();

            if (locationToRestore != null)
                barManager.RestoreLocation(locationToRestore);
            else
                rebuildSnapshot(forceNodesChanged: true);
        }

        public void NotifyArrived(EzSongSelectArrivalReason reason, bool dlbgClosedByCaller = false)
        {
            LastArrival = new EzSongSelectArrival(LastArrival.Sequence + 1, reason, dlbgClosedByCaller);
            Arrived?.Invoke(LastArrival);
        }

        public void SetScreenActive(bool active)
        {
            if (isScreenActive == active)
                return;

            isScreenActive = active;
            ScreenActiveChanged?.Invoke(active);
        }

        public void ReloadPreservingLocation()
        {
            barManager.ReloadPreservingLocation();
            requestDetailRefresh();
        }

        public IDisposable BeginThemeTakeover()
        {
            takeoverCount++;
            if (takeoverCount == 1)
                onTakeoverChanged(true);

            return new ThemeTakeoverLease(this);
        }

        private void releaseThemeTakeover()
        {
            if (takeoverCount <= 0)
                return;

            takeoverCount--;
            if (takeoverCount == 0)
                onTakeoverChanged(false);
        }

        public BmsSongBar? GetEffectiveSelectedSong()
        {
            if (activeSiblingOverride != null)
                return activeSiblingOverride;

            BmsBar? selected = barManager.GetSelectedBar();

            return selected switch
            {
                BmsSongBar song => song,
                BmsSongPackBar pack when pack.Difficulties.Count > 0 => new BmsSongBar(pack.Difficulties[0]),
                _ => null,
            };
        }

        public BmsMissingChartBar? GetSelectedMissingChart() => barManager.GetSelectedBar() as BmsMissingChartBar;

        public ISongSelectPlayerLoaderTransition? CreatePlayerLoaderTransition()
        {
            if (!IsThemeTakeoverActive || playerLoaderTransitionProvider == null)
                return null;

            EzSongSelectHierarchyNode? node = SelectedNode;
            if (node == null)
                return null;

            try
            {
                return playerLoaderTransitionProvider(node);
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Failed to create player loader transition overlay: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
                return null;
            }
        }

        public void SelectIndex(int index)
        {
            barManager.SelectIndex(index);
        }

        public void MoveSelection(int delta)
        {
            barManager.MoveSelection(delta);
        }

        public void OpenSelected()
        {
            BmsBar? selected = barManager.GetSelectedBar();
            if (selected == null || selected is BmsSectionLabelBar)
                return;

            if (selected is BmsSongBar or BmsSongPackBar)
            {
                onStartSelectedChart();
                return;
            }

            if (selected is BmsMissingChartBar)
            {
                onOpenSelectedDownload();
                return;
            }

            barManager.OpenSelected();
        }

        public void OpenIndex(int index)
        {
            barManager.SelectIndex(index);
            OpenSelected();
        }

        public bool GoBack()
        {
            activeSiblingOverride = null;
            return barManager.TryGoBack();
        }

        public void JumpToRootTab(string tabKey)
        {
            activeSiblingOverride = null;
            barManager.JumpToRootTab(tabKey);
        }

        public void StartSelectedChart()
        {
            if (GetEffectiveSelectedSong() == null && barManager.GetSelectedBar() is BmsRandomExecutableBar)
            {
                barManager.OpenSelected();
                if (GetEffectiveSelectedSong() == null)
                    return;
            }

            onStartSelectedChart();
        }

        public void SelectSiblingDifficulty(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || currentSiblings.Count == 0)
                return;

            BmsSongBar? match = currentSiblings.FirstOrDefault(s => string.Equals(getSongNodeId(s), nodeId, StringComparison.Ordinal));
            if (match == null)
                return;

            activeSiblingOverride = match;
            onEffectiveSongChanged();
            SelectionChanged?.Invoke();
            requestDetailRefresh();
        }

        public void OpenSelectedDownload() => onOpenSelectedDownload();

        public void ShowSameFolder()
        {
            activeSiblingOverride = null;
            barManager.ShowSameFolder();
        }

        public void Search(string query)
        {
            searchText = query ?? string.Empty;
            activeSiblingOverride = null;

            if (string.IsNullOrWhiteSpace(searchText))
            {
                barManager.ResetToRoot();
                return;
            }

            barManager.AddSearch(searchText);
        }

        public void CycleSort()
        {
            context.SortPolicy.CycleNext();
            barManager.ReloadPreservingLocation();
        }

        public void CycleModeFilter()
        {
            context.KeyModeFilter.CycleNext();
            barManager.ReloadPreservingLocation();
        }

        public bool NextPage()
        {
            activeSiblingOverride = null;
            return barManager.MoveToNextPage();
        }

        public bool PreviousPage()
        {
            activeSiblingOverride = null;
            return barManager.MoveToPreviousPage();
        }

        public void RefreshLibrary() => onRefreshLibrary();

        public void SyncBuiltinTables() => onSyncBuiltinTables();

        public void PromptAddTableUrl() => onPromptAddTableUrl();

        public void OpenTablesFolder() => onOpenTablesFolder();

        public bool HasSkinSelectBgm => hasSkinSelectBgm?.Invoke() ?? false;

        public void RequestThemeSongPreview(string songKey, string? externalPreviewPath = null, double fallbackDurationSec = 10.0)
        {
            requestThemeSongPreview?.Invoke(songKey, externalPreviewPath, fallbackDurationSec);
        }

        public void CancelThemeSongPreview(bool clearCompletedState = false)
        {
            cancelThemeSongPreview?.Invoke(clearCompletedState);
        }

        public void SetPreviewAudioSuppressed(bool suppressed)
        {
            if (previewAudioSuppressed == suppressed)
                return;

            previewAudioSuppressed = suppressed;
            onPreviewAudioSuppressedChanged(suppressed);
        }

        public void SetPlayerLoaderTransitionProvider(Func<EzSongSelectHierarchyNode, ISongSelectPlayerLoaderTransition?>? provider)
        {
            playerLoaderTransitionProvider = provider;
        }

        public void ExitScreen(bool dlbgClosedByCaller = false)
        {
            onExitScreen(dlbgClosedByCaller);
        }

        private void onBarManagerChanged()
        {
            rebuildSnapshot(forceNodesChanged: false);
        }

        private void rebuildSnapshot(bool forceNodesChanged)
        {
            IReadOnlyList<BmsBar> bars = barManager.CurrentBars;
            bool listChanged = forceNodesChanged
                               || !ReferenceEquals(bars, lastSnapshotBars)
                               || !string.Equals(barManager.Breadcrumb, lastBreadcrumb, StringComparison.Ordinal);

            int newSelectedIndex = barManager.SelectedIndex;
            bool selectionChanged = listChanged || newSelectedIndex != lastSelectedIndex;

            if (listChanged)
            {
                lastSnapshotBars = bars;
                lastBreadcrumb = barManager.Breadcrumb;
                var nodes = new List<EzSongSelectHierarchyNode>(bars.Count);
                int chartCount = 0;

                for (int i = 0; i < bars.Count; i++)
                {
                    EzSongSelectHierarchyNode node = mapBar(bars[i], i);
                    nodes.Add(node);
                    if (node.Kind is EzSongSelectHierarchyNodeKind.Chart or EzSongSelectHierarchyNodeKind.MissingChart)
                        chartCount++;
                }

                currentNodes = nodes;
                TotalChartsInCurrentView = chartCount;
                rebuildRootTabs();
            }

            if (selectionChanged)
            {
                lastSelectedIndex = newSelectedIndex;
                activeSiblingOverride = null;
                currentSiblings = Array.Empty<BmsSongBar>();
                onEffectiveSongChanged();
            }

            if (listChanged)
                NodesChanged?.Invoke();

            if (selectionChanged)
            {
                SelectionChanged?.Invoke();
                requestDetailRefresh();
            }
        }

        private void rebuildRootTabs()
        {
            int tableCount = barManager.GetTables().Count;
            int commandCount = BmsFolderConfigLoader.BuildRootCommandBars(context).Count;
            int folderCount = context.FolderTree.GetRootBars().Count;
            bool backbeatAvailable = context.BackbeatContentSource != null;
            int searchCount = barManager.SearchHistoryCount;

            rootTabs = new[]
            {
                new EzSongSelectHierarchyRootTab("tables", "TABLES", tableCount, true),
                new EzSongSelectHierarchyRootTab("commands", "FILTER", commandCount, commandCount > 0),
                new EzSongSelectHierarchyRootTab("folders", "FOLDER", folderCount, folderCount > 0),
                new EzSongSelectHierarchyRootTab("backbeat", "BACKBEAT", backbeatAvailable ? 1 : 0, backbeatAvailable),
                new EzSongSelectHierarchyRootTab("search", "SEARCH", searchCount, true),
            };
        }

        private EzSongSelectHierarchyNode mapBar(BmsBar bar, int index)
        {
            switch (bar)
            {
                case BmsSectionLabelBar section:
                    return new EzSongSelectHierarchyNode(
                        NodeId: $"section:{index}:{section.Title}",
                        Kind: EzSongSelectHierarchyNodeKind.SectionHeader,
                        Title: section.Title,
                        Subtitle: string.Empty,
                        Artist: string.Empty,
                        Genre: string.Empty,
                        DifficultyName: string.Empty,
                        DifficultyTier: 0,
                        LevelText: string.Empty,
                        LevelValue: 0,
                        KeyCount: 0,
                        Lamp: EzIidxClearLamp.NoPlay,
                        RankText: string.Empty,
                        Bpm: 0,
                        MinBpm: 0,
                        MaxBpm: 0,
                        NoteCount: 0,
                        DurationMs: 0,
                        ContentHash: string.Empty,
                        CanDownload: false,
                        IsSelectable: false,
                        IsDirectory: false,
                        ChildCount: 0);

                case BmsFolderBar folder:
                    return new EzSongSelectHierarchyNode(
                        NodeId: $"folder:{folder.Crc}:{folder.Title}",
                        Kind: EzSongSelectHierarchyNodeKind.Folder,
                        Title: folder.Title,
                        Subtitle: folder.Subtitle,
                        Artist: string.Empty,
                        Genre: string.Empty,
                        DifficultyName: string.Empty,
                        DifficultyTier: 0,
                        LevelText: string.Empty,
                        LevelValue: 0,
                        KeyCount: 0,
                        Lamp: EzIidxClearLamp.NoPlay,
                        RankText: string.Empty,
                        Bpm: 0,
                        MinBpm: 0,
                        MaxBpm: 0,
                        NoteCount: 0,
                        DurationMs: 0,
                        ContentHash: string.Empty,
                        CanDownload: false,
                        IsSelectable: true,
                        IsDirectory: true,
                        ChildCount: 0);

                case BmsTableBar table:
                    return new EzSongSelectHierarchyNode(
                        NodeId: $"table:{table.Table.Tag}:{table.Title}",
                        Kind: EzSongSelectHierarchyNodeKind.Table,
                        Title: table.Title,
                        Subtitle: table.Subtitle,
                        Artist: string.Empty,
                        Genre: string.Empty,
                        DifficultyName: string.Empty,
                        DifficultyTier: 0,
                        LevelText: table.Table.Tag,
                        LevelValue: 0,
                        KeyCount: 0,
                        Lamp: EzIidxClearLamp.NoPlay,
                        RankText: string.Empty,
                        Bpm: 0,
                        MinBpm: 0,
                        MaxBpm: 0,
                        NoteCount: 0,
                        DurationMs: 0,
                        ContentHash: string.Empty,
                        CanDownload: false,
                        IsSelectable: true,
                        IsDirectory: true,
                        ChildCount: table.Table.Levels.Count);

                case BmsHashBar hash:
                    return new EzSongSelectHierarchyNode(
                        NodeId: $"level:{hash.Table.Tag}:{hash.Level.Name}",
                        Kind: EzSongSelectHierarchyNodeKind.Level,
                        Title: hash.Title,
                        Subtitle: $"{hash.Level.Entries.Count} charts",
                        Artist: string.Empty,
                        Genre: string.Empty,
                        DifficultyName: string.Empty,
                        DifficultyTier: 0,
                        LevelText: hash.Level.Name,
                        LevelValue: 0,
                        KeyCount: 0,
                        Lamp: EzIidxClearLamp.NoPlay,
                        RankText: string.Empty,
                        Bpm: 0,
                        MinBpm: 0,
                        MaxBpm: 0,
                        NoteCount: 0,
                        DurationMs: 0,
                        ContentHash: string.Empty,
                        CanDownload: false,
                        IsSelectable: true,
                        IsDirectory: true,
                        ChildCount: hash.Level.Entries.Count);

                case BmsSongBar song:
                    return mapSongSummary(
                        getSongNodeId(song),
                        song.Summary,
                        song.Title,
                        song.Subtitle,
                        childCount: 0);

                case BmsSongPackBar pack:
                    {
                        BmsChartSummary primary = pack.Difficulties[0];
                        return mapSongSummary(
                            $"pack:{pack.FolderPath}",
                            primary,
                            pack.Title,
                            pack.Subtitle,
                            childCount: pack.Difficulties.Count);
                    }

                case BmsMissingChartBar missing:
                    return new EzSongSelectHierarchyNode(
                        NodeId: $"missing:{missing.Entry.PreferredHash}",
                        Kind: EzSongSelectHierarchyNodeKind.MissingChart,
                        Title: missing.Title,
                        Subtitle: missing.Subtitle,
                        Artist: missing.Entry.Artist,
                        Genre: string.Empty,
                        DifficultyName: string.Empty,
                        DifficultyTier: 0,
                        LevelText: missing.TableLevel,
                        LevelValue: 0,
                        KeyCount: 0,
                        Lamp: EzIidxClearLamp.NoPlay,
                        RankText: string.Empty,
                        Bpm: 0,
                        MinBpm: 0,
                        MaxBpm: 0,
                        NoteCount: 0,
                        DurationMs: 0,
                        ContentHash: missing.Entry.PreferredHash,
                        CanDownload: missing.Entry.HasDownloadUrl,
                        IsSelectable: true,
                        IsDirectory: false,
                        ChildCount: 0);

                case BmsSearchBar search:
                    return new EzSongSelectHierarchyNode(
                        NodeId: $"search:{search.Query}",
                        Kind: EzSongSelectHierarchyNodeKind.Search,
                        Title: search.Title,
                        Subtitle: search.Subtitle,
                        Artist: string.Empty,
                        Genre: string.Empty,
                        DifficultyName: string.Empty,
                        DifficultyTier: 0,
                        LevelText: string.Empty,
                        LevelValue: 0,
                        KeyCount: 0,
                        Lamp: EzIidxClearLamp.NoPlay,
                        RankText: string.Empty,
                        Bpm: 0,
                        MinBpm: 0,
                        MaxBpm: 0,
                        NoteCount: 0,
                        DurationMs: 0,
                        ContentHash: string.Empty,
                        CanDownload: false,
                        IsSelectable: true,
                        IsDirectory: true,
                        ChildCount: 0);

                case BmsRandomExecutableBar random:
                    return new EzSongSelectHierarchyNode(
                        NodeId: $"random:{random.RandomName}",
                        Kind: EzSongSelectHierarchyNodeKind.RandomAction,
                        Title: random.Title,
                        Subtitle: random.Subtitle,
                        Artist: string.Empty,
                        Genre: string.Empty,
                        DifficultyName: string.Empty,
                        DifficultyTier: 0,
                        LevelText: string.Empty,
                        LevelValue: 0,
                        KeyCount: 0,
                        Lamp: EzIidxClearLamp.NoPlay,
                        RankText: string.Empty,
                        Bpm: 0,
                        MinBpm: 0,
                        MaxBpm: 0,
                        NoteCount: 0,
                        DurationMs: 0,
                        ContentHash: string.Empty,
                        CanDownload: false,
                        IsSelectable: true,
                        IsDirectory: false,
                        ChildCount: 0);

                case BmsGradeBar grade:
                    return new EzSongSelectHierarchyNode(
                        NodeId: $"course:{grade.Title}",
                        Kind: EzSongSelectHierarchyNodeKind.Course,
                        Title: grade.Title,
                        Subtitle: grade.Subtitle,
                        Artist: string.Empty,
                        Genre: string.Empty,
                        DifficultyName: string.Empty,
                        DifficultyTier: 0,
                        LevelText: string.Empty,
                        LevelValue: 0,
                        KeyCount: 0,
                        Lamp: EzIidxClearLamp.NoPlay,
                        RankText: string.Empty,
                        Bpm: 0,
                        MinBpm: 0,
                        MaxBpm: 0,
                        NoteCount: 0,
                        DurationMs: 0,
                        ContentHash: string.Empty,
                        CanDownload: false,
                        IsSelectable: true,
                        IsDirectory: false,
                        ChildCount: 0);

                case BmsBackbeatLibraryBar backbeat:
                    return new EzSongSelectHierarchyNode(
                        NodeId: $"backbeat:{backbeat.Title}",
                        Kind: EzSongSelectHierarchyNodeKind.Folder,
                        Title: backbeat.Title,
                        Subtitle: backbeat.Subtitle,
                        Artist: string.Empty,
                        Genre: string.Empty,
                        DifficultyName: string.Empty,
                        DifficultyTier: 0,
                        LevelText: string.Empty,
                        LevelValue: 0,
                        KeyCount: 0,
                        Lamp: EzIidxClearLamp.NoPlay,
                        RankText: string.Empty,
                        Bpm: 0,
                        MinBpm: 0,
                        MaxBpm: 0,
                        NoteCount: 0,
                        DurationMs: 0,
                        ContentHash: string.Empty,
                        CanDownload: false,
                        IsSelectable: true,
                        IsDirectory: true,
                        ChildCount: 0);

                case BmsSameFolderBar sameFolder:
                    return new EzSongSelectHierarchyNode(
                        NodeId: $"samefolder:{sameFolder.Title}",
                        Kind: EzSongSelectHierarchyNodeKind.Folder,
                        Title: sameFolder.Title,
                        Subtitle: sameFolder.Subtitle,
                        Artist: string.Empty,
                        Genre: string.Empty,
                        DifficultyName: string.Empty,
                        DifficultyTier: 0,
                        LevelText: string.Empty,
                        LevelValue: 0,
                        KeyCount: 0,
                        Lamp: EzIidxClearLamp.NoPlay,
                        RankText: string.Empty,
                        Bpm: 0,
                        MinBpm: 0,
                        MaxBpm: 0,
                        NoteCount: 0,
                        DurationMs: 0,
                        ContentHash: string.Empty,
                        CanDownload: false,
                        IsSelectable: true,
                        IsDirectory: true,
                        ChildCount: 0);

                default:
                    return new EzSongSelectHierarchyNode(
                        NodeId: $"cmd:{bar.GetType().Name}:{bar.Title}",
                        Kind: EzSongSelectHierarchyNodeKind.Command,
                        Title: bar.Title,
                        Subtitle: bar.Subtitle,
                        Artist: string.Empty,
                        Genre: string.Empty,
                        DifficultyName: string.Empty,
                        DifficultyTier: 0,
                        LevelText: string.Empty,
                        LevelValue: 0,
                        KeyCount: 0,
                        Lamp: EzIidxClearLamp.NoPlay,
                        RankText: string.Empty,
                        Bpm: 0,
                        MinBpm: 0,
                        MaxBpm: 0,
                        NoteCount: 0,
                        DurationMs: 0,
                        ContentHash: string.Empty,
                        CanDownload: false,
                        IsSelectable: bar.IsSelectable || bar.IsDirectory,
                        IsDirectory: bar.IsDirectory,
                        ChildCount: 0);
            }
        }

        private EzSongSelectHierarchyNode mapSongSummary(string nodeId, BmsChartSummary summary, string title, string subtitle, int childCount)
        {
            BMSChartCache? cache = null;
            context.BeatmapManager.TryGetChart(summary.BeatmapId, out cache);

            BmsLampRecord? lampRecord = (!string.IsNullOrEmpty(summary.ContentHash) && context.LampStore.TryGetRecordByContentHash(summary.ContentHash, out BmsLampRecord bySummaryHash))
                ? bySummaryHash
                : (context.LampStore.TryGetRecord(summary.BeatmapId, out BmsLampRecord byId)
                    ? byId
                    : (cache != null && !string.IsNullOrEmpty(cache.ContentSha256) && context.LampStore.TryGetRecordByContentHash(cache.ContentSha256, out BmsLampRecord bySha)
                        ? bySha
                        : (cache != null && !string.IsNullOrEmpty(cache.ContentMd5) && context.LampStore.TryGetRecordByContentHash(cache.ContentMd5, out BmsLampRecord byMd5)
                            ? byMd5
                            : null)));

            EzIidxClearLamp lamp = mapLamp(lampRecord?.Lamp ?? BmsClearLamp.NoPlay);
            string rankText = computeRankText(lampRecord, summary.TotalNotes > 0 ? summary.TotalNotes : cache?.TotalNotes ?? 0);
            string contentHash = cache?.ContentSha256 ?? string.Empty;
            if (string.IsNullOrEmpty(contentHash))
                contentHash = cache?.ContentMd5 ?? summary.PathKey;

            int difficultyTier = deriveDifficultyTier(summary.PlayLevel, summary.FileName);
            string difficultyName = tierToDifficultyName(difficultyTier);
            double bpm = summary.Bpm > 0 ? summary.Bpm : cache?.Bpm ?? 0;
            double minBpm = cache?.MinBpm > 0 ? cache.MinBpm : bpm;
            double maxBpm = cache?.MaxBpm > 0 ? cache.MaxBpm : bpm;
            int noteCount = summary.TotalNotes > 0 ? summary.TotalNotes : cache?.TotalNotes ?? 0;
            double durationMs = cache?.Duration ?? 0;
            string genre = cache?.Genre ?? string.Empty;
            string? artworkPath = BmsSongListArtwork.ResolveArtworkPath(cache?.FullPath ?? summary.ChartPath, summary.FolderPath);

            return new EzSongSelectHierarchyNode(
                NodeId: nodeId,
                Kind: EzSongSelectHierarchyNodeKind.Chart,
                Title: title,
                Subtitle: subtitle,
                Artist: summary.Artist,
                Genre: genre,
                DifficultyName: difficultyName,
                DifficultyTier: difficultyTier,
                LevelText: summary.PlayLevel > 0 ? summary.PlayLevel.ToString() : "-",
                LevelValue: summary.PlayLevel,
                KeyCount: summary.KeyCount,
                Lamp: lamp,
                RankText: rankText,
                Bpm: bpm,
                MinBpm: minBpm,
                MaxBpm: maxBpm,
                NoteCount: noteCount,
                DurationMs: durationMs,
                ContentHash: contentHash,
                CanDownload: false,
                IsSelectable: true,
                IsDirectory: false,
                ChildCount: childCount,
                ArtworkPath: artworkPath);
        }

        private void cancelAndDisposeDetailCts()
        {
            CancellationTokenSource? cts;
            lock (detailCtsLock)
            {
                cts = detailCts;
                detailCts = null;
            }

            if (cts == null)
                return;

            cts.Cancel();
            cts.Dispose();
        }

        private void requestDetailRefresh()
        {
            cancelAndDisposeDetailCts();

            if (disposed)
                return;

            BmsSongBar? effectiveSong = GetEffectiveSelectedSong();
            BmsBar? selectedBar = barManager.GetSelectedBar();

            if (effectiveSong == null)
            {
                currentSiblings = Array.Empty<BmsSongBar>();
                if (selectedChartDetail != null)
                {
                    selectedChartDetail = null;
                    DetailChanged?.Invoke();
                }

                return;
            }

            long generation = Interlocked.Increment(ref detailGeneration);
            var newCts = new CancellationTokenSource();
            CancellationToken token;
            lock (detailCtsLock)
            {
                if (disposed)
                {
                    newCts.Dispose();
                    return;
                }

                CancellationTokenSource? previous = detailCts;
                detailCts = newCts;
                token = newCts.Token;
                previous?.Cancel();
                previous?.Dispose();
            }

            string nodeId = SelectedNode?.NodeId ?? getSongNodeId(effectiveSong);
            BmsBarContext localContext = context;
            BmsBarManager localManager = barManager;
            BmsSongPackBar? packBar = selectedBar as BmsSongPackBar;
            Guid effectiveId = effectiveSong.BeatmapId;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(50, token).ConfigureAwait(false);
                    if (token.IsCancellationRequested)
                        return;

                    IReadOnlyList<BmsSongBar> siblings = packBar != null
                        ? packBar.Difficulties.Select(d => new BmsSongBar(d)).ToList()
                        : localManager.GetSiblingDifficulties(effectiveSong);

                    if (token.IsCancellationRequested)
                        return;

                    localContext.BeatmapManager.TryGetChart(effectiveId, out BMSChartCache? cache);
                    string? chartPath = cache?.FullPath;
                    if (string.IsNullOrEmpty(chartPath) && effectiveSong.BackbeatBundleId == null)
                        chartPath = effectiveSong.Summary.ChartPath;

                    BmsNotesRadarSummary radar = effectiveSong.BackbeatBundleId == null && !string.IsNullOrEmpty(chartPath)
                        ? BmsNotesRadarSummary.FromChartPath(chartPath, token)
                        : BmsNotesRadarSummary.Unavailable();

                    if (token.IsCancellationRequested)
                        return;

                    BeatmapInfo? beatmapInfo = BmsScoreLeaderboardQuery.FindBeatmap(
                        localContext.Realm,
                        effectiveId,
                        effectiveSong.PathKey,
                        byBeatmapId: effectiveSong.BackbeatBundleId != null || effectiveId != Guid.Empty);

                    List<ScoreInfo> localScores = beatmapInfo != null
                        ? BmsScoreLeaderboardQuery.GetLocalScores(localContext.Realm, beatmapInfo, LeaderboardSortMode.Score, null)
                        : new List<ScoreInfo>();

                    BmsLampRecord? lampRecord = (!string.IsNullOrEmpty(effectiveSong.Summary.ContentHash) && localContext.LampStore.TryGetRecordByContentHash(effectiveSong.Summary.ContentHash, out BmsLampRecord bySummaryHash))
                        ? bySummaryHash
                        : (localContext.LampStore.TryGetRecord(effectiveId, out BmsLampRecord byId)
                            ? byId
                            : (cache != null && !string.IsNullOrEmpty(cache.ContentSha256) && localContext.LampStore.TryGetRecordByContentHash(cache.ContentSha256, out BmsLampRecord bySha)
                                ? bySha
                                : (cache != null && !string.IsNullOrEmpty(cache.ContentMd5) && localContext.LampStore.TryGetRecordByContentHash(cache.ContentMd5, out BmsLampRecord byMd5)
                                    ? byMd5
                                    : null)));

                    int noteCount = effectiveSong.Summary.TotalNotes > 0 ? effectiveSong.Summary.TotalNotes : cache?.TotalNotes ?? 0;
                    ScoreInfo? bestScore = localScores.Count > 0 ? localScores.OrderByDescending(s => s.TotalScore).First() : null;
                    BmsScoreDataSummary scoreSummary = BmsScoreDataSummary.FromLocalData(bestScore, localScores.Count, lampRecord, noteCount);

                    EzSongSelectLocalScoreSummary? mappedBestScore = scoreSummary.HasRecord
                        ? new EzSongSelectLocalScoreSummary(
                            BestLamp: mapLamp(lampRecord?.Lamp ?? (bestScore?.Passed == true ? BmsClearLamp.Normal : BmsClearLamp.Failed)),
                            BestRank: mapRank(scoreSummary.DjLevel),
                            BestExScore: scoreSummary.ExScore ?? 0,
                            MaxExScore: scoreSummary.MaxExScore ?? 0,
                            BestDjLevel: scoreSummary.DjLevel?.GetDisplayName() ?? "-",
                            BestAccuracy: scoreSummary.ExRate ?? 0,
                            BestMissCount: scoreSummary.MissCount,
                            PlayCount: scoreSummary.PlayCount ?? 0,
                            DjPointContribution: 0)
                        : null;

                    var siblingSnapshots = new List<EzSongSelectHierarchySiblingDifficulty>(siblings.Count);
                    foreach (BmsSongBar sibling in siblings)
                    {
                        BmsLampRecord? sibLamp = (!string.IsNullOrEmpty(sibling.Summary.ContentHash) && localContext.LampStore.TryGetRecordByContentHash(sibling.Summary.ContentHash, out BmsLampRecord sByHash))
                            ? sByHash
                            : (localContext.LampStore.TryGetRecord(sibling.BeatmapId, out BmsLampRecord sRec) ? sRec : null);
                        int sibTier = deriveDifficultyTier(sibling.Summary.PlayLevel, sibling.Summary.FileName);
                        siblingSnapshots.Add(new EzSongSelectHierarchySiblingDifficulty(
                            NodeId: getSongNodeId(sibling),
                            DifficultyName: tierToDifficultyName(sibTier),
                            DifficultyTier: sibTier,
                            LevelValue: sibling.Summary.PlayLevel,
                            LevelText: sibling.Summary.PlayLevel > 0 ? sibling.Summary.PlayLevel.ToString() : "-",
                            KeyCount: sibling.Summary.KeyCount,
                            Lamp: mapLamp(sibLamp?.Lamp ?? BmsClearLamp.NoPlay),
                            RankText: computeRankText(sibLamp, sibling.Summary.TotalNotes),
                            NoteCount: sibling.Summary.TotalNotes,
                            Bpm: sibling.Summary.Bpm,
                            IsCurrent: sibling.BeatmapId == effectiveId));
                    }

                    var rows = BmsScoreLeaderboardQuery.BuildRows(localScores);
                    var leaderboard = new List<EzSongSelectHierarchyLeaderboardEntry>(rows.Count);
                    for (int i = 0; i < rows.Count; i++)
                    {
                        BmsScoreLeaderboardRow row = rows[i];
                        ScoreInfo s = localScores[i];
                        EzIidxClearLamp rowLamp = row.Lamp is BmsClearLamp realLamp
                            ? mapLamp(realLamp)
                            : (s.Passed ? EzIidxClearLamp.Clear : EzIidxClearLamp.Failed);
                        leaderboard.Add(new EzSongSelectHierarchyLeaderboardEntry(
                            RankPosition: row.Rank,
                            PlayerName: string.IsNullOrEmpty(row.Player) ? "PLAYER" : row.Player,
                            ExScore: (int)row.Score,
                            Accuracy: s.Accuracy,
                            DjLevel: row.Grade,
                            MissCount: s.Statistics.TryGetValue(HitResult.Miss, out int misses) ? misses : null,
                            Lamp: rowLamp,
                            AchievedAt: s.Date));
                    }

                    string? backgroundPath = BmsSongListArtwork.ResolveArtworkPath(chartPath, effectiveSong.Summary.FolderPath);
                    string? bannerPath = backgroundPath;

                    var detail = new EzSongSelectHierarchyChartDetail(
                        NodeId: nodeId,
                        BestScore: mappedBestScore,
                        NotesRadarRatios: radar.HasRadarData ? radar.VisualRatios : null,
                        NotesRadarLabels: radar.HasRadarData ? radar.AxisValues : null,
                        SiblingDifficulties: siblingSnapshots,
                        Leaderboard: leaderboard,
                        BackgroundPath: backgroundPath,
                        BannerPath: bannerPath);

                    if (token.IsCancellationRequested || disposed)
                        return;

                    schedule(() =>
                    {
                        if (disposed || generation != Interlocked.Read(ref detailGeneration))
                            return;

                        currentSiblings = siblings;
                        selectedChartDetail = detail;
                        DetailChanged?.Invoke();
                    });
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    Logger.Log($"[BMS] Hierarchy detail refresh failed: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                }
            }, token);
        }

        private static string getSongNodeId(BmsSongBar song) => $"song:{song.BeatmapId:N}";

        private static EzIidxClearLamp mapLamp(BmsClearLamp lamp) => lamp switch
        {
            BmsClearLamp.NoPlay => EzIidxClearLamp.NoPlay,
            BmsClearLamp.Failed => EzIidxClearLamp.Failed,
            BmsClearLamp.AssistEasy => EzIidxClearLamp.AssistClear,
            BmsClearLamp.LightAssistEasy => EzIidxClearLamp.AssistClear,
            BmsClearLamp.Easy => EzIidxClearLamp.EasyClear,
            BmsClearLamp.Normal => EzIidxClearLamp.Clear,
            BmsClearLamp.Hard => EzIidxClearLamp.HardClear,
            BmsClearLamp.ExHard => EzIidxClearLamp.ExHardClear,
            BmsClearLamp.FullCombo => EzIidxClearLamp.FullCombo,
            BmsClearLamp.Perfect => EzIidxClearLamp.FullCombo,
            BmsClearLamp.Max => EzIidxClearLamp.FullCombo,
            _ => EzIidxClearLamp.NoPlay,
        };

        private static ScoreRank mapRank(BmsScoreRank? rank) => rank switch
        {
            BmsScoreRank.AAA => ScoreRank.S,
            BmsScoreRank.AA => ScoreRank.A,
            BmsScoreRank.A => ScoreRank.B,
            BmsScoreRank.B => ScoreRank.C,
            BmsScoreRank.C => ScoreRank.D,
            BmsScoreRank.D => ScoreRank.D,
            BmsScoreRank.E => ScoreRank.D,
            BmsScoreRank.F => ScoreRank.D,
            _ => ScoreRank.D,
        };

        private static string computeRankText(BmsLampRecord? record, int noteCount)
        {
            if (record is not { } rec || (rec.Lamp == BmsClearLamp.NoPlay && rec.TotalNotes <= 0))
                return string.Empty;

            int notes = noteCount > 0 ? noteCount : rec.TotalNotes;
            if (notes <= 0)
                return string.Empty;

            int ex = rec.BestExScore > 0 ? rec.BestExScore : rec.PerfectGreatCount * 2 + rec.GreatCount;
            double rate = Math.Clamp(ex / (double)(notes * 2), 0, 1);
            return BmsScoreRankExtensions.FromExRate(rate).GetDisplayName();
        }

        private static int deriveDifficultyTier(int playLevel, string fileName)
        {
            string lower = fileName.ToLowerInvariant();
            if (lower.Contains("leggendaria") || lower.Contains("_l.") || lower.Contains("[l]"))
                return 4;
            if (lower.Contains("another") || lower.Contains("_a.") || lower.Contains("[a]"))
                return 3;
            if (lower.Contains("hyper") || lower.Contains("_h.") || lower.Contains("[h]"))
                return 2;
            if (lower.Contains("beginner") || lower.Contains("_b.") || lower.Contains("[b]"))
                return 0;
            if (lower.Contains("normal") || lower.Contains("_n.") || lower.Contains("[n]"))
                return 1;

            return playLevel switch
            {
                <= 3 => 0,
                <= 6 => 1,
                <= 9 => 2,
                <= 11 => 3,
                _ => 4,
            };
        }

        private static string tierToDifficultyName(int tier) => tier switch
        {
            0 => "BEGINNER",
            1 => "NORMAL",
            2 => "HYPER",
            3 => "ANOTHER",
            4 => "LEGGENDARIA",
            _ => "ANOTHER",
        };

        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            barManager.Changed -= onBarManagerChanged;
            cancelAndDisposeDetailCts();
        }

        private sealed class ThemeTakeoverLease : IDisposable
        {
            private BmsHierarchyThemeAdapter? host;

            public ThemeTakeoverLease(BmsHierarchyThemeAdapter host)
            {
                this.host = host;
            }

            public void Dispose()
            {
                Interlocked.Exchange(ref host, null)?.releaseThemeTakeover();
            }
        }
    }
}
