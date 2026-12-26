// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Carousel;
using osu.Game.Overlays;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Select;
using osu.Game.Screens.Select.Filter;

namespace osu.Game.EzOsuGame.Screens.Select
{
    /// <summary>
    /// 选歌进入 <see cref="osu.Game.Screens.Play.PlayerLoader"/> 时的可选全屏决定切入过渡契约。
    /// </summary>
    public interface ISongSelectPlayerLoaderTransition
    {
        /// <summary>
        /// 挂载于 <see cref="osu.Game.Screens.Play.PlayerLoader"/> 最顶层的全屏过渡 Drawable。
        /// </summary>
        Drawable Overlay { get; }

        /// <summary>
        /// 决定演出是否已播放完成（或被用户快进跳过），允许立即推入已就绪的游玩界面。
        /// </summary>
        bool IsReadyToEnterGameplay { get; }

        /// <summary>
        /// 当后台游玩实例加载完成时通知过渡演出。
        /// </summary>
        void OnPlayerReady();

        /// <summary>
        /// 当用户在过渡期间取消进图并返回选歌时通知过渡演出（用于停止决定音效等）。
        /// </summary>
        void OnCancelled();
    }

    /// <summary>
    /// 选歌主题皮肤（含 <c>.csx</c> 脚本皮肤）与 <see cref="SongSelect"/> 宿主之间的受控桥接契约。
    /// </summary>
    /// <remarks>
    /// 由 <see cref="SongSelect"/> 实现并缓存至依赖树，供选歌视觉层复用官方筛选/排序/分组、
    /// 防抖选曲、音频试听、Mod/收藏集/预览弹窗与本地成绩缓存，而不复制平行状态机。
    /// </remarks>
    [Cached]
    public interface ISongSelectThemeHost
    {
        /// <summary>
        /// 当前是否已有选歌主题接管了默认主视觉与输入。
        /// </summary>
        bool IsThemeTakeoverActive { get; }

        /// <summary>
        /// 选歌屏幕当前是否处于前台活跃状态（非主菜单后台预加载、非退屏/进入游玩挂起态）。
        /// </summary>
        bool IsScreenActive { get; }

        /// <summary>
        /// 当选歌屏幕前台活跃态变化时触发。
        /// </summary>
        event Action<bool>? ScreenActiveChanged;

        /// <summary>
        /// 当筛选、排序或分组后的可见列表更新时触发。
        /// </summary>
        event Action? ItemsChanged;

        /// <summary>
        /// 当本地成绩缓存失效（例如从游玩或结算返回选歌）时触发。
        /// </summary>
        event Action? LocalScoresInvalidated;

        /// <summary>
        /// 申请接管默认选歌主视觉、底栏与默认卡片输入，同时保活后台筛选引擎。
        /// 释放返回的句柄后自动还原默认选歌界面。
        /// </summary>
        IDisposable BeginThemeTakeover();

        /// <summary>
        /// 获取当前筛选/排序/分组后的轮播条目只读快照。
        /// </summary>
        IReadOnlyList<CarouselItem> GetCarouselItems();

        /// <summary>
        /// 当前匹配的谱面数量。
        /// </summary>
        int MatchedBeatmapsCount { get; }

        /// <summary>
        /// 轮播是否正在执行筛选。
        /// </summary>
        bool IsFiltering { get; }

        /// <summary>
        /// 轮播当前选中的分组谱面。
        /// </summary>
        GroupedBeatmap? CurrentGroupedBeatmap { get; }

        /// <summary>
        /// 当前生效的筛选条件快照。
        /// </summary>
        FilterCriteria? CurrentCriteria { get; }

        /// <summary>
        /// 选中指定分组谱面（沿用宿主防抖与试听链路）。
        /// </summary>
        void SelectBeatmap(GroupedBeatmap groupedBeatmap);

        /// <summary>
        /// 按谱面信息选中（供同曲包切难度等操作使用）。
        /// </summary>
        void SelectBeatmapInfo(BeatmapInfo beatmap, GroupDefinition? group = null);

        /// <summary>
        /// 激活轮播条目（展开/收起分组或曲包，或启动选中谱面）。
        /// </summary>
        void ActivateItem(CarouselItem item);

        /// <summary>
        /// 进入目标谱面游玩（沿用宿主 <c>SelectAndRun</c> 与 <c>OnStart</c>）。
        /// </summary>
        void StartBeatmap(BeatmapInfo beatmap);

        /// <summary>
        /// 随机下一首。
        /// </summary>
        bool NextRandom();

        /// <summary>
        /// 返回上一首随机谱面。
        /// </summary>
        bool PreviousRandom();

        /// <summary>
        /// 当前搜索词（与 <see cref="FilterControl"/> 双向同步）。
        /// </summary>
        string SearchText { get; set; }

        /// <summary>
        /// 当前排序模式。
        /// </summary>
        SortMode SortMode { get; set; }

        /// <summary>
        /// 当前排序方向。
        /// </summary>
        SortDirection SortDirection { get; set; }

        /// <summary>
        /// 当前分组模式。
        /// </summary>
        GroupMode GroupMode { get; set; }

        /// <summary>
        /// 当前收藏集过滤名称（空字符串表示全部）。
        /// </summary>
        string CollectionFilter { get; set; }

        /// <summary>
        /// 当前规则集下的键数 / CS 过滤集合（空集合表示不限，例如 Mania 模式下 <c>[8]</c> 对应 SP、<c>[16]</c> 对应 DP）。
        /// </summary>
        IReadOnlyList<int> KeyModeFilter { get; set; }

        /// <summary>
        /// 获取当前全部本地收藏集名称（按名称排序）。
        /// </summary>
        IReadOnlyList<string> GetCollectionNames();

        /// <summary>
        /// 打开原生 Mod 选择面板。
        /// </summary>
        void OpenModSelect();

        /// <summary>
        /// 打开原生收藏集管理弹窗。
        /// </summary>
        void OpenManageCollections();

        /// <summary>
        /// 切换 Ez 谱面预览浮层。
        /// </summary>
        void ToggleBeatmapPreview();

        /// <summary>
        /// 是否处于可编辑状态并进入谱面编辑器。
        /// </summary>
        void EditBeatmap(BeatmapInfo beatmap);

        /// <summary>
        /// 请求删除指定谱面集（弹出原生确认框）。
        /// </summary>
        void DeleteBeatmapSet(BeatmapSetInfo beatmapSet);

        /// <summary>
        /// 恢复指定谱面集中全部被隐藏的难度。
        /// </summary>
        void RestoreAllHidden(BeatmapSetInfo beatmapSet);

        /// <summary>
        /// 查看指定成绩的结算页或回放。
        /// </summary>
        void PresentScore(ScoreInfo score, ScorePresentType presentType = ScorePresentType.Results);

        /// <summary>
        /// 退出选歌界面返回上级屏幕。
        /// </summary>
        void ExitScreen();

        /// <summary>
        /// 从单次批查缓存获取指定谱面在当前规则集下的本地最佳成绩摘要。
        /// </summary>
        EzSongSelectLocalScoreSummary? GetLocalBestScore(Guid beatmapId);

        /// <summary>
        /// 获取当前规则集下的本地玩家汇总（含估算 Total DJ Point 与游玩统计）。
        /// </summary>
        EzSongSelectPlayerSummary GetPlayerSummary();

        /// <summary>
        /// 强制清空本地成绩缓存，下次读取时重新批查。
        /// </summary>
        void InvalidateLocalScoreCache();

        /// <summary>
        /// 注册或清除进入游玩时的可选 <see cref="osu.Game.Screens.Play.PlayerLoader"/> 全屏决定演出提供者。
        /// 仅在主题接管态且非快速重开时生效；退出或释放接管时应传 <see langword="null"/> 清除。
        /// </summary>
        void SetPlayerLoaderTransitionProvider(Func<BeatmapInfo, ISongSelectPlayerLoaderTransition?>? provider);
    }
}
