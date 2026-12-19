// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using osu.Framework.Logging;
using osu.Game.Database;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Scoring;
using JsonConvert = Newtonsoft.Json.JsonConvert;

// 本目录命名空间叫 Storage，会遮蔽 osu.Framework.Platform.Storage 类型名，故用别名。
using FrameworkStorage = osu.Framework.Platform.Storage;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    /// <summary>
    /// 独立 Course 的磁盘存储：卡组定义存于 <c>EzCourses/Definitions/&lt;course-guid&gt;.json</c>，
    /// 通关成绩委托至独立 SQLite（<c>EzCourses/courses.sqlite</c>），首次建库时幂等迁移旧版
    /// <c>EzCourses/Results/*.json</c> 历史成绩。
    /// </summary>
    /// <remarks>
    /// 卡组定义沿用 <see cref="Presets.EzSettingsPresetStore"/>（CreateFileSafely 原子写入 +
    /// 损坏文件跳过记日志）；成绩存储不触碰主 <c>client.realm</c> Schema。
    /// </remarks>
    public class CourseStore : IDisposable
    {
        /// <summary>根目录名，位于游戏数据目录（存放 <c>Ez2game.ini</c> 的同级）。</summary>
        public const string ROOT_DIRECTORY = "EzCourses";

        public const string DEFINITIONS_DIRECTORY = "Definitions";
        public const string RESULTS_DIRECTORY = "Results";

        private const string extension = ".json";

        private readonly FrameworkStorage definitionsStorage;
        private readonly FrameworkStorage resultsStorage;
        private readonly CourseDatabase? ownedDatabase;
        private readonly CourseSqliteStore sqliteStore;
        private readonly CourseScoreIndex? scoreIndex;
        private readonly DanCourseRelationStore relationStore;
        private readonly RealmAccess? realm;

        public CourseStore(FrameworkStorage storage)
            : this(storage, new CourseDatabase(storage), null, new DanCourseRelationStore(new EzLocalProfileDatabase(storage)), null, ownsDatabase: true)
        {
        }

        public CourseStore(FrameworkStorage storage, CourseDatabase database, CourseScoreIndex? scoreIndex = null)
            : this(storage, database, scoreIndex, new DanCourseRelationStore(new EzLocalProfileDatabase(storage)), null, ownsDatabase: false)
        {
        }

        public CourseStore(FrameworkStorage storage, CourseDatabase database, CourseScoreIndex? scoreIndex, DanCourseRelationStore relationStore, RealmAccess? realm = null)
            : this(storage, database, scoreIndex, relationStore, realm, ownsDatabase: false)
        {
        }

        private CourseStore(FrameworkStorage storage, CourseDatabase database, CourseScoreIndex? scoreIndex, DanCourseRelationStore relationStore, RealmAccess? realm, bool ownsDatabase)
        {
            ArgumentNullException.ThrowIfNull(storage);
            ArgumentNullException.ThrowIfNull(database);
            ArgumentNullException.ThrowIfNull(relationStore);

            var root = storage.GetStorageForDirectory(ROOT_DIRECTORY);
            definitionsStorage = root.GetStorageForDirectory(DEFINITIONS_DIRECTORY);
            resultsStorage = root.GetStorageForDirectory(RESULTS_DIRECTORY);
            ownedDatabase = ownsDatabase ? database : null;
            sqliteStore = new CourseSqliteStore(database);
            this.scoreIndex = scoreIndex;
            this.relationStore = relationStore;
            this.realm = realm;
        }

        public void Dispose()
        {
            ownedDatabase?.Dispose();
        }

        /// <summary>底层 SQLite 成绩仓储（供两阶段事务与双 Hash 查询使用）。</summary>
        public CourseSqliteStore SqliteStore => sqliteStore;

        #region 卡组定义

        public void SaveDefinition(CourseDefinition definition)
        {
            writeJson(definitionsStorage, fileNameFor(definition.CourseId), definition);
        }

        /// <summary>读取单张卡组定义；文件缺失或损坏返回 <see langword="null"/>。</summary>
        public CourseDefinition? LoadDefinition(Guid courseId)
        {
            foreach (var definition in loadAll(definitionsStorage, CourseJson.Parse<CourseDefinition>))
            {
                if (definition.CourseId == courseId)
                    return definition;
            }

            return null;
        }

        public List<CourseDefinition> LoadAllDefinitions() => loadAll(definitionsStorage, CourseJson.Parse<CourseDefinition>);

        /// <summary>
        /// 删除指定段位定义文件，并在 SQLite 单事务内清理该段位的全部历史连打记录（含残留旧版结果 JSON），
        /// 同时刷新内存 <see cref="CourseScoreIndex"/>；绝不触碰主 Realm 单曲成绩与回放文件。
        /// </summary>
        public void DeleteCourse(Guid courseId)
        {
            sqliteStore.MigrateLegacyResultsIfNeeded(resultsStorage);

            deleteDefinitionFiles(courseId);

            var deletedRunIds = sqliteStore.DeleteRunsByCourse(courseId);
            var deletedRelationRunIds = relationStore.DeleteCourse(courseId);
            deleteLegacyResultFilesByCourse(courseId);

            if (deletedRunIds.Count > 0 || deletedRelationRunIds.Count > 0)
                scoreIndex?.RemoveRuns(deletedRunIds.Concat(deletedRelationRunIds).Distinct());
        }

        #endregion

        #region 通关成绩

        public void SaveRunResult(CourseRunResult run)
        {
            ArgumentNullException.ThrowIfNull(run);

            scoreIndex?.SetCourseName(run.CourseId, run.CourseName);
            relationStore.SaveRun(createRunRelation(run), resolveScoreIdentity);

            scoreIndex?.Reload(score => resolveScoreIdentity(score.ScoreId!.Value) is { } identity
                                       && string.Equals(identity.ScoreHash, score.ScoreHash, StringComparison.Ordinal)
                                       && identity.DanMode
                                       && string.Equals(identity.BeatmapMd5, score.BeatmapMd5, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 删除单条段位历史成绩（含残留旧版结果 JSON）并同步刷新 <see cref="CourseScoreIndex"/>；
        /// 绝不触碰主 Realm 单曲成绩与回放文件。
        /// </summary>
        public void DeleteRun(Guid runId)
        {
            sqliteStore.MigrateLegacyResultsIfNeeded(resultsStorage);
            sqliteStore.DeleteRun(runId);
            relationStore.DeleteRun(runId);
            deleteLegacyResultFileByRun(runId);
            scoreIndex?.RemoveRun(runId);
        }

        /// <summary>
        /// 读取某卡组的全部历史成绩（按时间倒序）。
        /// </summary>
        /// <param name="courseId">卡组标识。</param>
        /// <param name="currentContentHash">
        /// 当前卡组的 <see cref="CourseDefinition.ContentHash"/>；提供时给每条成绩标记
        /// <see cref="CourseRunResult.IsOutdatedVersion"/>（通关时版本 ≠ 当前版本）。
        /// </param>
        public List<CourseRunResult> LoadRunResults(Guid courseId, string? currentContentHash = null)
        {
            var verifiedRuns = new List<CourseRunResult>();

            foreach (var relation in relationStore.LoadRuns(courseId))
            {
                if (!isDisplayableTerminalRun(relation) || relation.Tracks.Count == 0)
                    continue;

                bool relationInvalid = relation.Status == DanCourseRunStatus.Invalid;
                if (relation.Status == DanCourseRunStatus.Cleared
                    && relation.Tracks.Any(track => track.Status != DanCourseTrackStatus.Passed))
                    continue;

                var definition = LoadDefinition(relation.CourseId) ?? new CourseDefinition
                {
                    CourseId = relation.CourseId,
                    Name = relation.CourseId.ToString("D"),
                    ContentHash = relation.CourseContentHash,
                };

                var tracks = new List<CourseTrackResult>();
                var unavailableTracks = new List<CourseTrackResult>();
                string? evidenceJson = null;
                string? verifiedModsJson = null;
                bool evidenceMatchesAcrossTracks = true;

                foreach (var track in relation.Tracks.OrderBy(t => t.Order))
                {
                    if (relationInvalid || track.Status == DanCourseTrackStatus.Invalid)
                    {
                        unavailableTracks.Add(createUnavailableTrack(track, definition, relation,
                            firstNonEmpty(track.InvalidReason, relation.InvalidReason, "run_invalid")));
                        continue;
                    }

                    // Failed and pending tracks are run state, not score projections.
                    if (track.Status != DanCourseTrackStatus.Passed)
                        continue;

                    ScoreInfo? score = resolveVerifiedScore(relation, track, allowInProgress: false);
                    if (score == null)
                    {
                        unavailableTracks.Add(createUnavailableTrack(track, definition, relation, "score_unavailable"));
                        continue;
                    }

                    tracks.Add(projectTrack(track, score));
                    verifiedModsJson ??= score.ModsJson;
                    evidenceJson ??= track.EvidenceJson;
                    evidenceMatchesAcrossTracks &= string.Equals(evidenceJson, track.EvidenceJson, StringComparison.Ordinal);
                }

                GameplayEnvironment? environment = null;
                string modsJson = verifiedModsJson ?? string.Empty;
                if (evidenceMatchesAcrossTracks && evidenceJson != null && tryReadEnvironment(evidenceJson, out string? evidenceMods))
                {
                    environment = environmentFromEvidence(evidenceJson);
                    if (!string.IsNullOrWhiteSpace(evidenceMods))
                        modsJson = evidenceMods;
                }

                var projectedRun = CourseResultAggregator.Aggregate(
                    definition,
                    tracks,
                    DateTimeOffset.FromUnixTimeMilliseconds(relation.CompletedAtMs.GetValueOrDefault()),
                    relation.RunId);
                projectedRun.TrackResults = tracks.Concat(unavailableTracks).OrderBy(t => t.Order).ToList();
                projectedRun.Status = toCourseRunStatus(relation.Status);
                projectedRun.ContentHash = relation.CourseContentHash;
                projectedRun.DanHash = relation.Tracks[0].RunFingerprint;
                projectedRun.EnvironmentSnapshotJson = environment == null ? string.Empty : JsonConvert.SerializeObject(environment);
                projectedRun.ModsJson = modsJson;
                projectedRun.RelationInvalid = relationInvalid;
                projectedRun.InvalidReason = relationInvalid
                    ? firstNonEmpty(relation.InvalidReason, unavailableTracks.FirstOrDefault()?.InvalidReason ?? string.Empty, "run_invalid")
                    : string.Empty;
                projectedRun.IsOutdatedVersion = !string.IsNullOrEmpty(currentContentHash)
                                                 && !string.Equals(currentContentHash, relation.CourseContentHash, StringComparison.Ordinal);
                verifiedRuns.Add(projectedRun);
            }

            return verifiedRuns.OrderByDescending(r => r.Date).ToList();
        }

        /// <summary>Loads a detached Realm score only while its Course relation still matches the stored identity.</summary>
        public ScoreInfo? LoadVerifiedScore(CourseRunResult run, CourseTrackResult track)
        {
            ArgumentNullException.ThrowIfNull(run);
            ArgumentNullException.ThrowIfNull(track);

            if (run.RelationInvalid || track.State != CourseTrackState.Passed || !track.ScoreId.HasValue)
                return null;

            var relation = relationStore.LoadRuns(run.CourseId)
                                        .FirstOrDefault(r => r.RunId == run.RunId);
            if (relation == null || relation.CourseContentHash != run.ContentHash || !isDisplayableTerminalRun(relation))
                return null;

            var storedTrack = relation.Tracks.FirstOrDefault(t => t.Order == track.Order);
            if (storedTrack == null || storedTrack.ScoreId != track.ScoreId || storedTrack.ScoreHash != track.ScoreHash
                || !string.Equals(storedTrack.BeatmapMd5, track.BeatmapMd5, StringComparison.OrdinalIgnoreCase))
                return null;

            return resolveVerifiedScore(relation, storedTrack, allowInProgress: false);
        }

        /// <summary>Loads a current in-progress or terminal track for the single-track results screen.</summary>
        public ScoreInfo? LoadVerifiedScore(Guid courseId, string contentHash, CourseTrackResult track, bool allowInProgress)
        {
            ArgumentNullException.ThrowIfNull(track);

            if (track.State != CourseTrackState.Passed || !track.ScoreId.HasValue)
                return null;

            foreach (var relation in relationStore.LoadRuns(courseId))
            {
                bool recoverableInvalid = isRecoverableInvalidRun(relation, allowInProgress);
                if (relation.CourseContentHash != contentHash || !isDisplayableRun(relation, allowInProgress) && !recoverableInvalid)
                    continue;

                var storedTrack = relation.Tracks.FirstOrDefault(t => t.Order == track.Order);
                if (storedTrack == null || storedTrack.ScoreId != track.ScoreId || storedTrack.ScoreHash != track.ScoreHash
                    || !string.Equals(storedTrack.BeatmapMd5, track.BeatmapMd5, StringComparison.OrdinalIgnoreCase))
                    continue;

                return resolveVerifiedScore(relation, storedTrack, allowInProgress, recoverableInvalid);
            }

            return null;
        }

        /// <summary>Returns persisted relation invalidation diagnostics for a course track.</summary>
        public (bool IsInvalid, string InvalidReason) LoadTrackRelationDiagnostic(Guid courseId, Guid runId, string contentHash, CourseTrackResult track)
        {
            ArgumentNullException.ThrowIfNull(track);

            var relation = relationStore.LoadRuns(courseId).FirstOrDefault(candidate => candidate.RunId == runId);
            if (relation == null || !string.Equals(relation.CourseContentHash, contentHash, StringComparison.Ordinal))
                return (true, "run_relation_unavailable");

            var storedTrack = relation.Tracks.FirstOrDefault(candidate => candidate.Order == track.Order);
            if (relation.Status == DanCourseRunStatus.Invalid || storedTrack?.Status == DanCourseTrackStatus.Invalid)
                return (true, firstNonEmpty(storedTrack?.InvalidReason ?? string.Empty, relation.InvalidReason, "track_invalid"));

            return (false, string.Empty);
        }

        public (bool IsInvalid, string InvalidReason) LoadRunRelationDiagnostic(Guid courseId, Guid runId, string contentHash)
        {
            var relation = relationStore.LoadRuns(courseId).FirstOrDefault(candidate => candidate.RunId == runId);
            if (relation == null || !string.Equals(relation.CourseContentHash, contentHash, StringComparison.Ordinal))
                return (true, "run_relation_unavailable");

            DanCourseTrackRelation? invalidTrack = relation.Tracks.FirstOrDefault(track => track.Status == DanCourseTrackStatus.Invalid);
            return relation.Status == DanCourseRunStatus.Invalid || invalidTrack != null
                ? (true, firstNonEmpty(invalidTrack?.InvalidReason ?? string.Empty, relation.InvalidReason, "run_invalid"))
                : (false, string.Empty);
        }

        /// <summary>Loads the stored environment for a verified Course track, or null when the evidence is missing or invalid.</summary>
        public GameplayEnvironment? LoadVerifiedTrackEnvironment(Guid courseId, string contentHash, CourseTrackResult track, bool allowInProgress)
            => LoadVerifiedTrackEnvironment(courseId, contentHash, track, allowInProgress, out _, out _);

        /// <summary>Loads the stored environment and starting health for a verified Course track.</summary>
        public GameplayEnvironment? LoadVerifiedTrackEnvironment(
            Guid courseId,
            string contentHash,
            CourseTrackResult track,
            bool allowInProgress,
            out double startHealth)
            => LoadVerifiedTrackEnvironment(courseId, contentHash, track, allowInProgress, out startHealth, out _);

        /// <summary>Loads stored environment and health endpoints for a verified Course track.</summary>
        public GameplayEnvironment? LoadVerifiedTrackEnvironment(
            Guid courseId,
            string contentHash,
            CourseTrackResult track,
            bool allowInProgress,
            out double startHealth,
            out double endHealth)
        {
            ArgumentNullException.ThrowIfNull(track);
            startHealth = 0;
            endHealth = 0;

            if (track.State != CourseTrackState.Passed || !track.ScoreId.HasValue)
                return null;

            foreach (var relation in relationStore.LoadRuns(courseId))
            {
                bool recoverableInvalid = isRecoverableInvalidRun(relation, allowInProgress);
                if (relation.CourseContentHash != contentHash || !isDisplayableRun(relation, allowInProgress) && !recoverableInvalid)
                    continue;

                var storedTrack = relation.Tracks.FirstOrDefault(t => t.Order == track.Order);
                if (storedTrack == null || storedTrack.ScoreId != track.ScoreId || storedTrack.ScoreHash != track.ScoreHash
                    || !string.Equals(storedTrack.BeatmapMd5, track.BeatmapMd5, StringComparison.OrdinalIgnoreCase)
                    || resolveVerifiedScore(relation, storedTrack, allowInProgress, recoverableInvalid) == null)
                    continue;

                if (!double.IsFinite(storedTrack.StartHealth) || storedTrack.StartHealth is < 0 or > 1
                    || !double.IsFinite(storedTrack.EndHealth) || storedTrack.EndHealth is < 0 or > 1)
                    return null;

                startHealth = storedTrack.StartHealth;
                endHealth = storedTrack.EndHealth;
                return tryReadEnvironment(storedTrack.EvidenceJson, out _)
                    ? environmentFromEvidence(storedTrack.EvidenceJson)
                    : null;
            }

            return null;
        }

        /// <summary>Restores the full frozen environment from the relation evidence, or null when it is incomplete.</summary>
        public GameplayEnvironment? LoadVerifiedRunEnvironment(Guid courseId, Guid runId, string contentHash)
        {
            var relation = relationStore.LoadRuns(courseId).FirstOrDefault(r => r.RunId == runId);
            if (relation == null || relation.CourseContentHash != contentHash || !isDisplayableRun(relation, allowInProgress: true))
                return null;

            var evidence = relation.Tracks.FirstOrDefault(t => t.Status == DanCourseTrackStatus.Passed)?.EvidenceJson;
            return evidence != null && tryReadEnvironment(evidence, out _) ? environmentFromEvidence(evidence) : null;
        }

        #endregion

        private DanCourseRunRelation createRunRelation(CourseRunResult run)
        {
            long runDateMs = run.Date.ToUnixTimeMilliseconds();
            long startedAtMs = run.TrackResults.Count == 0
                ? runDateMs
                : run.TrackResults.Min(t => t.Date).ToUnixTimeMilliseconds();
            long? completedAtMs = run.Status == CourseRunStatus.InProgress ? null : runDateMs;
            string evidence = JsonSerializer.Serialize(new { run.EnvironmentSnapshotJson, run.ModsJson });

            return new DanCourseRunRelation
            {
                RunId = run.RunId,
                CourseId = run.CourseId,
                CourseContentHash = run.ContentHash,
                DefinitionVersion = 0,
                Status = toRelationStatus(run.Status),
                StartedAtMs = startedAtMs,
                CompletedAtMs = completedAtMs,
                Tracks = run.TrackResults.Select(track => new DanCourseTrackRelation
                {
                    RunId = run.RunId,
                    Order = track.Order,
                    BeatmapMd5 = track.BeatmapMd5,
                    ScoreId = track.ScoreId,
                    ScoreHash = track.ScoreHash,
                    StartHealth = track.StartHealth,
                    EndHealth = track.EndHealth,
                    Status = toRelationStatus(track.State),
                    EvidenceJson = evidence,
                }).ToArray(),
            };
        }

        private DanCourseScoreIdentity? resolveScoreIdentity(Guid scoreId)
        {
            if (realm == null)
                return null;

            return realm.Run(r =>
            {
                r.Refresh();
                ScoreInfo? score = r.Find<ScoreInfo>(scoreId);
                if (score == null)
                    return null;

                return new DanCourseScoreIdentity
                {
                    ScoreHash = score.Hash,
                    BeatmapMd5 = score.BeatmapInfo?.MD5Hash ?? string.Empty,
                    DanMode = score.DanMode,
                };
            });
        }

        private ScoreInfo? resolveVerifiedScore(
            DanCourseRunRelation run,
            DanCourseTrackRelation track,
            bool allowInProgress,
            bool allowRecoverableInvalid = false)
        {
            bool recoverableInvalid = allowRecoverableInvalid && isRecoverableInvalidRun(run, allowInProgress)
                                     && track.Status == DanCourseTrackStatus.Invalid
                                     && track.InvalidReason == "score_not_found";

            if (realm == null || track.Status != DanCourseTrackStatus.Passed && !recoverableInvalid
                || track.RunId != run.RunId || track.CourseId != run.CourseId
                || track.RunStatus != run.Status || string.IsNullOrWhiteSpace(track.RunFingerprint)
                || !isDisplayableRun(run, allowInProgress) && !recoverableInvalid || !track.ScoreId.HasValue
                || string.IsNullOrWhiteSpace(track.ScoreHash) || string.IsNullOrWhiteSpace(track.BeatmapMd5))
                return null;

            return realm.Run(r =>
            {
                r.Refresh();
                var score = r.Find<ScoreInfo>(track.ScoreId.Value);
                if (score == null || score.DeletePending || !score.DanMode
                    || score.Ruleset == null || score.Ruleset.OnlineID < 0
                    || !string.Equals(score.Hash, track.ScoreHash, StringComparison.Ordinal)
                    || score.BeatmapInfo is not { } beatmap
                    || beatmap.Ruleset.OnlineID != score.Ruleset.OnlineID
                    || !string.Equals(beatmap.MD5Hash, track.BeatmapMd5, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(score.BeatmapHash, beatmap.Hash, StringComparison.Ordinal)
                    || !double.IsFinite(track.StartHealth) || track.StartHealth is < 0 or > 1
                    || !double.IsFinite(track.EndHealth) || track.EndHealth is < 0 or > 1)
                    return null;

                return score.DeepClone();
            });
        }

        private static CourseTrackResult projectTrack(DanCourseTrackRelation track, ScoreInfo score)
        {
            var beatmap = score.BeatmapInfo!;
            return new CourseTrackResult
            {
                Order = track.Order,
                BeatmapMd5 = track.BeatmapMd5,
                ScoreId = score.ID,
                ScoreHash = score.Hash,
                DanHash = track.RunFingerprint,
                State = CourseTrackState.Passed,
                Snapshot = new CourseBeatmapSnapshot
                {
                    RulesetShortName = beatmap.Ruleset.ShortName,
                    Artist = beatmap.Metadata.Artist,
                    Title = beatmap.Metadata.Title,
                    Author = beatmap.Metadata.Author.Username,
                    DifficultyName = beatmap.DifficultyName,
                    StarRating = beatmap.StarRating,
                    Length = beatmap.Length,
                    Bpm = beatmap.BPM,
                },
                TotalScore = score.TotalScore,
                Accuracy = score.Accuracy,
                Rank = score.Rank,
                MaxCombo = score.MaxCombo,
                Date = score.Date,
                StartHealth = track.StartHealth,
                EndHealth = track.EndHealth,
                Statistics = new Dictionary<osu.Game.Rulesets.Scoring.HitResult, int>(score.Statistics),
                MaximumStatistics = new Dictionary<osu.Game.Rulesets.Scoring.HitResult, int>(score.MaximumStatistics),
                ModsJson = score.ModsJson,
            };
        }

        private static CourseTrackResult createUnavailableTrack(
            DanCourseTrackRelation track,
            CourseDefinition definition,
            DanCourseRunRelation run,
            string invalidReason)
        {
            CourseBeatmapSnapshot snapshot = run.CourseContentHash == definition.ContentHash
                                            && track.Order > 0
                                            && track.Order <= definition.Tracks.Count
                ? definition.Tracks[track.Order - 1].Snapshot
                : new CourseBeatmapSnapshot();

            return new CourseTrackResult
            {
                Order = track.Order,
                BeatmapMd5 = track.BeatmapMd5,
                ScoreId = track.ScoreId,
                ScoreHash = track.ScoreHash,
                DanHash = track.RunFingerprint,
                State = CourseTrackState.ImportFailed,
                InvalidReason = invalidReason,
                Snapshot = snapshot,
                Date = run.CompletedAtMs.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(run.CompletedAtMs.Value) : DateTimeOffset.MinValue,
                StartHealth = track.StartHealth,
                EndHealth = track.EndHealth,
            };
        }

        private static bool isDisplayableTerminalRun(DanCourseRunRelation run)
            => run.CompletedAtMs.HasValue
               && run.Tracks.Count > 0
               && (run.Status == DanCourseRunStatus.Invalid
                   || run.InvalidReason.Length == 0
                   && run.Status is DanCourseRunStatus.Cleared or DanCourseRunStatus.Failed or DanCourseRunStatus.Aborted);

        private static bool isDisplayableRun(DanCourseRunRelation run, bool allowInProgress)
            => run.InvalidReason.Length == 0
               && run.DefinitionVersion == 0
               && (run.Status switch
               {
                   DanCourseRunStatus.Cleared or DanCourseRunStatus.Failed or DanCourseRunStatus.Aborted => run.CompletedAtMs.HasValue,
                   DanCourseRunStatus.InProgress => allowInProgress && !run.CompletedAtMs.HasValue,
                   _ => false,
               });

        private static bool isRecoverableInvalidRun(DanCourseRunRelation run, bool allowInProgress)
            => allowInProgress
               && run.Status == DanCourseRunStatus.Invalid
               && !run.CompletedAtMs.HasValue
               && run.InvalidReason == "score_not_found";

        private static CourseRunStatus toCourseRunStatus(DanCourseRunStatus status) => status switch
        {
            DanCourseRunStatus.Failed => CourseRunStatus.Failed,
            DanCourseRunStatus.Aborted => CourseRunStatus.Aborted,
            DanCourseRunStatus.Invalid => CourseRunStatus.Failed,
            _ => CourseRunStatus.Cleared,
        };

        private static string firstNonEmpty(params string[] values)
            => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? string.Empty;

        private static GameplayEnvironment? environmentFromEvidence(string evidenceJson)
        {
            if (!tryReadEnvironment(evidenceJson, out _))
                return null;

            using var evidence = JsonDocument.Parse(evidenceJson);
            string environmentJson = getEvidenceProperty(evidence.RootElement, nameof(CourseRunResult.EnvironmentSnapshotJson)).GetString()!;
            return JsonConvert.DeserializeObject<GameplayEnvironment>(environmentJson);
        }

        private static bool tryReadEnvironment(string evidenceJson, out string? modsJson)
        {
            modsJson = null;

            try
            {
                using var evidence = JsonDocument.Parse(evidenceJson);
                JsonElement environmentElement = getEvidenceProperty(evidence.RootElement, nameof(CourseRunResult.EnvironmentSnapshotJson));
                JsonElement modsElement = getEvidenceProperty(evidence.RootElement, nameof(CourseRunResult.ModsJson));

                if (environmentElement.ValueKind != JsonValueKind.String || modsElement.ValueKind != JsonValueKind.String)
                    return false;

                string environmentJson = environmentElement.GetString()!;
                using var environmentDocument = JsonDocument.Parse(environmentJson);
                string[] requiredFields =
                {
                    "judge_mode",
                    "health_mode",
                    "judge_precedence",
                    "offset_plus_mania",
                    "offset_plus_non_mania",
                    "bms_poor_hit_result_enable",
                    "apply_input_offset_via_replay_frame_shift",
                    "dan_health_mode",
                };

                foreach (string field in requiredFields)
                {
                    if (!environmentDocument.RootElement.TryGetProperty(field, out _))
                        return false;
                }

                var environment = JsonConvert.DeserializeObject<GameplayEnvironment>(environmentJson);
                if (environment == null
                    || !Enum.IsDefined(environment.JudgeMode)
                    || !Enum.IsDefined(environment.HealthMode)
                    || !Enum.IsDefined(environment.JudgePrecedence)
                    || !double.IsFinite(environment.OffsetPlusMania)
                    || !double.IsFinite(environment.OffsetPlusNonMania))
                    return false;

                modsJson = modsElement.GetString();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static JsonElement getEvidenceProperty(JsonElement evidence, string name)
        {
            foreach (JsonProperty property in evidence.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    return property.Value;
            }

            throw new JsonException($"Missing evidence property {name}.");
        }

        private static DanCourseRunStatus toRelationStatus(CourseRunStatus status) => status switch
        {
            CourseRunStatus.Cleared => DanCourseRunStatus.Cleared,
            CourseRunStatus.Failed => DanCourseRunStatus.Failed,
            CourseRunStatus.Aborted => DanCourseRunStatus.Aborted,
            _ => DanCourseRunStatus.InProgress,
        };

        private static DanCourseTrackStatus toRelationStatus(CourseTrackState status) => status switch
        {
            CourseTrackState.Passed => DanCourseTrackStatus.Passed,
            CourseTrackState.Failed or CourseTrackState.ImportFailed => DanCourseTrackStatus.Failed,
            _ => DanCourseTrackStatus.Pending,
        };

        private static string fileNameFor(Guid id) => $"{id}{extension}";

        private void deleteDefinitionFiles(Guid courseId)
        {
            string exactFile = fileNameFor(courseId);
            tryDeleteFile(definitionsStorage, exactFile);

            foreach (string file in definitionsStorage.GetFiles(string.Empty, "*" + extension))
            {
                if (string.Equals(file, exactFile, StringComparison.OrdinalIgnoreCase))
                    continue;

                bool matches = false;

                try
                {
                    using var stream = definitionsStorage.GetStream(file);

                    if (stream == null)
                        continue;

                    using var reader = new StreamReader(stream);
                    var definition = CourseJson.Parse<CourseDefinition>(reader.ReadToEnd());
                    matches = definition.CourseId == courseId;
                }
                catch
                {
                    // 损坏的定义文件保持跳过，不影响正常删除流程。
                }

                if (matches)
                    tryDeleteFile(definitionsStorage, file);
            }
        }

        private void deleteLegacyResultFilesByCourse(Guid courseId)
        {
            foreach (string file in resultsStorage.GetFiles(string.Empty, "*" + extension))
            {
                bool matches = false;

                try
                {
                    using var stream = resultsStorage.GetStream(file);

                    if (stream == null)
                        continue;

                    using var reader = new StreamReader(stream);
                    var run = CourseJson.Parse<CourseRunResult>(reader.ReadToEnd());
                    matches = run.CourseId == courseId;
                }
                catch
                {
                    // 损坏的历史成绩 JSON 跳过，不阻断删除。
                }

                if (matches)
                    tryDeleteFile(resultsStorage, file);
            }
        }

        private void deleteLegacyResultFileByRun(Guid runId)
        {
            string exactFile = fileNameFor(runId);

            if (tryDeleteFile(resultsStorage, exactFile))
                return;

            foreach (string file in resultsStorage.GetFiles(string.Empty, "*" + extension))
            {
                bool matches = false;

                try
                {
                    using var stream = resultsStorage.GetStream(file);

                    if (stream == null)
                        continue;

                    using var reader = new StreamReader(stream);
                    var run = CourseJson.Parse<CourseRunResult>(reader.ReadToEnd());
                    matches = run.RunId == runId;
                }
                catch
                {
                    // 损坏的历史成绩 JSON 跳过，不阻断删除。
                }

                if (matches)
                {
                    tryDeleteFile(resultsStorage, file);
                    return;
                }
            }
        }

        private static bool tryDeleteFile(FrameworkStorage storage, string fileName)
        {
            if (!storage.Exists(fileName))
                return false;

            try
            {
                storage.Delete(fileName);
                return true;
            }
            catch (Exception e)
            {
                Logger.Log($"[Ez] Course 存档 {fileName} 删除失败：{e.Message}", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                return false;
            }
        }

        private void writeJson<T>(FrameworkStorage storage, string fileName, T value)
        {
            using (var stream = storage.CreateFileSafely(fileName))
            using (var writer = new StreamWriter(stream))
                writer.Write(CourseJson.Serialize(value));
        }

        private List<T> loadAll<T>(FrameworkStorage storage, Func<string, T> parse)
        {
            var loaded = new List<T>();

            foreach (string file in storage.GetFiles(string.Empty, "*" + extension))
            {
                try
                {
                    using (var stream = storage.GetStream(file))
                    {
                        if (stream == null)
                            continue;

                        using (var reader = new StreamReader(stream))
                            loaded.Add(parse(reader.ReadToEnd()));
                    }
                }
                catch (Exception e)
                {
                    Logger.Log($"[Ez] Course 存档 {file} 读取失败，已跳过：{e.Message}", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                }
            }

            return loaded;
        }
    }
}
