// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using osu.Framework.Bindables;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.Skills.Dan;
using osu.Game.EzOsuGame.Skills.PPP;
using osu.Game.EzOsuGame.Skills.SSR;
using osu.Game.Online.API;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace osu.Game.EzOsuGame.Analysis
{
    /// <summary>
    /// 选歌 Ez 分析持久化入口（主 SQLite + 分支库）。
    ///
    /// 开关分工：
    /// - <see cref="Ez2Setting.EzAnalysisSqliteEnabled"/>：主库与分支库的读写总开关。
    /// - <see cref="Ez2Setting.EzAnalysisRecEnabled"/>：选歌时是否即时计算/补全 SQLite 体系内指标（经 <see cref="EzAnalysisCache"/>），关闭则只读已落盘数据。
    ///
    /// 数据层（见 <see cref="EzSongSelectAnalysisDisplay"/>）：
    /// - L1 Realm：<see cref="BeatmapInfo.EzRatingData"/>（各系统 SR / PP）与 <see cref="BeatmapInfo.StarRating"/> / <see cref="BeatmapInfo.PerformancePoints"/>，不受上述开关影响。
    /// - L2 主 SQLite：NoMod kps + mania 列统计（不含 ssr/PP）。
    /// - 分支库：预生成 Mod 快照 ssr/PP（及关联指标）；激活后只读，构建/刷新走维护流程。
    /// </summary>
    public class EzAnalysisDatabase
    {
        private static int computeFailCount;
        private static int songsBranchComputeFailCount;
        private static readonly IReadOnlyDictionary<Guid, double> empty_sunny_sr_values = new Dictionary<Guid, double>();
        private static readonly IReadOnlyDictionary<Guid, double> empty_pp_values = new Dictionary<Guid, double>();

        private readonly EzAnalysisPersistentStore persistentStore;
        private readonly BeatmapManager beatmapManager;
        private readonly RulesetStore rulesetStore;
        private readonly RealmAccess? realmAccess;
        private readonly IBindable<bool> sqliteAnalysisEnabled;
        private readonly Bindable<string?> activeSongsBranchDisplayName = new Bindable<string?>();
        private readonly Bindable<int> activeSongsBranchVersion = new Bindable<int>();
        private readonly Lock activeSongsBranchStateLock = new Lock();
        private readonly List<ActiveSongsBranchState> activeSongsBranches = new List<ActiveSongsBranchState>();

        private readonly record struct ActiveSongsBranchState(string DatabasePath, string DisplayName, int RulesetOnlineId, string ModsFingerprint);

        /// <summary>Rows written per batch during a branch refresh, so an interrupted run keeps its progress.</summary>
        private const int songs_branch_refresh_chunk = 200;

        public readonly record struct SongsBranchRefreshPlan(
            EzAnalysisPersistentStore.SongsBranchDescriptor Branch,
            bool RefreshSunnySR,
            bool RefreshPp,
            int CurrentSunnySRVersion,
            int CurrentPpVersion,
            bool RefreshMirrored = false,
            bool RetireSunnySR = false,
            bool RetirePp = false);

        public readonly record struct SongsBranchBuildResult(
            bool Success,
            LocalisableString Message,
            string? DatabasePath,
            string? DisplayName,
            int RequestedBeatmapCount,
            int StoredBeatmapCount);

        /// <summary>
        /// The stored per-system ratings of <paramref name="beatmaps"/>, read from Realm.
        /// </summary>
        /// <remarks>
        /// NoMod branches project Realm; mod profiles only use this for systems whose results do not depend on mods (CSI, dan).
        /// Mod-sensitive mirrors are recomputed when the branch is built or refreshed.
        /// </remarks>
        private Dictionary<Guid, EzRatingData> loadStoredRatings(IReadOnlyCollection<BeatmapInfo> beatmaps)
        {
            var ids = new List<(Guid Id, string Hash)>(beatmaps.Count);

            foreach (var beatmap in beatmaps)
                ids.Add((beatmap.ID, beatmap.Hash));

            return loadStoredRatings(ids);
        }

        private Dictionary<Guid, EzRatingData> loadStoredRatings(IReadOnlyCollection<(Guid Id, string Hash)> charts)
        {
            var ratings = new Dictionary<Guid, EzRatingData>();

            if (realmAccess == null || charts.Count == 0)
                return ratings;

            var wanted = new HashSet<Guid>();

            foreach (var (id, _) in charts)
                wanted.Add(id);

            try
            {
                realmAccess.Run(r =>
                {
                    foreach (var beatmap in r.All<BeatmapInfo>().AsEnumerable())
                    {
                        if (!wanted.Contains(beatmap.ID))
                            continue;

                        ratings[beatmap.ID] = beatmap.EzRatingData.Copy();
                    }
                });
            }
            catch (Exception e)
            {
                Logger.Error(e, "[EzAnalysisDatabase] Failed to read stored ratings for a songs branch; the branch will be written without them.");
            }

            return ratings;
        }

        /// <summary>
        /// The axis rows of the systems whose result is not a scalar, read from Realm.
        /// </summary>
        private List<EzAnalysisPersistentStore.SongsBranchSkillRow> loadSkillRows(IReadOnlyCollection<BeatmapInfo> beatmaps, int rulesetOnlineId)
        {
            var charts = new List<(Guid Id, string Hash)>(beatmaps.Count);

            foreach (var beatmap in beatmaps)
            {
                if (!string.IsNullOrEmpty(beatmap.Hash))
                    charts.Add((beatmap.ID, beatmap.Hash));
            }

            return loadSkillRowsForHashes(charts, rulesetOnlineId);
        }

        private List<EzAnalysisPersistentStore.SongsBranchSkillRow> loadSkillRowsForHashes(IReadOnlyCollection<(Guid Id, string Hash)> charts, int rulesetOnlineId)
        {
            var rows = new List<EzAnalysisPersistentStore.SongsBranchSkillRow>();

            if (realmAccess == null || charts.Count == 0)
                return rows;

            var idByHash = new Dictionary<string, Guid>(StringComparer.Ordinal);

            foreach (var (id, hash) in charts)
                idByHash[hash] = id;

            if (idByHash.Count == 0)
                return rows;

            try
            {
                realmAccess.Run(r =>
                {
                    foreach (var value in r.All<EzBeatmapSkillValue>().AsEnumerable())
                    {
                        if (!idByHash.TryGetValue(value.BeatmapHash, out Guid beatmapId))
                            continue;

                        if ((EzSkillRowState)value.State != EzSkillRowState.Current)
                            continue;

                        rows.Add(new EzAnalysisPersistentStore.SongsBranchSkillRow(
                            beatmapId,
                            value.SystemId,
                            value.RulesetOnlineId < 0 ? rulesetOnlineId : value.RulesetOnlineId,
                            value.SkillId,
                            value.Value,
                            value.AlgorithmVersion));
                    }

                    // Dan lives in its own table rather than the shared value table: its result is a per-side verdict
                    // with a label, not a set of axes. Flattened here so a branch carries every system's stored result.
                    foreach (var chartDan in r.All<EzChartDan>().AsEnumerable())
                    {
                        if (!idByHash.TryGetValue(chartDan.BeatmapHash, out Guid beatmapId))
                            continue;

                        rows.Add(new EzAnalysisPersistentStore.SongsBranchSkillRow(
                            beatmapId, EzAnalysisSystem.Dan.ToStorageId(), rulesetOnlineId, "rc.raw_dan", chartDan.RcRawDan, chartDan.AlgorithmVersion));

                        rows.Add(new EzAnalysisPersistentStore.SongsBranchSkillRow(
                            beatmapId, EzAnalysisSystem.Dan.ToStorageId(), rulesetOnlineId, "ln.raw_dan", chartDan.LnRawDan, chartDan.AlgorithmVersion));

                        if (!string.IsNullOrEmpty(chartDan.RcLabel))
                        {
                            rows.Add(new EzAnalysisPersistentStore.SongsBranchSkillRow(
                                beatmapId, EzAnalysisSystem.Dan.ToStorageId(), rulesetOnlineId, "rc.label", 0, chartDan.AlgorithmVersion, chartDan.RcLabel));
                        }

                        if (!string.IsNullOrEmpty(chartDan.LnLabel))
                        {
                            rows.Add(new EzAnalysisPersistentStore.SongsBranchSkillRow(
                                beatmapId, EzAnalysisSystem.Dan.ToStorageId(), rulesetOnlineId, "ln.label", 0, chartDan.AlgorithmVersion, chartDan.LnLabel));
                        }
                    }
                });
            }
            catch (Exception e)
            {
                Logger.Error(e, "[EzAnalysisDatabase] Failed to read stored skill rows for a songs branch; the branch will be written without them.");
                rows.Clear();
            }

            return rows;
        }

        private static bool branchMirrorsFromRealm(string modsFingerprint) => string.IsNullOrEmpty(modsFingerprint);

        private static bool isModInsensitiveMirroredSkill(string systemId)
            => systemId == EzAnalysisSystem.CSI.ToStorageId() || systemId == EzAnalysisSystem.Dan.ToStorageId();

        private List<EzAnalysisPersistentStore.SongsBranchSkillRow> loadModInsensitiveSkillRows(IReadOnlyCollection<BeatmapInfo> beatmaps, int rulesetOnlineId)
        {
            var rows = loadSkillRows(beatmaps, rulesetOnlineId);
            rows.RemoveAll(row => !isModInsensitiveMirroredSkill(row.SystemId));
            return rows;
        }

        private List<EzAnalysisPersistentStore.SongsBranchSkillRow> loadModInsensitiveSkillRowsForHashes(
            IReadOnlyCollection<(Guid Id, string Hash)> charts,
            int rulesetOnlineId)
        {
            var rows = loadSkillRowsForHashes(charts, rulesetOnlineId);
            rows.RemoveAll(row => !isModInsensitiveMirroredSkill(row.SystemId));
            return rows;
        }

        private static void appendBranchAxisSkillRows(
            ICollection<EzAnalysisPersistentStore.SongsBranchSkillRow> target,
            Guid beatmapId,
            int rulesetOnlineId,
            EzAnalysisSystem system,
            IReadOnlyDictionary<string, double>? axes,
            string? excludeSkillId)
        {
            if (axes == null || axes.Count == 0)
                return;

            int version = system.CurrentVersion();
            string systemId = system.ToStorageId();

            foreach (var (skillId, value) in axes)
            {
                if (excludeSkillId != null && skillId == excludeSkillId)
                    continue;

                if (!double.IsFinite(value))
                    continue;

                target.Add(new EzAnalysisPersistentStore.SongsBranchSkillRow(
                    beatmapId, systemId, rulesetOnlineId, skillId, value, version));
            }
        }

        private static void appendModSensitiveBranchSkillRows(
            ICollection<EzAnalysisPersistentStore.SongsBranchSkillRow> target,
            Guid beatmapId,
            int rulesetOnlineId,
            in EzAnalysisComputation.ModSensitiveBranchMirror mirror)
        {
            appendBranchAxisSkillRows(target, beatmapId, rulesetOnlineId, EzAnalysisSystem.Mina, mirror.MinaAxes, excludeSkillId: null);
            appendBranchAxisSkillRows(target, beatmapId, rulesetOnlineId, EzAnalysisSystem.PPP, mirror.PppAxes, EzPPPSkillCatalog.STAR_RATING);
        }

        private static IReadOnlyCollection<(Guid Id, string Hash)> chartsOf(IEnumerable<EzAnalysisPersistentStore.SongsBranchRow> rows)
        {
            var charts = new List<(Guid Id, string Hash)>();
            var seen = new HashSet<Guid>();

            foreach (var row in rows)
            {
                if (seen.Add(row.BeatmapId))
                    charts.Add((row.BeatmapId, row.BeatmapHash));
            }

            return charts;
        }

        /// <summary>
        /// The stored per-system star and pp of one chart, as the branch row carries them.
        /// </summary>
        private static (double? OfficialSr, double? MinaSr, double? MinaPp, double? PppSr, double? PppPp) ratingsOf(
            Dictionary<Guid, EzRatingData> ratings,
            Guid beatmapId)
        {
            if (!ratings.TryGetValue(beatmapId, out var data))
                return (null, null, null, null, null);

            return (present(data.OfficialSR), present(data.MinaSR), present(data.MinaPP), present(data.PppSR), present(data.PppPP));

            // Realm writes -1 for "never computed"; the column stores null for the same thing.
            static double? present(double value) => double.IsFinite(value) && value >= 0 ? value : null;
        }

        public EzAnalysisDatabase(EzAnalysisPersistentStore persistentStore,
                                  BeatmapManager beatmapManager,
                                  RulesetStore rulesetStore,
                                  Ez2ConfigManager ezConfig,
                                  RealmAccess? realmAccess = null)
        {
            this.persistentStore = persistentStore;
            this.beatmapManager = beatmapManager;
            this.rulesetStore = rulesetStore;
            this.realmAccess = realmAccess;

            sqliteAnalysisEnabled = ezConfig.GetBindable<bool>(Ez2Setting.EzAnalysisSqliteEnabled);
        }

        /// <summary>
        /// 主 SQLite 读写是否可用（设置开关与 <see cref="EzAnalysisPersistentStore.Enabled"/> 同时为 true）。
        /// </summary>
        public bool IsSqliteAnalysisEnabled => sqliteAnalysisEnabled.Value && EzAnalysisPersistentStore.Enabled;

        /// <summary>
        /// 读取主 SQLite 中的 kps/KPC 切片（NoMod）。不含 ssr/PP。
        /// </summary>
        public bool TryGetStoredSqliteSlice(IBeatmapInfo beatmapInfo, IRulesetInfo? rulesetInfo, out EzAnalysisResult result)
        {
            result = default;

            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
                return false;

            if (!tryCreateStoredLookup(beatmapInfo, rulesetInfo, mods: null, out var lookup))
                return false;

            return persistentStore.TryGetMemoised(lookup.BeatmapInfo, out result);
        }

        /// <summary>
        /// 外部规则集离线分析统一落盘：Realm NoMod 基线（Star/ssr/PP）+ 主 SQLite kps/KPC 切片。
        /// 调用方负责将规则集私有分析结果转换为 <see cref="EzAnalysisResult"/>。
        /// </summary>
        /// <remarks>
        /// 只能由用户显式发起的外部规则集离线分析（如 BMS 的「构建分析」）调用；不作为读路径的副作用。
        /// </remarks>
        /// <returns><see langword="true"/> when <paramref name="beatmapId"/> exists in Realm and at least one field or slice was written.</returns>
        public bool TryCommitExternalOfflineAnalysis(RealmAccess realmAccess, Guid beatmapId, in EzExternalBeatmapAnalysisPayload payload)
        {
            bool committed = false;
            var localPayload = payload;

            try
            {
                realmAccess.Write(r =>
                {
                    var beatmap = r.Find<BeatmapInfo>(beatmapId);

                    if (beatmap == null)
                        return;

                    if (tryApplyRealmBaseline(beatmap, localPayload))
                        committed = true;

                    if (tryStoreNoModSlice(beatmap, localPayload.NoModSlice))
                        committed = true;
                });
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"[EzAnalysisDatabase] External offline analysis commit failed for beatmap {beatmapId}.", Ez2ConfigManager.LOGGER_NAME);
                return false;
            }

            return committed;
        }

        public bool TryGetSunnySR(IBeatmapInfo beatmapInfo, IRulesetInfo? rulesetInfo, out double sunnySR)
        {
            sunnySR = 0;

            if (beatmapInfo is BeatmapInfo beatmap && beatmap.EzRatingData.SunnySR >= 0)
            {
                sunnySR = beatmap.EzRatingData.SunnySR;
                return true;
            }

            return false;
        }

        public IBindable<string?> ActiveSongsBranchDisplayName => activeSongsBranchDisplayName;

        public IBindable<int> ActiveSongsBranchVersion => activeSongsBranchVersion;

        public bool HasActiveSongsBranch
        {
            get
            {
                lock (activeSongsBranchStateLock)
                    return activeSongsBranches.Count > 0;
            }
        }

        public bool HasActiveSongsBranchFor(IRulesetInfo? rulesetInfo)
        {
            int? rulesetOnlineId = rulesetInfo?.OnlineID;

            if (!rulesetOnlineId.HasValue)
                return false;

            lock (activeSongsBranchStateLock)
                return activeSongsBranches.Any(branch => branch.RulesetOnlineId == rulesetOnlineId.Value);
        }

        public IReadOnlyDictionary<Guid, double> GetActiveSongsBranchValues(IEnumerable<BeatmapInfo> beatmaps, IRulesetInfo? rulesetInfo, IReadOnlyList<Mod>? mods = null)
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled || !IsActiveSongsBranchFor(rulesetInfo, mods))
                return empty_sunny_sr_values;

            return getResolvedActiveBranchValues(beatmaps, rulesetInfo, createModsProfileFingerprint(mods), persistentStore.GetSongsBranchValues, empty_sunny_sr_values);
        }

        public IReadOnlyDictionary<Guid, double> GetActiveSongsBranchPpValues(IEnumerable<BeatmapInfo> beatmaps, IRulesetInfo? rulesetInfo, IReadOnlyList<Mod>? mods = null)
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled || !IsActiveSongsBranchFor(rulesetInfo, mods))
                return empty_pp_values;

            return getResolvedActiveBranchValues(beatmaps, rulesetInfo, createModsProfileFingerprint(mods), persistentStore.GetSongsBranchPpValues, empty_pp_values);
        }

        /// <summary>
        /// NoMod 基线 ssr：直读 Realm（对齐 carousel 读 <see cref="BeatmapInfo.StarRating"/>）。
        /// 有 mod 时仅返回已激活且指纹匹配的分支库值（需 SQLite 开关）。
        /// </summary>
        public IReadOnlyDictionary<Guid, double> GetBaselineSunnySRFromRealm(IEnumerable<BeatmapInfo> beatmaps, IRulesetInfo? rulesetInfo, IReadOnlyList<Mod>? mods = null)
        {
            var beatmapList = beatmaps.Distinct().ToList();

            if (beatmapList.Count == 0)
                return empty_sunny_sr_values;

            if (IsActiveSongsBranchFor(rulesetInfo, mods))
            {
                if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
                    return empty_sunny_sr_values;

                return getResolvedActiveBranchValues(beatmapList, rulesetInfo, createModsProfileFingerprint(mods), persistentStore.GetSongsBranchValues, empty_sunny_sr_values);
            }

            if (mods?.Any() == true)
                return empty_sunny_sr_values;

            var resolvedValues = persistentStore.GetBaselineSunnySRFromRealm(beatmapList);
            return resolvedValues.Count == 0 ? empty_sunny_sr_values : resolvedValues;
        }

        public IReadOnlyDictionary<Guid, double> GetStoredPpValues(IEnumerable<BeatmapInfo> beatmaps, IRulesetInfo? rulesetInfo, IReadOnlyList<Mod>? mods = null)
        {
            var beatmapList = beatmaps.Distinct().ToList();

            if (beatmapList.Count == 0)
                return empty_pp_values;

            if (IsActiveSongsBranchFor(rulesetInfo, mods)
                && sqliteAnalysisEnabled.Value
                && EzAnalysisPersistentStore.Enabled)
            {
                return getResolvedActiveBranchValues(beatmapList, rulesetInfo, createModsProfileFingerprint(mods), persistentStore.GetSongsBranchPpValues, empty_pp_values);
            }

            if (mods?.Any() == true)
                return empty_pp_values;

            var resolvedValues = new Dictionary<Guid, double>();

            foreach (var beatmap in beatmapList)
            {
                if (beatmap.PerformancePoints >= 0)
                    resolvedValues[beatmap.ID] = beatmap.PerformancePoints;
            }

            return resolvedValues.Count == 0 ? empty_pp_values : resolvedValues;
        }

        public bool IsActiveSongsBranchFor(IRulesetInfo? rulesetInfo, IReadOnlyList<Mod>? mods)
        {
            int? rulesetOnlineId = rulesetInfo?.OnlineID;

            if (!rulesetOnlineId.HasValue)
                return false;

            string modsFingerprint = createModsProfileFingerprint(mods);

            lock (activeSongsBranchStateLock)
            {
                return activeSongsBranches.Any(branch => branch.RulesetOnlineId == rulesetOnlineId.Value
                                                         && string.Equals(branch.ModsFingerprint, modsFingerprint, StringComparison.Ordinal));
            }
        }

        public bool IsSongsBranchActive(string databasePath)
        {
            string fullPath = Path.GetFullPath(databasePath);

            lock (activeSongsBranchStateLock)
                return activeSongsBranches.Any(branch => string.Equals(branch.DatabasePath, fullPath, StringComparison.OrdinalIgnoreCase));
        }

        public void ActivateSongsBranch(string databasePath, IRulesetInfo? rulesetInfo, IReadOnlyList<Mod>? mods, int beatmapCount = 0, string? displayName = null)
        {
            activateSongsBranch(databasePath, new EzAnalysisPersistentStore.SongsBranchMetadata(
                rulesetInfo?.OnlineID ?? 0,
                rulesetInfo?.ShortName ?? "ruleset",
                createModsProfileFingerprint(mods),
                createModsDisplay(mods),
                beatmapCount,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                displayName ?? createBranchDisplayName(null, mods),
                createModsJson(mods)));
        }

        public void DeactivateSongsBranch()
        {
            lock (activeSongsBranchStateLock)
            {
                activeSongsBranches.Clear();
                updateActiveBranchBindablesLocked();
                activeSongsBranchVersion.Value++;
            }
        }

        public Task<SongsBranchBuildResult> CreateAndActivateSongsBranchAsync(
            IEnumerable<BeatmapInfo> beatmaps,
            EzAnalysisPersistentStore.SourceCollectionSnapshot? sourceCollection,
            IRulesetInfo? rulesetInfo,
            IReadOnlyList<Mod>? mods,
            bool activateAfterCreate = true,
            Action<int, int>? progress = null,
            CancellationToken cancellationToken = default)
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
                return Task.FromResult(new SongsBranchBuildResult(false, SongsBranchStrings.SQLITE_DISABLED, null, null, 0, 0));

            if (rulesetInfo is not RulesetInfo localRulesetInfo)
                return Task.FromResult(new SongsBranchBuildResult(false, SongsBranchStrings.NO_WRITABLE_RESULTS, null, null, 0, 0));

            var requestedBeatmaps = beatmaps.Distinct().ToList();

            if (requestedBeatmaps.Count == 0)
                return Task.FromResult(new SongsBranchBuildResult(false, SongsBranchStrings.EMPTY_FILTER_RESULT, null, null, 0, 0));

            return Task.Run(() =>
            {
                var beatmapList = requestedBeatmaps.Where(beatmap => beatmap.Ruleset.OnlineID == localRulesetInfo.OnlineID).ToList();

                if (beatmapList.Count == 0)
                    return new SongsBranchBuildResult(false, SongsBranchStrings.NO_WRITABLE_RESULTS, null, null, requestedBeatmaps.Count, 0);

                string modsFingerprint = createModsProfileFingerprint(mods);
                string modsDisplay = createModsDisplay(mods);
                Guid resolvedSourceCollectionId = sourceCollection?.CollectionId ?? Guid.Empty;
                string resolvedSourceCollectionName = sourceCollection?.Name.Trim() ?? string.Empty;
                string displayName = createBranchDisplayName(resolvedSourceCollectionName, mods);
                long lastProgressReportAt = Environment.TickCount64;
                var metadata = new EzAnalysisPersistentStore.SongsBranchMetadata(
                    localRulesetInfo.OnlineID,
                    localRulesetInfo.ShortName,
                    modsFingerprint,
                    modsDisplay,
                    beatmapList.Count,
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    displayName,
                    createModsJson(mods),
                    SourceCollectionId: resolvedSourceCollectionId,
                    SourceCollectionName: resolvedSourceCollectionName,
                    SourceCollectionLastModifiedUnixMilliseconds: sourceCollection?.LastModifiedUnixMilliseconds ?? 0,
                    SourceCollectionBeatmapCount: sourceCollection?.BeatmapMd5Hashes.Count ?? beatmapList.Count);
                string databasePath = persistentStore.CreateSongsBranchDatabasePath(metadata);
                var rows = new List<EzAnalysisPersistentStore.SongsBranchRow>(beatmapList.Count);
                bool mirrorFromRealm = branchMirrorsFromRealm(modsFingerprint);
                var storedRatings = mirrorFromRealm ? loadStoredRatings(beatmapList) : null;
                var skillRows = mirrorFromRealm
                    ? loadSkillRows(beatmapList, localRulesetInfo.OnlineID)
                    : loadModInsensitiveSkillRows(beatmapList, localRulesetInfo.OnlineID);

                for (int i = 0; i < beatmapList.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var beatmap = beatmapList[i];
                    double sunnySR = 0;
                    double? pp = null;
                    double? officialSr = null;
                    double? minaSr = null;
                    double? minaPp = null;
                    double? pppSr = null;
                    double? pppPp = null;

                    try
                    {
                        var lookup = new EzAnalysisLookupCache(beatmap, localRulesetInfo, mods);

                        if (EzAnalysisComputation.TryComputeSunnySRAndPp(beatmapManager, lookup, cancellationToken, out double? computedSunnySR, out double? computedPp))
                        {
                            if (computedSunnySR is double resolvedSunnySR)
                                sunnySR = resolvedSunnySR;

                            pp = computedPp;
                        }

                        if (!mirrorFromRealm
                            && EzAnalysisComputation.TryComputeModSensitiveBranchMirror(beatmapManager, lookup, cancellationToken, out var modMirror))
                        {
                            officialSr = modMirror.OfficialSr;
                            minaSr = modMirror.MinaSr;
                            minaPp = modMirror.MinaPp;
                            pppSr = modMirror.PppSr;
                            pppPp = modMirror.PppPp;
                            appendModSensitiveBranchSkillRows(skillRows, beatmap.ID, localRulesetInfo.OnlineID, modMirror);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (BeatmapInvalidForRulesetException)
                    {
                    }
                    catch (Exception ex)
                    {
                        if (Interlocked.Increment(ref songsBranchComputeFailCount) <= 10)
                        {
                            Logger.Error(ex,
                                $"[EzAnalysisDatabase] CreateAndActivateSongsBranchAsync failed. beatmapId={beatmap.ID} diff=\"{beatmap.DifficultyName}\" ruleset={localRulesetInfo.ShortName} mods={modsDisplay}",
                                Ez2ConfigManager.LOGGER_NAME);
                        }
                    }

                    if (mirrorFromRealm)
                    {
                        var stored = ratingsOf(storedRatings!, beatmap.ID);
                        officialSr = stored.OfficialSr;
                        minaSr = stored.MinaSr;
                        minaPp = stored.MinaPp;
                        pppSr = stored.PppSr;
                        pppPp = stored.PppPp;
                    }

                    rows.Add(new EzAnalysisPersistentStore.SongsBranchRow(beatmap.ID, beatmap.Hash, beatmap.MD5Hash, sunnySR, pp,
                        officialSr, minaSr, minaPp, pppSr, pppPp));

                    long now = Environment.TickCount64;

                    if (i == 0 || i + 1 == beatmapList.Count || now - lastProgressReportAt >= 100)
                    {
                        lastProgressReportAt = now;
                        progress?.Invoke(i + 1, beatmapList.Count);
                    }
                }

                try
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    int sunnySRAlgorithmVersion = 0;
                    int ppAlgorithmVersion = 0;

                    if (EzSSRUnit.SupportsRuleset(localRulesetInfo.OnlineID))
                        sunnySRAlgorithmVersion = EzSSRUnit.VERSION;

                    if (tryGetOfficialPerformancePointsVersion(localRulesetInfo, out int resolvedPpVersion))
                        ppAlgorithmVersion = resolvedPpVersion;

                    persistentStore.StoreSongsBranch(databasePath, metadata, rows, skillRows, sourceCollection, sunnySRAlgorithmVersion, ppAlgorithmVersion, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();

                    deleteBranchesForSourceCollection(resolvedSourceCollectionId, databasePath);

                    if (activateAfterCreate)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        activateSongsBranch(databasePath, metadata);
                        return new SongsBranchBuildResult(true, SongsBranchStrings.GENERATED_AND_ACTIVATED, databasePath, displayName, beatmapList.Count, rows.Count);
                    }

                    return new SongsBranchBuildResult(true, SongsBranchStrings.GENERATED_ONLY, databasePath, displayName, beatmapList.Count, rows.Count);
                }
                catch (OperationCanceledException)
                {
                    persistentStore.DeleteSongsBranch(databasePath);
                    throw;
                }
            }, cancellationToken);
        }

        public IReadOnlyList<EzAnalysisPersistentStore.SongsBranchDescriptor> GetAvailableSongsBranches(IRulesetInfo? rulesetInfo = null, IReadOnlyList<Mod>? mods = null, int maxCount = 0)
        {
            var branches = persistentStore.GetAvailableSongsBranches();

            if (branches.Count == 0)
                return branches;

            int? currentRulesetOnlineId = rulesetInfo?.OnlineID;
            string currentModsFingerprint = createModsProfileFingerprint(mods);

            var ordered = branches
                          .OrderByDescending(branch
                              => currentRulesetOnlineId.HasValue && branch.Metadata.RulesetOnlineId == currentRulesetOnlineId.Value
                                                                 && string.Equals(branch.Metadata.ModsFingerprint, currentModsFingerprint, StringComparison.Ordinal))
                          .ThenByDescending(branch => currentRulesetOnlineId.HasValue && branch.Metadata.RulesetOnlineId == currentRulesetOnlineId.Value)
                          .ThenByDescending(branch => branch.Metadata.CreatedAtUnixMilliseconds)
                          .ToList();

            if (maxCount > 0 && ordered.Count > maxCount)
                ordered = ordered.Take(maxCount).ToList();

            return ordered;
        }

        public bool TryActivateSongsBranch(string databasePath, out LocalisableString message)
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
            {
                message = SongsBranchStrings.SQLITE_DISABLED;
                return false;
            }

            if (!persistentStore.TryGetSongsBranchDescriptor(databasePath, out var branch))
            {
                message = SongsBranchStrings.INVALID_BRANCH;
                return false;
            }

            if (IsSongsBranchActive(branch.DatabasePath))
            {
                message = LocalisableString.Format(SongsBranchStrings.ALREADY_ACTIVE_BRANCH, branch.Metadata.DisplayName);
                return true;
            }

            activateSongsBranch(branch.DatabasePath, branch.Metadata);
            message = LocalisableString.Format(SongsBranchStrings.ACTIVATED_BRANCH, branch.Metadata.DisplayName);
            return true;
        }

        public bool TryToggleSongsBranchActivation(string databasePath, out LocalisableString message)
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
            {
                message = SongsBranchStrings.SQLITE_DISABLED;
                return false;
            }

            if (!persistentStore.TryGetSongsBranchDescriptor(databasePath, out var branch))
            {
                message = SongsBranchStrings.INVALID_BRANCH;
                return false;
            }

            if (removeActiveSongsBranch(branch.DatabasePath))
            {
                message = LocalisableString.Format(SongsBranchStrings.DEACTIVATED_BRANCH, branch.Metadata.DisplayName);
                return true;
            }

            activateSongsBranch(branch.DatabasePath, branch.Metadata);
            message = LocalisableString.Format(SongsBranchStrings.ACTIVATED_BRANCH, branch.Metadata.DisplayName);
            return true;
        }

        public bool TryDeleteSongsBranch(string databasePath, out LocalisableString message)
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
            {
                message = SongsBranchStrings.SQLITE_DISABLED;
                return false;
            }

            if (!persistentStore.TryGetSongsBranchDescriptor(databasePath, out var branch))
            {
                message = SongsBranchStrings.INVALID_BRANCH;
                return false;
            }

            bool wasActive = removeActiveSongsBranch(branch.DatabasePath);

            if (!persistentStore.DeleteSongsBranch(branch.DatabasePath))
            {
                if (wasActive)
                    activateSongsBranch(branch.DatabasePath, branch.Metadata);

                message = SongsBranchStrings.DELETE_BRANCH_FAILED;
                return false;
            }

            message = LocalisableString.Format(SongsBranchStrings.DELETED_BRANCH, branch.Metadata.DisplayName);
            return true;
        }

        public IReadOnlySet<Guid> GetHiddenCollectionIds() => persistentStore.GetHiddenCollectionIds();

        public IReadOnlyList<Guid> GetBeatmapsNeedingRecompute(IEnumerable<(Guid id, string hash, int rulesetOnlineId)> beatmaps)
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
                return Array.Empty<Guid>();

            return persistentStore.GetBeatmapsNeedingRecompute(beatmaps);
        }

        public bool TrySetForceRecompute(bool force)
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
                return false;

            return persistentStore.TrySetForceRecompute(force);
        }

        public bool ShouldRunAutomaticSqliteWarmup()
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
                return false;

            string databasePath = persistentStore.GetMainDatabasePath();
            return EzAnalysisSchemaManager.ShouldRunAutomaticSqliteWarmup(databasePath);
        }

        public void EnsureInitialised() => persistentStore.Initialise();

        /// <summary>
        /// Whether a branch's mirrored values were written by an older revision of a system that produces them.
        /// </summary>
        /// <remarks>
        /// Missing stamps mean the branch predates the mirror (it was migrated from an older schema), so its mirrored
        /// columns hold nothing and have to be filled. NoMod branches re-read Realm; mod profiles recompute mod-sensitive systems.
        /// </remarks>
        private bool needsMirrorRefresh(string databasePath)
        {
            var stored = persistentStore.GetSongsBranchMirroredSystemVersions(databasePath);

            foreach (var (systemId, version) in mirroredVersionsOfPlan())
            {
                if (!stored.TryGetValue(systemId, out int storedVersion))
                    return true;

                if (version > 0 && storedVersion != version)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 扫描所有分支库：v2+ legacy 库补写版本 meta；v1 迁移后标记全量 refresh；返回 ssr或 PP 算法落后、需要重算的分支计划。
        /// </summary>
        public IReadOnlyList<SongsBranchRefreshPlan> GetSongsBranchesNeedingRefresh()
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
                return Array.Empty<SongsBranchRefreshPlan>();

            var plans = new List<SongsBranchRefreshPlan>();

            foreach (var branch in persistentStore.GetAvailableSongsBranches())
            {
                var rulesetInfo = rulesetStore.GetRuleset(branch.Metadata.RulesetOnlineId);

                if (rulesetInfo is not RulesetInfo localRulesetInfo)
                    continue;

                bool supportsSunnySR = EzSSRUnit.SupportsRuleset(localRulesetInfo.OnlineID);
                int currentSunnySRVersion = supportsSunnySR ? EzSSRUnit.VERSION : 0;
                bool supportsPp = tryGetOfficialPerformancePointsVersion(localRulesetInfo, out int currentPpVersion);

                if (!supportsSunnySR && !supportsPp)
                    continue;

                if (persistentStore.TryGetSongsBranchRequiresPostMigrationRefresh(branch.DatabasePath, out bool requiresPostMigrationRefresh)
                    && requiresPostMigrationRefresh)
                {
                    plans.Add(new SongsBranchRefreshPlan(
                        branch,
                        RefreshSunnySR: supportsSunnySR,
                        RefreshPp: supportsPp,
                        CurrentSunnySRVersion: supportsSunnySR ? currentSunnySRVersion : 0,
                        CurrentPpVersion: supportsPp ? currentPpVersion : 0,
                        // The migration that got here also added the mirrored columns, so they are empty too.
                        RefreshMirrored: true));
                    continue;
                }

                int effectiveSunnySR = supportsSunnySR ? currentSunnySRVersion : 0;
                int effectivePp = supportsPp ? currentPpVersion : 0;

                if (persistentStore.SongsBranchContentHashMatches(branch.DatabasePath, branch.Metadata, effectiveSunnySR, effectivePp))
                    continue;

                persistentStore.TryGetSongsBranchStoredSunnySRVersion(branch.DatabasePath, out int storedSunnySRVersion);
                persistentStore.TryGetSongsBranchStoredPpVersion(branch.DatabasePath, out int storedPpVersion);

                if (supportsSunnySR && storedSunnySRVersion <= 0)
                    persistentStore.EnsureSongsBranchSunnySRVersionMeta(branch.DatabasePath, currentSunnySRVersion);

                if (supportsPp && storedPpVersion <= 0)
                    persistentStore.EnsureSongsBranchPpVersionMeta(branch.DatabasePath, currentPpVersion);

                // Legacy branches without content_hash get stamped during Ensure* above; re-check before planning work.
                if (persistentStore.SongsBranchContentHashMatches(branch.DatabasePath, branch.Metadata, effectiveSunnySR, effectivePp))
                    continue;

                bool refreshSunnySR = supportsSunnySR && persistentStore.SongsBranchNeedsSunnySRRefresh(storedSunnySRVersion, currentSunnySRVersion);
                bool refreshPp = supportsPp && persistentStore.SongsBranchNeedsPpRefresh(storedPpVersion, currentPpVersion);
                bool refreshMirrored = needsMirrorRefresh(branch.DatabasePath);

                // A pass that was interrupted left the revision stamped and the values retired, so "still empty" is
                // the only signal that work remains. Without it the branch would stay at -1 until something moved
                // its revision again.
                bool retireSunnySR = refreshSunnySR;
                bool retirePp = refreshPp;

                if (persistentStore.SongsBranchHasPendingComputedValues(branch.DatabasePath, out bool pendingSunnySR, out bool pendingPp))
                {
                    refreshSunnySR |= supportsSunnySR && pendingSunnySR;
                    refreshPp |= supportsPp && pendingPp;
                }

                if (refreshSunnySR || refreshPp || refreshMirrored)
                {
                    plans.Add(new SongsBranchRefreshPlan(
                        branch,
                        refreshSunnySR,
                        refreshPp,
                        supportsSunnySR ? currentSunnySRVersion : 0,
                        supportsPp ? currentPpVersion : 0,
                        refreshMirrored,
                        retireSunnySR,
                        retirePp));
                }
            }

            return plans;
        }

        /// <summary>
        /// 为每个可用分支曲库生成强制 refresh 计划（忽略 stored 版本）。
        /// </summary>
        public IReadOnlyList<SongsBranchRefreshPlan> GetAllSongsBranchesForceRefreshPlans()
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
                return Array.Empty<SongsBranchRefreshPlan>();

            var plans = new List<SongsBranchRefreshPlan>();

            foreach (var branch in persistentStore.GetAvailableSongsBranches())
            {
                var rulesetInfo = rulesetStore.GetRuleset(branch.Metadata.RulesetOnlineId);

                if (rulesetInfo is not RulesetInfo localRulesetInfo)
                    continue;

                bool supportsSunnySR = EzSSRUnit.SupportsRuleset(localRulesetInfo.OnlineID);
                int currentSunnySRVersion = supportsSunnySR ? EzSSRUnit.VERSION : 0;
                bool supportsPp = tryGetOfficialPerformancePointsVersion(localRulesetInfo, out int currentPpVersion);

                if (!supportsSunnySR && !supportsPp)
                    continue;

                plans.Add(new SongsBranchRefreshPlan(
                    branch,
                    RefreshSunnySR: supportsSunnySR,
                    RefreshPp: supportsPp,
                    CurrentSunnySRVersion: supportsSunnySR ? currentSunnySRVersion : 0,
                    CurrentPpVersion: supportsPp ? currentPpVersion : 0,
                    RetireSunnySR: supportsSunnySR,
                    RetirePp: supportsPp));
            }

            return plans;
        }

        public Task RefreshSongsBranchAsync(SongsBranchRefreshPlan plan, Action<int, int>? progress = null, CancellationToken cancellationToken = default)
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
                return Task.CompletedTask;

            if (!plan.RefreshSunnySR && !plan.RefreshPp && !plan.RefreshMirrored)
                return Task.CompletedTask;

            return Task.Run(() =>
            {
                var rulesetInfo = rulesetStore.GetRuleset(plan.Branch.Metadata.RulesetOnlineId);

                if (rulesetInfo is not RulesetInfo localRulesetInfo)
                    return;

                var storedRows = persistentStore.ReadAllSongsBranchRows(plan.Branch.DatabasePath);

                if (storedRows.Count == 0)
                {
                    persistentStore.EnsureSongsBranchVersionMeta(plan.Branch.DatabasePath, plan.CurrentSunnySRVersion, plan.CurrentPpVersion);
                    persistentStore.ClearSongsBranchPostMigrationRefresh(plan.Branch.DatabasePath);
                    return;
                }

                // Retire before computing: the revision is stamped here, and the values go to -1, so "still -1" is
                // the work list. A pass that is interrupted keeps both its stamp and the rows it finished.
                if (plan.RetireSunnySR || plan.RetirePp)
                {
                    persistentStore.RetireSongsBranchComputedValues(
                        plan.Branch.DatabasePath,
                        plan.RetireSunnySR,
                        plan.CurrentSunnySRVersion,
                        plan.RetirePp,
                        plan.CurrentPpVersion);
                }

                bool mirrorFromRealm = plan.RefreshMirrored && branchMirrorsFromRealm(plan.Branch.Metadata.ModsFingerprint);
                bool recomputeModMirror = plan.RefreshMirrored && !mirrorFromRealm;

                var mirroredRatings = mirrorFromRealm ? loadStoredRatings(chartsOf(storedRows)) : null;
                var mirroredSkills = plan.RefreshMirrored
                    ? mirrorFromRealm
                        ? loadSkillRowsForHashes(chartsOf(storedRows), plan.Branch.Metadata.RulesetOnlineId)
                        : loadModInsensitiveSkillRowsForHashes(chartsOf(storedRows), plan.Branch.Metadata.RulesetOnlineId)
                    : null;
                var modMirrorSkillRows = recomputeModMirror
                    ? new List<EzAnalysisPersistentStore.SongsBranchSkillRow>()
                    : null;

                var beatmapLookup = buildLocalBeatmapLookup();
                var mods = restoreModsFromJson(localRulesetInfo, plan.Branch.Metadata.ModsJson);
                var pendingWrites = new List<EzAnalysisPersistentStore.SongsBranchRow>(songs_branch_refresh_chunk);
                long lastProgressReportAt = Environment.TickCount64;

                for (int i = 0; i < storedRows.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var storedRow = storedRows[i];

                    // Retired rows are the work list; everything else already answers the current revision.
                    bool needsSunny = plan.RefreshSunnySR && storedRow.SunnySR < 0;
                    bool needsPp = plan.RefreshPp && storedRow.Pp is < 0;

                    double sunnySR = storedRow.SunnySR;
                    double? pp = storedRow.Pp;
                    double? officialSr = storedRow.OfficialSr;
                    double? minaSr = storedRow.MinaSr;
                    double? minaPp = storedRow.MinaPp;
                    double? pppSr = storedRow.PppSr;
                    double? pppPp = storedRow.PppPp;

                    if (mirroredRatings != null)
                    {
                        var mirrored = ratingsOf(mirroredRatings, storedRow.BeatmapId);
                        officialSr = mirrored.OfficialSr;
                        minaSr = mirrored.MinaSr;
                        minaPp = mirrored.MinaPp;
                        pppSr = mirrored.PppSr;
                        pppPp = mirrored.PppPp;
                    }

                    if ((needsSunny || needsPp || recomputeModMirror)
                        && beatmapLookup.TryGetValue(storedRow.BeatmapId, out var beatmap)
                        && string.Equals(beatmap.Hash, storedRow.BeatmapHash, StringComparison.Ordinal))
                    {
                        try
                        {
                            var lookup = new EzAnalysisLookupCache(beatmap, localRulesetInfo, mods);

                            // A chart that fails keeps its retired value, so the next refresh retries it instead of
                            // reading as done.
                            if (needsSunny
                                && EzAnalysisComputation.TryComputeSunnySR(beatmapManager, lookup, cancellationToken, out double computedSunnySR))
                            {
                                sunnySR = computedSunnySR;
                            }

                            if (needsPp
                                && EzAnalysisComputation.TryComputePerformancePoints(beatmapManager, lookup, cancellationToken, out double computedPp))
                            {
                                pp = computedPp;
                            }

                            if (recomputeModMirror
                                && EzAnalysisComputation.TryComputeModSensitiveBranchMirror(beatmapManager, lookup, cancellationToken, out var modMirror))
                            {
                                officialSr = modMirror.OfficialSr ?? officialSr;
                                minaSr = modMirror.MinaSr ?? minaSr;
                                minaPp = modMirror.MinaPp ?? minaPp;
                                pppSr = modMirror.PppSr ?? pppSr;
                                pppPp = modMirror.PppPp ?? pppPp;
                                appendModSensitiveBranchSkillRows(modMirrorSkillRows!, storedRow.BeatmapId, localRulesetInfo.OnlineID, modMirror);
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            throw;
                        }
                        catch (BeatmapInvalidForRulesetException)
                        {
                        }
                        catch (Exception ex)
                        {
                            if (Interlocked.Increment(ref songsBranchComputeFailCount) <= 10)
                            {
                                Logger.Error(ex,
                                    $"[EzAnalysisDatabase] RefreshSongsBranchAsync failed. beatmapId={beatmap.ID} branch=\"{plan.Branch.Metadata.DisplayName}\"",
                                    Ez2ConfigManager.LOGGER_NAME);
                            }
                        }
                    }

                    pendingWrites.Add(new EzAnalysisPersistentStore.SongsBranchRow(storedRow.BeatmapId, storedRow.BeatmapHash, storedRow.BeatmapMd5, sunnySR, pp,
                        officialSr, minaSr, minaPp, pppSr, pppPp));

                    bool isLast = i + 1 == storedRows.Count;

                    // Written in chunks so an interrupted pass keeps what it finished; the revision is already stamped,
                    // so the rows still holding -1 are exactly the remaining work.
                    if (isLast || pendingWrites.Count >= songs_branch_refresh_chunk)
                    {
                        IEnumerable<EzAnalysisPersistentStore.SongsBranchSkillRow>? skillRowsToWrite = null;

                        if (isLast && plan.RefreshMirrored)
                        {
                            if (recomputeModMirror && mirroredSkills != null && modMirrorSkillRows != null)
                            {
                                skillRowsToWrite = mirroredSkills.Concat(modMirrorSkillRows);
                            }
                            else
                            {
                                skillRowsToWrite = mirroredSkills;
                            }
                        }

                        persistentStore.UpdateSongsBranchRows(
                            plan.Branch.DatabasePath,
                            pendingWrites,
                            null,
                            null,
                            skillRowsToWrite,
                            isLast && plan.RefreshMirrored ? mirroredVersionsOfPlan() : null,
                            writeMirrored: plan.RefreshMirrored);

                        pendingWrites.Clear();
                    }

                    long now = Environment.TickCount64;

                    if (i == 0 || isLast || now - lastProgressReportAt >= 100)
                    {
                        lastProgressReportAt = now;
                        progress?.Invoke(i + 1, storedRows.Count);
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();

                persistentStore.ClearSongsBranchPostMigrationRefresh(plan.Branch.DatabasePath);

                lock (activeSongsBranchStateLock)
                {
                    if (activeSongsBranches.Any(state => string.Equals(state.DatabasePath, plan.Branch.DatabasePath, StringComparison.OrdinalIgnoreCase)))
                        activeSongsBranchVersion.Value++;
                }
            }, cancellationToken);
        }

        /// <summary>The revision each mirrored system is currently at, for stamping a branch that was just re-read.</summary>
        private static IReadOnlyDictionary<string, int> mirroredVersionsOfPlan()
        {
            var versions = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var system in new[] { EzAnalysisSystem.Mina, EzAnalysisSystem.CSI, EzAnalysisSystem.Dan, EzAnalysisSystem.PPP })
                versions[system.ToStorageId()] = system.CurrentVersion();

            return versions;
        }

        public bool NeedsOnDemandBackfill(IBeatmapInfo beatmapInfo)
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
                return false;

            return beatmapInfo is BeatmapInfo localBeatmapInfo && persistentStore.NeedsOnDemandBackfill(localBeatmapInfo);
        }

        public Task<EzAnalysisResult?> BackfillStoredDataAsync(BeatmapInfo beatmapInfo, bool skipExistingComparison = false, CancellationToken cancellationToken = default)
        {
            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
                return Task.FromResult<EzAnalysisResult?>(null);

            if (!tryCreateStoredLookup(beatmapInfo, beatmapInfo.Ruleset, mods: null, out var lookup))
                return Task.FromResult<EzAnalysisResult?>(null);

            return Task.Run(() => backfillStoredData(beatmapInfo, lookup, skipExistingComparison, cancellationToken), cancellationToken);
        }

        public Task<EzAnalysisResult?> RecomputeStoredAnalysisAsync(BeatmapInfo beatmapInfo, CancellationToken cancellationToken = default)
            => BackfillStoredDataAsync(beatmapInfo, skipExistingComparison: false, cancellationToken);

        internal static bool CanUseStoredAnalysis(BeatmapInfo beatmapInfo, IRulesetInfo? rulesetInfo, IEnumerable<Mod>? mods)
        {
            var localRulesetInfo = (rulesetInfo ?? beatmapInfo.Ruleset) as RulesetInfo;

            if (localRulesetInfo == null)
                return false;

            if (!localRulesetInfo.Equals(beatmapInfo.Ruleset))
                return false;

            return mods == null || !mods.Any();
        }

        private EzAnalysisResult? backfillStoredData(BeatmapInfo beatmapInfo, EzAnalysisLookupCache lookup, bool skipExistingComparison, CancellationToken cancellationToken)
        {
            try
            {
                EzAnalysisResult? storedAnalysis = persistentStore.TryGet(beatmapInfo, out var existingAnalysis)
                    ? existingAnalysis
                    : null;

                var missingData = EzAnalysisPersistentStore.GetMissingData(storedAnalysis, beatmapInfo.Ruleset.OnlineID);
                bool needsAnalysis = EzAnalysisPersistentStore.RequiresAnalysisComputation(missingData);

                if (!needsAnalysis)
                    return storedAnalysis;

                var workingBeatmap = beatmapManager.GetWorkingBeatmap(lookup.BeatmapInfo);

                EzAnalysisResult result = EzAnalysisComputation.ComputePersistedSqliteSlice(workingBeatmap, lookup, cancellationToken);

                if (skipExistingComparison)
                    persistentStore.Store(beatmapInfo, result);
                else
                    persistentStore.StoreIfDifferent(beatmapInfo, result);

                return result;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (BeatmapInvalidForRulesetException invalidForRuleset)
            {
                if (lookup.Ruleset.Equals(lookup.BeatmapInfo.Ruleset))
                {
                    Logger.Error(invalidForRuleset, $"[EzAnalysisDatabase] Failed to convert {lookup.BeatmapInfo.OnlineID} to the beatmap's default ruleset ({lookup.BeatmapInfo.Ruleset}).",
                        Ez2ConfigManager.LOGGER_NAME);
                }

                return null;
            }
            catch (Exception ex)
            {
                if (Interlocked.Increment(ref computeFailCount) <= 10)
                {
                    string mods = lookup.OrderedMods.Length == 0 ? "(none)" : string.Join(',', lookup.OrderedMods.Select(m => m.Acronym));
                    Logger.Error(ex,
                        $"[EzAnalysisDatabase] backfillStoredData failed. beatmapId={lookup.BeatmapInfo.ID} diff=\"{lookup.BeatmapInfo.DifficultyName}\" ruleset={lookup.Ruleset.ShortName} mods={mods}",
                        Ez2ConfigManager.LOGGER_NAME);
                }

                return null;
            }
        }

        private static bool tryApplyRealmBaseline(BeatmapInfo beatmap, in EzExternalBeatmapAnalysisPayload payload)
        {
            bool wrote = false;

            if (payload.StarRating is double star && double.IsFinite(star) && star >= 0)
            {
                EzRatingWriter.WriteSR(beatmap, EzAnalysisSystem.Official, star);
                wrote = true;
            }

            if (payload.SunnyStarRating is double ssr && double.IsFinite(ssr) && ssr >= 0)
            {
                EzRatingWriter.WriteSR(beatmap, EzAnalysisSystem.SSR, ssr);
                wrote = true;
            }

            if (payload.PerformancePoints is double pp && double.IsFinite(pp) && pp >= 0)
            {
                EzRatingWriter.WritePP(beatmap, EzAnalysisSystem.Official, pp);
                wrote = true;
            }

            return wrote;
        }

        private bool tryStoreNoModSlice(BeatmapInfo beatmap, EzAnalysisResult? slice)
        {
            if (!slice.HasValue)
                return false;

            if (!sqliteAnalysisEnabled.Value || !EzAnalysisPersistentStore.Enabled)
                return false;

            EzAnalysisResult analysis = slice.Value;

            if (analysis.CommonSummary == null)
                return false;

            if (!hasStorableNoModSlice(analysis))
                return false;

            persistentStore.Store(beatmap, analysis);
            return true;
        }

        private static bool hasStorableNoModSlice(in EzAnalysisResult analysis)
        {
            if (analysis.KpsList.Count > 0)
                return true;

            return analysis.ManiaSummary?.ColumnCounts.Count > 0;
        }

        private static bool tryCreateStoredLookup(IBeatmapInfo beatmapInfo, IRulesetInfo? rulesetInfo, IEnumerable<Mod>? mods, out EzAnalysisLookupCache lookup)
        {
            lookup = default;

            if (beatmapInfo is not BeatmapInfo localBeatmapInfo)
                return false;

            if (!CanUseStoredAnalysis(localBeatmapInfo, rulesetInfo, mods))
                return false;

            var localRulesetInfo = (rulesetInfo ?? localBeatmapInfo.Ruleset) as RulesetInfo;
            if (localRulesetInfo == null)
                return false;

            lookup = new EzAnalysisLookupCache(localBeatmapInfo, localRulesetInfo, mods: null);
            return true;
        }

        private static string createBranchDisplayName(string? sourceCollectionName, IReadOnlyList<Mod>? mods) => string.IsNullOrWhiteSpace(sourceCollectionName)
            ? $"songs | {createModsDisplay(mods)}"
            : $"{sourceCollectionName.Trim()} | {createModsDisplay(mods)}";

        private IReadOnlyDictionary<Guid, double> getResolvedActiveBranchValues(IEnumerable<BeatmapInfo> beatmaps,
                                                                                IRulesetInfo? rulesetInfo,
                                                                                string? modsFingerprint,
                                                                                Func<string, IEnumerable<BeatmapInfo>, IReadOnlyDictionary<Guid, double>> getBranchValues,
                                                                                IReadOnlyDictionary<Guid, double> emptyValues)
        {
            int? rulesetOnlineId = rulesetInfo?.OnlineID;

            if (!rulesetOnlineId.HasValue)
                return emptyValues;

            var beatmapList = beatmaps.Distinct().ToList();

            if (beatmapList.Count == 0)
                return emptyValues;

            List<ActiveSongsBranchState> activeBranches;

            lock (activeSongsBranchStateLock)
            {
                activeBranches = activeSongsBranches
                                 .Where(branch => branch.RulesetOnlineId == rulesetOnlineId.Value
                                                  && (modsFingerprint == null || string.Equals(branch.ModsFingerprint, modsFingerprint, StringComparison.Ordinal)))
                                 .ToList();
            }

            if (activeBranches.Count == 0)
                return emptyValues;

            var resolvedValues = new Dictionary<Guid, double>(beatmapList.Count);

            foreach (ActiveSongsBranchState activeBranch in activeBranches)
            {
                IReadOnlyDictionary<Guid, double> branchValues = getBranchValues(activeBranch.DatabasePath, beatmapList);

                List<BeatmapInfo>? unresolvedBeatmaps = null;

                foreach (BeatmapInfo beatmap in beatmapList)
                {
                    if (beatmap.Ruleset.OnlineID != rulesetOnlineId.Value)
                        continue;

                    if (branchValues.TryGetValue(beatmap.ID, out double branchValue))
                    {
                        resolvedValues[beatmap.ID] = branchValue;
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(beatmap.MD5Hash))
                        continue;

                    unresolvedBeatmaps ??= new List<BeatmapInfo>();
                    unresolvedBeatmaps.Add(beatmap);
                }

                if (unresolvedBeatmaps == null || unresolvedBeatmaps.Count == 0)
                    continue;

                IReadOnlySet<string> matchedMd5Hashes = persistentStore.GetSongsBranchCollectionMatchingMd5Hashes(activeBranch.DatabasePath,
                    unresolvedBeatmaps.Select(b => b.MD5Hash).Where(h => !string.IsNullOrWhiteSpace(h)));

                if (matchedMd5Hashes.Count == 0)
                    continue;

                foreach (BeatmapInfo beatmap in unresolvedBeatmaps)
                {
                    if (!matchedMd5Hashes.Contains(beatmap.MD5Hash))
                        continue;

                    resolvedValues[beatmap.ID] = 0;
                }
            }

            return resolvedValues.Count == 0 ? emptyValues : resolvedValues;
        }

        #region 分支库隐藏功能

        // public bool TryToggleSongsBranchHidden(string databasePath, out LocalisableString message, out IReadOnlyList<BeatmapSetInfo> nonHideableBeatmapSets)
        // {
        //     nonHideableBeatmapSets = Array.Empty<BeatmapSetInfo>();
        //
        //     if (!persistentStore.TryGetSongsBranchDescriptor(databasePath, out var branch))
        //     {
        //         message = SongsBranchStrings.INVALID_BRANCH;
        //         return false;
        //     }
        //
        //     List<BeatmapInfo> localBeatmaps = beatmapManager.GetAllUsableBeatmapSets().SelectMany(set => set.Beatmaps).Distinct().ToList();
        //     IReadOnlyDictionary<string, List<BeatmapInfo>> localBeatmapsByMd5 = createLocalBeatmapsByMd5Lookup(localBeatmaps);
        //     List<BeatmapInfo> branchBeatmaps = getLocalBeatmapsForBranchCollection(branch.DatabasePath, localBeatmapsByMd5);
        //
        //     if (branchBeatmaps.Count == 0)
        //     {
        //         message = LocalisableString.Format(SongsBranchStrings.BRANCH_HIDE_NO_LOCAL_BEATMAPS, branch.Metadata.DisplayName);
        //         return false;
        //     }
        //
        //     if (branch.Metadata.HiddenApplied)
        //         return tryRestoreBranchHiddenState(branch, localBeatmapsByMd5, branchBeatmaps, out message);
        //
        //     return tryApplyBranchHiddenState(branch, localBeatmapsByMd5, branchBeatmaps, out message, out nonHideableBeatmapSets);
        // }
        //
        // private bool tryApplyBranchHiddenState(EzAnalysisPersistentStore.SongsBranchDescriptor branch, IReadOnlyDictionary<string, List<BeatmapInfo>> localBeatmapsByMd5,
        //                                        IReadOnlyList<BeatmapInfo> branchBeatmaps, out LocalisableString message,
        //                                        out IReadOnlyList<BeatmapSetInfo> nonHideableBeatmapSets)
        // {
        //     HashSet<Guid> hiddenByOtherBranches = getHiddenBeatmapIdsFromOtherSources(localBeatmapsByMd5, excludedBranchDatabasePath: branch.DatabasePath);
        //     var preexistingHiddenBeatmapIds = new HashSet<Guid>();
        //     var nonHideableBeatmapSetIds = new HashSet<Guid>();
        //     var nonHideableBeatmapSetList = new List<BeatmapSetInfo>();
        //     int hiddenCount = 0;
        //     int skippedCount = 0;
        //
        //     foreach (BeatmapInfo beatmap in branchBeatmaps)
        //     {
        //         if (beatmap.Hidden)
        //         {
        //             if (!hiddenByOtherBranches.Contains(beatmap.ID))
        //                 preexistingHiddenBeatmapIds.Add(beatmap.ID);
        //
        //             continue;
        //         }
        //
        //         if (beatmapManager.Hide(beatmap))
        //             hiddenCount++;
        //         else
        //         {
        //             skippedCount++;
        //
        //             if (beatmap.BeatmapSet != null && nonHideableBeatmapSetIds.Add(beatmap.BeatmapSet.ID))
        //                 nonHideableBeatmapSetList.Add(beatmap.BeatmapSet);
        //         }
        //     }
        //
        //     nonHideableBeatmapSets = nonHideableBeatmapSetList;
        //
        //     if (!persistentStore.TrySetSongsBranchHideState(branch.DatabasePath, true, preexistingHiddenBeatmapIds))
        //     {
        //         nonHideableBeatmapSets = Array.Empty<BeatmapSetInfo>();
        //         message = SongsBranchStrings.HIDE_BRANCH_FAILED;
        //         return false;
        //     }
        //
        //     message = skippedCount > 0
        //         ? LocalisableString.Format(SongsBranchStrings.HIDDEN_BRANCH_WITH_SKIPS, branch.Metadata.DisplayName, hiddenCount, skippedCount)
        //         : LocalisableString.Format(SongsBranchStrings.HIDDEN_BRANCH, branch.Metadata.DisplayName, hiddenCount);
        //
        //     return true;
        // }
        //
        // private bool tryRestoreBranchHiddenState(EzAnalysisPersistentStore.SongsBranchDescriptor branch, IReadOnlyDictionary<string, List<BeatmapInfo>> localBeatmapsByMd5,
        //                                          IReadOnlyList<BeatmapInfo> branchBeatmaps, out LocalisableString message)
        // {
        //     HashSet<Guid> keepHiddenBeatmapIds = getHiddenBeatmapIdsFromOtherSources(localBeatmapsByMd5, excludedBranchDatabasePath: branch.DatabasePath);
        //
        //     foreach (Guid beatmapId in getPersistedPreexistingHiddenBeatmapIds())
        //         keepHiddenBeatmapIds.Add(beatmapId);
        //
        //     int restoredCount = 0;
        //
        //     foreach (BeatmapInfo beatmap in branchBeatmaps)
        //     {
        //         if (keepHiddenBeatmapIds.Contains(beatmap.ID) || !beatmap.Hidden)
        //             continue;
        //
        //         beatmapManager.Restore(beatmap);
        //         restoredCount++;
        //     }
        //
        //     if (!persistentStore.TrySetSongsBranchHideState(branch.DatabasePath, false,
        //             persistentStore.GetSongsBranchPreexistingHiddenBeatmapIds(branch.DatabasePath)))
        //     {
        //         message = SongsBranchStrings.RESTORE_BRANCH_HIDE_FAILED;
        //         return false;
        //     }
        //
        //     message = LocalisableString.Format(SongsBranchStrings.RESTORED_BRANCH_HIDDEN, branch.Metadata.DisplayName, restoredCount);
        //     return true;
        // }

        #endregion

        #region 收藏夹隐藏功能

        public bool TryToggleCollectionHidden(Guid collectionId,
                                              string collectionName,
                                              IEnumerable<string> beatmapMd5Hashes,
                                              out LocalisableString message,
                                              out IReadOnlyList<BeatmapSetInfo> nonHideableBeatmapSets,
                                              long lastModifiedUnixMilliseconds = 0)
        {
            nonHideableBeatmapSets = Array.Empty<BeatmapSetInfo>();

            if (collectionId == Guid.Empty)
            {
                message = SongsBranchStrings.INVALID_COLLECTION;
                return false;
            }

            List<BeatmapInfo> localBeatmaps = beatmapManager.GetAllUsableBeatmapSets().SelectMany(set => set.Beatmaps).Distinct().ToList();
            IReadOnlyDictionary<string, List<BeatmapInfo>> localBeatmapsByMd5 = createLocalBeatmapsByMd5Lookup(localBeatmaps);
            List<BeatmapInfo> collectionBeatmaps = getLocalBeatmapsForCollection(beatmapMd5Hashes, localBeatmapsByMd5);
            IReadOnlySet<Guid> hiddenCollectionIds = persistentStore.GetHiddenCollectionIds();
            bool hiddenApplied = hiddenCollectionIds.Contains(collectionId);

            if (hiddenApplied)
                return tryRestoreCollectionHiddenState(collectionId, collectionName, localBeatmapsByMd5, collectionBeatmaps, out message);

            return tryApplyCollectionHiddenState(collectionId, collectionName, beatmapMd5Hashes, localBeatmapsByMd5, collectionBeatmaps, out message, out nonHideableBeatmapSets,
                lastModifiedUnixMilliseconds);
        }

        private bool tryApplyCollectionHiddenState(Guid collectionId,
                                                   string collectionName,
                                                   IEnumerable<string> beatmapMd5Hashes,
                                                   IReadOnlyDictionary<string, List<BeatmapInfo>> localBeatmapsByMd5,
                                                   IReadOnlyList<BeatmapInfo> collectionBeatmaps,
                                                   out LocalisableString message,
                                                   out IReadOnlyList<BeatmapSetInfo> nonHideableBeatmapSets,
                                                   long lastModifiedUnixMilliseconds = 0)
        {
            HashSet<Guid> hiddenByOtherSources = getHiddenBeatmapIdsFromOtherSources(localBeatmapsByMd5, excludedCollectionId: collectionId);
            var preexistingHiddenBeatmapIds = new HashSet<Guid>();
            var nonHideableBeatmapSetIds = new HashSet<Guid>();
            var nonHideableBeatmapSetList = new List<BeatmapSetInfo>();
            int hiddenCount = 0;
            int skippedCount = 0;

            foreach (BeatmapInfo beatmap in collectionBeatmaps)
            {
                if (beatmap.Hidden)
                {
                    if (!hiddenByOtherSources.Contains(beatmap.ID))
                        preexistingHiddenBeatmapIds.Add(beatmap.ID);

                    continue;
                }

                if (beatmapManager.Hide(beatmap))
                    hiddenCount++;
                else
                {
                    skippedCount++;

                    if (beatmap.BeatmapSet != null && nonHideableBeatmapSetIds.Add(beatmap.BeatmapSet.ID))
                        nonHideableBeatmapSetList.Add(beatmap.BeatmapSet);
                }
            }

            nonHideableBeatmapSets = nonHideableBeatmapSetList;

            if (!persistentStore.TrySetCollectionHideState(collectionId, true, preexistingHiddenBeatmapIds, beatmapMd5Hashes, lastModifiedUnixMilliseconds))
            {
                nonHideableBeatmapSets = Array.Empty<BeatmapSetInfo>();
                message = SongsBranchStrings.HIDE_COLLECTION_FAILED;
                return false;
            }

            message = skippedCount > 0
                ? LocalisableString.Format(SongsBranchStrings.HIDDEN_COLLECTION_WITH_SKIPS, collectionName, hiddenCount, skippedCount)
                : LocalisableString.Format(SongsBranchStrings.HIDDEN_COLLECTION, collectionName, hiddenCount);

            return true;
        }

        private bool tryRestoreCollectionHiddenState(Guid collectionId,
                                                     string collectionName,
                                                     IReadOnlyDictionary<string, List<BeatmapInfo>> localBeatmapsByMd5,
                                                     IReadOnlyList<BeatmapInfo> collectionBeatmaps,
                                                     out LocalisableString message)
        {
            HashSet<Guid> keepHiddenBeatmapIds = getHiddenBeatmapIdsFromOtherSources(localBeatmapsByMd5, excludedCollectionId: collectionId);

            foreach (Guid beatmapId in getPersistedPreexistingHiddenBeatmapIds())
                keepHiddenBeatmapIds.Add(beatmapId);

            int restoredCount = 0;

            foreach (BeatmapInfo beatmap in collectionBeatmaps)
            {
                if (keepHiddenBeatmapIds.Contains(beatmap.ID) || !beatmap.Hidden)
                    continue;

                beatmapManager.Restore(beatmap);
                restoredCount++;
            }

            if (!persistentStore.TrySetCollectionHideState(collectionId, false, persistentStore.GetCollectionPreexistingHiddenBeatmapIds(collectionId), Array.Empty<string>()))
            {
                message = SongsBranchStrings.RESTORE_COLLECTION_HIDE_FAILED;
                return false;
            }

            message = LocalisableString.Format(SongsBranchStrings.RESTORED_COLLECTION_HIDDEN, collectionName, restoredCount);
            return true;
        }

        #endregion

        private static IReadOnlyDictionary<string, List<BeatmapInfo>> createLocalBeatmapsByMd5Lookup(IEnumerable<BeatmapInfo> localBeatmaps)
        {
            var beatmapsByMd5 = new Dictionary<string, List<BeatmapInfo>>(StringComparer.OrdinalIgnoreCase);

            foreach (BeatmapInfo beatmap in localBeatmaps)
            {
                if (string.IsNullOrWhiteSpace(beatmap.MD5Hash))
                    continue;

                if (!beatmapsByMd5.TryGetValue(beatmap.MD5Hash, out List<BeatmapInfo>? beatmaps))
                {
                    beatmaps = new List<BeatmapInfo>();
                    beatmapsByMd5.Add(beatmap.MD5Hash, beatmaps);
                }

                if (beatmaps.All(existingBeatmap => existingBeatmap.ID != beatmap.ID))
                    beatmaps.Add(beatmap);
            }

            return beatmapsByMd5;
        }

        private List<BeatmapInfo> getLocalBeatmapsForBranchCollection(string databasePath, IReadOnlyDictionary<string, List<BeatmapInfo>> localBeatmapsByMd5)
        {
            IReadOnlySet<string> beatmapMd5Hashes = persistentStore.GetSongsBranchCollectionBeatmapMd5Hashes(databasePath);
            return getLocalBeatmapsForCollection(beatmapMd5Hashes, localBeatmapsByMd5);
        }

        private List<BeatmapInfo> getLocalBeatmapsForCollection(IEnumerable<string> beatmapMd5Hashes, IReadOnlyDictionary<string, List<BeatmapInfo>> localBeatmapsByMd5)
        {
            var branchBeatmaps = new Dictionary<Guid, BeatmapInfo>();

            foreach (string beatmapMd5 in beatmapMd5Hashes)
            {
                if (!localBeatmapsByMd5.TryGetValue(beatmapMd5, out List<BeatmapInfo>? beatmaps))
                    continue;

                foreach (BeatmapInfo beatmap in beatmaps)
                    branchBeatmaps.TryAdd(beatmap.ID, beatmap);
            }

            return branchBeatmaps.Values.ToList();
        }

        private HashSet<Guid> getHiddenBeatmapIdsFromOtherSources(IReadOnlyDictionary<string, List<BeatmapInfo>> localBeatmapsByMd5,
                                                                  string? excludedBranchDatabasePath = null,
                                                                  Guid? excludedCollectionId = null)
        {
            var hiddenBeatmapIds = new HashSet<Guid>();

            foreach (var branch in persistentStore.GetAvailableSongsBranches())
            {
                if (!branch.Metadata.HiddenApplied || string.Equals(branch.DatabasePath, excludedBranchDatabasePath, StringComparison.OrdinalIgnoreCase))
                    continue;

                foreach (BeatmapInfo beatmap in getLocalBeatmapsForBranchCollection(branch.DatabasePath, localBeatmapsByMd5))
                    hiddenBeatmapIds.Add(beatmap.ID);
            }

            foreach (Guid collectionId in persistentStore.GetHiddenCollectionIds())
            {
                if (excludedCollectionId == collectionId)
                    continue;

                foreach (BeatmapInfo beatmap in getLocalBeatmapsForCollection(persistentStore.GetHiddenCollectionBeatmapMd5Hashes(collectionId), localBeatmapsByMd5))
                    hiddenBeatmapIds.Add(beatmap.ID);
            }

            return hiddenBeatmapIds;
        }

        private HashSet<Guid> getPersistedPreexistingHiddenBeatmapIds()
        {
            var hiddenBeatmapIds = new HashSet<Guid>();

            foreach (var branch in persistentStore.GetAvailableSongsBranches())
            {
                foreach (Guid beatmapId in persistentStore.GetSongsBranchPreexistingHiddenBeatmapIds(branch.DatabasePath))
                    hiddenBeatmapIds.Add(beatmapId);
            }

            foreach (Guid collectionId in persistentStore.GetHiddenCollectionIds())
            {
                foreach (Guid beatmapId in persistentStore.GetCollectionPreexistingHiddenBeatmapIds(collectionId))
                    hiddenBeatmapIds.Add(beatmapId);
            }

            return hiddenBeatmapIds;
        }

        private void activateSongsBranch(string databasePath, EzAnalysisPersistentStore.SongsBranchMetadata metadata)
        {
            string fullPath = Path.GetFullPath(databasePath);

            lock (activeSongsBranchStateLock)
            {
                activeSongsBranches.RemoveAll(branch => string.Equals(branch.DatabasePath, fullPath, StringComparison.OrdinalIgnoreCase));
                activeSongsBranches.Add(new ActiveSongsBranchState(fullPath, metadata.DisplayName, metadata.RulesetOnlineId, metadata.ModsFingerprint));

                updateActiveBranchBindablesLocked();
                activeSongsBranchVersion.Value++;
            }
        }

        private bool isActiveSongsBranch(string databasePath) => IsSongsBranchActive(databasePath);

        private bool removeActiveSongsBranch(string databasePath)
        {
            string fullPath = Path.GetFullPath(databasePath);

            lock (activeSongsBranchStateLock)
            {
                int removedCount = activeSongsBranches.RemoveAll(branch => string.Equals(branch.DatabasePath, fullPath, StringComparison.OrdinalIgnoreCase));

                if (removedCount <= 0)
                    return false;

                updateActiveBranchBindablesLocked();
                activeSongsBranchVersion.Value++;
                return true;
            }
        }

        private void updateActiveBranchBindablesLocked()
        {
            if (activeSongsBranches.Count == 0)
            {
                activeSongsBranchDisplayName.Value = null;
                return;
            }

            ActiveSongsBranchState lastActiveBranch = activeSongsBranches[^1];
            activeSongsBranchDisplayName.Value = activeSongsBranches.Count == 1
                ? lastActiveBranch.DisplayName
                : $"{lastActiveBranch.DisplayName} +{activeSongsBranches.Count - 1}";
        }

        private void deleteBranchesForSourceCollection(Guid sourceCollectionId, string keepDatabasePath)
        {
            if (sourceCollectionId == Guid.Empty)
                return;

            foreach (var existingBranch in persistentStore.GetAvailableSongsBranches())
            {
                if (existingBranch.Metadata.SourceCollectionId != sourceCollectionId
                    || string.Equals(existingBranch.DatabasePath, keepDatabasePath, StringComparison.OrdinalIgnoreCase))
                    continue;

                bool wasActive = removeActiveSongsBranch(existingBranch.DatabasePath);

                if (persistentStore.DeleteSongsBranch(existingBranch.DatabasePath))
                    continue;

                if (wasActive)
                    activateSongsBranch(existingBranch.DatabasePath, existingBranch.Metadata);
            }
        }

        private Dictionary<Guid, BeatmapInfo> buildLocalBeatmapLookup()
        {
            return beatmapManager.GetAllUsableBeatmapSets()
                                 .SelectMany(set => set.Beatmaps)
                                 .GroupBy(beatmap => beatmap.ID)
                                 .ToDictionary(group => group.Key, group => group.First());
        }

        private bool tryGetOfficialPerformancePointsVersion(RulesetInfo rulesetInfo, out int version)
        {
            version = 0;

            var workingBeatmap = tryGetDifficultyCalculatorWorkingBeatmap();
            return workingBeatmap != null && EzPerformancePointsSupport.TryGetPerformancePointsVersion(rulesetInfo, workingBeatmap, out version);
        }

        private IWorkingBeatmap? tryGetDifficultyCalculatorWorkingBeatmap()
        {
            var beatmapInfo = beatmapManager.GetAllUsableBeatmapSets()
                                            .SelectMany(set => set.Beatmaps)
                                            .FirstOrDefault();

            return beatmapInfo != null ? beatmapManager.GetWorkingBeatmap(beatmapInfo) : null;
        }

        private static IReadOnlyList<Mod> restoreModsFromJson(RulesetInfo rulesetInfo, string modsJson)
        {
            if (string.IsNullOrWhiteSpace(modsJson))
                return Array.Empty<Mod>();

            try
            {
                var apiMods = JsonConvert.DeserializeObject<IEnumerable<APIMod>>(modsJson)?.ToArray();

                if (apiMods == null || apiMods.Length == 0)
                    return Array.Empty<Mod>();

                return apiMods.ToMods(rulesetInfo.CreateInstance());
            }
            catch
            {
                return Array.Empty<Mod>();
            }
        }

        private static string createModsDisplay(IReadOnlyList<Mod>? mods)
        {
            var relevantMods = getSunnySRRelevantMods(mods).ToList();
            return relevantMods.Count == 0 ? "NoMod" : string.Join('+', relevantMods.Select(m => m.Acronym));
        }

        private static string createModsJson(IReadOnlyList<Mod>? mods)
        {
            var apiMods = (mods ?? Array.Empty<Mod>()).Select(mod => new APIMod(mod)).ToArray();
            return JsonConvert.SerializeObject(apiMods);
        }

        private static string createModsProfileFingerprint(IEnumerable<Mod>? mods)
        {
            var relevantMods = getSunnySRRelevantMods(mods).ToList();

            if (relevantMods.Count == 0)
                return string.Empty;

            var builder = new StringBuilder();

            foreach (var mod in relevantMods.OrderBy(m => m.GetType().FullName, StringComparer.Ordinal))
            {
                builder.Append(mod.GetType().FullName);

                foreach (var setting in mod.SettingsBindables)
                {
                    builder.Append('|');
                    builder.Append(JsonSerializer.Serialize(setting.GetUnderlyingSettingValue()));
                }

                builder.Append(';');
            }

            return builder.ToString();
        }

        private static IEnumerable<Mod> getSunnySRRelevantMods(IEnumerable<Mod>? mods)
        {
            if (mods == null)
                yield break;

            foreach (var mod in mods)
            {
                if (modAffectsSunnySR(mod))
                    yield return mod;
            }
        }

        private static bool modAffectsSunnySR(Mod mod) => mod is IApplicableToRate
                                                                 or IApplicableToBeatmapConverter
                                                                 or IApplicableAfterBeatmapConversion
                                                                 or IApplicableToDifficulty
                                                                 or IApplicableToBeatmapProcessor
                                                                 or IApplicableToHitObject
                                                                 or IApplicableToBeatmap;

        private static class SongsBranchStrings
        {
            internal static readonly EzLocalizationManager.EzLocalisableString SQLITE_DISABLED =
                new EzLocalizationManager.EzLocalisableString("Ez analysis sqlite 未启用。", "Ez analysis sqlite is disabled.");

            internal static readonly EzLocalizationManager.EzLocalisableString MANIA_ONLY =
                new EzLocalizationManager.EzLocalisableString("当前仅支持在 mania 下生成分支曲库。", "Generating branch libraries is currently only supported under mania.");

            internal static readonly EzLocalizationManager.EzLocalisableString EMPTY_FILTER_RESULT =
                new EzLocalizationManager.EzLocalisableString("当前筛选结果为空，未生成分支库。", "The current filtered result is empty. No branch sqlite was generated.");

            internal static readonly EzLocalizationManager.EzLocalisableString NO_WRITABLE_RESULTS =
                new EzLocalizationManager.EzLocalisableString("当前收藏夹里没有可写入分支曲库的 mania 谱面。", "The selected collection does not contain any mania beatmaps that can be written into the branch library.");

            internal static readonly EzLocalizationManager.EzLocalisableString GENERATED_AND_ACTIVATED =
                new EzLocalizationManager.EzLocalisableString("分支曲库已生成并启用。", "The branch library has been generated and activated.");

            internal static readonly EzLocalizationManager.EzLocalisableString GENERATED_ONLY = new EzLocalizationManager.EzLocalisableString("分支曲库已生成。", "The branch library has been generated.");
            internal static readonly EzLocalizationManager.EzLocalisableString INVALID_BRANCH = new EzLocalizationManager.EzLocalisableString("所选分支曲库无效。", "The selected branch library is invalid.");
            internal static readonly EzLocalizationManager.EzLocalisableString INVALID_COLLECTION = new EzLocalizationManager.EzLocalisableString("所选收藏夹无效。", "The selected collection is invalid.");

            internal static readonly EzLocalizationManager.EzLocalisableString ALREADY_ACTIVE_BRANCH =
                new EzLocalizationManager.EzLocalisableString("分支曲库已在启用列表中：{0}", "Branch library is already active: {0}");

            internal static readonly EzLocalizationManager.EzLocalisableString ACTIVATED_BRANCH = new EzLocalizationManager.EzLocalisableString("已启用分支曲库：{0}", "Activated branch library: {0}");
            internal static readonly EzLocalizationManager.EzLocalisableString DEACTIVATED_BRANCH = new EzLocalizationManager.EzLocalisableString("已停用分支曲库：{0}", "Deactivated branch library: {0}");
            internal static readonly EzLocalizationManager.EzLocalisableString DELETED_BRANCH = new EzLocalizationManager.EzLocalisableString("已删除分支曲库：{0}", "Deleted branch library: {0}");

            internal static readonly EzLocalizationManager.EzLocalisableString DELETE_BRANCH_FAILED =
                new EzLocalizationManager.EzLocalisableString("删除分支曲库失败。", "Failed to delete the branch library.");

            internal static readonly EzLocalizationManager.EzLocalisableString BRANCH_HIDE_NO_LOCAL_BEATMAPS =
                new EzLocalizationManager.EzLocalisableString("分支曲库“{0}”当前没有可处理的本地谱面。", "Branch library \"{0}\" currently has no local beatmaps to process.");

            // 分支库隐藏
            // internal static readonly EzLocalizationManager.EzLocalisableString HIDDEN_BRANCH = new EzLocalizationManager.EzLocalisableString("已对分支曲库“{0}”应用隐藏，隐藏 {1:#,0} 张。", "Applied hide for
            // branch library \"{0}\". Hid {1:#,0} beatmaps.");
            // internal static readonly EzLocalizationManager.EzLocalisableString HIDDEN_BRANCH_WITH_SKIPS = new EzLocalizationManager.EzLocalisableString("已对分支曲库“{0}”应用隐藏，隐藏 {1:#,0} 张，跳过 {2:#,0} 张。",
            // "Applied hide for branch library \"{0}\". Hid {1:#,0} beatmaps and skipped {2:#,0}.");
            // internal static readonly EzLocalizationManager.EzLocalisableString HIDE_BRANCH_FAILED = new EzLocalizationManager.EzLocalisableString("应用分支曲库隐藏失败。", "Failed to apply branch library
            // hide.");
            // internal static readonly EzLocalizationManager.EzLocalisableString RESTORED_BRANCH_HIDDEN = new EzLocalizationManager.EzLocalisableString("已取消分支曲库“{0}”的隐藏，恢复 {1:#,0} 张。", "Removed
            // branch library hide for \"{0}\". Restored {1:#,0} beatmaps.");
            // internal static readonly EzLocalizationManager.EzLocalisableString RESTORE_BRANCH_HIDE_FAILED = new EzLocalizationManager.EzLocalisableString("取消分支曲库隐藏失败。", "Failed to remove branch
            // library hide.");

            // 收藏夹隐藏
            internal static readonly EzLocalizationManager.EzLocalisableString HIDDEN_COLLECTION =
                new EzLocalizationManager.EzLocalisableString("已对收藏夹“{0}”应用隐藏，隐藏 {1:#,0} 张。", "Applied hide for collection \"{0}\". Hid {1:#,0} beatmaps.");

            internal static readonly EzLocalizationManager.EzLocalisableString HIDDEN_COLLECTION_WITH_SKIPS =
                new EzLocalizationManager.EzLocalisableString("已对收藏夹“{0}”应用隐藏，隐藏 {1:#,0} 张，跳过 {2:#,0} 张。", "Applied hide for collection \"{0}\". Hid {1:#,0} beatmaps and skipped {2:#,0}.");

            internal static readonly EzLocalizationManager.EzLocalisableString HIDE_COLLECTION_FAILED = new EzLocalizationManager.EzLocalisableString("应用收藏夹隐藏失败。", "Failed to apply collection hide.");

            internal static readonly EzLocalizationManager.EzLocalisableString RESTORED_COLLECTION_HIDDEN =
                new EzLocalizationManager.EzLocalisableString("已取消收藏夹“{0}”的隐藏，恢复 {1:#,0} 张。", "Removed collection hide for \"{0}\". Restored {1:#,0} beatmaps.");

            internal static readonly EzLocalizationManager.EzLocalisableString RESTORE_COLLECTION_HIDE_FAILED =
                new EzLocalizationManager.EzLocalisableString("取消收藏夹隐藏失败。", "Failed to remove collection hide.");
        }
    }
}
