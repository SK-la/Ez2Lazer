// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Mods;

namespace osu.Game.EzOsuGame.Courses.Gameplay
{
    /// <summary>
    /// 一次独立 Course 运行的会话状态枚举；流转只经 <see cref="CourseCoordinator"/>。
    /// </summary>
    public enum CourseSessionState
    {
        /// <summary>无活跃会话。</summary>
        Idle,

        /// <summary>会话已建立（环境 / Mod 已冻结），在卡片舞台等待开曲。</summary>
        StageReady,

        /// <summary>已请求开局某一曲，正在准备。</summary>
        Preparing,

        /// <summary>正在加载 / 推入该曲的 <see cref="CoursePlayer"/>。</summary>
        LoadingTrack,

        /// <summary>该曲局内游玩中。</summary>
        PlayingTrack,

        /// <summary>单曲通关，单曲结算页展示中。</summary>
        TrackResults,

        /// <summary>全曲通关，聚合成绩已落盘，总成绩页展示中。</summary>
        CourseCleared,

        /// <summary>中途 Fail（血量归零），会话结束。</summary>
        CourseFailed,

        /// <summary>任意路径主动退出，会话中止。</summary>
        Aborted,
    }

    /// <summary>
    /// 独立 Course 的活跃运行态：持有卡组定义、冻结的游玩环境 / Mod 快照、曲目进度、
    /// 跨曲继承的余血与已收集的单曲明细。所有可变状态只由 <see cref="CourseCoordinator"/> 推进。
    /// </summary>
    public sealed class CourseSession
    {
        private readonly HashSet<int> completedTrackIndexes = new HashSet<int>();
        private readonly List<CourseTrackResult> trackResults = new List<CourseTrackResult>();

        public CourseSession(CourseDefinition definition, GameplayEnvironment frozenEnvironment, IReadOnlyList<Mod> frozenMods)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            FrozenEnvironment = frozenEnvironment ?? throw new ArgumentNullException(nameof(frozenEnvironment));
            FrozenMods = frozenMods ?? throw new ArgumentNullException(nameof(frozenMods));

            State = CourseSessionState.StageReady;
            CarriedHealth = 1.0;
        }

        /// <summary>本会话的卡组定义。</summary>
        public CourseDefinition Definition { get; }

        /// <summary>建卡组时的内容哈希（通关成绩与卡组版本对齐用）。</summary>
        public string ContentHash => Definition.ContentHash;

        /// <summary>开局前冻结的游玩环境快照，经 <c>Player.EzGameplayEnvironmentSnapshot</c> Seam 注入局内。</summary>
        public GameplayEnvironment FrozenEnvironment { get; }

        /// <summary>开局前冻结的 Mod 列表（深拷贝，与外部请求隔离）。</summary>
        public IReadOnlyList<Mod> FrozenMods { get; }

        /// <summary>当前状态机状态；仅 <see cref="CourseCoordinator"/> 可推进。</summary>
        public CourseSessionState State { get; internal set; }

        /// <summary>当前曲目索引（0 起序；结算返回推进到下一曲）。</summary>
        public int CurrentTrackIndex { get; internal set; }

        /// <summary>已通关曲目的索引集合。</summary>
        public IReadOnlyCollection<int> CompletedTrackIndexes => completedTrackIndexes;

        /// <summary>跨曲继承的余血（上一曲 <see cref="CourseTrackResult.EndHealth"/>；收尾路径归位 1.0）。</summary>
        public double CarriedHealth { get; internal set; }

        /// <summary>已收集的单曲明细（按完成顺序追加）。</summary>
        public IReadOnlyList<CourseTrackResult> TrackResults => trackResults;

        /// <summary>当前曲目的卡组条目；索引越界时返回 <see langword="null"/>（正常流转内恒有值）。</summary>
        public CourseTrackEntry? CurrentTrackEntry =>
            CurrentTrackIndex >= 0 && CurrentTrackIndex < Definition.Tracks.Count
                ? Definition.Tracks[CurrentTrackIndex]
                : null;

        /// <summary>全部曲目是否都已通关。</summary>
        public bool IsAllTracksCompleted => completedTrackIndexes.Count >= Definition.Tracks.Count;

        /// <summary>收录一首通关单曲的明细，并把跨曲余血推进到该曲末余血；仅 <see cref="CourseCoordinator"/> 调用。</summary>
        internal void AddTrackResult(CourseTrackResult result)
        {
            trackResults.Add(result);
            completedTrackIndexes.Add(result.Order - 1);
            CarriedHealth = result.EndHealth;
        }
    }
}
