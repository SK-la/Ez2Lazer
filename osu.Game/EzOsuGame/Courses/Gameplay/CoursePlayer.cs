// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Screens;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.Ranking;

namespace osu.Game.EzOsuGame.Courses.Gameplay
{
    /// <summary>
    /// 独立 Course 的局内播放器：直接继承 <see cref="Player"/>（不继承 SoloPlayer / SubmittingPlayer），
    /// 通过基类 ScoreManager 保存通过单曲的 DanMode 成绩，并将 Course 关系与末余血回写会话。
    /// </summary>
    public partial class CoursePlayer : Player
    {
        [Cached(typeof(IGameplayLeaderboardProvider))]
        private readonly EmptyGameplayLeaderboardProvider leaderboardProvider = new EmptyGameplayLeaderboardProvider();

        private readonly CourseSession session;
        private readonly CourseCoordinator coordinator;
        private readonly object importCompletionLock = new object();

        /// <summary>后台成绩收集完成后的放行句柄；被丢弃（离场 / 回收）时需放行基类后台任务。</summary>
        private TaskCompletionSource? importCompletion;
        private bool disposed;

        public CoursePlayer(CourseSession session, CourseCoordinator coordinator, PlayerConfiguration? configuration = null)
            : base(configuration)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));

            // 禁 Retry：Course 单曲失败即整场结束，没有原地重开语义。
            Configuration.AllowRestart = false;
        }

        /// <summary>
        /// 经 #107 Seam 注入会话冻结的游玩环境快照：判定 / 血量档在开局前冻结，整场 Course 一致。
        /// </summary>
        protected override GameplayEnvironment? EzGameplayEnvironmentSnapshot => session.FrozenEnvironment;

        [BackgroundDependencyLoader]
        private void load()
        {
            // Player.load 未成功（无效谱面等提前退出）时无局可打，不回报状态。
            if (HealthProcessor == null)
                return;

            // 此处为派生 BDL（基类 load 之后、HUD LoadComplete 之前），是继承残血的唯一合法注入时机：
            // Player.load 内的 HealthProcessor.ApplyBeatmap() 已把血量 Reset 回 1.0，严禁在更早时机注入，
            // 也严禁临时写满血再降回的做法。残血 < 1 时 HealthDisplay.LoadComplete 会自动跳过从 0 充能的开场动画。
            if (session.CarriedHealth < 1.0)
                HealthProcessor.Health.Value = session.CarriedHealth;

            coordinator.NotifyTrackPlaying();
        }

        /// <summary>
        /// 仅通过 Course 成绩导入：通过曲目先写入 DanMode Realm 成绩，再将单曲明细与末余血回写会话；
        /// 失败和中止曲目不导入，避免 failed-score save 意外产生 Course 成绩。
        /// </summary>
        /// <remarks>
        /// 基类经 <c>Task.Run</c> 在后台线程调用本方法；明细收集涉及
        /// <see cref="HealthProcessor"/> 与 <see cref="CourseSession"/> 的主线程状态，
        /// 一律 <see cref="Drawable.Schedule"/> 回主线程执行，避免与 Update 线程的读写竞态。
        /// </remarks>
        protected override async Task ImportScore(Score score)
        {
            var preparation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            lock (importCompletionLock)
            {
                if (disposed)
                    return;

                importCompletion = preparation;
            }

            bool shouldImport = false;

            Schedule(() =>
            {
                try
                {
                    // Failed-score save and aborted plays must not create a local score or Course relation.
                    if (GameplayState.HasPassed && session.State == CourseSessionState.PlayingTrack)
                    {
                        // ScoreManager clones this ScoreInfo into Realm, so mark it before the base import.
                        score.ScoreInfo.DanMode = true;
                        score.ScoreInfo.GameplayEnvironmentSnapshot = session.FrozenEnvironment;
                        shouldImport = true;
                    }
                }
                finally
                {
                    lock (importCompletionLock)
                    {
                        if (ReferenceEquals(importCompletion, preparation))
                            importCompletion = null;
                    }

                    preparation.TrySetResult();
                }
            });

            await preparation.Task.ConfigureAwait(false);

            if (!shouldImport)
                return;

            // Preserve Player's background import behavior after the main-thread pass/state check.
            await Task.Run(() => base.ImportScore(score)).ConfigureAwait(false);

            // ImportScore runs on a worker thread and copies the persisted score ID/hash/replay files back to
            // the detached ScoreInfo. Only after that completes can the Course relation be recorded.
            var collection = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            lock (importCompletionLock)
            {
                if (disposed)
                    return;

                importCompletion = collection;
            }

            Schedule(() =>
            {
                try
                {
                    lock (importCompletionLock)
                    {
                        if (disposed)
                            return;
                    }

                    collectTrackResult(score);
                }
                finally
                {
                    lock (importCompletionLock)
                    {
                        if (ReferenceEquals(importCompletion, collection))
                            importCompletion = null;
                    }
                    collection.TrySetResult();
                }
            });

            await collection.Task.ConfigureAwait(false);
        }

        /// <summary>主线程内完成单曲明细收集与会话回写；非通关或会话已不在游玩态时静默丢弃。</summary>
        private void collectTrackResult(Score score)
        {
            // 失败路径不收集明细：会话即将以 CourseFailed 收尾，也无单曲结算页可展示。
            if (!GameplayState.HasPassed || session.State != CourseSessionState.PlayingTrack)
                return;

            var entry = session.CurrentTrackEntry;

            coordinator.NotifyTrackCompleted(new CourseTrackResult
            {
                Order = session.CurrentTrackIndex + 1,
                BeatmapMd5 = entry?.BeatmapMd5 ?? score.ScoreInfo.BeatmapInfo?.MD5Hash ?? string.Empty,
                ScoreId = score.ScoreInfo.ID,
                ScoreHash = score.ScoreInfo.Hash,
                State = CourseTrackState.Passed,
                Snapshot = entry?.Snapshot ?? new CourseBeatmapSnapshot(),
                TotalScore = score.ScoreInfo.TotalScore,
                Accuracy = score.ScoreInfo.Accuracy,
                Rank = score.ScoreInfo.Rank,
                MaxCombo = score.ScoreInfo.MaxCombo,
                Date = DateTimeOffset.Now,
                StartHealth = session.CarriedHealth,
                EndHealth = HealthProcessor.Health.Value,
                Statistics = new Dictionary<HitResult, int>(score.ScoreInfo.Statistics),
                MaximumStatistics = new Dictionary<HitResult, int>(score.ScoreInfo.MaximumStatistics),
                // ScoreInfo 在设置 Mods 时会同步维护 Newtonsoft 形态的 ModsJson（与本地存档解析路径一致）。
                ModsJson = score.ScoreInfo.ModsJson,
            });
        }

        /// <summary>
        /// Course 专属单曲结算路由：优先消费 5/5 注入的专属结算页工厂，未注入时回退常规单曲结算屏。
        /// </summary>
        /// <remarks>
        /// 基类结算推进中的快速轮换 / 心流跳过分支对 Course 不生效：
        /// Course 不经 EzQuickRotationGameplayLauncher 启动（快速轮换会话不活跃），
        /// 卡片舞台也不在 SoloSongSelect 父链上（<c>EzFlowMode.ShouldSkipResults</c> 的两条 skip 前置均不成立）。
        /// </remarks>
        protected override ResultsScreen CreateResults(ScoreInfo score)
        {
            return coordinator.TrackResultsScreenFactory?.Invoke(score) ?? new SoloResultsScreen(score);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            bool result = base.OnExiting(e);

            // 退出被取消时不收尾：玩家仍在本局。
            // GameplayState 为 null = 局内加载未完成（谱面缺失 / 损坏等）提前离场，
            // 此时同样按主动退出收尾，防止会话卡死在 LoadingTrack 导致无法重开。
            // 两条收尾路径都触发 ResetSessionAndHealth，防止残血残留到下一局。
            if (!result)
            {
                if (GameplayState is { HasFailed: true, HasPassed: false })
                    coordinator.NotifyTrackFailed();
                else if (GameplayState == null || GameplayState is { HasPassed: false })
                    coordinator.NotifyAborted();
            }

            return result;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                // 回收会清掉未执行的 Schedule；放行基类后台任务，避免 prepare 任务永久挂起。
                lock (importCompletionLock)
                {
                    disposed = true;
                    importCompletion?.TrySetResult();
                    importCompletion = null;
                }
            }

            base.Dispose(isDisposing);
        }
    }
}
