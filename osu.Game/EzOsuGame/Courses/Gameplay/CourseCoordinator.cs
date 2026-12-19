// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking;

namespace osu.Game.EzOsuGame.Courses.Gameplay
{
    /// <summary>
    /// Course 会话与 UI 层的解耦导航契约；由卡片舞台 / 结算页装配（4/5、5/5）。
    /// </summary>
    public interface ICourseNavigation
    {
        /// <summary>加载并推入指定曲目的 <see cref="CoursePlayer"/>（含 PlayerLoader 异步加载流程）。</summary>
        void LoadTrack(CourseSession session, int trackIndex);

        /// <summary>最后一曲结算返回并聚合落盘后，进入总成绩页。</summary>
        void EnterCourseResults(CourseSession session, CourseRunResult run);
    }

    /// <summary>
    /// 独立 Course 的核心运行态编排：严格状态机（StageReady → LoadingTrack → PlayingTrack → TrackResults → …），
    /// 拥有环境 / Mod 冻结、禁用 Mod 硬拦截、跨曲血量链、4 大血量重置点与通关聚合落盘。
    /// </summary>
    /// <remarks>
    /// 所有状态推进只经本类公共方法；单曲结算页入口走 <see cref="TrackResultsScreenFactory"/>（由
    /// CoursePlayer.CreateResults 消费），避免与基类结算推屏形成双跳。
    /// </remarks>
    public sealed class CourseCoordinator
    {
        private readonly Func<GameplayEnvironment>? environmentProvider;
        private readonly Action<CourseRunResult>? runPersister;
        private Guid activeRunId;

        /// <summary>UI 导航回调（4/5 装配 <see cref="ICourseNavigation.LoadTrack"/>，5/5 装配总成绩页）。</summary>
        public ICourseNavigation? Navigation { get; set; }

        /// <summary>
        /// 单曲结算页工厂（5/5 注入专属结算页）；未注入时 CoursePlayer 回退常规单曲结算屏。
        /// </summary>
        public Func<ScoreInfo, ResultsScreen>? TrackResultsScreenFactory { get; set; }

        /// <summary>当前活跃会话；已收尾（通关 / 失败 / 中止）的会话保留到下次 BeginSession 覆盖。</summary>
        public CourseSession? Session { get; private set; }

        /// <summary>当前 Course 会话使用的持久化运行标识。</summary>
        public Guid CurrentRunId => activeRunId;

        /// <param name="environmentProvider">
        /// 游玩环境冻结来源；未提供时回退 <see cref="GlobalConfigStore.EzConfig"/> 的实时配置（按开局规则集取档）。
        /// </param>
        /// <param name="runPersister">
        /// 运行快照与通关聚合成绩的落盘回调（UI 装配 CourseStore.SaveRunResult）；未提供时结果只保留在内存。
        /// </param>
        public CourseCoordinator(Func<GameplayEnvironment>? environmentProvider = null, Action<CourseRunResult>? runPersister = null)
        {
            this.environmentProvider = environmentProvider;
            this.runPersister = runPersister;
        }

        /// <summary>
        /// 建立新会话：硬拦截禁用 Mod，冻结游玩环境与 Mod 列表，归位血量后进入 <see cref="CourseSessionState.StageReady"/>。
        /// </summary>
        /// <exception cref="InvalidOperationException">已存在未收尾会话，或请求 Mod 中含禁用项。</exception>
        public CourseSession BeginSession(CourseDefinition definition, IReadOnlyList<Mod> requestedMods, RulesetInfo? ruleset = null)
        {
            if (Session != null && Session.State is not (CourseSessionState.CourseCleared or CourseSessionState.CourseFailed or CourseSessionState.Aborted))
                throw new InvalidOperationException("已有进行中的 Course 会话，重开前必须先经失败 / 退出收尾。");

            Mod? offending = CourseModValidator.FindDisabled(requestedMods);
            if (offending != null)
                throw new InvalidOperationException($"Course 禁用的 Mod：{offending.Name}（{offending.Acronym}）。");

            // 冻结游玩环境与 Mods：局内一律读冻结值，不再回读全局配置（GameplayEnvironment 为不可变 record）。
            var baseEnvironment = environmentProvider?.Invoke() ?? GlobalConfigStore.EzConfig.GetGameplayEnvironment(ruleset);
            var environment = CourseDanPresetResolver.ApplyTo(baseEnvironment, definition.DanPreset);
            var frozenMods = requestedMods.Select(m => m.DeepClone()).ToArray();

            Session = new CourseSession(definition, environment, frozenMods);
            activeRunId = Guid.NewGuid();
            ResetSessionAndHealth(); // 重置点 1：新开局前
            return Session;
        }

        /// <summary>
        /// 从卡片舞台请求开局某一曲：校验索引后推进 <c>StageReady → Preparing → LoadingTrack</c>，并经导航回调推入播放器。
        /// </summary>
        /// <exception cref="InvalidOperationException">状态不允许，或该曲目已通关（Course 内不可重打）。</exception>
        public void RequestStartTrack(int trackIndex)
        {
            var session = requireActiveSession();

            if (session.State != CourseSessionState.StageReady)
                throw new InvalidOperationException($"状态 {session.State} 不允许开局曲目。");

            if (trackIndex < 0 || trackIndex >= session.Definition.Tracks.Count)
                throw new ArgumentOutOfRangeException(nameof(trackIndex));

            if (session.CompletedTrackIndexes.Contains(trackIndex))
                throw new InvalidOperationException("该曲目已通关，Course 内不可重打。");

            session.CurrentTrackIndex = trackIndex;
            session.State = CourseSessionState.Preparing;
            session.State = CourseSessionState.LoadingTrack;

            Navigation?.LoadTrack(session, trackIndex);
        }

        /// <summary>CoursePlayer 进入游玩时回报：<c>LoadingTrack → PlayingTrack</c>。</summary>
        public void NotifyTrackPlaying()
        {
            var session = requireActiveSession();

            if (session.State != CourseSessionState.LoadingTrack)
                throw new InvalidOperationException($"状态 {session.State} 不允许进入游玩回报。");

            session.State = CourseSessionState.PlayingTrack;
        }

        /// <summary>单曲通关回报（CoursePlayer.ImportScore 收集明细与末余血）：<c>PlayingTrack → TrackResults</c>。</summary>
        public void NotifyTrackCompleted(CourseTrackResult result)
        {
            var session = requireActiveSession();

            if (session.State != CourseSessionState.PlayingTrack)
                throw new InvalidOperationException($"状态 {session.State} 不允许收单曲成绩。");

            session.AddTrackResult(result);
            session.State = CourseSessionState.TrackResults;
            persistRunSnapshot(session, CourseRunStatus.InProgress);
        }

        /// <summary>
        /// 单曲结算页返回：非全通则推进索引回到 <see cref="CourseSessionState.StageReady"/>；
        /// 全通则聚合落盘、进入 <see cref="CourseSessionState.CourseCleared"/>、归位血量并导航到总成绩页。
        /// </summary>
        public void NotifyTrackResultsReturned()
        {
            var session = requireActiveSession();

            if (session.State != CourseSessionState.TrackResults)
                throw new InvalidOperationException($"状态 {session.State} 不允许结算返回。");

            if (session.IsAllTracksCompleted)
            {
                var run = persistClearedRun(session);

                session.State = CourseSessionState.CourseCleared;
                ResetSessionAndHealth(); // 重置点 2：全曲通关落盘后

                Navigation?.EnterCourseResults(session, run);
            }
            else
            {
                session.CurrentTrackIndex++;
                session.State = CourseSessionState.StageReady;
            }
        }

        /// <summary>
        /// 中途 Fail（血量归零）回报：结束会话进入 <see cref="CourseSessionState.CourseFailed"/>，不退回置灰舞台。
        /// 幂等：已收尾的会话重复回报安全。
        /// </summary>
        public void NotifyTrackFailed()
        {
            if (Session == null)
                return;

            if (Session.State is not (CourseSessionState.Preparing or CourseSessionState.LoadingTrack or CourseSessionState.PlayingTrack))
                return;

            persistTerminalRun(Session, CourseRunStatus.Failed);
            Session.State = CourseSessionState.CourseFailed;
            ResetSessionAndHealth(); // 重置点 3：中途 Fail / 血量归零后
        }

        /// <summary>
        /// 任意路径主动退出（中途退出 / 暂停退出 / 进行中离开卡片舞台）回报：
        /// 进入 <see cref="CourseSessionState.Aborted"/>。幂等：已收尾的会话重复回报安全。
        /// </summary>
        public void NotifyAborted()
        {
            if (Session == null)
                return;

            if (Session.State is not (CourseSessionState.StageReady or CourseSessionState.Preparing or CourseSessionState.LoadingTrack
                    or CourseSessionState.PlayingTrack or CourseSessionState.TrackResults))
                return;

            persistTerminalRun(Session, CourseRunStatus.Aborted);
            Session.State = CourseSessionState.Aborted;
            ResetSessionAndHealth(); // 重置点 4：任意路径主动退出
        }

        /// <summary>
        /// 4 大血量重置点（新开局前 / 全曲通关落盘后 / 中途 Fail 后 / 主动退出后）的统一入口：归位血量 1.0，
        /// 防止中途退出后下一局残留残血。
        /// </summary>
        private void ResetSessionAndHealth()
        {
            if (Session != null)
                Session.CarriedHealth = 1.0;
        }

        /// <summary>全曲通关聚合并将同一 RunId 的 in-progress 关系推进为 cleared。</summary>
        private CourseRunResult persistClearedRun(CourseSession session)
        {
            var run = createRunSnapshot(session, CourseRunStatus.Cleared);

            runPersister?.Invoke(run);

            return run;
        }

        /// <summary>通过曲目后立即追加 in-progress 快照，确保已导入成绩的 Course 关系可恢复。</summary>
        private void persistRunSnapshot(CourseSession session, CourseRunStatus status)
        {
            var run = createRunSnapshot(session, status);
            runPersister?.Invoke(run);
        }

        /// <summary>失败 / 中止时封存已有通过曲目；当前失败或未完成曲目不会被加入轨道。</summary>
        private void persistTerminalRun(CourseSession session, CourseRunStatus status)
        {
            if (session.TrackResults.Count == 0)
                return;

            var run = createRunSnapshot(session, status);
            if (status == CourseRunStatus.Failed)
                run.FailedTrackIndex = session.CurrentTrackIndex + 1;

            runPersister?.Invoke(run);
        }

        private CourseRunResult createRunSnapshot(CourseSession session, CourseRunStatus status)
        {
            var run = CourseResultAggregator.Aggregate(session.Definition, session.TrackResults, DateTimeOffset.Now, activeRunId);
            run.Status = status;
            run.EnvironmentSnapshotJson = JsonConvert.SerializeObject(session.FrozenEnvironment);
            return run;
        }

        private CourseSession requireActiveSession() =>
            Session ?? throw new InvalidOperationException("尚无活跃的 Course 会话。");
    }
}
