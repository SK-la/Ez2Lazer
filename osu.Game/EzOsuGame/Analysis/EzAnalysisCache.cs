// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Lists;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.Skills.Dan;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.SkillTag.KeyPattern;
using osu.Game.EzOsuGame.Skills.SSR;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Select;

namespace osu.Game.EzOsuGame.Analysis
{
    /// <summary>
    /// 选歌 Ez 分析前台缓存与派发点。调用方只描述要分析的谱面 / 规则集 / mods，不指定读哪一层。
    ///
    /// 数据层：L1 Realm 基线列（星 / PP）；L2 主 SQLite NoMod KPS 切片与本会话 store；L3
    /// <see cref="EzAnalysisComputation"/> 整段 live pass。合成发生在 L3 结果进入 session 之前
    /// （Sunny 星可覆盖为 L1），以及 <see cref="ReadVariantValues"/>。
    ///
    /// 派发顺序：本会话 store → 即时计算（受 <see cref="Ez2Setting.EzAnalysisRecEnabled"/>）→ 主 SQLite NoMod 切片
    /// （受 <see cref="Ez2Setting.EzAnalysisSqliteEnabled"/>）→ 无结果。
    /// 已存切片只描述本规则集 NoMod 的 kps/KPC，没有轴和 Dan。
    /// 面板绑定不在调用线程上读切片；已存切片立即调度回填，<c>computationDelay</c> 只约束 live pass。
    /// Rec 关闭时 Sunny 与 KeyPattern 多边形可从已落库轴合成；Rec 开启时 live pass 覆盖它们。有 mod 或换规则集的请求没有已存切片，由即时计算回答。
    /// 标量（星 / PP / 技能星）经 <see cref="ReadVariantValues"/> 按当前选中系统读取，缺失的半侧才回落到基线列。
    /// Realm 写入由启动期 BDSP 或谱面更新期 BeatmapUpdater 发起；本 cache 的计算结果只进入会话缓存。
    /// </summary>
    /// <summary>
    /// The single place every analysis consumer goes through. Schedule (debounce, cancellation, tracked bindables)
    /// is its job; the values themselves live in <see cref="EzAnalysisLiveCache"/>, which is shared with the
    /// skill provider so there is one session store rather than one per component.
    /// </summary>
    public partial class EzAnalysisCache : Component, IEzChartAnalysisLookup
    {
        private static int computeFailCount;
        private readonly EzAnalysisLiveCache liveMetrics;

        /// <summary>
        /// Results from batch passes that run while on-demand analysis is off. <see cref="TryGet"/> does not read this,
        /// so a profile or dan backfill cannot publish a live pass onto song select.
        /// </summary>
        private readonly EzAnalysisLiveCache batchMetrics = new EzAnalysisLiveCache();

        /// <summary>
        /// Passes currently running or queued, keyed like <see cref="EzAnalysisLiveCache"/>. A second request for the
        /// same key joins the running pass instead of queueing a duplicate behind it.
        /// </summary>
        private readonly ConcurrentDictionary<EzAnalysisLiveCache.AnalysisKey, InFlightPass> inFlightPasses
            = new ConcurrentDictionary<EzAnalysisLiveCache.AnalysisKey, InFlightPass>();

        public EzAnalysisCache(EzAnalysisLiveCache? liveMetrics = null)
        {
            this.liveMetrics = liveMetrics ?? new EzAnalysisLiveCache();
        }

        internal EzAnalysisCache(EzAnalysisLiveCache? liveMetrics, EzSkillProvider skillProvider)
            : this(liveMetrics)
        {
            this.skillProvider = skillProvider;
        }

        private readonly ThreadedTaskScheduler updateScheduler = new ThreadedTaskScheduler(1, nameof(EzAnalysisCache));
        private readonly WeakList<BindableBeatmapEzAnalysis> trackedBindables = new WeakList<BindableBeatmapEzAnalysis>();
        private readonly WeakList<BindableBeatmapChartDan> trackedChartDanBindables = new WeakList<BindableBeatmapChartDan>();
        private readonly WeakList<BindableBeatmapSkillTags> trackedSkillTagBindables = new WeakList<BindableBeatmapSkillTags>();
        private readonly List<CancellationTokenSource> linkedCancellationSources = new List<CancellationTokenSource>();
        private readonly Lock bindableUpdateLock = new Lock();

        private CancellationTokenSource trackedUpdateCancellationSource = new CancellationTokenSource();
        private ModSettingChangeTracker? modSettingChangeTracker;
        private ScheduledDelegate? debouncedModSettingsChange;

        private readonly Bindable<bool> runtimeAnalysisEnabled = new Bindable<bool>();
        private IBindable<string>? analysisSystemSelection;
        private EzRadarDisplayMode? skillTagRadarMode;

        /// <summary>
        /// The two SunnySR coefficients. Session results are dropped when either changes, because an entry computed
        /// under the old pair would otherwise answer for the new one.
        /// </summary>
        /// <remarks>
        /// This is a session-only invalidation, not a version bump: stored rows keep whatever they were computed
        /// with, exactly as the settings describe themselves.
        /// </remarks>
        private readonly List<IBindable<double>> ssrTuningBindables = new List<IBindable<double>>();

        private const int mod_settings_debounce = SongSelect.DIFFICULTY_CALCULATION_DEBOUNCE + 10;

        [Resolved]
        private EzAnalysisDatabase analysisDatabase { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [Resolved]
        private Bindable<RulesetInfo> currentRuleset { get; set; } = null!;

        [Resolved]
        private Bindable<IReadOnlyList<Mod>> currentMods { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private EzSkillProvider? skillProvider { get; set; }

        [BackgroundDependencyLoader]
        private void load(Ez2ConfigManager ezConfig)
        {
            // GetBindable() is a weak copy; BindWith keeps this cache on the config bindable.
            ezConfig.BindWith(Ez2Setting.EzAnalysisRecEnabled, runtimeAnalysisEnabled);

            // A coefficient change makes every held result stale; dropping them costs a recompute of whatever is on
            // screen, the same price the first visit paid.
            ssrTuningBindables.Add(ezConfig.GetBindable<double>(Ez2Setting.SsrRescaleThreshold));
            ssrTuningBindables.Add(ezConfig.GetBindable<double>(Ez2Setting.SsrLnMultiplier));

            analysisSystemSelection = ezConfig.GetBindable<string>(Ez2Setting.AnalysisSystemSelection);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            runtimeAnalysisEnabled.BindValueChanged(v =>
            {
                if (!v.NewValue)
                {
                    disableAnalysisRuntime();
                    return;
                }

                Scheduler.AddOnce(updateTrackedBindables);
            }, true);

            foreach (var tuning in ssrTuningBindables)
            {
                tuning.BindValueChanged(_ =>
                {
                    // Live values only: no version bump, no stored row is touched.
                    liveMetrics.ClearAll();
                    Scheduler.AddOnce(updateTrackedBindables);
                });
            }

            currentRuleset.BindValueChanged(_ => Scheduler.AddOnce(updateTrackedBindables));

            analysisSystemSelection?.BindValueChanged(_ => Scheduler.AddOnce(refreshTrackedSkillTags));

            if (skillProvider != null)
                skillProvider.SongSelectSkillFiltersInvalidated += onSongSelectSkillFiltersInvalidated;

            currentMods.BindValueChanged(mods =>
            {
                if (mods.OldValue.SequenceEqual(mods.NewValue, ReferenceEqualityComparer.Instance))
                    return;

                modSettingChangeTracker?.Dispose();

                Scheduler.AddOnce(updateTrackedBindables);

                modSettingChangeTracker = new ModSettingChangeTracker(mods.NewValue);
                modSettingChangeTracker.SettingChanged += _ =>
                {
                    lock (bindableUpdateLock)
                    {
                        debouncedModSettingsChange?.Cancel();
                        debouncedModSettingsChange = Scheduler.AddDelayed(updateTrackedBindables, mod_settings_debounce);
                    }
                };
            }, true);
        }

        public void Invalidate(IBeatmapInfo oldBeatmap, IBeatmapInfo newBeatmap)
        {
            liveMetrics.InvalidateSubject(oldBeatmap.Hash);

            lock (bindableUpdateLock)
            {
                bool trackedBindablesRefreshRequired = false;

                foreach (var bindable in trackedBindables.Where(b => b.BeatmapInfo.Equals(oldBeatmap)))
                {
                    bindable.BeatmapInfo = newBeatmap;
                    trackedBindablesRefreshRequired = true;
                }

                if (newBeatmap is BeatmapInfo replacement)
                {
                    foreach (var bindable in trackedChartDanBindables)
                    {
                        if (!bindable.Beatmap.Equals(oldBeatmap))
                            continue;

                        bindable.Beatmap = replacement;
                        trackedBindablesRefreshRequired = true;
                    }

                    foreach (var bindable in trackedSkillTagBindables)
                    {
                        if (!bindable.Beatmap.Equals(oldBeatmap))
                            continue;

                        bindable.Beatmap = replacement;
                        trackedBindablesRefreshRequired = true;
                    }
                }

                if (trackedBindablesRefreshRequired)
                    Scheduler.AddOnce(updateTrackedBindables);
            }
        }

        internal void InvalidatePersistedAnalysisBatch(IReadOnlyList<EzChartSkillStore.RealtimeAnalysisApplyResult> results)
        {
            if (results.Count == 0)
                return;

            foreach (var result in results)
            {
                liveMetrics.InvalidateSubject(result.BeatmapHash);
                skillProvider?.InvalidateBeatmapSkillAxes(result.BeatmapHash, result.RulesetOnlineId, result.UpdatedSystems);

                if (result.ChartDanUpdated)
                    skillProvider?.InvalidateChartDanSession(result.BeatmapHash);
            }

            skillProvider?.InvalidateSongSelectSkillFilters();
            Scheduler.AddOnce(updateTrackedBindables);
        }

        public IBindable<EzAnalysisResult> GetBindableAnalysis(IBeatmapInfo beatmapInfo, CancellationToken cancellationToken = default, int computationDelay = 0)
        {
            var bindable = new BindableBeatmapEzAnalysis(beatmapInfo, cancellationToken);

            // 不在这里读 SQLite。已存切片由调度器立即回填；computationDelay 只推迟 live pass。
            if (beatmapInfo is BeatmapInfo localBeatmapInfo)
                updateBindable(bindable, localBeatmapInfo, currentRuleset.Value, currentMods.Value, cancellationToken, computationDelay);

            lock (bindableUpdateLock)
                trackedBindables.Add(bindable);

            return bindable;
        }

        public IBindable<EzChartDanVerdict?> GetBindableChartDan(BeatmapInfo beatmap, CancellationToken cancellationToken = default)
        {
            var bindable = new BindableBeatmapChartDan(beatmap, cancellationToken);

            if (beatmap.Ruleset.OnlineID != EzLocalProfileConstants.MANIA_RULESET_ID)
                return bindable;

            lock (bindableUpdateLock)
                trackedChartDanBindables.Add(bindable);

            updateChartDanBindable(bindable, cancellationToken, SongSelect.DIFFICULTY_CALCULATION_DEBOUNCE);
            return bindable;
        }

        public IBindable<EzSkillTag[]> GetBindableSkillTags(BeatmapInfo beatmap, CancellationToken cancellationToken = default)
        {
            var bindable = new BindableBeatmapSkillTags(beatmap, cancellationToken);

            lock (bindableUpdateLock)
                trackedSkillTagBindables.Add(bindable);

            updateSkillTagBindable(bindable, cancellationToken, SongSelect.DIFFICULTY_CALCULATION_DEBOUNCE);
            return bindable;
        }

        internal void SetSkillTagRadarMode(EzRadarDisplayMode? mode)
        {
            if (skillTagRadarMode == mode)
                return;

            skillTagRadarMode = mode;
            Scheduler.AddOnce(refreshTrackedSkillTags);
        }

        internal int GetTrackedBindableCount()
        {
            lock (bindableUpdateLock)
            {
                int count = 0;

                foreach (var _ in trackedBindables)
                    count++;

                return count;
            }
        }

        /// <summary>
        /// The single read entry every consumer goes through. Callers state what they want analysed; which source
        /// answers is decided here from the request and the current database state.
        /// </summary>
        /// <remarks>
        /// Dispatch order: this session's store, then a live pass when on-demand computation is enabled, then the
        /// stored SQLite slice. A stored slice is kps/KPC only (no live radar). Rec off therefore yields no
        /// <see cref="EzAnalysisResult.SsrPatternRadar"/> and KeyPattern radar may still be synthesised from stored axes.
        /// A stored slice only describes a NoMod request for the beatmap's own ruleset, so a modded or foreign-ruleset
        /// request is answered by the live pass.
        /// </remarks>
        public virtual Task<EzAnalysisResult?> GetAnalysisAsync(IBeatmapInfo beatmapInfo,
                                                                IRulesetInfo? rulesetInfo = null,
                                                                IEnumerable<Mod>? mods = null,
                                                                CancellationToken cancellationToken = default,
                                                                int computationDelay = 0,
                                                                bool includeStoredSlice = true)
        {
            rulesetInfo ??= beatmapInfo.Ruleset;

            if (beatmapInfo is not BeatmapInfo localBeatmapInfo
                || ((rulesetInfo as RulesetInfo) ?? localBeatmapInfo.Ruleset) is not { } localRulesetInfo)
                return Task.FromResult<EzAnalysisResult?>(null);

            return resolveAsync(new EzAnalysisLookupCache(localBeatmapInfo, localRulesetInfo, mods), computationDelay, includeStoredSlice, cancellationToken);
        }

        private async Task<EzAnalysisResult?> resolveAsync(EzAnalysisLookupCache lookup, int computationDelay, bool includeStoredSlice, CancellationToken cancellationToken)
        {
            var key = keyOf(lookup);

            if (liveMetrics.Get(key) is { } cached)
                return cached;

            if (UseLivePass)
            {
                var dynamicAnalysis = await computeIntoStoreAsync(lookup, cancellationToken, computationDelay).ConfigureAwait(false);

                if (dynamicAnalysis != null)
                    return dynamicAnalysis;
            }

            if (!includeStoredSlice
                || !analysisDatabase.IsSqliteAnalysisEnabled
                || !EzAnalysisDatabase.CanUseStoredAnalysis(lookup.BeatmapInfo, lookup.Ruleset, lookup.OrderedMods))
                return null;

            var sliceLookup = lookup;

            return await readStoredSliceAsync(sliceLookup, cancellationToken).ConfigureAwait(false);
        }

        // 测试可替换：即时分析开启时，已存切片先回填，live pass 仍等 computationDelay。
        protected virtual bool UseLivePass => runtimeAnalysisEnabled.Value;

        private Task<EzAnalysisResult?> readStoredSliceAsync(EzAnalysisLookupCache lookup, CancellationToken cancellationToken)
            => Task.Factory.StartNew(() => readStoredSlice(lookup, cancellationToken),
                cancellationToken,
                TaskCreationOptions.HideScheduler | TaskCreationOptions.RunContinuationsAsynchronously,
                updateScheduler);

        // updateScheduler 上执行：面板绑定不能在更新线程上开 SQLite / Realm。
        private EzAnalysisResult? readStoredSlice(in EzAnalysisLookupCache lookup, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!analysisDatabase.TryGetStoredSqliteSlice(lookup.BeatmapInfo, lookup.Ruleset, out var storedSlice))
                return null;

            return overlayPersistedRadars(lookup.BeatmapInfo, storedSlice, lookup.Ruleset.OnlineID);
        }

        /// <summary>
        /// The selected system's star, pp and skill star for this chart. The cache decides whether the session
        /// result or the stored baseline answers each half.
        /// </summary>
        /// <param name="officialLive">
        /// Official difficulty the caller already holds from <see cref="BeatmapDifficultyCache"/>; used only when
        /// the selected system is the official one.
        /// </param>
        public EzReadoutValues ReadVariantValues(BeatmapInfo beatmap, IReadOnlyList<Mod>? mods = null, in EzReadoutValues officialLive = default)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            var readout = EzRulesetReadout.Selected(beatmap.Ruleset);

            if (readout is not { } selected)
                return EzReadoutValues.Empty;

            var live = TryGet(beatmap, mods) is { } analysis
                ? variantValuesOf(analysis, selected)
                : EzReadoutValues.Empty;

            if (EzRulesetReadout.IsOfficial(selected))
            {
                live = new EzReadoutValues(
                    officialLive.Star ?? live.Star,
                    officialLive.PerformancePoints ?? live.PerformancePoints,
                    live.SkillStar);
            }

            return EzRulesetReadout.Read(beatmap, selected, live);
        }

        private static EzReadoutValues variantValuesOf(in EzAnalysisResult analysis, EzReadout readout)
        {
            var rating = analysis.RatingOf(readout.Rating);

            double? skillStar = readout.SkillRating == EzAnalysisSystem.None
                ? null
                : EzRulesetReadout.LiveSkillStar(readout.SkillRating, analysis);

            return new EzReadoutValues(positive(rating.StarRating), positive(rating.PerformancePoints), skillStar);
        }

        private static double? positive(double? value)
            => value is { } actual && double.IsFinite(actual) && actual > 0 ? actual : null;

        public bool TryGetSunnySR(IBeatmapInfo beatmapInfo, IRulesetInfo? rulesetInfo, out double sunnySR)
            => analysisDatabase.TryGetSunnySR(beatmapInfo, rulesetInfo, out sunnySR);

        /// <summary>Cached result for this chart and mods; never computes.</summary>
        public EzAnalysisResult? TryGet(BeatmapInfo beatmap, IReadOnlyList<Mod>? mods)
        {
            ArgumentNullException.ThrowIfNull(beatmap);
            return tryGetLive(beatmap.Hash, beatmap.Ruleset.OnlineID, EzAnalysisLookupCache.ComputeModsSignature(mods));
        }

        private EzAnalysisResult? tryGetLive(string hash, int rulesetOnlineId, int modsSignature)
            => liveMetrics.Get(new EzAnalysisLiveCache.AnalysisKey(hash, rulesetOnlineId, modsSignature));

        /// <summary>
        /// Cached result, or a synchronous pass into the shared store when absent.
        /// </summary>
        /// <remarks>
        /// Batch callers only (player aggregation, dan backfill). The pass is heavy and synchronous, so calling this
        /// from draw/update would stall the frame. While on-demand analysis is on, the pass joins the session store.
        /// While it is off, the result stays in a batch store that <see cref="TryGet"/> does not read.
        /// </remarks>
        public EzAnalysisResult? GetOrCompute(BeatmapInfo beatmap, RulesetInfo ruleset, IReadOnlyList<Mod>? mods)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            var cached = TryGet(beatmap, mods);

            if (cached != null)
                return cached;

            var lookup = new EzAnalysisLookupCache(beatmap, ruleset, mods);

            try
            {
                if (runtimeAnalysisEnabled.Value)
                    return ComputeValueAsync(lookup, CancellationToken.None).GetAwaiter().GetResult();

                return computeForBatch(lookup);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }

        /// <summary>Chart dan for UI: L1 Realm / session, then optional memory compute. Does not write.</summary>
        public bool TryGetChartDanForUi(BeatmapInfo beatmapInfo, out EzPersistedChartDan? chartDan, bool allowMemoryCompute = false)
        {
            chartDan = null;
            return skillProvider != null && skillProvider.TryGetChartDanForUi(beatmapInfo, out chartDan, allowMemoryCompute);
        }

        public Task<EzChartDanVerdict?> GetChartDanPresentationAsync(BeatmapInfo beatmap, CancellationToken cancellationToken = default)
        {
            if (beatmap.Ruleset.OnlineID != EzLocalProfileConstants.MANIA_RULESET_ID)
                return Task.FromResult<EzChartDanVerdict?>(null);

            var detached = beatmap.Detach();

            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    if (!TryGetChartDanForUi(detached, out var persisted, allowMemoryCompute: false) || persisted == null)
                        return null;

                    return persisted.ToPresentationVerdict(detached);
                }
                catch (ObjectDisposedException)
                {
                    // RealmAccess or skill stores may be disposed while a delayed lookup is in flight during shutdown.
                    return null;
                }
            }, cancellationToken);
        }

        /// <summary>Current-version Realm ChartDan only. Miss when absent.</summary>
        public bool TryGetPersistedChartDan(BeatmapInfo beatmapInfo, out EzPersistedChartDan? chartDan)
            => TryGetChartDanForUi(beatmapInfo, out chartDan, allowMemoryCompute: false);

        /// <summary>One stored chart skill axis for many hashes (carousel sort/group). L1 rows only.</summary>
        public IReadOnlyDictionary<string, double> GetBeatmapSkillAxisForHashes(
            IEnumerable<string> beatmapHashes,
            EzAnalysisSystem system,
            string axisId,
            int rulesetOnlineId = -1)
            => skillProvider?.GetBeatmapSkillAxisForHashes(beatmapHashes, system, axisId, rulesetOnlineId)
               ?? new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>Stored chart-skill axes for many hashes, keyed by beatmap hash and axis id.</summary>
        public IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> GetBeatmapSkillAxesForHashes(
            IEnumerable<string> beatmapHashes,
            EzAnalysisSystem system,
            int rulesetOnlineId)
            => GetBeatmapSkillAxesForHashes(beatmapHashes, system, rulesetOnlineId, EzSkillTagUtil.AxisIds(system, rulesetOnlineId));

        /// <summary>Stored chart-skill axes for many hashes, restricted to the requested axis ids.</summary>
        public IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> GetBeatmapSkillAxesForHashes(
            IEnumerable<string> beatmapHashes,
            EzAnalysisSystem system,
            int rulesetOnlineId,
            IReadOnlyList<string> axisIds)
        {
            ArgumentNullException.ThrowIfNull(beatmapHashes);
            ArgumentNullException.ThrowIfNull(axisIds);

            return skillProvider?.GetBeatmapSkillsForHashes(beatmapHashes, system, rulesetOnlineId, axisIds)
                   ?? new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal);
        }

        /// <summary>Reads stored axis values for panel tags through the coalesced Realm read path.</summary>
        public Task<IReadOnlyDictionary<string, double>> GetBeatmapSkillAxesForTagAsync(
            string beatmapHash,
            EzAnalysisSystem system,
            int rulesetOnlineId,
            IReadOnlyList<string> axisIds,
            CancellationToken cancellationToken = default)
        {
            if (skillProvider != null)
                return skillProvider.GetBeatmapSkillAxesForTagAsync(beatmapHash, system, rulesetOnlineId, axisIds, cancellationToken);

            return Task.FromResult<IReadOnlyDictionary<string, double>>(new Dictionary<string, double>(StringComparer.Ordinal));
        }

        internal IReadOnlyDictionary<BeatmapInfo, string[]> GetProminentSkillTagsForBeatmaps(
            IEnumerable<BeatmapInfo> beatmaps,
            CancellationToken cancellationToken,
            EzRadarDisplayMode? skillTagRadarMode = null)
        {
            var result = new Dictionary<BeatmapInfo, string[]>();

            foreach (var rulesetGroup in beatmaps.GroupBy(static beatmap => (beatmap.Ruleset.OnlineID, beatmap.Ruleset.ShortName)))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var rulesetInfo = rulesetGroup.First().Ruleset;
                int rulesetOnlineId = rulesetInfo.OnlineID;
                EzAnalysisSystem readoutSystem = EzRulesetReadout.Selected(rulesetInfo)?.SkillAxisSystem ?? EzAnalysisSystem.None;
                EzAnalysisSystem system = skillTagRadarMode.SkillAxisSystemForSkillTag(rulesetOnlineId, readoutSystem);

                if (system == EzAnalysisSystem.None)
                    continue;

                bool usesLnTagAxes = system == EzAnalysisSystem.Mina && rulesetOnlineId == EzLocalProfileConstants.MANIA_RULESET_ID;
                var lnTagContexts = new Dictionary<BeatmapInfo, (double HoldRatio, int KeyCount)>();

                if (usesLnTagAxes)
                {
                    foreach (var beatmap in rulesetGroup)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        EzPersistedChartDan? persistedChartDan = null;

                        if ((int)Math.Round(beatmap.Difficulty.CircleSize) <= 0)
                            TryGetPersistedChartDan(beatmap, out persistedChartDan);

                        if (EzLnSkillRadar.ShouldUseLnAxes(beatmap, persistedChartDan, out double holdRatio, out int keyCount))
                            lnTagContexts[beatmap] = (holdRatio, keyCount);
                    }
                }

                var beatmapsToRead = new List<BeatmapInfo>();

                foreach (var beatmap in rulesetGroup)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (string.IsNullOrEmpty(beatmap.Hash))
                        continue;

                    beatmapsToRead.Add(beatmap);
                }

                if (beatmapsToRead.Count == 0)
                    continue;

                var lnMisses = beatmapsToRead.Where(lnTagContexts.ContainsKey).ToArray();
                var regularMisses = beatmapsToRead.Where(beatmap => !lnTagContexts.ContainsKey(beatmap)).ToArray();

                if (regularMisses.Length > 0)
                {
                    var storedTags = getStoredProminentSkillTags(regularMisses.Select(static beatmap => beatmap.Hash), system, rulesetOnlineId);

                    foreach (var beatmap in regularMisses)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        if (storedTags.TryGetValue(beatmap.Hash, out string[]? tags))
                            result[beatmap] = tags;
                    }
                }

                if (lnMisses.Length > 0)
                {
                    string[] lnAxisIds = EzManiaLNAxisExtensions.All.Select(static axis => axis.ToId()).ToArray();
                    var storedLnAxes = GetBeatmapSkillAxesForHashes(lnMisses.Select(static beatmap => beatmap.Hash), EzAnalysisSystem.CSI, rulesetOnlineId, lnAxisIds);

                    foreach (var beatmap in lnMisses)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        if (!storedLnAxes.TryGetValue(beatmap.Hash, out var axes))
                            continue;

                        var context = lnTagContexts[beatmap];
                        string[] tags = prominentTagIds(EzSkillTagUtil.FromLnAxes(axes, context.HoldRatio, context.KeyCount));

                        if (tags.Length > 0)
                            result[beatmap] = tags;
                    }
                }
            }

            return result;
        }

        private IReadOnlyDictionary<string, string[]> getStoredProminentSkillTags(
            IEnumerable<string> beatmapHashes,
            EzAnalysisSystem system,
            int rulesetOnlineId)
        {
            var valuesByHash = GetBeatmapSkillAxesForHashes(beatmapHashes, system, rulesetOnlineId);
            var result = new Dictionary<string, string[]>(valuesByHash.Count, StringComparer.Ordinal);

            foreach (var (hash, values) in valuesByHash)
            {
                string[] tags = prominentTagIds(EzSkillTagUtil.FromAxes(system, rulesetOnlineId, values));

                if (tags.Length > 0)
                    result[hash] = tags;
            }

            return result;
        }

        private static string[] prominentTagIds(IReadOnlyList<EzSkillTag> tags)
            => EzSkillTagUtil.SelectProminent(tags, EzSkillTagUtil.MAX_PROMINENT_TAGS).Select(static tag => tag.Id).ToArray();

        /// <summary>Stored skill-axis tags for one chart.</summary>
        public IReadOnlyList<EzSkillTag> GetSkillAxisTags(string hash, EzAnalysisSystem system, int rulesetOnlineId)
        {
            if (string.IsNullOrEmpty(hash))
                return Array.Empty<EzSkillTag>();

            var valuesByHash = GetBeatmapSkillAxesForHashes([hash], system, rulesetOnlineId);
            return valuesByHash.TryGetValue(hash, out var values)
                ? EzSkillTagUtil.FromAxes(system, rulesetOnlineId, values)
                : Array.Empty<EzSkillTag>();
        }

        /// <summary>Stored CSI pattern tags for many hashes. L1 rows only.</summary>
        public IReadOnlyDictionary<string, string[]> GetChartSkillTagsForHashes(IEnumerable<string> beatmapHashes)
            => skillProvider?.GetChartSkillTagsForHashes(beatmapHashes)
               ?? new Dictionary<string, string[]>(StringComparer.Ordinal);

        /// <summary>Stored CSI tags for one chart, from the same batch read as <see cref="GetChartSkillTagsForHashes"/>.</summary>
        public string[] GetChartSkillTags(string hash)
        {
            if (string.IsNullOrEmpty(hash))
                return [];

            return GetChartSkillTagsForHashes([hash]).TryGetValue(hash, out string[]? tags) ? tags : [];
        }

        /// <summary>Stored chart skill tags, or a session compute when the stored row is missing. Does not write Realm.</summary>
        public string[]? TryGetOrComputeChartSkillTags(BeatmapInfo beatmap)
            => skillProvider?.TryGetOrComputeChartSkillInfo(beatmap)?.SkillTags;

        private EzAnalysisResult? computeForBatch(in EzAnalysisLookupCache lookup)
        {
            var key = keyOf(lookup);

            if (batchMetrics.Get(key) is { } cached)
                return cached;

            var computed = computeAnalysis(lookup);

            if (computed is { } result)
                batchMetrics.Set(key, result);

            return computed;
        }

        private EzAnalysisResult overlayPersistedRadars(BeatmapInfo beatmap, EzAnalysisResult slice, int rulesetOnlineId)
            => overlayPersistedSunnyRadar(beatmap, overlayPersistedKeyPattern(beatmap, slice, rulesetOnlineId), rulesetOnlineId);

        private EzAnalysisResult overlayPersistedSunnyRadar(BeatmapInfo beatmap, EzAnalysisResult slice, int rulesetOnlineId)
        {
            if (slice.SsrPatternRadar != null
                || skillProvider == null
                || string.IsNullOrEmpty(beatmap.Hash)
                || !EzSSRUnit.SupportsRuleset(rulesetOnlineId))
                return slice;

            var skills = skillProvider.ChartStore.GetBeatmapSkills(beatmap.Hash, EzAnalysisSystem.SSR, rulesetOnlineId);
            var radar = EzSunnySrSkillRadar.TryCreateFromStored(skills);

            if (radar == null)
                return slice;

            return slice.WithPersistedSsrRadar(radar.Value);
        }

        private EzAnalysisResult overlayPersistedKeyPattern(BeatmapInfo beatmap, EzAnalysisResult slice, int rulesetOnlineId)
        {
            if (slice.KeyPatternRadar != null
                || skillProvider == null
                || string.IsNullOrEmpty(beatmap.Hash)
                || !EzKeyPatternUnit.SupportsRuleset(rulesetOnlineId))
                return slice;

            var skills = skillProvider.ChartStore.GetBeatmapSkills(beatmap.Hash, EzAnalysisSystem.KeyPattern, rulesetOnlineId);
            double holdRatio = EzHoldMetrics.HoldRatio(beatmap);
            var radar = EzKeyPatternRadar.TryCreateFromStored(skills, double.IsNaN(holdRatio) ? 0 : holdRatio);

            if (radar == null)
                return slice;

            double sunnySR = beatmap.EzRatingData.SunnySR;
            double sunnyPP = beatmap.EzRatingData.SunnyPP;
            return slice.WithPersistedKeyPattern(
                radar.Value,
                skills,
                double.IsFinite(sunnySR) && sunnySR > 0 ? sunnySR : null,
                double.IsFinite(sunnyPP) && sunnyPP > 0 ? sunnyPP : null);
        }

        public IBindable<string?> ActiveSongsBranchDisplayName => analysisDatabase.ActiveSongsBranchDisplayName;

        public IBindable<int> ActiveSongsBranchVersion => analysisDatabase.ActiveSongsBranchVersion;

        public bool HasActiveSongsBranch => analysisDatabase.HasActiveSongsBranch;

        public bool HasActiveSongsBranchFor(IRulesetInfo? rulesetInfo)
            => analysisDatabase.HasActiveSongsBranchFor(rulesetInfo);

        public IReadOnlyDictionary<Guid, double> GetActiveSongsBranchValues(IEnumerable<BeatmapInfo> beatmaps, IRulesetInfo? rulesetInfo, IReadOnlyList<Mod>? mods = null)
            => analysisDatabase.GetActiveSongsBranchValues(beatmaps, rulesetInfo, mods);

        public IReadOnlyDictionary<Guid, double> GetActiveSongsBranchPpValues(IEnumerable<BeatmapInfo> beatmaps, IRulesetInfo? rulesetInfo, IReadOnlyList<Mod>? mods = null)
            => analysisDatabase.GetActiveSongsBranchPpValues(beatmaps, rulesetInfo, mods);

        public IReadOnlyDictionary<Guid, double> GetBaselineSunnySRFromRealm(IEnumerable<BeatmapInfo> beatmaps, IRulesetInfo? rulesetInfo, IReadOnlyList<Mod>? mods = null)
            => analysisDatabase.GetBaselineSunnySRFromRealm(beatmaps, rulesetInfo, mods);

        public IReadOnlyDictionary<Guid, double> GetStoredPpValues(IEnumerable<BeatmapInfo> beatmaps, IRulesetInfo? rulesetInfo, IReadOnlyList<Mod>? mods = null)
            => analysisDatabase.GetStoredPpValues(beatmaps, rulesetInfo, mods);

        public bool IsActiveSongsBranchFor(IRulesetInfo? rulesetInfo, IReadOnlyList<Mod>? mods)
            => analysisDatabase.IsActiveSongsBranchFor(rulesetInfo, mods);

        public bool IsSongsBranchActive(string databasePath)
            => analysisDatabase.IsSongsBranchActive(databasePath);

        public void DeactivateSongsBranch()
            => analysisDatabase.DeactivateSongsBranch();

        public bool TryActivateSongsBranch(string databasePath, out LocalisableString message)
            => analysisDatabase.TryActivateSongsBranch(databasePath, out message);

        public bool TryToggleSongsBranchActivation(string databasePath, out LocalisableString message)
            => analysisDatabase.TryToggleSongsBranchActivation(databasePath, out message);

        public bool TryDeleteSongsBranch(string databasePath, out LocalisableString message)
            => analysisDatabase.TryDeleteSongsBranch(databasePath, out message);

        // public bool TryToggleSongsBranchHidden(string databasePath, out LocalisableString message, out IReadOnlyList<BeatmapSetInfo> nonHideableBeatmapSets)
        //     => analysisDatabase.TryToggleSongsBranchHidden(databasePath, out message, out nonHideableBeatmapSets);

        public bool TryToggleCollectionHidden(Guid collectionId,
                                              string collectionName,
                                              IEnumerable<string> beatmapMd5Hashes,
                                              out LocalisableString message,
                                              out IReadOnlyList<BeatmapSetInfo> nonHideableBeatmapSets,
                                              long lastModifiedUnixMilliseconds = 0)
            => analysisDatabase.TryToggleCollectionHidden(collectionId, collectionName, beatmapMd5Hashes, out message, out nonHideableBeatmapSets, lastModifiedUnixMilliseconds);

        public IReadOnlySet<Guid> GetHiddenCollectionIds()
            => analysisDatabase.GetHiddenCollectionIds();

        public IReadOnlyList<EzAnalysisPersistentStore.SongsBranchDescriptor> GetAvailableSongsBranches(IRulesetInfo? rulesetInfo = null, IReadOnlyList<Mod>? mods = null, int maxCount = 0)
            => analysisDatabase.GetAvailableSongsBranches(rulesetInfo, mods, maxCount);

        public Task<EzAnalysisDatabase.SongsBranchBuildResult> CreateAndActivateSongsBranchAsync(IEnumerable<BeatmapInfo> beatmaps,
                                                                                                 EzAnalysisPersistentStore.SourceCollectionSnapshot? sourceCollection,
                                                                                                 IRulesetInfo? rulesetInfo,
                                                                                                 IReadOnlyList<Mod>? mods,
                                                                                                 bool activateAfterCreate = true,
                                                                                                 Action<int, int>? progress = null,
                                                                                                 CancellationToken cancellationToken = default)
            => analysisDatabase.CreateAndActivateSongsBranchAsync(beatmaps, sourceCollection, rulesetInfo, mods, activateAfterCreate, progress, cancellationToken);

        private EzAnalysisLiveCache.AnalysisKey keyOf(in EzAnalysisLookupCache lookup)
            => new EzAnalysisLiveCache.AnalysisKey(lookup.BeatmapInfo.Hash, lookup.Ruleset.OnlineID, lookup.ModsSignature);

        /// <summary>
        /// Runs the pass for <paramref name="lookup"/> into the shared session store. There is no second cache below
        /// this one: a caller either finds the entry in <see cref="EzAnalysisLiveCache"/> or it is computed here.
        /// </summary>
        /// <remarks>
        /// Requests for the same key share one pass. Each waiter contributes a reference; the pass is cancelled only
        /// when the last of them goes away, so a panel recycled while another surface still wants the same chart does
        /// not abort the shared compute.
        /// </remarks>
        private async Task<EzAnalysisResult?> computeIntoStoreAsync(EzAnalysisLookupCache lookup, CancellationToken cancellationToken, int computationDelay)
        {
            if (computationDelay > 0)
                await Task.Delay(computationDelay, cancellationToken).ConfigureAwait(false);

            return await ComputeValueAsync(lookup, cancellationToken).ConfigureAwait(false);
        }

        protected virtual async Task<EzAnalysisResult?> ComputeValueAsync(EzAnalysisLookupCache lookup, CancellationToken cancellationToken = default)
        {
            var key = keyOf(lookup);

            while (true)
            {
                if (inFlightPasses.TryGetValue(key, out var existing))
                {
                    if (existing.TryJoin())
                    {
                        try
                        {
                            return await existing.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                        }
                        finally
                        {
                            existing.Leave();
                        }
                    }

                    // The pass completed between the lookup and the join; drop it so the next iteration can start a
                    // fresh one instead of spinning on a finished entry.
                    removeInFlightPass(key, existing);
                    continue;
                }

                var created = new InFlightPass();
                created.Task = startPassTask(key, lookup, created.Cancellation.Token);

                if (!inFlightPasses.TryAdd(key, created))
                {
                    // Another caller installed a pass for this key first; the one not observed must not keep running.
                    await created.Cancellation.CancelAsync().ConfigureAwait(false);
                    continue;
                }

                created.TryJoin();

                try
                {
                    return await created.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    created.Leave();
                    removeInFlightPass(key, created);
                }
            }
        }

        private Task<EzAnalysisResult?> startPassTask(EzAnalysisLiveCache.AnalysisKey key, EzAnalysisLookupCache lookup, CancellationToken cancellationToken)
        {
            return Task.Factory.StartNew(() =>
            {
                // The scheduler is single-threaded, so two callers that both missed before this task ran are queued
                // back to back. The second one folds into the entry the first wrote instead of re-running the pass:
                // a hit is only ever judged here, because no caller can see the queue.
                if (liveMetrics.Get(key) is { } existing)
                    return existing;

                var computed = computeAnalysis(lookup, cancellationToken);

                if (computed is { } result)
                    liveMetrics.Set(key, result);

                return computed;
            }, cancellationToken, TaskCreationOptions.HideScheduler | TaskCreationOptions.RunContinuationsAsynchronously, updateScheduler);
        }

        private void removeInFlightPass(EzAnalysisLiveCache.AnalysisKey key, InFlightPass pass)
        {
            if (inFlightPasses.TryGetValue(key, out var current) && ReferenceEquals(current, pass))
                inFlightPasses.TryRemove(key, out _);
        }

        /// <summary>
        /// One pass shared by every caller waiting on a key. The cancellation source is deliberately never disposed:
        /// a waiter that joins after the pass completed still releases its reference, and a disposed source would
        /// turn that release into an exception.
        /// </summary>
        private sealed class InFlightPass
        {
            public readonly CancellationTokenSource Cancellation = new CancellationTokenSource();
            public Task<EzAnalysisResult?> Task = null!;

            private readonly Lock gate = new Lock();
            private int waiters;
            private bool finished;

            public bool TryJoin()
            {
                lock (gate)
                {
                    if (finished)
                        return false;

                    waiters++;
                    return true;
                }
            }

            public void Leave()
            {
                lock (gate)
                {
                    if (waiters > 0)
                        waiters--;

                    if (waiters > 0 || finished)
                        return;

                    finished = true;
                    Cancellation.Cancel();
                }
            }
        }

        private void updateTrackedBindables()
        {
            lock (bindableUpdateLock)
            {
                cancelTrackedBindableUpdate();

                foreach (var bindable in trackedBindables)
                {
                    var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(trackedUpdateCancellationSource.Token, bindable.CancellationToken);
                    linkedCancellationSources.Add(linkedSource);

                    if (bindable.BeatmapInfo is BeatmapInfo localBeatmapInfo)
                        updateBindable(bindable, localBeatmapInfo, currentRuleset.Value, currentMods.Value, linkedSource.Token);
                }

                foreach (var bindable in trackedChartDanBindables)
                {
                    var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(trackedUpdateCancellationSource.Token, bindable.CancellationToken);
                    linkedCancellationSources.Add(linkedSource);
                    updateChartDanBindable(bindable, linkedSource.Token);
                }

                foreach (var bindable in trackedSkillTagBindables)
                {
                    var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(trackedUpdateCancellationSource.Token, bindable.CancellationToken);
                    linkedCancellationSources.Add(linkedSource);
                    updateSkillTagBindable(bindable, linkedSource.Token);
                }
            }
        }

        private void cancelTrackedBindableUpdate()
        {
            lock (bindableUpdateLock)
            {
                debouncedModSettingsChange?.Cancel();
                debouncedModSettingsChange = null;

                trackedUpdateCancellationSource.Cancel();
                trackedUpdateCancellationSource.Dispose();
                trackedUpdateCancellationSource = new CancellationTokenSource();

                foreach (var cancellationSource in linkedCancellationSources)
                    cancellationSource.Dispose();

                linkedCancellationSources.Clear();
            }
        }

        private void updateBindable(BindableBeatmapEzAnalysis bindable,
                                    BeatmapInfo beatmapInfo,
                                    IRulesetInfo? rulesetInfo,
                                    IEnumerable<Mod>? mods,
                                    CancellationToken cancellationToken = default,
                                    int computationDelay = 0)
        {
            // 上一次预览挂在面板令牌上，切 Mod / 规则集不会取消那个令牌。这里单独作废它。
            int generation = bindable.ReplacePreview();
            bool hadPriorKps = bindable.Value.KpsList.Count > 0;
            bindable.FinalPublished = false;

            // Live pass 仍等 computationDelay。这之前先把已落库的 KPS 填上，避免面板先空白。
            // 预览已经在读切片时，这里不再读第二遍，避免空的 live pass 把同一次查询排进调度器。
            bool slicePreviewStarted = UseLivePass && publishStoredSlicePreview(bindable, beatmapInfo, rulesetInfo, mods, generation, cancellationToken);

            // 当前请求不能用 NoMod 切片时，已定稿的 NoMod 结果也要清掉，不能留到 live pass 回来。
            if (!slicePreviewStarted && hadPriorKps
                && !EzAnalysisDatabase.CanUseStoredAnalysis(beatmapInfo, rulesetInfo ?? beatmapInfo.Ruleset, mods))
            {
                bindable.Value = default;
            }

            GetAnalysisAsync(beatmapInfo, rulesetInfo, mods, cancellationToken, computationDelay, includeStoredSlice: !slicePreviewStarted)
                .ContinueWith(task =>
                {
                    Schedule(() =>
                    {
                        if (cancellationToken.IsCancellationRequested || generation != bindable.PreviewGeneration)
                            return;

                        EzAnalysisResult? analysis = task.GetResultSafely();

                        if (analysis != null)
                        {
                            // 挡住迟到的切片，避免 kps-only 结果盖掉已经回来的 live pass。
                            bindable.FinalPublished = true;
                            bindable.Value = analysis.Value;

                            if (mods is IReadOnlyList<Mod> modList && hasHighDifferenceConversionMods(modList))
                                refreshSkillTagsForBeatmap(beatmapInfo);
                        }
                    });
                }, cancellationToken);
        }

        private bool publishStoredSlicePreview(BindableBeatmapEzAnalysis bindable,
                                               BeatmapInfo beatmapInfo,
                                               IRulesetInfo? rulesetInfo,
                                               IEnumerable<Mod>? mods,
                                               int generation,
                                               CancellationToken cancellationToken)
        {
            if (!analysisDatabase.IsSqliteAnalysisEnabled)
                return false;

            rulesetInfo ??= beatmapInfo.Ruleset;

            if (((rulesetInfo as RulesetInfo) ?? beatmapInfo.Ruleset) is not { } localRuleset)
                return false;

            if (!EzAnalysisDatabase.CanUseStoredAnalysis(beatmapInfo, localRuleset, mods))
                return false;

            IReadOnlyList<Mod>? modList = mods as IReadOnlyList<Mod> ?? mods?.ToArray();

            if (TryGet(beatmapInfo, modList) != null)
                return false;

            var sliceLookup = new EzAnalysisLookupCache(beatmapInfo, localRuleset, mods);
            var previewToken = bindable.PreviewToken;

            readStoredSliceAsync(sliceLookup, previewToken).ContinueWith(task =>
            {
                Schedule(() =>
                {
                    if (previewToken.IsCancellationRequested || generation != bindable.PreviewGeneration || bindable.FinalPublished)
                        return;

                    EzAnalysisResult? slice = task.GetResultSafely();

                    if (slice != null)
                        bindable.Value = slice.Value;
                });
            }, previewToken);

            return true;
        }

        private void onSongSelectSkillFiltersInvalidated() => Scheduler.AddOnce(refreshTrackedSkillTags);

        private void refreshTrackedSkillTags()
        {
            lock (bindableUpdateLock)
            {
                foreach (var bindable in trackedSkillTagBindables)
                {
                    if (!bindable.CancellationToken.IsCancellationRequested)
                        updateSkillTagBindable(bindable, bindable.CancellationToken);
                }
            }
        }

        private void refreshSkillTagsForBeatmap(BeatmapInfo beatmap)
        {
            lock (bindableUpdateLock)
            {
                foreach (var bindable in trackedSkillTagBindables)
                {
                    if (bindable.CancellationToken.IsCancellationRequested || !sameBeatmap(bindable.Beatmap, beatmap))
                        continue;

                    updateSkillTagBindable(bindable, bindable.CancellationToken);
                }
            }
        }

        private static bool sameBeatmap(BeatmapInfo candidate, BeatmapInfo completed)
        {
            if (candidate.ID != Guid.Empty && candidate.ID == completed.ID)
                return true;

            return !string.IsNullOrEmpty(candidate.Hash) && candidate.Hash == completed.Hash;
        }

        private void updateChartDanBindable(BindableBeatmapChartDan bindable, CancellationToken cancellationToken, int computationDelay = 0)
        {
            int generation = ++bindable.Generation;

            chartDanAfterDelay(bindable.Beatmap, cancellationToken, computationDelay).ContinueWith(task =>
            {
                if (task.IsFaulted)
                {
                    _ = task.Exception;
                    return;
                }

                if (task.IsCanceled)
                    return;

                Schedule(() =>
                {
                    if (generation != bindable.Generation || cancellationToken.IsCancellationRequested)
                        return;

                    bindable.Value = task.GetResultSafely();
                });
            }, CancellationToken.None);
        }

        private async Task<EzChartDanVerdict?> chartDanAfterDelay(BeatmapInfo beatmap, CancellationToken cancellationToken, int computationDelay)
        {
            if (computationDelay > 0)
                await Task.Delay(computationDelay, cancellationToken).ConfigureAwait(false);

            return await GetChartDanPresentationAsync(beatmap, cancellationToken).ConfigureAwait(false);
        }

        private void updateSkillTagBindable(BindableBeatmapSkillTags bindable, CancellationToken cancellationToken, int computationDelay = 0)
        {
            int generation = ++bindable.Generation;
            var mods = currentMods.Value;

            skillTagsAfterDelay(bindable.Beatmap, mods, cancellationToken, computationDelay).ContinueWith(task =>
            {
                if (task.IsFaulted)
                {
                    _ = task.Exception;
                    return;
                }

                if (task.IsCanceled)
                    return;

                Schedule(() =>
                {
                    if (generation != bindable.Generation || cancellationToken.IsCancellationRequested)
                        return;

                    bindable.Value = task.GetResultSafely();
                });
            }, CancellationToken.None);
        }

        private async Task<EzSkillTag[]> skillTagsAfterDelay(BeatmapInfo beatmap, IReadOnlyList<Mod> mods, CancellationToken cancellationToken, int computationDelay)
        {
            if (computationDelay > 0)
                await Task.Delay(computationDelay, cancellationToken).ConfigureAwait(false);

            return await GetSkillTagsAsync(beatmap, mods, cancellationToken).ConfigureAwait(false);
        }

        private EzAnalysisResult? computeAnalysis(in EzAnalysisLookupCache lookup, CancellationToken cancellationToken = default)
        {
            try
            {
                // L3 is the full pass: axes, dan, radar and the typed structure summary. The SQLite slice is a
                // different, narrower shape (kps/kpc only) and is pre-filled by the caller instead, so returning it
                // from here would hand consumers an entry with no axes.
                return EzAnalysisComputation.Compute(beatmapManager, lookup, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (BeatmapInvalidForRulesetException invalidForRuleset)
            {
                EzAnalysisPassPerf.RecordPass(succeeded: false);

                if (lookup.Ruleset.Equals(lookup.BeatmapInfo.Ruleset))
                {
                    Logger.Error(invalidForRuleset, $"[EzAnalysisCache] Failed to convert {lookup.BeatmapInfo.OnlineID} to the beatmap's default ruleset ({lookup.BeatmapInfo.Ruleset}).",
                        Ez2ConfigManager.LOGGER_NAME);
                }

                return null;
            }
            catch (Exception ex)
            {
                EzAnalysisPassPerf.RecordPass(succeeded: false);

                if (Interlocked.Increment(ref computeFailCount) <= 10)
                {
                    string mods = lookup.OrderedMods.Length == 0 ? "(none)" : string.Join(',', lookup.OrderedMods.Select(m => m.Acronym));
                    Logger.Error(ex,
                        $"[EzAnalysisCache] computeAnalysis failed. beatmapId={lookup.BeatmapInfo.ID} diff=\"{lookup.BeatmapInfo.DifficultyName}\" ruleset={lookup.Ruleset.ShortName} mods={mods}",
                        Ez2ConfigManager.LOGGER_NAME);
                }

                return null;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            modSettingChangeTracker?.Dispose();

            foreach (var tuning in ssrTuningBindables)
                tuning.UnbindAll();

            analysisSystemSelection?.UnbindAll();

            if (skillProvider != null)
                skillProvider.SongSelectSkillFiltersInvalidated -= onSongSelectSkillFiltersInvalidated;

            cancelTrackedBindableUpdate();
            trackedUpdateCancellationSource.Dispose();
            updateScheduler.Dispose();
        }

        private void disableAnalysisRuntime()
        {
            cancelTrackedBindableUpdate();
            liveMetrics.Clear();
        }

        private sealed class BindableBeatmapEzAnalysis : Bindable<EzAnalysisResult>
        {
            public IBeatmapInfo BeatmapInfo;
            public readonly CancellationToken CancellationToken;
            public bool FinalPublished;
            public int PreviewGeneration { get; private set; }
            public CancellationToken PreviewToken => previewCancellation?.Token ?? CancellationToken.None;

            private CancellationTokenSource? previewCancellation;

            public BindableBeatmapEzAnalysis(IBeatmapInfo beatmapInfo, CancellationToken cancellationToken)
            {
                BeatmapInfo = beatmapInfo;
                CancellationToken = cancellationToken;
            }

            public int ReplacePreview()
            {
                previewCancellation?.Cancel();
                previewCancellation?.Dispose();
                previewCancellation = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
                return ++PreviewGeneration;
            }
        }

        private sealed class BindableBeatmapChartDan : Bindable<EzChartDanVerdict?>
        {
            public BeatmapInfo Beatmap;
            public readonly CancellationToken CancellationToken;
            public int Generation;

            public BindableBeatmapChartDan(BeatmapInfo beatmap, CancellationToken cancellationToken)
            {
                Beatmap = beatmap;
                CancellationToken = cancellationToken;
            }
        }

        private sealed class BindableBeatmapSkillTags : Bindable<EzSkillTag[]>
        {
            public BeatmapInfo Beatmap;
            public readonly CancellationToken CancellationToken;
            public int Generation;

            public BindableBeatmapSkillTags(BeatmapInfo beatmap, CancellationToken cancellationToken)
            {
                Beatmap = beatmap;
                CancellationToken = cancellationToken;
                Value = [];
            }
        }
    }
}
