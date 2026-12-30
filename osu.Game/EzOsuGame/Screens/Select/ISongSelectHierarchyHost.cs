// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;

namespace osu.Game.EzOsuGame.Screens.Select
{
    /// <summary>
    /// 通用层级选歌目录树中的节点类型（规则集无关）。
    /// </summary>
    public enum EzSongSelectHierarchyNodeKind
    {
        SectionHeader = 0,
        Folder = 1,
        Table = 2,
        Level = 3,
        Chart = 4,
        MissingChart = 5,
        Command = 6,
        Search = 7,
        RandomAction = 8,
        Course = 9,
    }

    /// <summary>
    /// 通用层级选歌列表的单行节点只读快照（可供选歌皮肤零分配/O(1) 读取）。
    /// </summary>
    public sealed record EzSongSelectHierarchyNode(
        string NodeId,
        EzSongSelectHierarchyNodeKind Kind,
        string Title,
        string Subtitle,
        string Artist,
        string Genre,
        string DifficultyName,
        int DifficultyTier,
        string LevelText,
        int LevelValue,
        int KeyCount,
        EzIidxClearLamp Lamp,
        string RankText,
        double Bpm,
        double MinBpm,
        double MaxBpm,
        int NoteCount,
        double DurationMs,
        string ContentHash,
        bool CanDownload,
        bool IsSelectable,
        bool IsDirectory,
        int ChildCount,
        string? ArtworkPath = null);

    /// <summary>
    /// 根目录快捷分区入口定义（用于主题顶栏快捷分类跳转）。
    /// </summary>
    public readonly record struct EzSongSelectHierarchyRootTab(
        string Key,
        string Label,
        int ItemCount,
        bool IsAvailable);

    /// <summary>
    /// 与当前选中曲目位于同一本地目录的同曲多难度条目快照。
    /// </summary>
    public sealed record EzSongSelectHierarchySiblingDifficulty(
        string NodeId,
        string DifficultyName,
        int DifficultyTier,
        int LevelValue,
        string LevelText,
        int KeyCount,
        EzIidxClearLamp Lamp,
        string RankText,
        int NoteCount,
        double Bpm,
        bool IsCurrent);

    /// <summary>
    /// 通用层级选歌选中曲目的本地成绩榜条目快照。
    /// </summary>
    public sealed record EzSongSelectHierarchyLeaderboardEntry(
        int RankPosition,
        string PlayerName,
        int ExScore,
        double Accuracy,
        string DjLevel,
        int? MissCount,
        EzIidxClearLamp Lamp,
        DateTimeOffset AchievedAt);

    /// <summary>
    /// 当前选中曲目的详细数据快照（成绩摘要、六轴雷达、同目录多难度、本地排行榜与曲绘路径）。
    /// </summary>
    public sealed record EzSongSelectHierarchyChartDetail(
        string NodeId,
        EzSongSelectLocalScoreSummary? BestScore,
        IReadOnlyList<float>? NotesRadarRatios,
        IReadOnlyList<string>? NotesRadarLabels,
        IReadOnlyList<EzSongSelectHierarchySiblingDifficulty> SiblingDifficulties,
        IReadOnlyList<EzSongSelectHierarchyLeaderboardEntry> Leaderboard,
        string? BackgroundPath,
        string? BannerPath);

    /// <summary>
    /// 面向任意深度目录树选歌屏幕（如外部曲库/难度表/命令目录）的通用皮肤主题宿主契约。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="ISongSelectThemeHost"/> 平行且完全规则集无关，允许主题皮肤在不向 <c>osu.Game</c>
    /// 泄漏特定规则集类型的前提下接管独立选歌屏幕的视觉渲染与交互。
    /// </remarks>
    [Cached]
    public interface ISongSelectHierarchyHost
    {
        /// <summary>
        /// 当前是否已有主题皮肤接管了默认主视觉与输入。
        /// </summary>
        bool IsThemeTakeoverActive { get; }

        /// <summary>
        /// 选歌屏幕当前是否处于前台活跃状态。
        /// </summary>
        bool IsScreenActive { get; }

        /// <summary>
        /// 最近一次进入或返回前台的到达快照。
        /// </summary>
        EzSongSelectArrival LastArrival { get; }

        /// <summary>
        /// 进入或返回前台时触发。
        /// </summary>
        event Action<EzSongSelectArrival>? Arrived;

        /// <summary>
        /// 前台活跃态变化时触发。
        /// </summary>
        event Action<bool>? ScreenActiveChanged;

        /// <summary>
        /// 当前层级的可见节点列表发生变化时触发（进出目录、排序、筛选、搜索、翻页或库刷新）。
        /// </summary>
        event Action? NodesChanged;

        /// <summary>
        /// 当前列表选中索引发生变化时触发。
        /// </summary>
        event Action? SelectionChanged;

        /// <summary>
        /// 当前选中曲目的异步详情（六轴雷达、本地成绩、排行榜、同目录多难度）更新时触发。
        /// </summary>
        event Action? DetailChanged;

        /// <summary>
        /// 申请接管默认选歌视觉壳层与输入；释放返回的句柄后恢复默认界面。
        /// </summary>
        IDisposable BeginThemeTakeover();

        /// <summary>
        /// 当前层级下的可见节点快照列表。
        /// </summary>
        IReadOnlyList<EzSongSelectHierarchyNode> CurrentNodes { get; }

        /// <summary>
        /// 当前选中的节点索引（无节点时为 0）。
        /// </summary>
        int SelectedIndex { get; }

        /// <summary>
        /// 当前选中的节点快照（列表为空时为 <see langword="null"/>）。
        /// </summary>
        EzSongSelectHierarchyNode? SelectedNode { get; }

        /// <summary>
        /// 当前选中曲目的详情快照（选中目录或未就绪时为 <see langword="null"/>）。
        /// </summary>
        EzSongSelectHierarchyChartDetail? SelectedChartDetail { get; }

        /// <summary>
        /// 当前视图内的谱面条目数量（不含纯分组标题行）。
        /// </summary>
        int TotalChartsInCurrentView { get; }

        /// <summary>
        /// 面包屑路径文本（例如 <c>Tables &gt; Satellite &gt; sl5</c>）。
        /// </summary>
        string Breadcrumb { get; }

        /// <summary>
        /// 分段后的面包屑路径。
        /// </summary>
        IReadOnlyList<string> BreadcrumbSegments { get; }

        /// <summary>
        /// 当前是否位于根目录。
        /// </summary>
        bool IsAtRoot { get; }

        /// <summary>
        /// 根目录快捷分区入口列表。
        /// </summary>
        IReadOnlyList<EzSongSelectHierarchyRootTab> RootTabs { get; }

        /// <summary>
        /// 当前高亮的根目录快捷分区 Key（无明确归属时可为空字符串）。
        /// </summary>
        string ActiveRootTabKey { get; }

        /// <summary>
        /// 当前排序模式显示文本。
        /// </summary>
        string CurrentSortLabel { get; }

        /// <summary>
        /// 当前键数/模式过滤显示文本。
        /// </summary>
        string CurrentModeFilterLabel { get; }

        /// <summary>
        /// 当前搜索关键词。
        /// </summary>
        string SearchText { get; }

        /// <summary>
        /// 当前分页索引（从 0 开始）。
        /// </summary>
        int PageIndex { get; }

        /// <summary>
        /// 是否存在下一页。
        /// </summary>
        bool HasNextPage { get; }

        /// <summary>
        /// 是否存在上一页。
        /// </summary>
        bool HasPreviousPage { get; }

        /// <summary>
        /// 直接选中指定索引的节点。
        /// </summary>
        void SelectIndex(int index);

        /// <summary>
        /// 相对移动选中项（自动跳过不可选的分组标题行）。
        /// </summary>
        void MoveSelection(int delta);

        /// <summary>
        /// 激活当前选中节点（进入目录、执行随机项、打开缺谱下载或启动游玩）。
        /// </summary>
        void OpenSelected();

        /// <summary>
        /// 选中并激活指定索引的节点。
        /// </summary>
        void OpenIndex(int index);

        /// <summary>
        /// 返回上一级目录；已在根目录时返回 <see langword="false"/>。
        /// </summary>
        bool GoBack();

        /// <summary>
        /// 跳转至指定根目录快捷分区。
        /// </summary>
        void JumpToRootTab(string tabKey);

        /// <summary>
        /// 启动当前选中谱面游玩。
        /// </summary>
        void StartSelectedChart();

        /// <summary>
        /// 切换至同目录的另一个难度节点（并设为当前选中待游玩谱面）。
        /// </summary>
        void SelectSiblingDifficulty(string nodeId);

        /// <summary>
        /// 打开当前缺谱条目的下载链接。
        /// </summary>
        void OpenSelectedDownload();

        /// <summary>
        /// 展开当前选中曲目所在本地目录的全部同文件夹谱面。
        /// </summary>
        void ShowSameFolder();

        /// <summary>
        /// 执行全局文本搜索并进入结果目录。
        /// </summary>
        void Search(string query);

        /// <summary>
        /// 切换排序方式。
        /// </summary>
        void CycleSort();

        /// <summary>
        /// 切换键数/模式过滤。
        /// </summary>
        void CycleModeFilter();

        /// <summary>
        /// 翻至下一页。
        /// </summary>
        bool NextPage();

        /// <summary>
        /// 翻至上一页。
        /// </summary>
        bool PreviousPage();

        /// <summary>
        /// 触发曲库刷新。
        /// </summary>
        void RefreshLibrary();

        /// <summary>
        /// 触发内置难度表同步。
        /// </summary>
        void SyncBuiltinTables();

        /// <summary>
        /// 打开添加难度表 URL 弹窗。
        /// </summary>
        void PromptAddTableUrl();

        /// <summary>
        /// 打开本地难度表文件夹。
        /// </summary>
        void OpenTablesFolder();

        /// <summary>
        /// 选歌界面是否配置了有效的皮肤选歌系统 BGM。
        /// </summary>
        bool HasSkinSelectBgm { get; }

        /// <summary>
        /// 请求触发选歌曲目试听：皮肤系统 BGM 激活时委托其分通道淡入淡出调度。
        /// </summary>
        void RequestThemeSongPreview(string songKey, string? externalPreviewPath = null, double fallbackDurationSec = 10.0);

        /// <summary>
        /// 取消当前正在播放的选曲试听并平滑恢复系统 BGM。
        /// </summary>
        void CancelThemeSongPreview(bool clearCompletedState = false);

        /// <summary>
        /// 抑制或恢复宿主谱面预览音频。
        /// </summary>
        void SetPreviewAudioSuppressed(bool suppressed);

        /// <summary>
        /// 注册或清除进入游玩时的可选全屏决定过渡演出提供者。
        /// </summary>
        void SetPlayerLoaderTransitionProvider(Func<EzSongSelectHierarchyNode, ISongSelectPlayerLoaderTransition?>? provider);

        /// <summary>
        /// 退出选歌界面返回上级屏幕。
        /// </summary>
        void ExitScreen(bool dlbgClosedByCaller = false);
    }

    /// <summary>
    /// 供 <c>MainMenu.OnResuming</c> 识别自定义或脚本选歌屏在退回主菜单时是否已由调用方闭合 DLBG 转场幕布。
    /// </summary>
    public interface ISongSelectDlbgExitState
    {
        bool ExitedWithDlbgCurtain { get; }
    }
}
