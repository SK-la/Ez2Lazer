// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Development;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Extensions;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Database;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.Skills.Dan;
using osu.Game.EzOsuGame.Skills.Mina;
using osu.Game.EzOsuGame.Skills.PPP;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.SkillTag.KeyPattern;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.EzOsuGame.Skills.SSR;
using osu.Game.EzOsuGame.Startup;
using osu.Game.Online.API;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Performance;
using osu.Game.Rulesets;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Screens.Play;
using Realms;

namespace osu.Game.Database
{
    /// <summary>
    /// Performs background updating of data stores at startup.
    /// </summary>
    public partial class BackgroundDataStoreProcessor : Component
    {
        protected Task ProcessingTask { get; private set; } = null!;

        /// <summary>
        /// Whether the initial startup processing pass has completed (success, failure, or skipped).
        /// </summary>
        public bool IsStartupProcessingFinished { get; private set; }

        /// <summary>
        /// Fired on the update thread once when <see cref="IsStartupProcessingFinished"/> becomes true.
        /// </summary>
        public event Action? StartupProcessingFinished;

        private void markStartupProcessingFinished()
        {
            if (IsStartupProcessingFinished)
                return;

            IsStartupProcessingFinished = true;
            EzStartupTrace.Log("BDSP finished");
            StartupProcessingFinished?.Invoke();
        }

        [Resolved]
        private RulesetStore rulesetStore { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [Resolved]
        private ScoreManager scoreManager { get; set; } = null!;

        [Resolved]
        private RealmAccess realmAccess { get; set; } = null!;

        [Resolved]
        private IBeatmapUpdater beatmapUpdater { get; set; } = null!;

        [Resolved]
        private IBindable<WorkingBeatmap> gameBeatmap { get; set; } = null!;

        [Resolved]
        private ILocalUserPlayInfo? localUserPlayInfo { get; set; }

        [Resolved]
        private IHighPerformanceSessionManager? highPerformanceSessionManager { get; set; }

        [Resolved]
        private INotificationOverlay? notificationOverlay { get; set; }

        /// <summary>
        /// [Ez] 全量成绩重算的 Session 入口（选歌右键同款）。
        /// </summary>
        [Resolved]
        private IEzReplaySession? ezReplaySession { get; set; }

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private Storage storage { get; set; } = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private EzMinaUnit ezBeatmapMinaComputer { get; set; } = null!;

        [Resolved]
        private EzPPPUnit ezBeatmapPPPComputer { get; set; } = null!;

        [Resolved]
        private EzChartSkillStore skillStore { get; set; } = null!;

        [Resolved]
        private EzSSRUnit ezSSRUnit { get; set; } = null!;

        [Resolved]
        private EzKeyPatternUnit ezKeyPatternUnit { get; set; } = null!;

        [Resolved]
        private EzCSIUnit ezCSIUnit { get; set; } = null!;

        [Resolved]
        private EzDanUnit chartDanUnit { get; set; } = null!;

        [Resolved]
        private EzSkillProvider skillProvider { get; set; } = null!;

        private LocalCachedBeatmapMetadataSource localMetadataSource = null!;

        private readonly Lock ezRealmMetadataBackfillLock = new Lock();
        private bool ezRealmMetadataBackfillQueued;

        private ProgressNotification? ezRealmMaintenancePrepNotification;
        private bool ezRealmMaintenanceStageNotificationPosted;

        /// <summary>
        /// Request that arrived while a backfill was already running. Kept (rather than dropped) so
        /// "a version bump is recomputed on the next launch" holds even when the startup pass loses the
        /// race with a manual queue. Merged with any earlier deferred request; drained by the running
        /// task before it releases the slot.
        /// </summary>
        private EzAnalysisSystem? deferredEzAnalysisSystem;

        private bool deferredEzRealmMetadataForceAll;

        protected virtual int TimeToSleepDuringGameplay => 30000;

        /// <summary>
        /// How long to wait for the API to finish connecting before giving up on online metadata lookups for this run.
        /// </summary>
        protected virtual int APISettleTimeout => 30000;

        protected virtual bool SkipProcessing => DebugUtils.IsNUnitRunning;

        /// <summary>
        /// 进主循环前等待，避免选歌刚出现就遭遇 Ez/官方 backfill 的 Invalidate/Replace 风暴。
        /// 默认 0（<see cref="EzStartupTuning.BdspStartupBackfillDelaySeconds"/>）以便在 intro 期间消化 Realm 写入。
        /// 测试覆写为 <see cref="TimeSpan.Zero"/>；开发期可增大该值做 A/B 对比。
        /// </summary>
        protected virtual TimeSpan StartupBackfillDelay => TimeSpan.FromSeconds(EzStartupTuning.BdspStartupBackfillDelaySeconds);

        /// <summary>
        /// Whether Ez Realm metadata backfill is currently running (startup or manual queue).
        /// </summary>
        public bool IsEzRealmMetadataBackfillRunning
        {
            get
            {
                lock (ezRealmMetadataBackfillLock)
                    return ezRealmMetadataBackfillQueued;
            }
        }

        public bool IsEzScoreRecalculationRunning
        {
            get
            {
                lock (ezScoreRecalculationLock)
                    return ezScoreRecalculationQueued;
            }
        }

        /// <summary>
        /// Queue Ez Realm metadata backfill (Tag / SunnySR / PP / Mina) on a background thread.
        /// </summary>
        /// <param name="forceAll">When true, clears persisted values first so all supported beatmaps are recomputed.</param>
        public EzDataRebuildDispatchResult QueueEzRealmMetadataBackfill(bool forceAll = false) => QueueEzRealmMetadataRebuild(EzAnalysisSystem.All, forceAll);

        /// <summary>
        /// Queue scoped Ez Realm metadata rebuild on a background thread.
        /// </summary>
        public EzDataRebuildDispatchResult QueueEzRealmMetadataRebuild(EzAnalysisSystem scope, bool forceAll)
        {
            if (!tryBeginEzRealmMetadataBackfill())
            {
                deferEzRealmMetadataRebuild(scope, forceAll);
                Logger.Log($"Ez Realm metadata backfill is already running; deferring {scope} (forceAll={forceAll}) to the end of that run.");
                return EzDataRebuildDispatchResult.AlreadyRunning;
            }

            Task.Factory.StartNew(() => runEzRealmMetadataBackfillTask(scope, forceAll), TaskCreationOptions.LongRunning);

            return EzDataRebuildDispatchResult.Queued;
        }

        /// <summary>
        /// Runs one scoped backfill, then drains anything deferred while it ran, repeating until nothing
        /// is pending. Requests therefore pile up as a union of scopes instead of being discarded.
        /// </summary>
        private void runEzRealmMetadataBackfillTask(EzAnalysisSystem scope, bool forceAll)
        {
            beginEzRealmMaintenancePrepNotification();

            try
            {
                using (skillProvider.DeferSongSelectSkillFilterNotifications())
                {
                    while (true)
                    {
                        try
                        {
                            if (forceAll)
                                clearEzRealmMetadata(scope);

                            runEzRealmMetadataBackfill(scope);
                        }
                        catch (Exception e)
                        {
                            // A failing scope must not strand the ones deferred behind it.
                            Logger.Log($"Ez Realm metadata backfill failed: {e}");
                        }

                        if (!finishEzRealmMetadataBackfillOrTakeDeferred(out scope, out forceAll))
                            return;
                    }
                }
            }
            finally
            {
                finishEzRealmMaintenancePrepNotification();
                endEzRealmMetadataBackfill();
            }
        }

        private void beginEzRealmMaintenancePrepNotification()
        {
            ezRealmMaintenanceStageNotificationPosted = false;

            if (notificationOverlay == null)
                return;

            ezRealmMaintenancePrepNotification = showProgressNotification(
                1,
                EzAnalysisNotificationStrings.MAINTENANCE_PREP_RUNNING,
                EzAnalysisNotificationStrings.MAINTENANCE_PREP_COMPLETED,
                dismissOverlappingPrep: false);
        }

        private void dismissEzRealmMaintenancePrepNotification()
        {
            var notification = ezRealmMaintenancePrepNotification;
            ezRealmMaintenancePrepNotification = null;

            if (notification == null)
                return;

            Schedule(notification.CompleteSilently);
        }

        private void finishEzRealmMaintenancePrepNotification()
        {
            if (ezRealmMaintenanceStageNotificationPosted)
            {
                dismissEzRealmMaintenancePrepNotification();
                return;
            }

            if (ezRealmMaintenancePrepNotification == null)
                return;

            dismissEzRealmMaintenancePrepNotification();

            Schedule(() =>
            {
                notificationOverlay?.Post(new SimpleNotification
                {
                    Text = EzAnalysisNotificationStrings.MAINTENANCE_NOTHING_PENDING,
                });
            });
        }

        /// <summary>
        /// Records <paramref name="scope"/> as the deferred request, unioned with any already deferred.
        /// Caller must not hold <see cref="ezRealmMetadataBackfillLock"/>.
        /// </summary>
        private void deferEzRealmMetadataRebuild(EzAnalysisSystem scope, bool forceAll)
        {
            lock (ezRealmMetadataBackfillLock)
            {
                deferredEzAnalysisSystem = deferredEzAnalysisSystem == null
                    ? scope
                    : deferredEzAnalysisSystem.Value | scope;

                deferredEzRealmMetadataForceAll |= forceAll;
            }
        }

        /// <summary>
        /// Atomically takes the deferred request if there is one. Otherwise releases the running slot as
        /// part of the same lock, so a request arriving right now starts a fresh task instead of being
        /// deferred into a task that is already exiting.
        /// </summary>
        private bool finishEzRealmMetadataBackfillOrTakeDeferred(out EzAnalysisSystem scope, out bool forceAll)
        {
            lock (ezRealmMetadataBackfillLock)
            {
                if (deferredEzAnalysisSystem == null)
                {
                    ezRealmMetadataBackfillQueued = false;
                    scope = default;
                    forceAll = false;
                    return false;
                }

                scope = deferredEzAnalysisSystem.Value;
                forceAll = deferredEzRealmMetadataForceAll;
                deferredEzAnalysisSystem = null;
                deferredEzRealmMetadataForceAll = false;
                return true;
            }
        }

        private bool tryBeginEzRealmMetadataBackfill()
        {
            lock (ezRealmMetadataBackfillLock)
            {
                if (ezRealmMetadataBackfillQueued)
                    return false;

                ezRealmMetadataBackfillQueued = true;
                return true;
            }
        }

        private void endEzRealmMetadataBackfill()
        {
            lock (ezRealmMetadataBackfillLock)
                ezRealmMetadataBackfillQueued = false;

            // Raised off the update thread, after the whole drain loop (including deferred scopes) has finished.
            // Consumers use it to notice that chart-side rows they were waiting on now exist.
            EzRealmMetadataBackfillFinished?.Invoke();
        }

        /// <summary>
        /// Raised once an Ez Realm metadata backfill (startup or queued) has fully drained, including any scopes
        /// deferred into that run. Fires on the worker thread.
        /// </summary>
        public event Action? EzRealmMetadataBackfillFinished;

        private readonly Lock ezScoreRecalculationLock = new Lock();
        private bool ezScoreRecalculationQueued;

        /// <summary>
        /// [Ez] Realm 维护：全量成绩重算（修复被错误后台转换破坏的本地成绩）。
        /// <list type="bullet">
        /// <item>mania 且有 replay：Session ForStored 重算（与选歌右键「原始环境重算」同款路径）。</item>
        /// <item>stable legacy 且无 replay：重走干净的官方 <see cref="StandardisedScoreMigrationTools.UpdateFromLegacy(ScoreInfo, WorkingBeatmap)"/>（从 LegacyTotalScore 重转，修复被写坏的 Total/Acc/Rank）。</item>
        /// <item>嵌入 Ez 模式但无 replay：跳过（官方算法不理解 Ez 判定语义，重算只会二次破坏）。</item>
        /// <item>其余：官方 <see cref="ScoreManager.Recalculate"/>。</item>
        /// </list>
        /// </summary>
        /// <param name="includeAllRulesets">false 仅处理 mania 成绩（对应设置「尝试补算」）；true 处理当前已加载规则集（「完全重算」）。</param>
        public EzDataRebuildDispatchResult QueueEzScoreFullRecalculation(bool includeAllRulesets)
        {
            lock (ezScoreRecalculationLock)
            {
                if (ezScoreRecalculationQueued)
                {
                    Logger.Log("Ez full score recalculation is already running; ignoring duplicate request.");
                    return EzDataRebuildDispatchResult.AlreadyRunning;
                }

                ezScoreRecalculationQueued = true;
            }

            EzScoreScanStamp.Invalidate(storage);

            Task.Factory.StartNew(() =>
            {
                try
                {
                    runEzScoreFullRecalculation(includeAllRulesets);
                }
                catch (Exception e)
                {
                    Logger.Log($"Ez full score recalculation failed: {e}");
                }
                finally
                {
                    lock (ezScoreRecalculationLock)
                        ezScoreRecalculationQueued = false;
                }
            }, TaskCreationOptions.LongRunning);

            return EzDataRebuildDispatchResult.Queued;
        }

        private void runEzScoreFullRecalculation(bool includeAllRulesets)
        {
            Logger.Log($"Querying local scores for full recalculation (all available rulesets: {includeAllRulesets})...");

            int skippedUnavailable = 0;

            List<Guid> scoreIds = realmAccess.Run(r =>
            {
                var ids = new List<Guid>();

                foreach (var score in r.All<ScoreInfo>().Where(s => !s.DeletePending))
                {
                    if (!includeAllRulesets)
                    {
                        if (score.Ruleset.OnlineID != 3)
                            continue;
                    }
                    else if (!score.Ruleset.Available)
                    {
                        skippedUnavailable++;
                        continue;
                    }

                    ids.Add(score.ID);
                }

                return ids;
            });

            if (skippedUnavailable > 0)
                Logger.Log($"Skipped {skippedUnavailable} scores whose rulesets are not currently loaded.");

            Logger.Log($"Found {scoreIds.Count} local scores for full recalculation.");

            if (scoreIds.Count == 0)
                return;

            var notification = showProgressNotification(scoreIds.Count,
                EzAnalysisNotificationStrings.SCORES_RUNNING,
                EzAnalysisNotificationStrings.SCORES_COMPLETED);

            int processedCount = 0;
            int failedCount = 0;

            foreach (var id in scoreIds)
            {
                if (notification?.State == ProgressNotificationState.Cancelled)
                    break;

                updateNotificationProgress(notification, processedCount, scoreIds.Count);

                sleepIfRequired();

                try
                {
                    if (recalculateSingleScore(id))
                        ++processedCount;
                    else
                        ++failedCount;
                }
                catch (ObjectDisposedException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    Logger.Log($"Failed to recalculate score {id}: {e}");
                    ++failedCount;
                }
            }

            completeNotification(notification, processedCount, scoreIds.Count, failedCount);
        }

        private bool recalculateSingleScore(Guid id)
        {
            (ScoreInfo? score, bool hasReplay) = realmAccess.Run(r =>
            {
                var s = r.Find<ScoreInfo>(id);
                return s == null ? (null, false) : (s.Detach(), s.Files.Count > 0);
            });

            if (score == null)
            {
                Logger.Log($"Score {id} no longer exists, skipping.");
                return false;
            }

            if (!score.Ruleset.Available)
            {
                Logger.Log($"Skipping score {id}: ruleset '{score.Ruleset.ShortName}' is not currently loaded.");
                return false;
            }

            if (score.Ruleset.OnlineID == 3 && hasReplay && ezReplaySession != null)
            {
                try
                {
                    // 与选歌右键「原始环境重算」一致：Session ForStored（嵌入 HM/HM；无嵌入按双 Lazer）。
                    // 后台线程串行执行，同步阻塞等待即可。
                    EzScoreRecalculationService.RecalculateAsync(scoreManager, beatmapManager, ezReplaySession, score, ReplayRunPurpose.ForStored)
                                               .GetAwaiter().GetResult();
                    return true;
                }
                catch (LegacyScoreDecoder.BeatmapNotFoundException)
                {
                    // replay 头引用的谱面 MD5 不在本地（谱面被删/更新过版本），Session 无法重放。
                    // 退回下方无 replay 的官方路径（legacy 转换 / Recalculate）尽量修复。
                    Logger.Log($"Score {id}: replay references a beatmap not present locally, falling back to non-replay recalculation.");
                }
                catch (TimeoutException)
                {
                    // 批量后台负载下的偶发谱面加载超时（WorkingBeatmap 10s），谱面已进缓存后重试一次通常可过。
                    Logger.Log($"Score {id}: beatmap load timed out, retrying once...");
                    EzScoreRecalculationService.RecalculateAsync(scoreManager, beatmapManager, ezReplaySession, score, ReplayRunPurpose.ForStored)
                                               .GetAwaiter().GetResult();
                    return true;
                }
            }

            if (score.JudgeMode > (int)EzEnumJudgeMode.Lazer)
            {
                // 非官方判定语义成绩且无 replay：官方算法不理解 Ez 判定权重，重算只会破坏，保持原值。
                // 双 Lazer（JudgeMode=0）是官方语义，继续走下方官方路径。
                Logger.Log($"Skipping Ez gameplay-mode score {id} without replay (official recalculation not applicable).");
                return true;
            }

            if (score.IsLegacyScore && score.Ruleset.IsLegacyRuleset())
            {
                // stable 成绩无 replay：重新走干净的官方 legacy 转换（从 LegacyTotalScore），
                // 普通 Recalculate 修不了被污染转换写坏的 TotalScoreWithoutMods。
                return realmAccess.Write(r =>
                {
                    var s = r.Find<ScoreInfo>(id);

                    if (s == null)
                        return false;

                    StandardisedScoreMigrationTools.UpdateFromLegacy(s, beatmapManager.GetWorkingBeatmap(s.BeatmapInfo));
                    s.TotalScoreVersion = LegacyScoreEncoder.LATEST_VERSION;
                    s.BackgroundReprocessingFailed = false;
                    return true;
                });
            }

            scoreManager.Recalculate(score);
            return true;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (SkipProcessing)
            {
                markStartupProcessingFinished();
                return;
            }

            localMetadataSource = new LocalCachedBeatmapMetadataSource(storage);

            ProcessingTask = Task.Factory.StartNew(() =>
            {
                try
                {
                    Logger.Log("Beginning background data store processing..");
                    EzStartupTrace.Log("BDSP processing begin");

                    // Let SongSelect settle before Invalidate storms from Ez/official backfill
                    // (users see a 3–5s FPS cliff when unlimited carousel Replaces land in one burst).
                    Thread.Sleep(StartupBackfillDelay);
                    sleepIfRequired();

                    clearOutdatedStarRatings();

                    // Run Ez Realm backfill before official star population so it is not blocked for long periods.
                    if (tryBeginEzRealmMetadataBackfill())
                    {
                        beginEzRealmMaintenancePrepNotification();

                        try
                        {
                            using (skillProvider.DeferSongSelectSkillFilterNotifications())
                                runEzRealmMetadataBackfill();
                        }
                        finally
                        {
                            finishEzRealmMaintenancePrepNotification();
                            endEzRealmMetadataBackfill();
                        }
                    }
                    else
                    {
                        // Another pass (manual queue) holds the slot. Defer instead of dropping, so a
                        // version bump is still recomputed on this launch once that pass finishes.
                        deferEzRealmMetadataRebuild(EzAnalysisSystem.All, forceAll: false);
                        Logger.Log("Startup Ez Realm metadata backfill deferred: another backfill is running; it will run again when that one finishes.");
                    }

                    // The backfill above fills the official pair when Official is in its scope. This call covers the
                    // case where it was not (a deferred or narrower pass), and is a query-only no-op otherwise.
                    populateOfficialBaselines();
                    populateMissingMultiSystemBaselines();
                    processOnlineBeatmapSetsWithNoUpdate();
                    // Note that the previous method will also update these on a fresh run.
                    processBeatmapsWithMissingObjectCounts();

                    // [Ez] 淘汰 Classic 判定档的数据驱动 pass：每次启动都跑，不绑版本号、不绑 stamp。
                    // 选行条件本身就是「未完成」标记，无 replay / 谱面缺失的行原样保留，下次启动自动重试。
                    recalculateLegacyClassicScores();

                    // [Ez] Skip full score-upgrade table scans when a prior clean pass left a matching stamp.
                    var scoreScanSnapshot = readScoreScanSnapshot();

                    if (EzScoreScanStamp.Matches(storage, scoreScanSnapshot))
                    {
                        Logger.Log("Ez score scan stamp matched; skipping startup score upgrade passes.");
                    }
                    else
                    {
                        processScoresWithMissingStatistics();
                        // [Ez] Must run before all official score upgrade passes: scores judged under an Ez
                        // gameplay mode must never be rewritten by official conversion algorithms.
                        stampEzGameplayModeScores();
                        // ordering significant, `upgradeModMultipliers()` should run first as it will handle all scores
                        // (rather than only lazer scores, if it was called after `convertLegacyTotalScoreToStandardised()`)
                        upgradeModMultipliers();
                        convertLegacyTotalScoreToStandardised();
                        upgradeScoreRanks();

                        EzScoreScanStamp.Write(storage, readScoreScanSnapshot());
                        Logger.Log("Ez score scan stamp written after startup score upgrade passes.");
                    }

                    backpopulateMissingSubmissionAndRankDates();
                    backpopulateUserTags();
                }
                catch (Exception e)
                {
                    Logger.Log($"Background data store processing failed: {e}");
                }
            }, TaskCreationOptions.LongRunning).ContinueWith(t =>
            {
                if (t.Exception?.InnerException is ObjectDisposedException)
                {
                    Logger.Log("Finished background aborted during shutdown");
                    return;
                }

                Logger.Log("Finished background data store processing!");
                Scheduler.Add(markStartupProcessingFinished);
            });
        }

        /// <summary>
        /// Check whether the databased difficulty calculation version matches the latest ruleset provided version.
        /// If it doesn't, clear out any existing difficulties so they can be incrementally recalculated.
        /// Baseline PP (<see cref="BeatmapInfo.PerformancePoints"/>) is invalidated alongside star ratings.
        /// </summary>
        private void clearOutdatedStarRatings()
        {
            foreach (var ruleset in rulesetStore.AvailableRulesets)
            {
                // beatmap being passed in is arbitrary here. just needs to be non-null.
                int currentVersion = ruleset.CreateInstance().CreateDifficultyCalculator(gameBeatmap.Value).Version;

                if (ruleset.LastAppliedDifficultyVersion < currentVersion)
                {
                    Logger.Log($"Resetting star ratings and baseline PP for {ruleset.Name} (difficulty calculation version updated from {ruleset.LastAppliedDifficultyVersion} to {currentVersion})");

                    int countReset = 0;

                    realmAccess.Write(r =>
                    {
                        foreach (var b in r.All<BeatmapInfo>())
                        {
                            if (b.Ruleset.ShortName == ruleset.ShortName)
                            {
                                EzRatingWriter.Clear(b, EzAnalysisSystem.Official);
                                countReset++;
                            }
                        }

                        r.Find<RulesetInfo>(ruleset.ShortName)!.LastAppliedDifficultyVersion = currentVersion;
                    });

                    Logger.Log($"Finished resetting {countReset} beatmaps for {ruleset.Name}");
                }
            }
        }

        private void runEzRealmMetadataBackfill() => runEzRealmMetadataBackfill(EzAnalysisSystem.All, isStartup: true);

        private void runEzRealmMetadataBackfill(EzAnalysisSystem scope, bool isStartup = false)
        {
            EzStartupTrace.Log($"BDSP EzRealm backfill begin scope={scope}");

            if (scope.HasFlag(EzAnalysisSystem.KeyPattern) && skillStore.IsExpired(EzAnalysisSystem.KeyPattern))
                Logger.Log($"Retiring KeyPattern axes for recomputation: {string.Join(", ", skillStore.Invalidate(EzAnalysisSystem.KeyPattern, includeDownstream: false))}.");

            bool sunnyFillFinished = true;

            if (scope.HasFlag(EzAnalysisSystem.SSR))
            {
                // A tuning edit never bumps the revision, so the stored rows look current while having been produced
                // by another pair. Retiring them once, and recording the tuning in the same step, is what keeps that
                // from turning into a full pass on every launch after an interrupted one: the pass below only fills
                // what is still missing.
                if (skillStore.IsExpired(EzAnalysisSystem.SSR) || EzSSRTuningSnapshot.IsPending)
                {
                    // BeatmapInfo columns go to -1 (queued like every other BDSP pass); downstream Realm rows stay
                    // until Sunny finishes, with AppliedVersion=0 marking the owed downstream reset.
                    Logger.Log($"Retiring Sunny ratings for recomputation: {string.Join(", ", skillStore.Invalidate(EzAnalysisSystem.SSR, includeDownstream: false))}.");

                    if (EzSSRTuningSnapshot.IsPending)
                        EzSSRTuningSnapshot.Record();
                }

                (sunnyFillFinished, _) = populateMissingSunnyStarRatings();

                if (!sunnyFillFinished)
                    Logger.Log("Sunny rating pass did not finish; downstream chart skills stay until Sunny finishes.");

                if (sunnyFillFinished && skillStore.DownstreamAwaitingReset(EzAnalysisSystem.SSR))
                {
                    // KeyPattern rows were written in the same Sunny pass; retiring them would recompute the same axes.
                    Logger.Log($"Sunny fill finished; resetting downstream of SSR: {string.Join(", ", skillStore.InvalidateDownstream(EzAnalysisSystem.SSR, new[] { EzAnalysisSystem.KeyPattern }))}.");
                }

                if (sunnyFillFinished && !populateMissingSunnySrSkillAxes())
                    Logger.Log("Sunny SR4 skill axis pass did not finish; remaining charts are picked up next launch.");

                if (sunnyFillFinished)
                    populateMissingMultiSystemBaselines();
            }

            if (scope.HasFlag(EzAnalysisSystem.KeyPattern) && !populateMissingKeyPatternAxes())
                Logger.Log("KeyPattern axis pass did not finish; remaining charts are picked up next launch.");

            if (scope.HasFlag(EzAnalysisSystem.Official))
                populateOfficialBaselines();

            if (scope.HasFlag(EzAnalysisSystem.MetadataTags))
                populateMissingBeatmapTagFlags();

            // Chart chain in dependency order: Mina -> CSI -> ChartDan. Every stage is a true
            // incremental pass keyed on the single analysis revision (EzAnalysis), so bumping it
            // retires exactly the affected rows and this job recomputes them - no bulk clearing,
            // and "stale" stays observable.
            if (scope.HasFlag(EzAnalysisSystem.Mina)
                || scope.HasFlag(EzAnalysisSystem.CSI)
                || scope.HasFlag(EzAnalysisSystem.Dan))
            {
                // Names the revisions in force, so a version bump reads as an explanation for the
                // recompute instead of the job appearing to act for no reason. Rows stamped with an
                // older revision are simply "missing" to the incremental passes below (nothing is
                // bulk-cleared), so this line plus the per-stage progress notifications are the
                // whole startup signal.
                Logger.Log($"Ez analysis revisions: Mina v{EzMinaEngine.VERSION}, CSI v{EzCSIEngine.VERSION}, Dan v{EzDanEngine.VERSION}.");
            }

            EzChartChainBackfillScope.Resolve(scope, out _, out _, out _, out _, out bool needsChartChain);

            if (needsChartChain)
            {
                // Same contract as the Sunny pass: a revision that is behind is retired once instead of being read as
                // stale by every later pass, so a cancelled pass resumes on the rows still missing.
                retireExpiredChainSystems(scope, out bool stagedMinaUpstream, out bool stagedCsiUpstream);

                if (!runChartChainBackfill(scope, sunnyFillFinished, stagedMinaUpstream, stagedCsiUpstream, isStartup))
                    Logger.Log("Chart chain backfill did not finish; downstream rows stay until the upstream pass completes.");
            }

            EzStartupTrace.Log($"BDSP EzRealm backfill end scope={scope}");
        }

        private void retireExpiredChainSystems(EzAnalysisSystem scope, out bool stagedMinaUpstream, out bool stagedCsiUpstream)
        {
            stagedMinaUpstream = false;
            stagedCsiUpstream = false;

            foreach (var system in new[] { EzAnalysisSystem.Mina, EzAnalysisSystem.CSI, EzAnalysisSystem.Dan, EzAnalysisSystem.PPP })
            {
                if (!scope.HasFlag(system) || !skillStore.IsExpired(system))
                    continue;

                bool upstreamOnly = system is EzAnalysisSystem.Mina or EzAnalysisSystem.CSI;

                if (system == EzAnalysisSystem.Mina)
                    stagedMinaUpstream = true;

                if (system == EzAnalysisSystem.CSI)
                    stagedCsiUpstream = true;

                Logger.Log($"Retiring {system} rows for recomputation: {string.Join(", ", skillStore.Invalidate(system, includeDownstream: !upstreamOnly))}.");
            }
        }

        /// <summary>
        /// Runs the chart chain, staging downstream retirement until the upstream stage that forced it has finished.
        /// </summary>
        private bool runChartChainBackfill(EzAnalysisSystem scope, bool sunnyFillFinished, bool stagedMinaUpstream, bool stagedCsiUpstream, bool isStartup)
        {
            EzChartChainBackfillScope.Resolve(scope, out bool runMsd, out bool runCsi, out bool runDan, out bool runPpp, out _);

            if (scope.HasFlag(EzAnalysisSystem.SSR) && !sunnyFillFinished)
                runDan = false;

            if (stagedMinaUpstream)
            {
                if (!populateChartChainStages(msd: true, csi: false, ppp: false, dan: false, isStartup: isStartup))
                    return false;

                if (skillStore.DownstreamAwaitingReset(EzAnalysisSystem.Mina) && shouldResetDownstreamAfterUpstreamFill(scope, EzAnalysisSystem.Mina))
                    Logger.Log($"Mina fill finished; resetting downstream of Mina: {string.Join(", ", skillStore.InvalidateDownstream(EzAnalysisSystem.Mina))}.");

                EzChartChainBackfillScope.Resolve(scope, out _, out runCsi, out runDan, out runPpp, out _);

                if (scope.HasFlag(EzAnalysisSystem.SSR) && !sunnyFillFinished)
                    runDan = false;

                return populateChartChainStages(msd: false, csi: runCsi, ppp: runPpp, dan: runDan, isStartup: isStartup);
            }

            if (stagedCsiUpstream)
            {
                if (!populateChartChainStages(msd: runMsd, csi: true, ppp: false, dan: false, isStartup: isStartup))
                    return false;

                if (skillStore.DownstreamAwaitingReset(EzAnalysisSystem.CSI) && shouldResetDownstreamAfterUpstreamFill(scope, EzAnalysisSystem.CSI))
                    Logger.Log($"CSI fill finished; resetting downstream of CSI: {string.Join(", ", skillStore.InvalidateDownstream(EzAnalysisSystem.CSI))}.");

                EzChartChainBackfillScope.Resolve(scope, out _, out _, out runDan, out runPpp, out _);

                if (scope.HasFlag(EzAnalysisSystem.SSR) && !sunnyFillFinished)
                    runDan = false;

                return populateChartChainStages(msd: false, csi: false, ppp: runPpp, dan: runDan, isStartup: isStartup);
            }

            return populateChartChainStages(msd: runMsd, csi: runCsi, ppp: runPpp, dan: runDan, isStartup: isStartup);
        }

        private bool populateChartChainStages(bool msd, bool csi, bool ppp, bool dan, bool isStartup = false)
        {
            return populateChartChain(
                skillStore.CollectChartChainState("BDSP"),
                csi: csi,
                msd: msd,
                ppp: ppp,
                dan: dan,
                isStartup: isStartup);
        }

        private void clearEzRealmMetadata(EzAnalysisSystem scope)
        {
            Logger.Log($"Forcing Ez Realm metadata recalculation ({scope})...");

            // Retiring a system is the whole of "recompute everything": its rows are gone, and the dependency edges
            // carry that to the systems derived from it. The revision is recorded at the same time, so an interrupted
            // pass resumes on whatever is still missing instead of retiring the library again.
            if (scope.HasFlag(EzAnalysisSystem.Mina))
                retireRealmSystemForForce(scope, EzAnalysisSystem.Mina, "Retiring Mina");

            if (scope.HasFlag(EzAnalysisSystem.CSI))
                retireRealmSystemForForce(scope, EzAnalysisSystem.CSI, "Retiring CSI");

            if (scope.HasFlag(EzAnalysisSystem.Dan))
                retireRealmSystemForForce(scope, EzAnalysisSystem.Dan, "Retiring Dan");

            if (scope.HasFlag(EzAnalysisSystem.PPP))
                retireRealmSystemForForce(scope, EzAnalysisSystem.PPP, "Retiring PP+");

            if (scope.HasFlag(EzAnalysisSystem.SSR))
            {
                retireRealmSystemForForce(scope, EzAnalysisSystem.SSR, "Retiring Sunny ratings");
                skillProvider.InvalidateLiveMetrics();
            }

            if (scope.HasFlag(EzAnalysisSystem.KeyPattern))
                retireRealmSystemForForce(scope, EzAnalysisSystem.KeyPattern, "Retiring KeyPattern axes");

            bool clearBeatmapInfoFields = scope.HasFlag(EzAnalysisSystem.MetadataTags)
                                          || scope.HasFlag(EzAnalysisSystem.Official);

            if (!clearBeatmapInfoFields)
            {
                Logger.Log($"Marked skill Realm rows for recalculation ({scope}).");
                return;
            }

            // Read phase: collect all eligible beatmap IDs (no write lock).
            List<Guid> allIds = new List<Guid>();

            realmAccess.Run(r =>
            {
                allIds = r.All<BeatmapInfo>()
                          .Where(b => b.BeatmapSet != null)
                          .AsEnumerable()
                          .Select(b => b.ID)
                          .ToList();
            });

            if (allIds.Count == 0)
            {
                Logger.Log("No beatmaps to clear.");
                return;
            }

            const int batch_size = 500;
            int totalProcessed = 0;

            for (int i = 0; i < allIds.Count; i += batch_size)
            {
                var batchIds = allIds.Skip(i).Take(batch_size).ToList();

                realmAccess.Write(r =>
                {
                    foreach (var id in batchIds)
                    {
                        var beatmap = r.Find<BeatmapInfo>(id);

                        if (beatmap == null)
                            continue;

                        if (scope.HasFlag(EzAnalysisSystem.MetadataTags))
                        {
                            beatmap.HasVideo = null;
                            beatmap.HasStoryboard = null;
                        }

                        // Third-party / unavailable rulesets: keep persisted ssr/pp until the assembly is loadable again.
                        if (!beatmap.Ruleset.Available)
                        {
                            totalProcessed++;
                            continue;
                        }

                        if (scope.HasFlag(EzAnalysisSystem.Official))
                            EzRatingWriter.Clear(beatmap, EzAnalysisSystem.Official);

                        totalProcessed++;
                    }
                });

                // Yield between batches so Realm change notifications can be processed on the update thread,
                // preventing the UI from freezing during bulk clear operations.
                sleepIfRequired();
            }

            Logger.Log($"Marked {totalProcessed} beatmaps for Ez Realm metadata recalculation ({scope}).");
        }

        private void forceEzRealmMetadataRecalculation() => clearEzRealmMetadata(EzAnalysisSystem.All);

        private void retireRealmSystemForForce(EzAnalysisSystem scope, EzAnalysisSystem system, string logPrefix)
        {
            bool cascade = shouldCascadeInvalidationOnForce(scope, system);
            Logger.Log($"{logPrefix}{(cascade ? " and its downstream systems" : string.Empty)}: {string.Join(", ", skillStore.Invalidate(system, cascade))}.");
        }

        /// <summary>
        /// Force-clear only cascades to downstream when those systems are part of the same maintenance request.
        /// </summary>
        private static bool shouldCascadeInvalidationOnForce(EzAnalysisSystem scope, EzAnalysisSystem system)
        {
            if (scope.HasFlag(EzAnalysisSystem.All))
                return true;

            foreach (var downstream in EzChartSkillStore.DownstreamOf(system))
            {
                if (!scope.HasFlag(downstream))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// After an upstream pass, derived rows are reset only when the request also covers at least one downstream system.
        /// </summary>
        private static bool shouldResetDownstreamAfterUpstreamFill(EzAnalysisSystem scope, EzAnalysisSystem upstream)
        {
            if (scope.HasFlag(EzAnalysisSystem.All))
                return true;

            foreach (var downstream in EzChartSkillStore.DownstreamOf(upstream))
            {
                if (scope.HasFlag(downstream))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Fills the SunnyStarRatings that are not stored yet.
        /// </summary>
        /// <remarks>
        /// Retirement happens before this runs (<see cref="EzChartSkillStore.Invalidate(EzAnalysisSystem)"/>), so the only question here
        /// is whether a chart has a rating: a pass that is cancelled leaves the rest missing, and the next launch
        /// continues from there instead of retiring everything again.
        /// </remarks>
        private (bool completed, int starDebtCount) populateMissingSunnyStarRatings()
        {
            Logger.Log("Querying for beatmaps with missing SunnyStarRatings...");

            var beatmapIds = realmAccess.Run(r =>
            {
                var list = new List<Guid>();

                foreach (var b in r.All<BeatmapInfo>())
                {
                    if (b.BeatmapSet == null)
                        continue;

                    if (b.EzRatingData.SunnySR >= 0)
                        continue;

                    if (!EzSSRUnit.SupportsRuleset(b.Ruleset.OnlineID))
                        continue;

                    list.Add(b.ID);
                }

                return list;
            });

            if (beatmapIds.Count == 0)
                return (true, 0);

            Logger.Log($"Found {beatmapIds.Count} beatmaps which require SunnyStarRating reprocessing.");

            var notification = showProgressNotification(beatmapIds.Count,
                EzAnalysisNotificationStrings.SUNNY_RUNNING,
                EzAnalysisNotificationStrings.SUNNY_COMPLETED);

            ChartBatchResult batch = runSunnyMaintenance(beatmapIds, notification, beatmap => ezSSRUnit.TryCompute(beatmap, CancellationToken.None));

            completeNotification(notification, batch.Attempted, beatmapIds.Count, batch.Failed);

            bool completed = !batch.Aborted && notification?.State != ProgressNotificationState.Cancelled;
            return (completed, beatmapIds.Count);
        }

        /// <summary>
        /// Fills Sunny SR4 chart skill axes where the star is already stored (see <see cref="EzChartSkillStore.CollectSunnySrSkillDebt"/>).
        /// </summary>
        private bool populateMissingSunnySrSkillAxes()
        {
            IReadOnlyList<Guid> beatmapIds = skillStore.CollectSunnySrSkillDebt();

            if (beatmapIds.Count == 0)
                return true;

            Logger.Log($"Found {beatmapIds.Count} beatmaps which require Sunny SR4 skill axis backfill.");

            var notification = showProgressNotification(beatmapIds.Count,
                EzAnalysisNotificationStrings.SUNNY_SKILL_AXES_RUNNING,
                EzAnalysisNotificationStrings.SUNNY_SKILL_AXES_COMPLETED);

            ChartBatchResult batch = runSunnyAxesMaintenance(beatmapIds, notification, beatmap => ezSSRUnit.TryBackfillSunnyAxes(beatmap, CancellationToken.None));

            completeNotification(notification, batch.Attempted, beatmapIds.Count, batch.Failed);

            return !batch.Aborted && notification?.State != ProgressNotificationState.Cancelled;
        }

        private bool populateMissingKeyPatternAxes()
        {
            IReadOnlyList<Guid> beatmapIds = skillStore.CollectKeyPatternSkillDebt();

            if (beatmapIds.Count == 0)
                return true;

            Logger.Log($"Found {beatmapIds.Count} beatmaps which require KeyPattern axis backfill.");

            var notification = showProgressNotification(beatmapIds.Count,
                EzAnalysisNotificationStrings.KEYPATTERN_RUNNING,
                EzAnalysisNotificationStrings.KEYPATTERN_COMPLETED);

            ChartBatchResult batch = runKeyPatternAxesMaintenance(beatmapIds, notification, beatmap => ezKeyPatternUnit.TryCompute(beatmap, CancellationToken.None));

            completeNotification(notification, batch.Attempted, beatmapIds.Count, batch.Failed);

            return !batch.Aborted && notification?.State != ProgressNotificationState.Cancelled;
        }

        /// <summary>
        /// Runs every enabled chart-chain stage over one pass of the library.
        /// </summary>
        /// <remarks>
        /// One chart load per worker when multiple stages run. Stages keep separate revision gates; compute is
        /// DTO-only (Mina → CSI → Dan → PP+ in memory, no per-stage Realm writes). A single writer commits batches
        /// of 50; CSI live cache and ChartDan session invalidate after each batch flush.
        /// </remarks>
        private bool populateChartChain(EzChartChainState chain, bool csi, bool msd, bool ppp, bool dan, bool isStartup)
        {
            HashSet<Guid> pppDebt = ppp ? skillStore.CollectPppChartDebt().ToHashSet() : new HashSet<Guid>();

            var work = new List<(Guid Id, string? Hash)>();
            var seen = new HashSet<Guid>();

            if (csi || msd || dan)
            {
                foreach (string hash in enumerateOwedHashes())
                {
                    if (chain.RateableBeatmapIds.TryGetValue(hash, out Guid id) && seen.Add(id))
                        work.Add((id, hash));
                }
            }

            foreach (Guid id in pppDebt)
            {
                if (seen.Add(id))
                    work.Add((id, null));
            }

            if (work.Count == 0)
            {
                Logger.Log("Chart chain backfill: nothing owed.");
                return true;
            }

            Logger.Log(
                $"Found {work.Count} beatmaps which require chart chain reprocessing ({describeChartStages(csi, msd, ppp, dan)}; Mina v{EzMinaEngine.VERSION}, CSI v{EzCSIEngine.VERSION}, Dan v{EzDanEngine.VERSION}).");

            bool hasCsiWork = csi && work.Any(item => item.Hash != null && chain.ChartSkillInfoOwed.Contains(item.Hash));
            var notification = showProgressNotification(work.Count,
                EzAnalysisNotificationStrings.ChartChainRunning(msd, hasCsiWork, dan, ppp),
                EzAnalysisNotificationStrings.ChartChainCompleted(msd, hasCsiWork, dan, ppp),
                isCritical: isStartup && hasCsiWork);

            EzChartChainApplyFlags stageFlags = EzChartChainApplyFlags.None;

            if (msd)
                stageFlags |= EzChartChainApplyFlags.Msd;

            if (csi)
                stageFlags |= EzChartChainApplyFlags.Csi;

            if (dan)
                stageFlags |= EzChartChainApplyFlags.Dan;

            if (ppp)
                stageFlags |= EzChartChainApplyFlags.Ppp;

            ChartBatchResult result = runChartChainMaintenance(work, stageFlags, notification, computeChartChain);

            int attemptedCount = result.Attempted;
            int processedCount = result.Processed;
            int failedCount = result.Failed;

            if (result.Aborted)
                Logger.Log($"Chart chain backfill aborted during shutdown after {attemptedCount} of {work.Count}.");
            else
                Logger.Log($"Chart chain backfill progress: {attemptedCount} of {work.Count} (ok={processedCount}, fail={failedCount})");

            completeNotification(notification, processedCount, work.Count, failedCount);

            return !result.Aborted && notification?.State != ProgressNotificationState.Cancelled;

            EzChartChainMaintenanceResult? computeChartChain((Guid Id, string? Hash) item, BeatmapInfo beatmap)
            {
                bool msdWritten = false;
                EzMinaMaintenanceSection? mina = null;
                EzCsiMaintenanceSection? csiSection = null;
                IBeatmap? sharedPlayable = null;

                if (msd && item.Hash != null && chain.MsdOwed.Contains(item.Hash))
                {
                    mina = ezBeatmapMinaComputer.TryCompute(beatmap);

                    switch (mina)
                    {
                        case EzMinaMaintenanceSection.Vector:
                            msdWritten = true;
                            break;

                        case EzMinaMaintenanceSection.TransientFailure:
                            break;
                    }
                }

                if (csi && item.Hash != null && chain.ChartSkillInfoOwed.Contains(item.Hash))
                {
                    csiSection = ezCSIUnit.TryCompute(beatmap, mina, chartChainPass: true);
                }

                EzDanMaintenanceSection? danSection = null;

                if (dan && item.Hash != null && (msdWritten || chain.ChartDanOwed.Contains(item.Hash)))
                {
                    bool allowStoredMina = !msdWritten;

                    if ((csi || msd) && sharedPlayable == null)
                    {
                        try
                        {
                            sharedPlayable = EzPlayableBeatmapCache.GetShared(beatmapManager.GetWorkingBeatmap(beatmap), beatmap.Ruleset);
                        }
                        catch (Exception)
                        {
                            // Dan can fall back to beatmap scalars.
                        }
                    }

                    danSection = chartDanUnit.TryComputeFromInputs(beatmap, mina, csiSection, allowStoredMina, sharedPlayable);
                }

                EzPppMaintenanceSection? pppSection = null;

                if (ppp && pppDebt.Contains(item.Id))
                {
                    pppSection = ezBeatmapPPPComputer.TryCompute(beatmap);
                }

                bool invalidate = EzChartChainMaintenanceResult.ComputeRequiresBeatmapCacheInvalidate(mina, pppSection);

                return new EzChartChainMaintenanceResult(
                    beatmap.ID,
                    beatmap.Hash,
                    mina,
                    csiSection,
                    danSection,
                    pppSection,
                    invalidate);
            }

            IEnumerable<string> enumerateOwedHashes()
            {
                if (csi)
                {
                    foreach (string hash in chain.ChartSkillInfoOwed)
                        yield return hash;
                }

                if (msd)
                {
                    foreach (string hash in chain.MsdOwed)
                        yield return hash;
                }

                if (dan)
                {
                    foreach (string hash in chain.ChartDanOwed)
                        yield return hash;
                }
            }
        }

        // Names the stages a chart chain pass runs, in abbreviation form, for the log line that explains the pass.
        private static string describeChartStages(bool csi, bool msd, bool ppp, bool dan)
        {
            var labels = new List<string>(4);

            if (msd)
                labels.Add(EzAnalysisNotificationStrings.DataAbbreviation(EzAnalysisSystem.Mina));

            if (csi)
                labels.Add(EzAnalysisNotificationStrings.DataAbbreviation(EzAnalysisSystem.CSI));

            if (dan)
                labels.Add(EzAnalysisNotificationStrings.DataAbbreviation(EzAnalysisSystem.Dan));

            if (ppp)
                labels.Add(EzAnalysisNotificationStrings.DataAbbreviation(EzAnalysisSystem.PPP));

            return string.Join(" / ", labels);
        }

        /// <summary>
        /// Backfill Ez Realm tag columns on <see cref="BeatmapInfo"/> (baseline HasVideo/HasStoryboard).
        /// This method is intentionally separated from <see cref="BeatmapUpdater.Process"/> so we don't accidentally
        /// recompute unrelated fields (star / ssr/ pp) during PP/ssrbackfills.
        /// </summary>
        private void populateMissingBeatmapTagFlags()
        {
            Logger.Log("Querying for beatmaps requiring Ez Realm tag backfill...");

            // Read phase: collect beatmaps by set (no write lock, lightweight Realm query).
            // Grouping by BeatmapSetID allows us to reuse one WorkingBeatmap per set instead of creating
            // one per difficulty, dramatically reducing GC pressure during forceAll recalculation.
            Dictionary<Guid, (Guid firstBeatmapId, List<(Guid id, string? path)> difficulties)> bySet = null!;

            realmAccess.Run(r =>
            {
                bySet = r.All<BeatmapInfo>()
                         .AsEnumerable()
                         .Where(b => b.BeatmapSet != null && (b.HasVideo == null || b.HasStoryboard == null))
                         .GroupBy(b => b.BeatmapSet!.ID)
                         .ToDictionary(
                             g => g.Key,
                             g =>
                             {
                                 var diffs = g.Select(b => (b.ID, b.Path)).ToList();
                                 return (diffs[0].ID, diffs);
                             });
            });

            if (bySet == null || bySet.Count == 0)
                return;

            int totalBeatmaps = bySet.Sum(kv => kv.Value.difficulties.Count);
            Logger.Log($"Found {totalBeatmaps} beatmaps across {bySet.Count} sets which require Ez Realm tag population.");

            var notification = showProgressNotification(
                totalBeatmaps,
                EzAnalysisNotificationStrings.TAGS_RUNNING,
                EzAnalysisNotificationStrings.TAGS_COMPLETED);

            int processedCount = 0;
            int failedCount = 0;

            foreach (var (setId, (firstBeatmapId, difficulties)) in bySet)
            {
                if (notification?.State == ProgressNotificationState.Cancelled)
                    break;

                // Get one WorkingBeatmap per set and reuse its stream provider for all difficulties.
                WorkingBeatmap? working;

                var firstDetached = realmAccess.Run(r => r.Find<BeatmapInfo>(firstBeatmapId)?.Detach());

                if (firstDetached == null)
                {
                    failedCount += difficulties.Count;
                    continue;
                }

                try
                {
                    working = beatmapManager.GetWorkingBeatmap(firstDetached);
                }
                catch (Exception e)
                {
                    Logger.Log($"Failed to create working beatmap for set {setId}: {e}");
                    failedCount += difficulties.Count;
                    continue;
                }

                // Use the WorkingBeatmap's BeatmapSetInfo (includes populated Files list) and GetStream.
                var beatmapSet = working.BeatmapSetInfo;
                Func<string, Stream?> getStream = working.GetStream;

                // Cache the parser results for batch write.
                var results = new List<(Guid id, EzBeatmapTagSummary summary)>(
                    difficulties.Count < 256 ? difficulties.Count : 256);

                foreach (var (difficultyId, path) in difficulties)
                {
                    try
                    {
                        var tagSummary = EzBeatmapTagParser.Parse(beatmapSet, path, getStream);
                        results.Add((difficultyId, tagSummary));
                    }
                    catch (Exception e)
                    {
                        Logger.Log($"Tag parsing failed for beatmap {difficultyId}: {e}");
                        ++failedCount;
                    }
                }

                // Batch write all results for this set in a single transaction.
                if (results.Count > 0)
                {
                    realmAccess.Write(r =>
                    {
                        foreach (var (difficultyId, tagSummary) in results)
                        {
                            if (r.Find<BeatmapInfo>(difficultyId) is BeatmapInfo liveBeatmapInfo)
                            {
                                liveBeatmapInfo.HasVideo = tagSummary.HasVideo;
                                liveBeatmapInfo.HasStoryboard = tagSummary.HasStoryboard;
                            }
                        }
                    });
                }

                processedCount += results.Count;

                updateNotificationProgress(notification, processedCount, totalBeatmaps);
                sleepIfRequired();
            }

            completeNotification(notification, processedCount, totalBeatmaps, failedCount);
        }

        /// <summary>
        /// Fills the official star (and pp when the calculator can produce one) for charts that have never been rated.
        /// </summary>
        /// <remarks>
        /// Selection is <c>StarRating &lt; 0</c> only: both halves come from one difficulty calculation, so a chart
        /// that already holds a star is settled even when its pp stayed at the empty sentinel. A chart that cannot be
        /// loaded is stamped with zero (see <see cref="EzRatingWriter.MarkProcessingFailed"/>) so the next automatic
        /// pass skips it; a manual force rebuild clears back to <c>-1</c> and retries.
        /// </remarks>
        private void populateOfficialBaselines()
        {
            HashSet<Guid> beatmapIds = new HashSet<Guid>();

            Logger.Log("Querying for beatmaps with missing official star ratings...");

            realmAccess.Run(r =>
            {
                foreach (var b in r.All<BeatmapInfo>())
                {
                    if (!EzRatingWriter.NeedsOfficialBackfill(b))
                        continue;

                    beatmapIds.Add(b.ID);
                }
            });

            if (beatmapIds.Count == 0)
                return;

            Logger.Log($"Found {beatmapIds.Count} beatmaps which require official star and PP reprocessing.");

            var notification = showProgressNotification(beatmapIds.Count,
                EzAnalysisNotificationStrings.OFFICIAL_RUNNING,
                EzAnalysisNotificationStrings.OFFICIAL_COMPLETED);

            ChartBatchResult batch = runChartBatch(beatmapIds.ToList(), processBaseline, notification);

            completeNotification(notification, batch.Processed, beatmapIds.Count, batch.Failed);

            bool processBaseline(Guid id)
            {
                var beatmap = realmAccess.Run(r => r.Find<BeatmapInfo>(id)?.Detach());

                if (beatmap == null)
                    return false;

                bool computed = EzAnalysisComputation.TryComputeOfficialBaseline(beatmapManager, beatmap, CancellationToken.None,
                    out double starRating, out double performancePoints);

                if (!computed)
                {
                    realmAccess.Write(r =>
                    {
                        if (r.Find<BeatmapInfo>(id) is BeatmapInfo liveBeatmapInfo)
                            EzRatingWriter.MarkProcessingFailed(liveBeatmapInfo, EzAnalysisSystem.Official);
                    });
                    return false;
                }

                realmAccess.Write(r =>
                {
                    if (r.Find<BeatmapInfo>(id) is BeatmapInfo liveBeatmapInfo)
                        EzRatingWriter.Write(liveBeatmapInfo, EzAnalysisSystem.Official, starRating, performancePoints >= 0 ? performancePoints : null);
                });

                ((IWorkingBeatmapCache)beatmapManager).Invalidate(beatmap);
                return true;
            }
        }

        /// <summary>
        /// Fills Sunny pp and Mina rating columns from values that are already stored elsewhere.
        /// </summary>
        /// <remarks>
        /// Only charts that are missing a column <em>and</em> already hold its source are selected: Sunny pp needs a
        /// stored Sunny star, Mina ratings need a stored Mina overall axis. Charts with neither source are left alone
        /// (they are not "failed" - there is simply nothing this pass can write), so they do not reappear as a full
        /// library workload on every launch. PP+ columns are owned by the PP+ stage and are not filled here.
        /// </remarks>
        private void populateMissingMultiSystemBaselines()
        {
            var candidates = collectMultiSystemBaselineCandidates();

            if (candidates.Count == 0)
                return;

            Logger.Log($"Found {candidates.Count} beatmaps which require Sunny pp / Mina baseline fill.");

            var notification = showProgressNotification(candidates.Count,
                EzAnalysisNotificationStrings.BASELINE_RUNNING,
                EzAnalysisNotificationStrings.BASELINE_COMPLETED);

            ChartBatchResult batch = runChartBatch(candidates, processBaseline, notification);

            completeNotification(notification, batch.Processed, candidates.Count, batch.Failed);

            bool processBaseline((Guid Id, string Hash, bool NeedSunnyPp, bool NeedMinaSr, bool NeedMinaPp) candidate)
            {
                var beatmap = realmAccess.Run(r => r.Find<BeatmapInfo>(candidate.Id)?.Detach());

                if (beatmap == null)
                    return false;

                double sunnyPp = -1;
                double minaSr = -1;
                double minaPp = -1;

                if (candidate.NeedSunnyPp)
                    sunnyPp = EzAnalysisComputation.ComputeBaselineSunnyPerformancePointsForRealm(beatmapManager, beatmap, CancellationToken.None);

                if (candidate.NeedMinaSr || candidate.NeedMinaPp)
                {
                    var minaRows = skillStore.GetBeatmapSkills(candidate.Hash, EzAnalysisSystem.Mina);

                    if (minaRows.TryGetValue(EzMinaSkillAxis.Overall.ToMetaId(), out double storedMina) && storedMina > 0)
                    {
                        minaSr = EzMinaStarRatingScale.ToStarRating(storedMina);

                        double computed = EzAnalysisComputation.ComputeBaselinePerformancePointsForRating(
                            beatmapManager,
                            beatmap,
                            minaSr,
                            CancellationToken.None);

                        if (double.IsFinite(computed) && computed >= 0)
                            minaPp = computed;
                    }
                }

                bool wrote = false;

                realmAccess.Write(r =>
                {
                    if (r.Find<BeatmapInfo>(candidate.Id) is not BeatmapInfo liveBeatmapInfo)
                        return;

                    if (sunnyPp >= 0)
                    {
                        EzRatingWriter.WritePP(liveBeatmapInfo, EzAnalysisSystem.SSR, sunnyPp);
                        wrote = true;
                    }

                    if ((candidate.NeedMinaSr || candidate.NeedMinaPp) && minaSr >= 0)
                    {
                        EzRatingWriter.Write(liveBeatmapInfo, EzAnalysisSystem.Mina, minaSr, minaPp);
                        wrote = true;
                    }
                });

                if (!wrote)
                    return false;

                ((IWorkingBeatmapCache)beatmapManager).Invalidate(beatmap);
                return true;
            }
        }

        /// <summary>
        /// Charts that are missing a baseline column whose source is already stored.
        /// </summary>
        private List<(Guid Id, string Hash, bool NeedSunnyPp, bool NeedMinaSr, bool NeedMinaPp)> collectMultiSystemBaselineCandidates()
        {
            var provisional = new List<(Guid Id, string Hash, bool NeedSunnyPp, bool NeedMinaSr, bool NeedMinaPp)>();

            realmAccess.Run(r =>
            {
                foreach (var b in r.All<BeatmapInfo>().Where(b => b.BeatmapSet != null))
                {
                    // Mina overall is resolved in bulk below; here only remember charts that still lack MinaSR.
                    bool maybeMina = b.EzRatingData.MinaSR < 0;
                    bool maybeMinaPp = b.EzRatingData.MinaPP < 0;
                    bool needSunnyPp = b.EzRatingData.SunnyPP < 0 && b.EzRatingData.SunnySR > 0;

                    if (!needSunnyPp && !maybeMina && !maybeMinaPp)
                        continue;

                    provisional.Add((b.ID, b.Hash, needSunnyPp, maybeMina, maybeMinaPp));
                }
            });

            if (provisional.Count == 0)
                return provisional;

            string overallId = EzMinaSkillAxis.Overall.ToMetaId();
            var minaSkills = skillStore.GetBeatmapSkillsForHashes(
                provisional.Where(p => p.NeedMinaSr || p.NeedMinaPp).Select(p => p.Hash),
                EzAnalysisSystem.Mina);

            var candidates = new List<(Guid Id, string Hash, bool NeedSunnyPp, bool NeedMinaSr, bool NeedMinaPp)>(provisional.Count);

            foreach (var p in provisional)
            {
                double? minaOverall = null;

                if ((p.NeedMinaSr || p.NeedMinaPp)
                    && minaSkills.TryGetValue(p.Hash, out var skills)
                    && skills.TryGetValue(overallId, out double overall))
                {
                    minaOverall = overall;
                }

                bool needMinaSr = p.NeedMinaSr && minaOverall is double axis && axis > 0;
                bool needMinaPp = p.NeedMinaPp && minaOverall is double ppAxis && ppAxis > 0;

                if (!p.NeedSunnyPp && !needMinaSr && !needMinaPp)
                    continue;

                candidates.Add((p.Id, p.Hash, p.NeedSunnyPp, needMinaSr, needMinaPp));
            }

            return candidates;
        }

        private void processOnlineBeatmapSetsWithNoUpdate()
        {
            // BeatmapProcessor is responsible for both online and local processing, so a set queued here pays for a
            // full difficulty recalculation whether or not the online lookup ends up resolving. A lookup that cannot
            // resolve also leaves LastOnlineUpdate null, which re-queues the very same sets on the next startup.
            //
            // Deciding this up front rather than per set is therefore what keeps the redundant work from recurring.
            // Note that no login is required: the local cache is downloaded from assets.ppy.sh anonymously, same as
            // the user tag backpopulation below.
            bool apiAvailable = waitForAPIToSettle();
            bool cacheAvailable = localMetadataSource.Available;

            // the cache is the only source that works without a login, so it's worth fetching when the API can't
            // serve lookups by itself. Otherwise leave the (sizeable) download alone.
            if (!cacheAvailable && !apiAvailable)
                cacheAvailable = fetchLocalMetadataCache();

            if (!apiAvailable && !cacheAvailable)
            {
                Logger.Log("Skipping online beatmap updates because no metadata source is available.");
                return;
            }

            HashSet<Guid> beatmapSetIds = new HashSet<Guid>();

            Logger.Log("Querying for beatmap sets to reprocess...");

            realmAccess.Run(r =>
            {
                var candidates = r.All<BeatmapInfo>().Where(b => b.OnlineID > 0 && b.LastOnlineUpdate == null && b.BeatmapSet != null);

                // The local cache only holds ranked/approved/loved beatmaps, so with no API to give a definitive
                // answer, nothing else can ever resolve. Queueing those anyway would repeat a full difficulty
                // recalculation on every startup for no possible gain.
                if (!apiAvailable)
                {
                    candidates = candidates.Where(b => b.StatusInt == (int)BeatmapOnlineStatus.Ranked
                                                       || b.StatusInt == (int)BeatmapOnlineStatus.Approved
                                                       || b.StatusInt == (int)BeatmapOnlineStatus.Loved);
                }

                foreach (var b in candidates)
                    beatmapSetIds.Add(b.BeatmapSet!.ID);
            });

            if (beatmapSetIds.Count == 0)
                return;

            Logger.Log($"Found {beatmapSetIds.Count} beatmap sets which require online updates.");

            var notification = showProgressNotification(beatmapSetIds.Count, "Updating online data for beatmaps", "beatmaps' online data have been updated");

            int processedCount = 0;
            int failedCount = 0;

            foreach (var id in beatmapSetIds)
            {
                if (notification?.State == ProgressNotificationState.Cancelled)
                    break;

                updateNotificationProgress(notification, processedCount, beatmapSetIds.Count);

                sleepIfRequired();

                realmAccess.Run(r =>
                {
                    var set = r.Find<BeatmapSetInfo>(id);

                    if (set != null)
                    {
                        try
                        {
                            beatmapUpdater.Process(set);
                            ++processedCount;
                        }
                        catch (Exception e)
                        {
                            Logger.Log($"Background processing failed on {set}: {e}");
                            ++failedCount;
                        }
                    }
                });

                updateNotificationProgress(notification, processedCount, beatmapSetIds.Count);
            }

            completeNotification(notification, processedCount, beatmapSetIds.Count, failedCount);
        }

        /// <summary>
        /// Blocks until the API has settled into a state which tells us whether online lookups can be performed.
        /// </summary>
        /// <remarks>
        /// <see cref="IAPIProvider.IsLoggedIn"/> is not usable for this, as it becomes <see langword="true"/> at
        /// <see cref="APIState.Connecting"/>, while <see cref="APIBeatmapMetadataSource"/> requires
        /// <see cref="APIState.Online"/>. Acting on the former during startup means every lookup fails inconclusively.
        /// </remarks>
        /// <returns>Whether the API can serve lookups.</returns>
        private bool waitForAPIToSettle()
        {
            var timeout = Stopwatch.StartNew();

            while (api.State.Value == APIState.Connecting && timeout.ElapsedMilliseconds < APISettleTimeout)
                Thread.Sleep(500);

            // matches APIBeatmapMetadataSource.Available.
            if (api.State.Value == APIState.Online)
                return true;

            Logger.Log($"API is unavailable for online metadata lookups (state: {api.State.Value}).");
            return false;
        }

        /// <summary>
        /// Fetches the local metadata cache. Requires no login, as it is downloaded anonymously.
        /// </summary>
        /// <returns>Whether the local cache can serve lookups.</returns>
        private bool fetchLocalMetadataCache()
        {
            Logger.Log("Local metadata cache doesn't exist, attempting refetch...");
            localMetadataSource.FetchCache().WaitSafely();

            if (localMetadataSource.Available)
                return true;

            Logger.Log("Local metadata cache refetch failed.");
            return false;
        }

        private void processBeatmapsWithMissingObjectCounts()
        {
            Logger.Log("Querying for beatmaps with missing hitobject counts to reprocess...");

            HashSet<Guid> beatmapIds = new HashSet<Guid>();

            realmAccess.Run(r =>
            {
                foreach (var b in r.All<BeatmapInfo>().Where(b => b.TotalObjectCount < 0 || b.EndTimeObjectCount < 0))
                    beatmapIds.Add(b.ID);
            });

            if (beatmapIds.Count == 0)
                return;

            Logger.Log($"Found {beatmapIds.Count} beatmaps which require statistics population.");

            var notification = showProgressNotification(beatmapIds.Count, "Populating missing statistics for beatmaps", "beatmaps have been populated with missing statistics");

            int processedCount = 0;
            int failedCount = 0;

            foreach (var id in beatmapIds)
            {
                if (notification?.State == ProgressNotificationState.Cancelled)
                    break;

                updateNotificationProgress(notification, processedCount, beatmapIds.Count);

                sleepIfRequired();

                realmAccess.Run(r =>
                {
                    var beatmap = r.Find<BeatmapInfo>(id);

                    if (beatmap != null)
                    {
                        try
                        {
                            beatmapUpdater.ProcessObjectCounts(beatmap);
                            ++processedCount;
                        }
                        catch (Exception e)
                        {
                            Logger.Log($"Background processing failed on {beatmap}: {e}");
                            ++failedCount;
                        }
                    }
                });
            }

            completeNotification(notification, processedCount, beatmapIds.Count, failedCount);
        }

        private EzScoreScanStamp.Snapshot readScoreScanSnapshot()
        {
            return realmAccess.Run(r =>
            {
                int scoreCount = r.All<ScoreInfo>().Count(s => !s.DeletePending);
                int failedCount = r.All<ScoreInfo>().Count(s => !s.DeletePending && s.BackgroundReprocessingFailed);
                return new EzScoreScanStamp.Snapshot(scoreCount, failedCount);
            });
        }

        private void processScoresWithMissingStatistics()
        {
            HashSet<Guid> scoreIds = new HashSet<Guid>();

            Logger.Log("Querying for scores to reprocess...");

            realmAccess.Run(r =>
            {
                // Filter on persisted JSON strings so we never deserialize Statistics for the whole table.
                foreach (var score in r.All<ScoreInfo>().Where(s => !s.BackgroundReprocessingFailed
                                                                    && !s.DeletePending
                                                                    && s.BeatmapInfo != null
                                                                    && (s.MaximumStatisticsJson == string.Empty
                                                                        || s.MaximumStatisticsJson == "{}")))
                {
                    if (string.IsNullOrEmpty(score.StatisticsJson) || score.StatisticsJson == "{}")
                        continue;

                    scoreIds.Add(score.ID);
                }
            });

            if (scoreIds.Count == 0)
                return;

            Logger.Log($"Found {scoreIds.Count} scores which require statistics population.");

            var notification = showProgressNotification(scoreIds.Count, "Populating missing statistics for scores", "scores have been populated with missing statistics");

            int processedCount = 0;
            int failedCount = 0;

            foreach (var id in scoreIds)
            {
                if (notification?.State == ProgressNotificationState.Cancelled)
                    break;

                updateNotificationProgress(notification, processedCount, scoreIds.Count);

                sleepIfRequired();

                try
                {
                    var score = scoreManager.Query(s => s.ID == id);

                    if (score != null)
                    {
                        scoreManager.PopulateMaximumStatistics(score);

                        // Can't use async overload because we're not on the update thread.
                        // ReSharper disable once MethodHasAsyncOverload
                        realmAccess.Write(r =>
                        {
                            var s = r.Find<ScoreInfo>(id);
                            s?.MaximumStatisticsJson = JsonConvert.SerializeObject(score.MaximumStatistics);
                        });

                        ++processedCount;
                    }
                    else
                    {
                        // Score no longer exists, mark as failed to avoid re-processing
                        Logger.Log($"Score {id} no longer exists, marking as failed.");

                        try
                        {
                            realmAccess.Write(r =>
                            {
                                var s = r.Find<ScoreInfo>(id);
                                s?.BackgroundReprocessingFailed = true;
                            });
                        }
                        catch (Exception ex)
                        {
                            Logger.Log($"Failed to mark score {id} as failed: {ex}");
                        }

                        ++failedCount;
                    }
                }
                catch (ObjectDisposedException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    Logger.Log(@$"Failed to populate maximum statistics for {id}: {e}");

                    try
                    {
                        realmAccess.Write(r =>
                        {
                            var s = r.Find<ScoreInfo>(id);
                            s?.BackgroundReprocessingFailed = true;
                        });
                    }
                    catch (Exception ex)
                    {
                        Logger.Log($"Failed to mark score {id} as failed: {ex}");
                    }

                    ++failedCount;
                }
            }

            completeNotification(notification, processedCount, scoreIds.Count, failedCount);
        }

        /// <summary>
        /// [Ez] 把残留的 38（旧 Mania Classic 判定档）按规范化环境重放成 StableClassic(1)。
        /// </summary>
        /// <remarks>
        /// 只调用 <see cref="EzScoreRecalculationService.RecalculateWithPinnedJudgeModeAsync"/>：无 replay / 谱面缺失时
        /// 不回落到官方算法（那会用官方语义重写 Ez 成绩），下一轮启动继续尝试。
        /// 另记 <c>JudgeMode == 8</c> 的残余条数：非 Ez 模式库不会执行 <c>case 11</c>，8 会留下，需要可见。
        /// </remarks>
        private void recalculateLegacyClassicScores()
        {
            const int legacy_judge_mode = RealmAccess.LEGACY_CLASSIC_JUDGE_MODE;

            List<Guid> idList = realmAccess.Run(r => r.All<ScoreInfo>()
                                                      .Where(s => s.JudgeMode == legacy_judge_mode)
                                                      .AsEnumerable()
                                                      // Realm 不支持嵌套属性谓词，规则集与删除标记在物化后判断。
                                                      .Where(s => s.Ruleset.OnlineID == 3 && !s.DeletePending)
                                                      .Select(s => s.ID)
                                                      .ToList());

            int leftoverPreRemap = realmAccess.Run(r => r.All<ScoreInfo>().Count(s => s.JudgeMode == 8));

            if (leftoverPreRemap > 0)
                Logger.Log($"{leftoverPreRemap} score(s) still carry the pre-v11 judge mode 8; the v11 migration has not run on this database.");

            if (idList.Count == 0)
                return;

            Logger.Log($"Found {idList.Count} legacy Mania Classic (38) score(s); replaying into StableClassic.");

            if (ezReplaySession == null)
            {
                Logger.Log("Replay session unavailable; deferring legacy Classic score migration to next launch.");
                return;
            }

            const int batch_size = 500;

            int processedCount = 0;
            int failedCount = 0;

            for (int i = 0; i < idList.Count; i += batch_size)
            {
                sleepIfRequired();

                foreach (var id in idList.Skip(i).Take(batch_size))
                {
                    try
                    {
                        ScoreInfo? score = realmAccess.Run(r => r.Find<ScoreInfo>(id)?.Detach());

                        if (score == null)
                            continue;

                        if (EzScoreRecalculationService.RecalculateWithPinnedJudgeModeAsync(scoreManager, beatmapManager, ezReplaySession, score, EzEnumJudgeMode.StableClassic)
                                                       .GetAwaiter().GetResult())
                            ++processedCount;
                        else
                            ++failedCount;
                    }
                    catch (ObjectDisposedException)
                    {
                        throw;
                    }
                    catch (Exception e)
                    {
                        Logger.Log($"Failed to migrate legacy Classic score {id}: {e}");
                        ++failedCount;
                    }
                }
            }

            Logger.Log($"Legacy Classic score migration finished: converted={processedCount}, deferred={failedCount}.");
        }

        /// <summary>
        /// [Ez] 带非官方判定语义（JudgeMode &gt; Lazer，即 StableClassic 与 EZ2AC / O2Jam / IIDX / … / Classic）的成绩
        /// 不参与官方分数升级：官方 legacy 转换 / rank 重算 / mod 倍率升级都不理解 Ez 判定与计分语义
        /// （曾把成绩错转为 D + 超低分）。这里直接把 TotalScoreVersion 盖到最新，避免每次启动重查；
        /// 此类成绩仅能通过 Ez Session 重算刷新。
        /// 注意：Lazer（0，含存量 -1 的旧行）是官方语义，必须跟随 ppy 上游升级，
        /// 因此判据只看 JudgeMode &gt; 0；HealthMode 只影响血量、与计分无关，不参与判断。
        /// </summary>
        private void stampEzGameplayModeScores()
        {
            Logger.Log("Querying for Ez gameplay-mode scores to exempt from official score upgrades...");

            HashSet<Guid> scoreIds = realmAccess.Run(r => new HashSet<Guid>(
                r.All<ScoreInfo>()
                 .Where(s => s.TotalScoreVersion < LegacyScoreEncoder.LATEST_VERSION
                             && s.JudgeMode > (int)EzEnumJudgeMode.Lazer)
                 .AsEnumerable()
                 .Select(s => s.ID)));

            if (scoreIds.Count == 0)
                return;

            Logger.Log($"Found {scoreIds.Count} Ez gameplay-mode scores; stamping TotalScoreVersion without official conversion.");

            const int batch_size = 500;
            var idList = scoreIds.ToList();

            for (int i = 0; i < idList.Count; i += batch_size)
            {
                var batch = idList.Skip(i).Take(batch_size).ToList();

                sleepIfRequired();

                realmAccess.Write(r =>
                {
                    foreach (var id in batch)
                    {
                        var s = r.Find<ScoreInfo>(id);
                        s?.TotalScoreVersion = LegacyScoreEncoder.LATEST_VERSION;
                    }
                });
            }

            Logger.Log($"Finished stamping {scoreIds.Count} Ez gameplay-mode scores.");
        }

        private void upgradeModMultipliers()
        {
            Logger.Log("Querying for scores that need mod multiplier upgrade...");

            HashSet<Guid> scoreIds = realmAccess.Run(r => new HashSet<Guid>(
                r.All<ScoreInfo>()
                 .Where(s => !s.BackgroundReprocessingFailed
                             && s.BeatmapInfo != null
                             && s.TotalScoreVersion < EzScoreScanStamp.MOD_MULTIPLIER_GATE_VERSION
                             && s.TotalScoreWithoutMods > 0
                             // [Ez] non-official judge semantics are exempt from official upgrades (see stampEzGameplayModeScores).
                             // Lazer (0) and unset (-1) both follow ppy upstream behaviour.
                             && s.JudgeMode <= (int)EzEnumJudgeMode.Lazer)
                 .AsEnumerable()
                 // must be done after materialisation, as realm doesn't want to support
                 // nested property predicates
                 .Where(s => s.Ruleset.IsLegacyRuleset())
                 .Select(s => s.ID)));

            Logger.Log($"Found {scoreIds.Count} scores which require mod multiplier upgrade.");

            if (scoreIds.Count == 0)
                return;

            var notification = showProgressNotification(scoreIds.Count, "Upgrading scores to new mod multipliers", "scores have been upgraded to the new mod multipliers");

            int processedCount = 0;
            int failedCount = 0;

            foreach (var id in scoreIds)
            {
                if (notification?.State == ProgressNotificationState.Cancelled)
                    break;

                updateNotificationProgress(notification, processedCount, scoreIds.Count);

                sleepIfRequired();

                try
                {
                    // Can't use async overload because we're not on the update thread.
                    // ReSharper disable once MethodHasAsyncOverload
                    realmAccess.Write(r =>
                    {
                        ScoreInfo s = r.Find<ScoreInfo>(id)!;
                        if (s.BeatmapInfo == null)
                            return;

                        StandardisedScoreMigrationTools.UpdateToLatestScoreMultipliers(s, s.BeatmapInfo.Difficulty);
                        s.TotalScoreVersion = LegacyScoreEncoder.LATEST_VERSION;
                    });

                    ++processedCount;
                }
                catch (ObjectDisposedException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    Logger.Log($"Failed to upgrade mod multipliers for {id}: {e}");
                    realmAccess.Write(r => r.Find<ScoreInfo>(id)!.BackgroundReprocessingFailed = true);
                    ++failedCount;
                }
            }

            completeNotification(notification, processedCount, scoreIds.Count, failedCount);
        }

        private void convertLegacyTotalScoreToStandardised()
        {
            Logger.Log("Querying for scores that need total score conversion...");

            HashSet<Guid> scoreIds = realmAccess.Run(r => new HashSet<Guid>(
                r.All<ScoreInfo>()
                 .Where(s => !s.BackgroundReprocessingFailed
                             && s.BeatmapInfo != null
                             && s.IsLegacyScore
                             && s.TotalScoreVersion < LegacyScoreEncoder.LATEST_VERSION
                             // [Ez] non-official judge semantics are exempt from official upgrades (see stampEzGameplayModeScores).
                             // Lazer (0) and unset (-1) both follow ppy upstream behaviour.
                             && s.JudgeMode <= (int)EzEnumJudgeMode.Lazer)
                 .AsEnumerable()
                 // must be done after materialisation, as realm doesn't want to support
                 // nested property predicates
                 .Where(s => s.Ruleset.IsLegacyRuleset())
                 .Select(s => s.ID)));

            Logger.Log($"Found {scoreIds.Count} scores which require total score conversion.");

            if (scoreIds.Count == 0)
                return;

            var notification = showProgressNotification(scoreIds.Count, "Upgrading scores to new scoring algorithm", "scores have been upgraded to the new scoring algorithm");

            int processedCount = 0;
            int failedCount = 0;

            foreach (var id in scoreIds)
            {
                if (notification?.State == ProgressNotificationState.Cancelled)
                    break;

                updateNotificationProgress(notification, processedCount, scoreIds.Count);

                sleepIfRequired();

                try
                {
                    // Can't use async overload because we're not on the update thread.
                    // ReSharper disable once MethodHasAsyncOverload
                    bool success = realmAccess.Write(r =>
                    {
                        ScoreInfo? s = r.Find<ScoreInfo>(id);

                        if (s == null)
                        {
                            Logger.Log($"Score {id} no longer exists, skipping.");
                            return false;
                        }

                        StandardisedScoreMigrationTools.UpdateFromLegacy(s, beatmapManager.GetWorkingBeatmap(s.BeatmapInfo));
                        s.TotalScoreVersion = LegacyScoreEncoder.LATEST_VERSION;
                        return true;
                    });

                    if (success)
                        ++processedCount;
                    else
                        ++failedCount;
                }
                catch (ObjectDisposedException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    Logger.Log($"Failed to convert total score for {id}: {e}");

                    try
                    {
                        realmAccess.Write(r =>
                        {
                            var s = r.Find<ScoreInfo>(id);
                            s?.BackgroundReprocessingFailed = true;
                        });
                    }
                    catch (Exception ex)
                    {
                        Logger.Log($"Failed to mark score {id} as failed: {ex}");
                    }

                    ++failedCount;
                }
            }

            completeNotification(notification, processedCount, scoreIds.Count, failedCount);
        }

        private void upgradeScoreRanks()
        {
            Logger.Log("Querying for scores that need rank upgrades...");

            HashSet<Guid> scoreIds = realmAccess.Run(r => new HashSet<Guid>(
                r.All<ScoreInfo>()
                 .Where(s => s.TotalScoreVersion < EzScoreScanStamp.RANK_GATE_VERSION
                             && !s.BackgroundReprocessingFailed
                             // [Ez] non-official judge semantics are exempt from official upgrades (see stampEzGameplayModeScores).
                             // Lazer (0) and unset (-1) both follow ppy upstream behaviour.
                             && s.JudgeMode <= (int)EzEnumJudgeMode.Lazer)
                 .AsEnumerable()
                 // must be done after materialisation, as realm doesn't support
                 // filtering on nested property predicates or projection via `.Select()`
                 .Where(s => s.Ruleset.IsLegacyRuleset())
                 .Select(s => s.ID)));

            Logger.Log($"Found {scoreIds.Count} scores which require rank upgrades.");

            if (scoreIds.Count == 0)
                return;

            var notification = showProgressNotification(scoreIds.Count, "Adjusting ranks of scores", "scores now have more correct ranks.");

            int processedCount = 0;
            int failedCount = 0;

            foreach (var id in scoreIds)
            {
                if (notification?.State == ProgressNotificationState.Cancelled)
                    break;

                updateNotificationProgress(notification, processedCount, scoreIds.Count);

                sleepIfRequired();

                try
                {
                    // Can't use async overload because we're not on the update thread.
                    // ReSharper disable once MethodHasAsyncOverload
                    bool success = realmAccess.Write(r =>
                    {
                        ScoreInfo? s = r.Find<ScoreInfo>(id);

                        if (s == null)
                        {
                            Logger.Log($"Score {id} no longer exists, skipping.");
                            return false;
                        }

                        s.Rank = StandardisedScoreMigrationTools.ComputeRank(s);
                        s.TotalScoreVersion = LegacyScoreEncoder.LATEST_VERSION;
                        return true;
                    });

                    if (success)
                        ++processedCount;
                    else
                        ++failedCount;
                }
                catch (ObjectDisposedException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    Logger.Log($"Failed to update rank score {id}: {e}");

                    try
                    {
                        realmAccess.Write(r =>
                        {
                            var s = r.Find<ScoreInfo>(id);
                            s?.BackgroundReprocessingFailed = true;
                        });
                    }
                    catch (Exception ex)
                    {
                        Logger.Log($"Failed to mark score {id} as failed: {ex}");
                    }

                    ++failedCount;
                }
            }

            completeNotification(notification, processedCount, scoreIds.Count, failedCount);
        }

        private void backpopulateMissingSubmissionAndRankDates()
        {
            if (!localMetadataSource.Available)
            {
                Logger.Log("Cannot backpopulate missing submission/rank dates because the local metadata cache is missing.");
                return;
            }

            try
            {
                if (!localMetadataSource.IsAtLeastVersion(2))
                {
                    Logger.Log("Cannot backpopulate missing submission/rank dates because the local metadata cache is too old.");
                    return;
                }
            }
            catch (Exception ex)
            {
                Logger.Log($"Error when trying to query version of local metadata cache: {ex}");
                return;
            }

            Logger.Log("Querying for beatmap sets that contain missing submission/rank date...");

            // find all ranked beatmap sets with missing date ranked or date submitted that have at least one difficulty ranked as well.
            // the reason for checking ranked status of the difficulties is that they can be locally modified or unknown too, and for those the lookup is likely to fail.
            // this is because metadata lookups are primarily based on file hash, so they will fail to match if the beatmap does not match the online version
            // (which is likely to be the case if the beatmap is locally modified or unknown).
            // that said, one difficulty in ranked state is enough for the backpopulation to work.
            HashSet<Guid> beatmapSetIds = realmAccess.Run(r => new HashSet<Guid>(
                r.All<BeatmapSetInfo>()
                 .Filter($@"{nameof(BeatmapSetInfo.StatusInt)} > 0 && ({nameof(BeatmapSetInfo.DateRanked)} == null || {nameof(BeatmapSetInfo.DateSubmitted)} == null) "
                         + $@"&& ANY {nameof(BeatmapSetInfo.Beatmaps)}.{nameof(BeatmapInfo.StatusInt)} > 0")
                 .AsEnumerable()
                 .Select(b => b.ID)));

            if (beatmapSetIds.Count == 0)
                return;

            Logger.Log($"Found {beatmapSetIds.Count} beatmap sets with missing submission/rank date.");

            var notification = showProgressNotification(beatmapSetIds.Count, "Populating missing submission and rank dates", "beatmap sets now have correct submission and rank dates.");

            int processedCount = 0;
            int failedCount = 0;

            foreach (var id in beatmapSetIds)
            {
                if (notification?.State == ProgressNotificationState.Cancelled)
                    break;

                updateNotificationProgress(notification, processedCount, beatmapSetIds.Count);

                sleepIfRequired();

                try
                {
                    // Can't use async overload because we're not on the update thread.
                    // ReSharper disable once MethodHasAsyncOverload
                    bool succeeded = realmAccess.Write(r =>
                    {
                        BeatmapSetInfo? beatmapSet = r.Find<BeatmapSetInfo>(id);

                        if (beatmapSet == null)
                        {
                            Logger.Log($"Beatmap set {id} no longer exists, skipping.");
                            return false;
                        }

                        var beatmap = beatmapSet.Beatmaps.FirstOrDefault(b => b.Status >= BeatmapOnlineStatus.Ranked);

                        if (beatmap == null)
                        {
                            // No ranked beatmap found, set default dates to avoid re-processing
                            beatmapSet.DateSubmitted ??= beatmapSet.DateAdded;
                            beatmapSet.DateRanked ??= beatmapSet.DateAdded;
                            return false;
                        }

                        bool lookupSucceeded = localMetadataSource.TryLookup(beatmap, out var result);

                        if (lookupSucceeded)
                        {
                            Debug.Assert(result != null);
                            beatmapSet.DateRanked = result.DateRanked;
                            beatmapSet.DateSubmitted = result.DateSubmitted;
                            return true;
                        }

                        // Lookup failed, set default dates to avoid re-processing every startup
                        beatmapSet.DateSubmitted ??= beatmapSet.DateAdded;
                        beatmapSet.DateRanked ??= beatmapSet.DateAdded;
                        return false;
                    });

                    if (succeeded)
                        ++processedCount;
                    else
                        ++failedCount;
                }
                catch (ObjectDisposedException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    Logger.Log($"Failed to update ranked/submitted dates for beatmap set {id}: {e}");
                    ++failedCount;
                }
            }

            completeNotification(notification, processedCount, beatmapSetIds.Count, failedCount);
        }

        private void backpopulateUserTags()
        {
            if (!localMetadataSource.Available || !localMetadataSource.IsAtLeastVersion(3))
            {
                Logger.Log(@"Local metadata cache doesn't exist, or has too low version to backpopulate user tags, attempting refetch...");
                localMetadataSource.FetchCache().WaitSafely();

                if (!localMetadataSource.Available || !localMetadataSource.IsAtLeastVersion(3))
                {
                    Logger.Log(@"Local metadata cache refetch failed. Aborting user tags backpopulation.");
                    return;
                }
            }

            var lastPopulation = config.Get<DateTime?>(OsuSetting.LastOnlineTagsPopulation);
            // dropping time data here completely is intentional, because storing the date to config is a lossy operation
            // (truncates some ticks off of the date when it's being converted to string and back).
            // therefore, if precision isn't explicitly constrained, the condition below would always fail just because the date stored to config
            // is less accurate than the cache file's fetch date which is stored with higher precision in the filesystem metadata.
            var metadataSourceFetchDate = localMetadataSource.GetCacheFetchDate()?.Date;

            if (metadataSourceFetchDate <= lastPopulation)
            {
                Logger.Log(
                    $@"Skipping user tag population because the local metadata source hasn't been updated since the last time user tags were checked ({lastPopulation.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)})");
                return;
            }

            Logger.Log(@"Updating user tags");

            // while this is constrained to run every month or so (every time a new online.db cache is retrieved), there's some chance that this will still run much too often and be annoying to users.
            // if that turns out to be the case we may need a better way to debounce this (or just delete the backpopulation logic after some time has passed?)
            HashSet<Guid> beatmapIds = realmAccess.Run(r => new HashSet<Guid>(
                r.All<BeatmapInfo>()
                 .Filter($"{nameof(BeatmapInfo.StatusInt)} IN {{ 1,2,4 }}")
                 .AsEnumerable()
                 .Select(b => b.ID)));

            if (beatmapIds.Count == 0)
                return;

            Logger.Log($@"Checking for tag updates for {beatmapIds.Count} beatmaps.");

            var notification = showProgressNotification(beatmapIds.Count, @"Updating user tags",
                @"beatmaps have had their tags updated. This runs once a month to allow searching user tags.");

            int processedCount = 0;
            int updatedCount = 0;
            int failedCount = 0;

            foreach (var id in beatmapIds)
            {
                if (notification?.State == ProgressNotificationState.Cancelled)
                    break;

                updateNotificationProgress(notification, processedCount, beatmapIds.Count);

                sleepIfRequired();

                try
                {
                    var beatmap = realmAccess.Run(r => r.Find<BeatmapInfo>(id)?.Detach());

                    if (beatmap == null) continue;

                    bool lookupSucceeded = localMetadataSource.TryLookup(beatmap, out var result);

                    if (lookupSucceeded)
                    {
                        Debug.Assert(result != null);

                        HashSet<string> userTags = result.UserTags.ToHashSet();

                        if (!userTags.SetEquals(beatmap.Metadata.UserTags))
                        {
                            ++updatedCount;
                            realmAccess.Write(r =>
                            {
                                beatmap = r.Find<BeatmapInfo>(id);

                                if (beatmap == null)
                                    return;

                                beatmap.Metadata.UserTags.Clear();
                                beatmap.Metadata.UserTags.AddRange(userTags);
                            });
                        }
                    }
                    else
                    {
                        Logger.Log(@$"Could not find {beatmap.GetDisplayString()} in local cache while backpopulating missing user tags");
                    }

                    ++processedCount;
                }
                catch (ObjectDisposedException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    Logger.Log(@$"Failed to update user tags for beatmap {id}: {e}");
                    ++failedCount;
                }
            }

            // Report the updated item count rather than the total processed. Users don't really care about noops here.
            completeNotification(notification, updatedCount, updatedCount, failedCount);

            config.SetValue(OsuSetting.LastOnlineTagsPopulation, metadataSourceFetchDate);
        }

        private const int sunny_maintenance_store_batch_size = 50;

        private const int sunny_maintenance_queue_capacity = 100;

        /// <summary>
        /// Sunny maintenance: workers compute; one writer commits results in fixed batches aligned with progress.
        /// </summary>
        /// <remarks>
        /// Notification cancellation drains already-computed charts. Shutdown disposes Realm and abandons uncommitted queue items.
        /// </remarks>
        private ChartBatchResult runChartChainMaintenance(
            IReadOnlyList<(Guid Id, string? Hash)> work,
            EzChartChainApplyFlags stageFlags,
            ProgressNotification? notification,
            Func<(Guid Id, string? Hash), BeatmapInfo, EzChartChainMaintenanceResult?> compute)
        {
            int workers = Math.Min(analysisWorkerCount, Math.Max(work.Count, 1));
            var pending = new BlockingCollection<(Guid Id, EzChartChainMaintenanceResult? Result)>(sunny_maintenance_queue_capacity);

            lastChartChainMaintenanceProgressBatch = -1;

            try
            {
                return runChartChainMaintenanceWithQueue(work, stageFlags, notification, compute, pending, workers);
            }
            finally
            {
                pending.Dispose();
            }
        }

        private ChartBatchResult runChartChainMaintenanceWithQueue(
            IReadOnlyList<(Guid Id, string? Hash)> work,
            EzChartChainApplyFlags stageFlags,
            ProgressNotification? notification,
            Func<(Guid Id, string? Hash), BeatmapInfo, EzChartChainMaintenanceResult?> compute,
            BlockingCollection<(Guid Id, EzChartChainMaintenanceResult? Result)> pending,
            int workers)
        {
            int total = work.Count;
            int next = -1;
            int realmShutdown = 0;
            int processed = 0;
            int failed = 0;
            var storeBatch = new List<(Guid Id, EzChartChainMaintenanceResult? Result)>(sunny_maintenance_store_batch_size);

            var writer = new Thread(writePending, 4 * 1024 * 1024)
            {
                IsBackground = true,
                Name = "ez-chart-chain-write",
            };

            var threads = new Thread[workers];

            writer.Start();

            for (int i = 0; i < workers; i++)
            {
                threads[i] = new Thread(runComputeWorker, 4 * 1024 * 1024)
                {
                    IsBackground = true,
                    Name = $"ez-chart-chain-compute-{i}",
                };

                threads[i].Start();
            }

            foreach (var thread in threads)
                thread.Join();

            completePending();
            writer.Join();

            return new ChartBatchResult(processed + failed, processed, failed, Volatile.Read(ref realmShutdown) != 0);

            void completePending()
            {
                try
                {
                    pending.CompleteAdding();
                }
                catch (InvalidOperationException)
                {
                }
            }

            void enqueue(Guid id, EzChartChainMaintenanceResult? result)
            {
                try
                {
                    pending.Add((id, result));
                }
                catch (ObjectDisposedException)
                {
                    Interlocked.Exchange(ref realmShutdown, 1);
                    completePending();
                }
                catch (InvalidOperationException)
                {
                    Interlocked.Exchange(ref realmShutdown, 1);
                }
            }

            void runComputeWorker()
            {
                while (Volatile.Read(ref realmShutdown) == 0)
                {
                    if (notification?.State == ProgressNotificationState.Cancelled)
                        return;

                    int index = Interlocked.Increment(ref next);

                    if (index >= total)
                        return;

                    sleepIfRequired();
                    var item = work[index];

                    try
                    {
                        BeatmapInfo? beatmap = realmAccess.Run(r => r.Find<BeatmapInfo>(item.Id)?.Detach());
                        EzChartChainMaintenanceResult? result = beatmap == null ? null : compute(item, beatmap);
                        enqueue(item.Id, result);
                    }
                    catch (ObjectDisposedException)
                    {
                        Interlocked.Exchange(ref realmShutdown, 1);
                        completePending();
                        return;
                    }
                    catch (Exception e)
                    {
                        Logger.Log($"Chart chain compute failed on {item.Id}: {e}");
                        enqueue(item.Id, null);
                    }
                }
            }

            void writePending()
            {
                try
                {
                    foreach (var item in pending.GetConsumingEnumerable())
                    {
                        if (Volatile.Read(ref realmShutdown) != 0)
                            continue;

                        sleepIfRequired();

                        storeBatch.Add(item);

                        if (storeBatch.Count >= sunny_maintenance_store_batch_size)
                            flushStoreBatch(finalProgress: false);
                    }

                    if (storeBatch.Count > 0 && Volatile.Read(ref realmShutdown) == 0)
                        flushStoreBatch(finalProgress: true);
                }
                finally
                {
                    storeBatch.Clear();
                }
            }

            void flushStoreBatch(bool finalProgress)
            {
                if (storeBatch.Count == 0)
                    return;

                if (Volatile.Read(ref realmShutdown) != 0)
                {
                    storeBatch.Clear();
                    return;
                }

                try
                {
                    var batchCopy = storeBatch.ToArray();
                    EzChartSkillStore.ChartChainMaintenanceBatchResult batchResult =
                        skillStore.ApplyChartChainMaintenanceBatch(batchCopy, stageFlags);
                    processed += batchResult.Processed;
                    failed += batchResult.Failed;
                    storeBatch.Clear();

                    ezCSIUnit.InvalidateSubjectsAfterBatch(batchResult.CsiInvalidationHashes);

                    if (batchCopy.Any(static item =>
                            item.Result?.Mina is EzMinaMaintenanceSection.Vector or EzMinaMaintenanceSection.Unrateable
                            || item.Result?.Csi is EzCsiMaintenanceSection.Unavailable or EzCsiMaintenanceSection.Computed
                            || item.Result?.Ppp is EzPppMaintenanceSection.Skills))
                    {
                        skillProvider.InvalidateSongSelectSkillFilters();
                    }

                    foreach (string hash in batchResult.CsiTransientMissHashes)
                        ezCSIUnit.RecordSessionMissAfterCommit(hash);

                    foreach (string hash in batchResult.DanInvalidationHashes)
                        skillProvider.InvalidateChartDanSession(hash);

                    foreach (var (id, result) in batchCopy)
                    {
                        if (result is { RequiresBeatmapCacheInvalidate: true })
                        {
                            BeatmapInfo? beatmap = realmAccess.Run(r => r.Find<BeatmapInfo>(id)?.Detach());

                            if (beatmap != null)
                                ((IWorkingBeatmapCache)beatmapManager).Invalidate(beatmap);
                        }
                    }

                    if (Volatile.Read(ref realmShutdown) == 0)
                        updateChartChainMaintenanceBatchProgress(notification, processed + failed, total, finalProgress);
                }
                catch (ObjectDisposedException)
                {
                    Interlocked.Exchange(ref realmShutdown, 1);
                    storeBatch.Clear();
                }
                catch (Exception e)
                {
                    Logger.Log($"Chart chain maintenance store batch failed: {e}");
                    failed += storeBatch.Count;
                    storeBatch.Clear();
                }
            }
        }

        private ChartBatchResult runSunnyAxesMaintenance(
            IReadOnlyList<Guid> work,
            ProgressNotification? notification,
            Func<BeatmapInfo, EzSunnyAxesMaintenanceResult?> compute)
        {
            int workers = Math.Min(analysisWorkerCount, Math.Max(work.Count, 1));
            var pending = new BlockingCollection<(Guid Id, EzSunnyAxesMaintenanceResult? Result)>(sunny_maintenance_queue_capacity);

            lastSunnyAxesMaintenanceProgressBatch = -1;

            try
            {
                return runSunnyAxesMaintenanceWithQueue(work, notification, compute, pending, workers);
            }
            finally
            {
                pending.Dispose();
            }
        }

        private ChartBatchResult runSunnyAxesMaintenanceWithQueue(
            IReadOnlyList<Guid> work,
            ProgressNotification? notification,
            Func<BeatmapInfo, EzSunnyAxesMaintenanceResult?> compute,
            BlockingCollection<(Guid Id, EzSunnyAxesMaintenanceResult? Result)> pending,
            int workers)
            => runGuidMaintenanceWithQueue(
                work,
                notification,
                compute,
                pending,
                workers,
                "ez-sunny-axes",
                batch =>
                {
                    int failed = 0;
                    int processed = 0;
                    var toStore = new List<EzSunnyAxesMaintenanceResult>();

                    foreach (var (_, result) in batch)
                    {
                        if (result == null)
                        {
                            failed++;
                            continue;
                        }

                        if (!result.RequiresStore)
                        {
                            processed++;
                            continue;
                        }

                        toStore.Add(result);
                    }

                    (int stored, int storeFailed) = skillStore.ApplySunnyAxesMaintenanceBatch(toStore);

                    if (stored > 0)
                        skillProvider.InvalidateSongSelectSkillFilters();

                    return (processed + stored, failed + storeFailed);
                },
                beatmap => ((IWorkingBeatmapCache)beatmapManager).Invalidate(beatmap),
                r => r is { RequiresStore: true },
                (n, committed, total, final) =>
                    updateMaintenanceBatchProgress(n, committed, total, final, ref lastSunnyAxesMaintenanceProgressBatch, "Sunny skill axes maintenance"));

        private ChartBatchResult runKeyPatternAxesMaintenance(
            IReadOnlyList<Guid> work,
            ProgressNotification? notification,
            Func<BeatmapInfo, EzKeyPatternMaintenanceResult?> compute)
        {
            int workers = Math.Min(analysisWorkerCount, Math.Max(work.Count, 1));
            var pending = new BlockingCollection<(Guid Id, EzKeyPatternMaintenanceResult? Result)>(sunny_maintenance_queue_capacity);

            lastKeyPatternAxesMaintenanceProgressBatch = -1;

            try
            {
                return runKeyPatternAxesMaintenanceWithQueue(work, notification, compute, pending, workers);
            }
            finally
            {
                pending.Dispose();
            }
        }

        private ChartBatchResult runKeyPatternAxesMaintenanceWithQueue(
            IReadOnlyList<Guid> work,
            ProgressNotification? notification,
            Func<BeatmapInfo, EzKeyPatternMaintenanceResult?> compute,
            BlockingCollection<(Guid Id, EzKeyPatternMaintenanceResult? Result)> pending,
            int workers)
            => runGuidMaintenanceWithQueue(
                work,
                notification,
                compute,
                pending,
                workers,
                "ez-keypattern-axes",
                batch =>
                {
                    int failed = 0;
                    int processed = 0;
                    var toStore = new List<(Guid Id, EzKeyPatternMaintenanceResult?)>();

                    foreach (var (id, result) in batch)
                    {
                        if (result == null)
                        {
                            failed++;
                            continue;
                        }

                        if (!result.RequiresStore)
                        {
                            processed++;
                            continue;
                        }

                        toStore.Add((id, result));
                    }

                    (int stored, int storeFailed) = skillStore.ApplyKeyPatternMaintenanceBatch(toStore);

                    if (stored > 0)
                        skillProvider.InvalidateSongSelectSkillFilters();

                    return (processed + stored, failed + storeFailed);
                },
                beatmap => ((IWorkingBeatmapCache)beatmapManager).Invalidate(beatmap),
                r => r is { RequiresStore: true },
                (n, committed, total, final) =>
                    updateMaintenanceBatchProgress(n, committed, total, final, ref lastKeyPatternAxesMaintenanceProgressBatch, "KeyPattern axes maintenance"));

        private ChartBatchResult runGuidMaintenanceWithQueue<TBatchResult>(
            IReadOnlyList<Guid> work,
            ProgressNotification? notification,
            Func<BeatmapInfo, TBatchResult?> compute,
            BlockingCollection<(Guid Id, TBatchResult? Result)> pending,
            int workers,
            string threadPrefix,
            Func<IReadOnlyList<(Guid Id, TBatchResult? Result)>, (int Processed, int Failed)> applyBatch,
            Action<BeatmapInfo> invalidateBeatmap,
            Func<TBatchResult?, bool> shouldInvalidateBeatmap,
            Action<ProgressNotification?, int, int, bool> reportBatchProgress)
        {
            int total = work.Count;
            int next = -1;
            int realmShutdown = 0;
            int processed = 0;
            int failed = 0;
            var storeBatch = new List<(Guid Id, TBatchResult? Result)>(sunny_maintenance_store_batch_size);

            var writer = new Thread(writePending, 4 * 1024 * 1024)
            {
                IsBackground = true,
                Name = $"{threadPrefix}-write",
            };

            var threads = new Thread[workers];

            writer.Start();

            for (int i = 0; i < workers; i++)
            {
                threads[i] = new Thread(runComputeWorker, 4 * 1024 * 1024)
                {
                    IsBackground = true,
                    Name = $"{threadPrefix}-compute-{i}",
                };

                threads[i].Start();
            }

            foreach (var thread in threads)
                thread.Join();

            completePending();
            writer.Join();

            return new ChartBatchResult(processed + failed, processed, failed, Volatile.Read(ref realmShutdown) != 0);

            void completePending()
            {
                try
                {
                    pending.CompleteAdding();
                }
                catch (InvalidOperationException)
                {
                }
            }

            void enqueue(Guid id, TBatchResult? result)
            {
                try
                {
                    pending.Add((id, result));
                }
                catch (ObjectDisposedException)
                {
                    Interlocked.Exchange(ref realmShutdown, 1);
                    completePending();
                }
                catch (InvalidOperationException)
                {
                    Interlocked.Exchange(ref realmShutdown, 1);
                }
            }

            void runComputeWorker()
            {
                while (Volatile.Read(ref realmShutdown) == 0)
                {
                    if (notification?.State == ProgressNotificationState.Cancelled)
                        return;

                    int index = Interlocked.Increment(ref next);

                    if (index >= total)
                        return;

                    sleepIfRequired();
                    Guid id = work[index];

                    try
                    {
                        BeatmapInfo? beatmap = realmAccess.Run(r => r.Find<BeatmapInfo>(id)?.Detach());
                        TBatchResult? result = beatmap == null ? default : compute(beatmap);
                        enqueue(id, result);
                    }
                    catch (ObjectDisposedException)
                    {
                        Interlocked.Exchange(ref realmShutdown, 1);
                        completePending();
                        return;
                    }
                    catch (Exception e)
                    {
                        Logger.Log($"{threadPrefix} compute failed on {id}: {e}");
                        enqueue(id, default);
                    }
                }
            }

            void writePending()
            {
                try
                {
                    foreach (var item in pending.GetConsumingEnumerable())
                    {
                        if (Volatile.Read(ref realmShutdown) != 0)
                            continue;

                        sleepIfRequired();
                        storeBatch.Add(item);

                        if (storeBatch.Count >= sunny_maintenance_store_batch_size)
                            flushStoreBatch(finalProgress: false);
                    }

                    if (storeBatch.Count > 0 && Volatile.Read(ref realmShutdown) == 0)
                        flushStoreBatch(finalProgress: true);
                }
                finally
                {
                    storeBatch.Clear();
                }
            }

            void flushStoreBatch(bool finalProgress)
            {
                if (storeBatch.Count == 0)
                    return;

                if (Volatile.Read(ref realmShutdown) != 0)
                {
                    storeBatch.Clear();
                    return;
                }

                try
                {
                    var batchCopy = storeBatch.ToArray();
                    (int batchProcessed, int batchFailed) = applyBatch(batchCopy);
                    processed += batchProcessed;
                    failed += batchFailed;
                    storeBatch.Clear();

                    foreach (var (id, result) in batchCopy)
                    {
                        if (result != null && shouldInvalidateBeatmap(result))
                        {
                            BeatmapInfo? beatmap = realmAccess.Run(r => r.Find<BeatmapInfo>(id)?.Detach());

                            if (beatmap != null)
                                invalidateBeatmap(beatmap);
                        }
                    }

                    if (Volatile.Read(ref realmShutdown) == 0)
                        reportBatchProgress(notification, processed + failed, total, finalProgress);
                }
                catch (ObjectDisposedException)
                {
                    Interlocked.Exchange(ref realmShutdown, 1);
                    storeBatch.Clear();
                }
                catch (Exception e)
                {
                    Logger.Log($"{threadPrefix} maintenance store batch failed: {e}");
                    failed += storeBatch.Count;
                    storeBatch.Clear();
                }
            }
        }

        private ChartBatchResult runSunnyMaintenance(
            IReadOnlyList<Guid> work,
            ProgressNotification? notification,
            Func<BeatmapInfo, EzSunnyMaintenanceResult?> compute)
        {
            int workers = Math.Min(analysisWorkerCount, Math.Max(work.Count, 1));
            var pending = new BlockingCollection<(Guid Id, EzSunnyMaintenanceResult? Result)>(sunny_maintenance_queue_capacity);

            lastSunnyMaintenanceProgressBatch = -1;

            try
            {
                return runSunnyMaintenanceWithQueue(work, notification, compute, pending, workers);
            }
            finally
            {
                pending.Dispose();
            }
        }

        private ChartBatchResult runSunnyMaintenanceWithQueue(
            IReadOnlyList<Guid> work,
            ProgressNotification? notification,
            Func<BeatmapInfo, EzSunnyMaintenanceResult?> compute,
            BlockingCollection<(Guid Id, EzSunnyMaintenanceResult? Result)> pending,
            int workers)
        {
            int total = work.Count;
            int next = -1;
            int realmShutdown = 0;
            int processed = 0;
            int failed = 0;
            var storeBatch = new List<(Guid Id, EzSunnyMaintenanceResult? Result)>(sunny_maintenance_store_batch_size);

            var writer = new Thread(writePending, 4 * 1024 * 1024)
            {
                IsBackground = true,
                Name = "ez-sunny-write",
            };

            var threads = new Thread[workers];

            writer.Start();

            for (int i = 0; i < workers; i++)
            {
                threads[i] = new Thread(runComputeWorker, 4 * 1024 * 1024)
                {
                    IsBackground = true,
                    Name = $"ez-sunny-compute-{i}",
                };

                threads[i].Start();
            }

            foreach (var thread in threads)
                thread.Join();

            completePending();
            writer.Join();

            return new ChartBatchResult(processed + failed, processed, failed, Volatile.Read(ref realmShutdown) != 0);

            void completePending()
            {
                try
                {
                    pending.CompleteAdding();
                }
                catch (InvalidOperationException)
                {
                }
            }

            void enqueue(Guid id, EzSunnyMaintenanceResult? result)
            {
                try
                {
                    pending.Add((id, result));
                }
                catch (ObjectDisposedException)
                {
                    Interlocked.Exchange(ref realmShutdown, 1);
                    completePending();
                }
                catch (InvalidOperationException)
                {
                    Interlocked.Exchange(ref realmShutdown, 1);
                }
            }

            void runComputeWorker()
            {
                while (Volatile.Read(ref realmShutdown) == 0)
                {
                    if (notification?.State == ProgressNotificationState.Cancelled)
                        return;

                    int index = Interlocked.Increment(ref next);

                    if (index >= total)
                        return;

                    sleepIfRequired();
                    Guid id = work[index];

                    try
                    {
                        BeatmapInfo? beatmap = realmAccess.Run(r => r.Find<BeatmapInfo>(id)?.Detach());
                        EzSunnyMaintenanceResult? result = beatmap == null ? null : compute(beatmap);

                        if (beatmap != null && result is { RequiresStore: true, Star: >= 0 })
                            ((IWorkingBeatmapCache)beatmapManager).Invalidate(beatmap);

                        enqueue(id, result);
                    }
                    catch (ObjectDisposedException)
                    {
                        Interlocked.Exchange(ref realmShutdown, 1);
                        completePending();
                        return;
                    }
                    catch (Exception e)
                    {
                        Logger.Log($"Sunny compute failed on {id}: {e}");
                        enqueue(id, null);
                    }
                }
            }

            void writePending()
            {
                try
                {
                    foreach (var item in pending.GetConsumingEnumerable())
                    {
                        if (Volatile.Read(ref realmShutdown) != 0)
                            continue;

                        sleepIfRequired();

                        storeBatch.Add(item);

                        if (storeBatch.Count >= sunny_maintenance_store_batch_size)
                            flushStoreBatch(finalProgress: false);
                    }

                    if (storeBatch.Count > 0 && Volatile.Read(ref realmShutdown) == 0)
                        flushStoreBatch(finalProgress: true);
                }
                finally
                {
                    storeBatch.Clear();
                }
            }

            void flushStoreBatch(bool finalProgress)
            {
                if (storeBatch.Count == 0)
                    return;

                if (Volatile.Read(ref realmShutdown) != 0)
                {
                    storeBatch.Clear();
                    return;
                }

                try
                {
                    var batchCopy = storeBatch.ToArray();
                    (int batchProcessed, int batchFailed) = skillStore.ApplySunnyMaintenanceBatch(batchCopy);
                    processed += batchProcessed;
                    failed += batchFailed;
                    storeBatch.Clear();

                    if (Volatile.Read(ref realmShutdown) == 0)
                        updateSunnyMaintenanceBatchProgress(notification, processed + failed, total, finalProgress);
                }
                catch (ObjectDisposedException)
                {
                    Interlocked.Exchange(ref realmShutdown, 1);
                    storeBatch.Clear();
                }
                catch (Exception e)
                {
                    Logger.Log($"Sunny maintenance store batch failed: {e}");
                    failed += storeBatch.Count;
                    storeBatch.Clear();
                }
            }
        }

        /// <summary>
        /// How many charts the analysis passes compute at once.
        /// </summary>
        /// <remarks>
        /// The per-chart work is CPU bound and independent, so a single thread leaves most of the machine idle: one
        /// chart is a beatmap load, a conversion, and then the systems that read it. Workers are real threads rather
        /// than pool tasks because the engines behind them are per-thread state, and one core is left for the UI.
        /// Sunny SR uses <see cref="runSunnyMaintenance"/>: compute stays parallel; results store in batches of <see cref="sunny_maintenance_store_batch_size"/>.
        /// </remarks>
        private static int analysisWorkerCount => Math.Clamp(Environment.ProcessorCount - 1, 1, 8);

        /// <summary>
        /// Runs <paramref name="work"/> through <paramref name="process"/> on <see cref="analysisWorkerCount"/> threads.
        /// </summary>
        /// <param name="process">Per-item work. Returning false counts the item as failed instead of processed.</param>
        /// <remarks>
        /// A disposed store (shutdown) abandons the pass rather than being reported once per remaining chart, which is
        /// what a per-item exception would do. Cancellation is read from the notification's state, so a cancel takes
        /// effect between charts on every worker.
        /// </remarks>
        private ChartBatchResult runChartBatch<T>(IReadOnlyList<T> work, Func<T, bool> process, ProgressNotification? notification)
        {
            int total = work.Count;
            int next = -1;
            int attempted = 0;
            int processed = 0;
            int failed = 0;
            int aborted = 0;

            int workers = Math.Min(analysisWorkerCount, total);
            var threads = new Thread[workers];

            for (int i = 0; i < workers; i++)
            {
                threads[i] = new Thread(runWorker, 4 * 1024 * 1024)
                {
                    IsBackground = true,
                    Name = $"ez-analysis-{i}",
                };

                threads[i].Start();
            }

            foreach (var thread in threads)
                thread.Join();

            return new ChartBatchResult(Volatile.Read(ref attempted), processed, failed, Volatile.Read(ref aborted) != 0);

            void runWorker()
            {
                while (Volatile.Read(ref aborted) == 0)
                {
                    if (notification?.State == ProgressNotificationState.Cancelled)
                        return;

                    int index = Interlocked.Increment(ref next);

                    if (index >= total)
                        return;

                    sleepIfRequired();

                    bool ok;

                    try
                    {
                        ok = process(work[index]);
                    }
                    catch (ObjectDisposedException)
                    {
                        Interlocked.Exchange(ref aborted, 1);
                        return;
                    }
                    catch (Exception e)
                    {
                        Logger.Log($"Background analysis work failed on {work[index]}: {e}");
                        ok = false;
                    }

                    if (ok)
                        Interlocked.Increment(ref processed);
                    else
                        Interlocked.Increment(ref failed);

                    int current = Interlocked.Increment(ref attempted);
                    updateNotificationProgress(notification, current, total);
                }
            }
        }

        /// <summary>Outcome of one <see cref="runChartBatch{T}"/>.</summary>
        private readonly record struct ChartBatchResult(int Attempted, int Processed, int Failed, bool Aborted);

        private float lastNotificationProgressReported = -1;

        private int lastSunnyMaintenanceProgressBatch = -1;

        private int lastChartChainMaintenanceProgressBatch = -1;

        private int lastSunnyAxesMaintenanceProgressBatch = -1;

        private int lastKeyPatternAxesMaintenanceProgressBatch = -1;

        private const int notification_progress_update_interval = 25;

        /// <summary>
        /// Base text per notification, so a progress update replaces the count instead of parsing the current text.
        /// Parsing would cut a localized running line at its own parenthesis and drop the stage list.
        /// </summary>
        private readonly Dictionary<ProgressNotification, LocalisableString> notificationBaseText = new Dictionary<ProgressNotification, LocalisableString>();

        private readonly Lock notificationTextLock = new Lock();

        private void updateNotificationProgress(ProgressNotification? notification, int processedCount, int totalCount, float progressStart = 0, float progressScale = 1)
        {
            if (notification == null)
                return;

            // a fixed interval means batches smaller than it never report anything between the initial 0 and
            // completion, which reads as a permanently stuck progress bar.
            int updateInterval = Math.Max(1, Math.Min(notification_progress_update_interval, totalCount / 20));
            float progress = progressStart + progressScale * processedCount / totalCount;
            float progressInterval = progressScale * updateInterval / totalCount;

            bool shouldUpdate = processedCount == 0 ||
                                processedCount >= totalCount ||
                                progress - Volatile.Read(ref lastNotificationProgressReported) >= progressInterval;

            if (!shouldUpdate)
                return;

            // Several analysis workers report at once; a stale value here only means a redundant UI update.
            Volatile.Write(ref lastNotificationProgressReported, progress);

            Schedule(() =>
            {
                if (notification.State == ProgressNotificationState.Cancelled)
                    return;

                if (progress < notification.Progress)
                    return;

                LocalisableString baseText;

                lock (notificationTextLock)
                {
                    if (!notificationBaseText.TryGetValue(notification, out baseText))
                        baseText = notification.Text;
                }

                notification.Text = $"{baseText} ({EzAnalysisNotificationStrings.Progress(processedCount, totalCount)})";
                notification.Progress = progress;
            });

            if (processedCount > 0 && processedCount % 25 == 0)
                Logger.Log($"Background progress: {processedCount} of {totalCount}");
        }

        private void updateSunnyMaintenanceBatchProgress(ProgressNotification? notification, int committedCount, int totalCount, bool finalProgressUpdate)
            => updateMaintenanceBatchProgress(notification, committedCount, totalCount, finalProgressUpdate, ref lastSunnyMaintenanceProgressBatch, "Sunny maintenance");

        private void updateChartChainMaintenanceBatchProgress(ProgressNotification? notification, int committedCount, int totalCount, bool finalProgressUpdate)
            => updateMaintenanceBatchProgress(notification, committedCount, totalCount, finalProgressUpdate, ref lastChartChainMaintenanceProgressBatch, "Chart chain maintenance");

        private void updateMaintenanceBatchProgress(
            ProgressNotification? notification,
            int committedCount,
            int totalCount,
            bool finalProgressUpdate,
            ref int lastCompletedBatches,
            string progressLogLabel)
        {
            if (notification == null)
                return;

            int completedBatches = committedCount / sunny_maintenance_store_batch_size;

            if (!finalProgressUpdate)
            {
                if (committedCount == 0 || completedBatches <= Volatile.Read(ref lastCompletedBatches))
                    return;
            }

            int displayCount = finalProgressUpdate ? committedCount : completedBatches * sunny_maintenance_store_batch_size;

            if (!finalProgressUpdate && displayCount == 0)
                return;

            Volatile.Write(ref lastCompletedBatches, completedBatches);

            updateMaintenanceBatchProgressUi(notification, displayCount, totalCount, finalProgressUpdate, progressLogLabel);
        }

        private void updateMaintenanceBatchProgressUi(ProgressNotification? notification, int displayCount, int totalCount, bool finalProgressUpdate, string progressLogLabel)
        {
            if (notification == null)
                return;

            float progress = totalCount > 0 ? (float)displayCount / totalCount : 1;

            Schedule(() =>
            {
                if (notification.State == ProgressNotificationState.Cancelled && !finalProgressUpdate)
                    return;

                if (progress < notification.Progress)
                    return;

                LocalisableString baseText;

                lock (notificationTextLock)
                {
                    if (!notificationBaseText.TryGetValue(notification, out baseText))
                        baseText = notification.Text;
                }

                notification.Text = $"{baseText} ({EzAnalysisNotificationStrings.Progress(displayCount, totalCount)})";
                notification.Progress = progress;

                if (displayCount > 0 && displayCount % sunny_maintenance_store_batch_size == 0)
                    Logger.Log($"{progressLogLabel} progress: {displayCount} of {totalCount}");
            });
        }

        private void completeNotification(ProgressNotification? notification, int processedCount, int totalCount, int? failedCount = null)
        {
            if (notification == null)
                return;

            Schedule(() =>
            {
                if (totalCount == 0)
                {
                    notification.CompleteSilently();
                }
                else if (processedCount == totalCount)
                {
                    notification.CompletionText = $"{EzAnalysisNotificationStrings.CompletedCount(processedCount)}{notification.CompletionText}";
                    notification.Progress = 1;
                    notification.State = ProgressNotificationState.Completed;
                }
                else
                {
                    LocalisableString baseText;

                    lock (notificationTextLock)
                    {
                        if (!notificationBaseText.TryGetValue(notification, out baseText))
                            baseText = notification.Text;
                    }

                    notification.Text = $"{EzAnalysisNotificationStrings.Progress(processedCount, totalCount)} {baseText}";

                    // We may have arrived here due to user cancellation or completion with failures.
                    if (failedCount > 0)
                        notification.Text = $"{notification.Text}{EzAnalysisNotificationStrings.FailedCount(failedCount.Value)}";

                    notification.State = ProgressNotificationState.Cancelled;
                }

                lock (notificationTextLock)
                    notificationBaseText.Remove(notification);
            });
        }

        private ProgressNotification? showProgressNotification(int totalCount, LocalisableString running, LocalisableString completed, bool dismissOverlappingPrep = true, bool isCritical = false)
        {
            if (notificationOverlay == null)
            {
                Logger.Log("Background progress notification skipped because INotificationOverlay is unavailable.");
                return null;
            }

            if (dismissOverlappingPrep)
            {
                dismissEzRealmMaintenancePrepNotification();
                ezRealmMaintenanceStageNotificationPosted = true;
            }

            ProgressNotification notification = new ProgressNotification
            {
                Text = running,
                CompletionText = completed,
                State = ProgressNotificationState.Active,
                IsCritical = isCritical
            };

            notification.Text = $"{running} ({EzAnalysisNotificationStrings.Progress(0, totalCount)})";

            lock (notificationTextLock)
                notificationBaseText[notification] = running;

            lastNotificationProgressReported = -1;

            Schedule(() => notificationOverlay?.Post(notification));

            return notification;
        }

        private void sleepIfRequired()
        {
            // Importantly, also sleep if high performance session is active.
            // If we don't do this, memory usage can become runaway due to GC running in a more lenient mode.
            while (localUserPlayInfo?.PlayingState.Value != LocalUserPlayingState.NotPlaying || highPerformanceSessionManager?.IsSessionActive == true)
            {
                Logger.Log("Background processing sleeping due to active gameplay...");
                Thread.Sleep(TimeToSleepDuringGameplay);
            }
        }
    }
}
