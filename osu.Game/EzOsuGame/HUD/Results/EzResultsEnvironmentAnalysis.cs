// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Bindables;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Screen-scoped live environment analysis for Ez V2 results.
    /// Stored scores stay on the fast path; hypothetical JudgeMode, HealthMode or OffsetPlus reruns replay.
    /// </summary>
    public sealed class EzResultsEnvironmentAnalysis : IDisposable
    {
        public const int OFFSET_DEBOUNCE_MS = 300;

        private readonly object sync = new object();
        private readonly Dictionary<EzResultsEnvironmentKey, EzResultsEnvironmentSnapshot> cache = new Dictionary<EzResultsEnvironmentKey, EzResultsEnvironmentSnapshot>();
        private readonly Bindable<EzResultsEnvironmentSnapshot?> currentSnapshot = new Bindable<EzResultsEnvironmentSnapshot?>();
        private readonly BindableInt analysisVersion = new BindableInt();

        private readonly List<IBindable> configBindables = new List<IBindable>();
        private IBindable<int>? backfillVersion;

        private Ez2ConfigManager? ezConfig;
        private BeatmapManager? beatmapManager;
        private ScoreManager? scoreManager;
        private IEzReplaySession? replaySession;
        private Scheduler? scheduler;
        private ScoreInfo? currentScore;
        private GameplayEnvironment? lastRequestedEnvironment;
        private CancellationTokenSource? runCancellation;
        private CancellationTokenSource? debounceCancellation;
        private int generation;
        private bool disposed;
        private bool attached;

        internal int OffsetDebounceMilliseconds { get; set; } = OFFSET_DEBOUNCE_MS;

        private int replayRunCount;

        internal int ReplayRunCount => replayRunCount;

        internal Func<ScoreInfo, CancellationToken, Task<IBeatmap?>>? BeatmapLoader { get; set; }

        internal Func<ScoreInfo, Score?>? ScoreResolver { get; set; }

        /// <summary>
        /// Latest completed snapshot for the current score and environment.
        /// </summary>
        public IBindable<EzResultsEnvironmentSnapshot?> CurrentSnapshot => currentSnapshot;

        /// <summary>
        /// Increments after a snapshot for the current generation is published.
        /// </summary>
        public IBindable<int> AnalysisVersion => analysisVersion;

        public void Attach(Ez2ConfigManager ezConfig, BeatmapManager? beatmapManager, ScoreManager? scoreManager, IEzReplaySession? replaySession, Scheduler? scheduler = null)
        {
            lock (sync)
            {
                ObjectDisposedException.ThrowIf(disposed, this);

                if (attached)
                    return;

                this.ezConfig = ezConfig;
                this.beatmapManager = beatmapManager;
                this.scoreManager = scoreManager;
                this.replaySession = replaySession;
                this.scheduler = scheduler;
                attached = true;
            }

            bindConfig(ezConfig);
        }

        public void SetScore(ScoreInfo score)
        {
            lock (sync)
            {
                ObjectDisposedException.ThrowIf(disposed, this);

                if (ReferenceEquals(currentScore, score))
                    return;

                currentScore = score;
                cache.Clear();
                lastRequestedEnvironment = null;
            }

            requestAnalysis(debounceOffset: false);
        }

        /// <summary>
        /// Observes score-data backfill once for the owning results screen.
        /// </summary>
        public void ObserveBackfill(IBindable<int> version)
        {
            backfillVersion?.UnbindAll();
            backfillVersion = version.GetBoundCopy();
            backfillVersion.BindValueChanged(_ => NotifyScoreDataChanged());
        }

        /// <summary>
        /// Recomputes the current score after hit events or health data were backfilled in place.
        /// </summary>
        public void NotifyScoreDataChanged()
        {
            lock (sync)
            {
                ObjectDisposedException.ThrowIf(disposed, this);

                if (!attached || currentScore == null)
                    return;

                cache.Clear();
                lastRequestedEnvironment = null;
            }

            requestAnalysis(debounceOffset: false);
        }

        /// <summary>
        /// Whether the live environment or OffsetPlus requires a hypothetical replay rerun.
        /// </summary>
        public static bool IsHypothetical(ScoreInfo score, GameplayEnvironment live)
        {
            if (relevantOffset(score, live) != 0)
                return true;

            if (score.GameplayEnvironmentSnapshot is { } stored)
            {
                if (stored.JudgeMode != live.JudgeMode)
                    return true;

                if (isMania(score) && stored.HealthMode != live.HealthMode)
                    return true;

                if (isMania(score) && stored.JudgePrecedence != live.JudgePrecedence)
                    return true;

                if (isMania(score) && stored.BmsPoorHitResultEnable != live.BmsPoorHitResultEnable)
                    return true;

                return false;
            }

            if (score.TryGetManiaGameplayModes(out int judgeMode, out int healthMode))
                return live.JudgeMode != (EzEnumJudgeMode)judgeMode || live.HealthMode != (EzEnumHealthMode)healthMode;

            if (score.TryGetStdGameplayMode(out int stdMode))
                return live.JudgeMode != (EzEnumJudgeMode)stdMode;

            return false;
        }

        public GameplayEnvironment ReadLiveEnvironment(ScoreInfo score)
        {
            if (ezConfig == null)
                throw new InvalidOperationException($"{nameof(EzResultsEnvironmentAnalysis)} has not been attached.");

            return ezConfig.ResolveEnvironment(ReplayRunPurpose.ForLive, score);
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (disposed)
                    return;

                disposed = true;
                generation++;
                cancelLocked();
                cache.Clear();
                currentScore = null;
            }

            backfillVersion?.UnbindAll();
            backfillVersion = null;
            unbindConfig();
        }

        private void bindConfig(Ez2ConfigManager config)
        {
            bind<EzEnumJudgeMode>(config, Ez2Setting.ManiaJudgeMode, offsetOnly: false);
            bind<EzEnumJudgeMode>(config, Ez2Setting.StdJudgeMode, offsetOnly: false);
            bind<EzEnumHealthMode>(config, Ez2Setting.ManiaHealthMode, offsetOnly: false);
            bind<EzEnumJudgePrecedence>(config, Ez2Setting.JudgePrecedence, offsetOnly: false);
            bind<bool>(config, Ez2Setting.BmsPoorHitResultEnable, offsetOnly: false);
            bind<double>(config, Ez2Setting.OffsetPlusMania, offsetOnly: true);
            bind<double>(config, Ez2Setting.OffsetPlusNonMania, offsetOnly: true);
        }

        private void bind<T>(Ez2ConfigManager config, Ez2Setting setting, bool offsetOnly)
        {
            // BindWith attaches this owned instance to the config original. Dispose can UnbindAll it alone.
            var bindable = new Bindable<T>();
            config.BindWith(setting, bindable);
            bindable.BindValueChanged(_ => requestAnalysis(offsetOnly));
            configBindables.Add(bindable);
        }

        private void unbindConfig()
        {
            foreach (var bindable in configBindables)
                bindable.UnbindAll();

            configBindables.Clear();
        }

        private void requestAnalysis(bool debounceOffset)
        {
            ScoreInfo? score;
            GameplayEnvironment? live;
            bool shouldDebounce;

            lock (sync)
            {
                if (disposed || !attached || currentScore == null || ezConfig == null)
                    return;

                score = currentScore;
                live = ezConfig.ResolveEnvironment(ReplayRunPurpose.ForLive, score);
                shouldDebounce = debounceOffset && lastRequestedEnvironment != null && isOffsetOnlyChange(score, lastRequestedEnvironment, live);
                lastRequestedEnvironment = live;
            }

            if (shouldDebounce)
            {
                debounce(score, live);
                return;
            }

            lock (sync)
                cancelDebounceLocked();

            startRun(score, live);
        }

        private void debounce(ScoreInfo score, GameplayEnvironment live)
        {
            CancellationToken token;
            int debounceMs;

            lock (sync)
            {
                cancelDebounceLocked();
                debounceCancellation = new CancellationTokenSource();
                token = debounceCancellation.Token;
                debounceMs = OffsetDebounceMilliseconds;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(debounceMs, token).ConfigureAwait(false);

                    if (!token.IsCancellationRequested)
                        startRun(score, live);
                }
                catch (OperationCanceledException)
                {
                }
                catch (ObjectDisposedException)
                {
                }
            }, token);
        }

        private void startRun(ScoreInfo score, GameplayEnvironment live)
        {
            int runGeneration;
            CancellationToken token = default;
            EzResultsEnvironmentKey key = EzResultsEnvironmentKey.From(score, live);
            EzResultsEnvironmentSnapshot? cached = null;

            lock (sync)
            {
                if (disposed || !ReferenceEquals(currentScore, score) || lastRequestedEnvironment != live)
                    return;

                cancelRunLocked();
                runGeneration = ++generation;

                if (!cache.TryGetValue(key, out cached))
                {
                    runCancellation = new CancellationTokenSource();
                    token = runCancellation.Token;
                }
            }

            if (cached != null)
            {
                publish(cached);
                return;
            }

            _ = runAsync(score, live, key, runGeneration, token);
        }

        private async Task runAsync(ScoreInfo score, GameplayEnvironment live, EzResultsEnvironmentKey key, int runGeneration, CancellationToken cancellationToken)
        {
            try
            {
                var (snapshot, cacheable) = await computeAsync(score, live, cancellationToken).ConfigureAwait(false);
                EzResultsEnvironmentSnapshot? toPublish = null;

                lock (sync)
                {
                    if (disposed || runGeneration != generation || cancellationToken.IsCancellationRequested || !ReferenceEquals(currentScore, score))
                        return;

                    if (cacheable)
                        cache[key] = snapshot;

                    toPublish = snapshot;
                }

                if (toPublish != null)
                    publish(toPublish);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to analyse results environment for score {score.ID}.");
            }
        }

        private async Task<(EzResultsEnvironmentSnapshot Snapshot, bool Cacheable)> computeAsync(ScoreInfo score, GameplayEnvironment live, CancellationToken cancellationToken)
        {
            bool hypothetical = IsHypothetical(score, live);
            IBeatmap? playableBeatmap = await loadBeatmapAsync(score, cancellationToken).ConfigureAwait(false);

            if (!hypothetical)
                return (createStoredSnapshot(score, live, playableBeatmap), true);

            var replayScore = resolveReplayScore(score);

            if (replayScore == null || playableBeatmap == null || replaySession == null)
                return (createStoredSnapshot(score, live, playableBeatmap), false);

            Interlocked.Increment(ref replayRunCount);

            var result = await replaySession.RunRequestAsync(
                new ReplayRunRequest(replayScore.DeepClone(), playableBeatmap, ReplayRunPurpose.ForLive)
                {
                    IncludeGlobalManiaOffset = true,
                }, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            if (!result.IsValidReplay)
                return (createStoredSnapshot(score, live, playableBeatmap), false);

            return (createHypotheticalSnapshot(score, live, playableBeatmap, result.Score.ScoreInfo), true);
        }

        private EzResultsEnvironmentSnapshot createStoredSnapshot(ScoreInfo score, GameplayEnvironment live, IBeatmap? playableBeatmap)
        {
            IReadOnlyList<HitEvent> hitEvents = score.HitEvents.ToList();
            IReadOnlyList<HealthValue> healthGraph = score.HealthGraph.Count > 0
                ? score.HealthGraph.ToList()
                : EzResultsHealthSeries.Simulate(hitEvents);

            return new EzResultsEnvironmentSnapshot(
                score,
                score,
                false,
                live,
                playableBeatmap,
                hitEvents,
                healthGraph,
                createStatistics(score, hitEvents, playableBeatmap));
        }

        private static EzResultsEnvironmentSnapshot createHypotheticalSnapshot(ScoreInfo storedScore, GameplayEnvironment live, IBeatmap playableBeatmap, ScoreInfo sessionScore)
        {
            IReadOnlyList<HitEvent> hitEvents = sessionScore.HitEvents.ToList();
            IReadOnlyList<HealthValue> healthGraph = EzResultsHealthSimulator.Simulate(storedScore, playableBeatmap, hitEvents, live.HealthMode);

            var displayScore = storedScore.DeepClone();
            displayScore.HitEvents = hitEvents as List<HitEvent> ?? hitEvents.ToList();
            displayScore.HealthGraph = healthGraph as List<HealthValue> ?? healthGraph.ToList();
            displayScore.Statistics = new Dictionary<HitResult, int>(sessionScore.Statistics);
            displayScore.MaximumStatistics = new Dictionary<HitResult, int>(sessionScore.MaximumStatistics);
            displayScore.Accuracy = sessionScore.Accuracy;
            displayScore.TotalScore = sessionScore.TotalScore;
            displayScore.MaxCombo = sessionScore.MaxCombo;
            displayScore.Rank = sessionScore.Rank;
            displayScore.Passed = sessionScore.Passed;
            displayScore.Combo = sessionScore.Combo;
            displayScore.JudgeMode = (int)live.JudgeMode;
            displayScore.HealthMode = (int)live.HealthMode;
            displayScore.GameplayEnvironmentSnapshot = live;

            return new EzResultsEnvironmentSnapshot(
                storedScore,
                displayScore,
                true,
                live,
                playableBeatmap,
                hitEvents,
                healthGraph,
                createStatistics(displayScore, hitEvents, playableBeatmap));
        }

        private static StatisticItem[] createStatistics(ScoreInfo score, IReadOnlyList<HitEvent> hitEvents, IBeatmap? playableBeatmap)
        {
            if (playableBeatmap == null)
                return [];

            try
            {
                var statisticsScore = score;

                if (score.HitEvents.Count == 0 && hitEvents.Count > 0)
                {
                    statisticsScore = score.DeepClone();
                    statisticsScore.HitEvents = hitEvents as List<HitEvent> ?? hitEvents.ToList();
                }

                return score.Ruleset.CreateInstance().CreateStatisticsForScore(statisticsScore, playableBeatmap);
            }
            catch
            {
                return [];
            }
        }

        private async Task<IBeatmap?> loadBeatmapAsync(ScoreInfo score, CancellationToken cancellationToken)
        {
            if (BeatmapLoader != null)
                return await BeatmapLoader(score, cancellationToken).ConfigureAwait(false);

            if (beatmapManager == null || score.BeatmapInfo == null)
                return null;

            try
            {
                var workingBeatmap = beatmapManager.GetWorkingBeatmap(score.BeatmapInfo);
                IReadOnlyList<Mod> mods = score.Mods;
                return await Task.Run(() => workingBeatmap.GetPlayableBeatmap(score.Ruleset, mods, cancellationToken), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to load playable beatmap for results environment analysis of score {score.ID}.");
                return null;
            }
        }

        private Score? resolveReplayScore(ScoreInfo score)
        {
            if (ScoreResolver != null)
                return ScoreResolver(score);

            return scoreManager?.GetScore(score);
        }

        private void publish(EzResultsEnvironmentSnapshot snapshot)
        {
            void apply()
            {
                currentSnapshot.Value = snapshot;
                analysisVersion.Value++;
            }

            if (scheduler != null)
                scheduler.Add(apply);
            else
                apply();
        }

        private void cancelLocked()
        {
            cancelDebounceLocked();
            cancelRunLocked();
        }

        private void cancelRunLocked()
        {
            if (runCancellation == null)
                return;

            try
            {
                runCancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            runCancellation.Dispose();
            runCancellation = null;
        }

        private void cancelDebounceLocked()
        {
            if (debounceCancellation == null)
                return;

            try
            {
                debounceCancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            debounceCancellation.Dispose();
            debounceCancellation = null;
        }

        private static bool isOffsetOnlyChange(ScoreInfo score, GameplayEnvironment previous, GameplayEnvironment next)
        {
            if (previous.JudgeMode != next.JudgeMode
                || previous.HealthMode != next.HealthMode
                || previous.JudgePrecedence != next.JudgePrecedence
                || previous.BmsPoorHitResultEnable != next.BmsPoorHitResultEnable)
                return false;

            return relevantOffset(score, previous) != relevantOffset(score, next);
        }

        private static double relevantOffset(ScoreInfo score, GameplayEnvironment environment)
            => isMania(score) ? environment.OffsetPlusMania : environment.OffsetPlusNonMania;

        private static bool isMania(ScoreInfo score) => score.Ruleset.OnlineID == 3;
    }
}
