// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Configuration;

namespace osu.Game.EzOsuGame.LocalProfile
{
    public enum DanCourseRunStatus
    {
        InProgress = 0,
        Cleared = 1,
        Failed = 2,
        Aborted = 3,
        Invalid = 4,
    }

    public enum DanCourseTrackStatus
    {
        Pending = 0,
        Passed = 1,
        Failed = 2,
        Invalid = 3,
    }

    public sealed class DanCourseTrackRelation
    {
        public Guid RunId { get; init; }
        public DanCourseRunStatus RunStatus { get; init; }
        public Guid CourseId { get; init; }
        public string RunFingerprint { get; init; } = string.Empty;
        public int Order { get; init; }
        public string BeatmapMd5 { get; init; } = string.Empty;
        public Guid? ScoreId { get; init; }
        public string ScoreHash { get; init; } = string.Empty;
        public bool? DanMode { get; init; }
        public double StartHealth { get; init; }
        public double EndHealth { get; init; }
        public DanCourseTrackStatus Status { get; init; }
        public string EvidenceJson { get; init; } = string.Empty;
        public string InvalidReason { get; init; } = string.Empty;
    }

    public sealed class DanCourseRunRelation
    {
        public Guid RunId { get; init; }
        public Guid CourseId { get; init; }
        public string CourseContentHash { get; init; } = string.Empty;
        public Guid? DefinitionId { get; init; }
        public int DefinitionVersion { get; init; }
        public DanCourseRunStatus Status { get; init; }
        public long StartedAtMs { get; init; }
        public long? CompletedAtMs { get; init; }
        public string InvalidReason { get; init; } = string.Empty;
        public IReadOnlyList<DanCourseTrackRelation> Tracks { get; init; } = Array.Empty<DanCourseTrackRelation>();
    }

    public sealed class DanCourseScoreIdentity
    {
        public string ScoreHash { get; init; } = string.Empty;
        public string BeatmapMd5 { get; init; } = string.Empty;
        public bool DanMode { get; init; }
    }

    /// <summary>
    /// Stores Course/Dan run relationships in the shared local-profile database. A relationship is eligible only
    /// when the caller has verified the referenced score against Realm before writing it.
    /// </summary>
    public sealed class DanCourseRelationStore
    {
        private sealed record StoredRun(DanCourseRunRelation Header, string Fingerprint, IReadOnlyList<DanCourseTrackRelation> Tracks);

        private readonly EzLocalProfileDatabase database;

        public DanCourseRelationStore(EzLocalProfileDatabase database)
        {
            this.database = database ?? throw new ArgumentNullException(nameof(database));
        }

        /// <summary>
        /// Saves a run snapshot atomically. In-progress snapshots may append tracks; a terminal transition is accepted
        /// once. Replaying a snapshot is idempotent, while conflicting identities or track payloads invalidate the run.
        /// </summary>
        public bool SaveRun(DanCourseRunRelation run, Func<Guid, DanCourseScoreIdentity?> scoreResolver)
        {
            ArgumentNullException.ThrowIfNull(run);
            ArgumentNullException.ThrowIfNull(scoreResolver);

            Logger.Log(
                $"[EzCourseDiag][Relation] save-before runId={run.RunId} courseId={run.CourseId} contentHash={run.CourseContentHash} status={run.Status} startedAt={run.StartedAtMs} completedAt={run.CompletedAtMs?.ToString() ?? "null"} invalidReason={run.InvalidReason} tracks={formatTracks(run.Tracks)}",
                LoggingTarget.Runtime);

            if (run.RunId == Guid.Empty)
                throw new ArgumentException("RunId must be non-empty.", nameof(run));

            if (run.Tracks.Any(track => track.RunId != run.RunId))
                throw new ArgumentException("Every track must reference the saved RunId.", nameof(run));

            var orderedTracks = run.Tracks.OrderBy(t => t.Order)
                                          .GroupBy(t => t.Order)
                                          .Select(group =>
                                          {
                                              DanCourseTrackRelation first = group.First();
                                              return group.Count() == 1
                                                  ? validateTrack(first, scoreResolver)
                                                  : invalidate(first, "duplicate_track_order");
                                          })
                                          .ToArray();
            var duplicateScoreIds = orderedTracks
                                    .Where(t => t.ScoreId.HasValue && t.Status == DanCourseTrackStatus.Passed)
                                    .GroupBy(t => t.ScoreId!.Value)
                                    .Where(group => group.Count() > 1)
                                    .Select(group => group.Key)
                                    .ToHashSet();

            if (duplicateScoreIds.Count > 0)
                orderedTracks = orderedTracks.Select(track => track.ScoreId.HasValue && duplicateScoreIds.Contains(track.ScoreId.Value)
                    ? invalidate(track, "ambiguous_score_id")
                    : track).ToArray();

            var persistedRun = withValidationStatus(run, orderedTracks);
            Logger.Log(
                $"[EzCourseDiag][Relation] validated runId={persistedRun.RunId} status={persistedRun.Status} completedAt={persistedRun.CompletedAtMs?.ToString() ?? "null"} invalidReason={persistedRun.InvalidReason} tracks={formatTracks(orderedTracks)}",
                LoggingTarget.Runtime);
            bool saved = false;

            database.Write((connection, transaction) =>
            {
                StoredRun? existing = readExistingRun(connection, transaction, run.RunId);
                if (existing == null)
                {
                    Logger.Log(
                        $"[EzCourseDiag][Relation] insert runId={run.RunId} status={persistedRun.Status} completedAt={persistedRun.CompletedAtMs?.ToString() ?? "null"} invalidReason={persistedRun.InvalidReason}",
                        LoggingTarget.Runtime);
                    insertRun(connection, transaction, persistedRun);

                    foreach (var track in orderedTracks)
                        insertTrack(connection, transaction, track);

                    if (persistedRun.Status == DanCourseRunStatus.Invalid)
                        invalidateRun(connection, transaction, run.RunId, persistedRun.InvalidReason);
                    else
                        refreshFingerprint(connection, transaction, run.RunId);

                    saved = true;
                    return;
                }

                if (!hasSameIdentity(existing.Header, persistedRun))
                {
                    invalidateRun(connection, transaction, run.RunId, "run_id_conflict");
                    return;
                }

                string actualFingerprint = createFingerprint(existing.Header, existing.Tracks);
                if (!string.Equals(existing.Fingerprint, actualFingerprint, StringComparison.Ordinal))
                {
                    invalidateRun(connection, transaction, run.RunId, "relation_fingerprint_mismatch");
                    return;
                }

                if (existing.Header.Status == DanCourseRunStatus.Invalid)
                {
                    if (canRecoverInvalidRun(existing.Header, persistedRun, orderedTracks))
                    {
                        Logger.Log(
                            $"[EzCourseDiag][Relation] recover-invalid runId={run.RunId} previousReason={existing.Header.InvalidReason} recoveredStatus={persistedRun.Status} recoveredCompletedAt={persistedRun.CompletedAtMs?.ToString() ?? "null"}",
                            LoggingTarget.Runtime);

                        deleteTracks(connection, transaction, run.RunId);
                        foreach (var track in orderedTracks)
                            insertTrack(connection, transaction, track);

                        updateRunHeader(connection, transaction, persistedRun);
                        refreshFingerprint(connection, transaction, run.RunId);
                        saved = true;
                        return;
                    }

                    Logger.Log(
                        $"[EzCourseDiag][Relation] short-circuit-existing-invalid runId={run.RunId} existingReason={existing.Header.InvalidReason} incomingStatus={persistedRun.Status} incomingCompletedAt={persistedRun.CompletedAtMs?.ToString() ?? "null"}",
                        LoggingTarget.Runtime);
                    return;
                }

                if (isTerminal(existing.Header.Status))
                {
                    if (hasSameTerminalPayload(existing, persistedRun, orderedTracks))
                        return;

                    invalidateRun(connection, transaction, run.RunId, "run_id_conflict");
                    return;
                }

                if (existing.Header.Status != DanCourseRunStatus.InProgress)
                {
                    invalidateRun(connection, transaction, run.RunId, "run_status_conflict");
                    return;
                }

                if (!tryGetNewTracks(existing.Tracks, orderedTracks, out var newTracks))
                {
                    invalidateRun(connection, transaction, run.RunId, "run_id_conflict");
                    return;
                }

                var combinedTracks = existing.Tracks.Concat(newTracks).ToArray();
                if (hasDuplicateScoreIds(combinedTracks))
                {
                    invalidateRun(connection, transaction, run.RunId, "ambiguous_score_id");
                    return;
                }

                if (persistedRun.Status == DanCourseRunStatus.InProgress)
                {
                    if (persistedRun.CompletedAtMs.HasValue || !string.IsNullOrEmpty(persistedRun.InvalidReason))
                    {
                        invalidateRun(connection, transaction, run.RunId, "run_status_conflict");
                        return;
                    }

                    foreach (var track in newTracks)
                        insertTrack(connection, transaction, track);
                }
                else if (isTerminal(persistedRun.Status))
                {
                    foreach (var track in newTracks)
                        insertTrack(connection, transaction, track);

                    updateRunHeader(connection, transaction, persistedRun);

                    if (persistedRun.Status == DanCourseRunStatus.Invalid)
                    {
                        invalidateRun(connection, transaction, run.RunId, persistedRun.InvalidReason);
                        saved = true;
                        return;
                    }
                }
                else
                {
                    invalidateRun(connection, transaction, run.RunId, "run_status_conflict");
                    return;
                }

                if (newTracks.Count > 0 || persistedRun.Status != DanCourseRunStatus.InProgress)
                {
                    refreshFingerprint(connection, transaction, run.RunId);
                    saved = true;
                }
            });

            DanCourseRunRelation? readback = LoadRuns(run.CourseId).FirstOrDefault(candidate => candidate.RunId == run.RunId);
            Logger.Log(
                $"[EzCourseDiag][Relation] save-after runId={run.RunId} saved={saved} status={readback?.Status.ToString() ?? "missing"} startedAt={readback?.StartedAtMs.ToString() ?? "null"} completedAt={readback?.CompletedAtMs?.ToString() ?? "null"} invalidReason={readback?.InvalidReason ?? "missing"} tracks={formatTracks(readback?.Tracks)}",
                LoggingTarget.Runtime);

            return saved;
        }

        private static DanCourseRunRelation withValidationStatus(DanCourseRunRelation run, IReadOnlyList<DanCourseTrackRelation> tracks)
        {
            string invalidReason = run.Status == DanCourseRunStatus.Invalid
                ? (string.IsNullOrWhiteSpace(run.InvalidReason) ? "run_invalid" : run.InvalidReason)
                : tracks.FirstOrDefault(t => t.Status == DanCourseTrackStatus.Invalid)?.InvalidReason ?? string.Empty;

            return new DanCourseRunRelation
            {
                RunId = run.RunId,
                CourseId = run.CourseId,
                CourseContentHash = run.CourseContentHash,
                DefinitionId = run.DefinitionId,
                DefinitionVersion = run.DefinitionVersion,
                Status = invalidReason.Length > 0 ? DanCourseRunStatus.Invalid : run.Status,
                StartedAtMs = run.StartedAtMs,
                CompletedAtMs = run.CompletedAtMs,
                InvalidReason = invalidReason,
                Tracks = tracks,
            };
        }

        private static bool hasSameIdentity(DanCourseRunRelation first, DanCourseRunRelation second)
            => first.RunId == second.RunId
               && first.CourseId == second.CourseId
               && string.Equals(first.CourseContentHash, second.CourseContentHash, StringComparison.Ordinal)
               && first.DefinitionId == second.DefinitionId
               && first.DefinitionVersion == second.DefinitionVersion
               && first.StartedAtMs == second.StartedAtMs;

        private static bool isTerminal(DanCourseRunStatus status)
            => status is DanCourseRunStatus.Cleared or DanCourseRunStatus.Failed or DanCourseRunStatus.Aborted or DanCourseRunStatus.Invalid;

        private static bool canRecoverInvalidRun(
            DanCourseRunRelation existing,
            DanCourseRunRelation incoming,
            IReadOnlyList<DanCourseTrackRelation> tracks)
            => existing.InvalidReason == "score_not_found"
               && incoming.Status is DanCourseRunStatus.InProgress or DanCourseRunStatus.Cleared or DanCourseRunStatus.Failed or DanCourseRunStatus.Aborted
               && incoming.InvalidReason.Length == 0
               && tracks.Count > 0
               && tracks.All(track => track.Status == DanCourseTrackStatus.Passed);

        private static bool hasDuplicateScoreIds(IEnumerable<DanCourseTrackRelation> tracks)
            => tracks.Where(t => t.ScoreId.HasValue && t.Status == DanCourseTrackStatus.Passed)
                     .GroupBy(t => t.ScoreId!.Value)
                     .Any(group => group.Count() > 1);

        private static bool tryGetNewTracks(
            IReadOnlyList<DanCourseTrackRelation> existingTracks,
            IReadOnlyList<DanCourseTrackRelation> incomingTracks,
            out IReadOnlyList<DanCourseTrackRelation> newTracks)
        {
            var existingByOrder = existingTracks.ToDictionary(t => t.Order);
            var additions = new List<DanCourseTrackRelation>();

            foreach (var incoming in incomingTracks)
            {
                if (existingByOrder.TryGetValue(incoming.Order, out var existing))
                {
                    if (!sameTrackPayload(existing, incoming))
                    {
                        newTracks = Array.Empty<DanCourseTrackRelation>();
                        return false;
                    }

                    continue;
                }

                additions.Add(incoming);
            }

            newTracks = additions;
            return true;
        }

        private static bool hasSameTerminalPayload(StoredRun existing, DanCourseRunRelation run, IReadOnlyList<DanCourseTrackRelation> tracks)
        {
            if (existing.Header.Status != run.Status
                || existing.Header.CompletedAtMs != run.CompletedAtMs
                || !string.Equals(existing.Header.InvalidReason, run.InvalidReason, StringComparison.Ordinal)
                || existing.Tracks.Count != tracks.Count)
                return false;

            var existingByOrder = existing.Tracks.ToDictionary(t => t.Order);

            return tracks.All(track => existingByOrder.TryGetValue(track.Order, out var stored)
                                       && sameTrackPayload(stored, track));
        }

        private static bool sameTrackPayload(DanCourseTrackRelation first, DanCourseTrackRelation second)
            => first.RunId == second.RunId
               && first.Order == second.Order
               && string.Equals(first.BeatmapMd5, second.BeatmapMd5, StringComparison.Ordinal)
               && first.ScoreId == second.ScoreId
               && string.Equals(first.ScoreHash, second.ScoreHash, StringComparison.Ordinal)
               && first.DanMode == second.DanMode
               && first.StartHealth.Equals(second.StartHealth)
               && first.EndHealth.Equals(second.EndHealth)
               && first.Status == second.Status
               && string.Equals(first.EvidenceJson, second.EvidenceJson, StringComparison.Ordinal)
               && string.Equals(first.InvalidReason, second.InvalidReason, StringComparison.Ordinal);

        private static DanCourseTrackRelation validateTrack(DanCourseTrackRelation track, Func<Guid, DanCourseScoreIdentity?> scoreResolver)
        {
            if (track.Status != DanCourseTrackStatus.Passed)
                return track;

            if (!track.ScoreId.HasValue)
            {
                Logger.Log(
                    $"[EzCourseDiag][Relation] validate-track runId={track.RunId} order={track.Order} scoreId=null result=invalid reason=missing_score_id",
                    LoggingTarget.Runtime);
                return invalidate(track, "missing_score_id");
            }

            DanCourseScoreIdentity? score = scoreResolver(track.ScoreId.Value);
            if (score == null)
            {
                Logger.Log(
                    $"[EzCourseDiag][Relation] validate-track runId={track.RunId} order={track.Order} scoreId={track.ScoreId} result=invalid reason=score_not_found",
                    LoggingTarget.Runtime);
                return invalidate(track, "score_not_found");
            }

            if (!string.Equals(score.ScoreHash, track.ScoreHash, StringComparison.Ordinal))
            {
                Logger.Log(
                    $"[EzCourseDiag][Relation] validate-track runId={track.RunId} order={track.Order} scoreId={track.ScoreId} result=invalid reason=score_hash_mismatch expected={track.ScoreHash} actual={score.ScoreHash}",
                    LoggingTarget.Runtime);
                return invalidate(track, "score_hash_mismatch");
            }

            if (!score.DanMode)
            {
                Logger.Log(
                    $"[EzCourseDiag][Relation] validate-track runId={track.RunId} order={track.Order} scoreId={track.ScoreId} result=invalid reason=dan_mode_false",
                    LoggingTarget.Runtime);
                return invalidate(track, "dan_mode_false");
            }

            if (string.IsNullOrWhiteSpace(track.BeatmapMd5)
                || !string.Equals(score.BeatmapMd5, track.BeatmapMd5, StringComparison.OrdinalIgnoreCase))
            {
                Logger.Log(
                    $"[EzCourseDiag][Relation] validate-track runId={track.RunId} order={track.Order} scoreId={track.ScoreId} result=invalid reason=beatmap_identity_mismatch expected={track.BeatmapMd5} actual={score.BeatmapMd5}",
                    LoggingTarget.Runtime);
                return invalidate(track, "beatmap_identity_mismatch");
            }

            Logger.Log(
                $"[EzCourseDiag][Relation] validate-track runId={track.RunId} order={track.Order} scoreId={track.ScoreId} result=passed hash={score.ScoreHash} beatmapMd5={score.BeatmapMd5} danMode={score.DanMode}",
                LoggingTarget.Runtime);

            return new DanCourseTrackRelation
            {
                RunId = track.RunId,
                Order = track.Order,
                BeatmapMd5 = track.BeatmapMd5,
                ScoreId = track.ScoreId,
                ScoreHash = track.ScoreHash,
                DanMode = true,
                StartHealth = track.StartHealth,
                EndHealth = track.EndHealth,
                Status = DanCourseTrackStatus.Passed,
                EvidenceJson = track.EvidenceJson,
                InvalidReason = string.Empty,
            };
        }

        private static DanCourseTrackRelation invalidate(DanCourseTrackRelation track, string reason)
            => new DanCourseTrackRelation
            {
                RunId = track.RunId,
                Order = track.Order,
                BeatmapMd5 = track.BeatmapMd5,
                ScoreId = track.ScoreId,
                ScoreHash = track.ScoreHash,
                DanMode = track.DanMode,
                StartHealth = track.StartHealth,
                EndHealth = track.EndHealth,
                Status = DanCourseTrackStatus.Invalid,
                EvidenceJson = track.EvidenceJson,
                InvalidReason = reason,
            };

        private static string formatTracks(IEnumerable<DanCourseTrackRelation>? tracks)
            => tracks == null
                ? "missing"
                : string.Join(
                    ";",
                    tracks.OrderBy(track => track.Order)
                          .Select(track =>
                              $"order={track.Order},scoreId={track.ScoreId?.ToString() ?? "null"},scoreHash={track.ScoreHash},beatmapMd5={track.BeatmapMd5},status={track.Status},danMode={track.DanMode?.ToString() ?? "null"},invalid={track.InvalidReason}"));

        public IReadOnlyList<DanCourseTrackRelation> LoadTracks(Guid runId)
        {
            return database.Read(connection =>
            {
                using var command = connection.CreateCommand();
                command.CommandText = """
                                      SELECT t.run_id, r.run_status, r.course_id, r.relation_fingerprint,
                                             t.track_order, t.beatmap_md5, t.score_id, t.score_hash, t.dan_mode,
                                             t.start_health, t.end_health, t.evaluation_status, t.evidence_json, t.invalid_reason
                                      FROM dan_run_tracks t
                                      JOIN dan_runs r ON r.run_id = t.run_id
                                      WHERE t.run_id = $run_id
                                      ORDER BY t.track_order;
                                      """;
                command.Parameters.AddWithValue("$run_id", format(runId));
                using var reader = command.ExecuteReader();
                var tracks = new List<DanCourseTrackRelation>();

                while (reader.Read())
                    tracks.Add(readTrack(reader));

                return (IReadOnlyList<DanCourseTrackRelation>)tracks;
            });
        }

        public IReadOnlyList<DanCourseTrackRelation> LoadAllTracks()
        {
            return database.Read(connection =>
            {
                using var command = connection.CreateCommand();
                command.CommandText = """
                                      SELECT t.run_id, r.run_status, r.course_id, r.relation_fingerprint,
                                             t.track_order, t.beatmap_md5, t.score_id, t.score_hash, t.dan_mode,
                                             t.start_health, t.end_health, t.evaluation_status, t.evidence_json, t.invalid_reason
                                      FROM dan_run_tracks t
                                      JOIN dan_runs r ON r.run_id = t.run_id
                                      ORDER BY t.run_id, t.track_order;
                                      """;
                using var reader = command.ExecuteReader();
                var tracks = new List<DanCourseTrackRelation>();

                while (reader.Read())
                    tracks.Add(readTrack(reader));

                return (IReadOnlyList<DanCourseTrackRelation>)tracks;
            });
        }

        public IReadOnlyList<DanCourseRunRelation> LoadRuns(Guid? courseId = null)
        {
            var headers = database.Read(connection =>
            {
                using var command = connection.CreateCommand();
                command.CommandText = courseId.HasValue
                    ? """
                      SELECT run_id, course_id, course_content_hash, definition_id, definition_version,
                             run_status, started_at_ms, completed_at_ms, invalid_reason
                      FROM dan_runs
                      WHERE course_id = $course_id
                      ORDER BY completed_at_ms DESC;
                      """
                    : """
                      SELECT run_id, course_id, course_content_hash, definition_id, definition_version,
                             run_status, started_at_ms, completed_at_ms, invalid_reason
                      FROM dan_runs
                      ORDER BY completed_at_ms DESC;
                      """;
                if (courseId.HasValue)
                    command.Parameters.AddWithValue("$course_id", format(courseId.Value));
                using var reader = command.ExecuteReader();
                var runs = new List<DanCourseRunRelation>();

                while (reader.Read())
                {
                    runs.Add(new DanCourseRunRelation
                    {
                        RunId = Guid.Parse(reader.GetString(0)),
                        CourseId = Guid.Parse(reader.GetString(1)),
                        CourseContentHash = reader.GetString(2),
                        DefinitionId = reader.IsDBNull(3) ? null : Guid.Parse(reader.GetString(3)),
                        DefinitionVersion = reader.GetInt32(4),
                        Status = (DanCourseRunStatus)reader.GetInt32(5),
                        StartedAtMs = reader.GetInt64(6),
                        CompletedAtMs = reader.IsDBNull(7) ? null : reader.GetInt64(7),
                        InvalidReason = reader.GetString(8),
                    });
                }

                return runs;
            });

            return headers.Select(header => new DanCourseRunRelation
            {
                RunId = header.RunId,
                CourseId = header.CourseId,
                CourseContentHash = header.CourseContentHash,
                DefinitionId = header.DefinitionId,
                DefinitionVersion = header.DefinitionVersion,
                Status = header.Status,
                StartedAtMs = header.StartedAtMs,
                CompletedAtMs = header.CompletedAtMs,
                InvalidReason = header.InvalidReason,
                Tracks = LoadTracks(header.RunId),
            }).ToArray();
        }

        public IReadOnlyList<Guid> DeleteCourse(Guid courseId)
        {
            return database.Write((connection, transaction) =>
            {
                var runIds = new List<Guid>();
                using (var select = connection.CreateCommand())
                {
                    select.Transaction = transaction;
                    select.CommandText = "SELECT run_id FROM dan_runs WHERE course_id = $course_id;";
                    select.Parameters.AddWithValue("$course_id", format(courseId));
                    using var reader = select.ExecuteReader();
                    while (reader.Read())
                        runIds.Add(Guid.Parse(reader.GetString(0)));
                }

                using (var deleteTracks = connection.CreateCommand())
                {
                    deleteTracks.Transaction = transaction;
                    deleteTracks.CommandText = "DELETE FROM dan_run_tracks WHERE run_id IN (SELECT run_id FROM dan_runs WHERE course_id = $course_id);";
                    deleteTracks.Parameters.AddWithValue("$course_id", format(courseId));
                    deleteTracks.ExecuteNonQuery();
                }

                using var deleteRuns = connection.CreateCommand();
                deleteRuns.Transaction = transaction;
                deleteRuns.CommandText = "DELETE FROM dan_runs WHERE course_id = $course_id;";
                deleteRuns.Parameters.AddWithValue("$course_id", format(courseId));
                deleteRuns.ExecuteNonQuery();
                return (IReadOnlyList<Guid>)runIds;
            });
        }

        public void DeleteRun(Guid runId)
        {
            database.Write((connection, transaction) =>
            {
                using (var deleteTracks = connection.CreateCommand())
                {
                    deleteTracks.Transaction = transaction;
                    deleteTracks.CommandText = "DELETE FROM dan_run_tracks WHERE run_id = $run_id;";
                    deleteTracks.Parameters.AddWithValue("$run_id", format(runId));
                    deleteTracks.ExecuteNonQuery();
                }

                using var deleteRun = connection.CreateCommand();
                deleteRun.Transaction = transaction;
                deleteRun.CommandText = "DELETE FROM dan_runs WHERE run_id = $run_id;";
                deleteRun.Parameters.AddWithValue("$run_id", format(runId));
                deleteRun.ExecuteNonQuery();
            });
        }

        private static void insertTrack(SqliteConnection connection, SqliteTransaction transaction, DanCourseTrackRelation track)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                                  INSERT INTO dan_run_tracks (
                                      run_id, track_order, beatmap_md5, score_id, score_hash, dan_mode,
                                      start_health, end_health, evaluation_status, evidence_json, invalid_reason
                                  ) VALUES (
                                      $run_id, $track_order, $beatmap_md5, $score_id, $score_hash, $dan_mode,
                                      $start_health, $end_health, $evaluation_status, $evidence_json, $invalid_reason
                                  );
                                  """;
            command.Parameters.AddWithValue("$run_id", format(track.RunId));
            command.Parameters.AddWithValue("$track_order", track.Order);
            command.Parameters.AddWithValue("$beatmap_md5", track.BeatmapMd5);
            command.Parameters.AddWithValue("$score_id", track.ScoreId.HasValue ? format(track.ScoreId.Value) : DBNull.Value);
            command.Parameters.AddWithValue("$score_hash", track.ScoreHash);
            command.Parameters.AddWithValue("$dan_mode", track.DanMode.HasValue ? (track.DanMode.Value ? 1 : 0) : DBNull.Value);
            command.Parameters.AddWithValue("$start_health", track.StartHealth);
            command.Parameters.AddWithValue("$end_health", track.EndHealth);
            command.Parameters.AddWithValue("$evaluation_status", (int)track.Status);
            command.Parameters.AddWithValue("$evidence_json", track.EvidenceJson);
            command.Parameters.AddWithValue("$invalid_reason", track.InvalidReason);
            command.ExecuteNonQuery();
        }

        private static void deleteTracks(SqliteConnection connection, SqliteTransaction transaction, Guid runId)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM dan_run_tracks WHERE run_id = $run_id;";
            command.Parameters.AddWithValue("$run_id", format(runId));
            command.ExecuteNonQuery();
        }

        private static void insertRun(SqliteConnection connection, SqliteTransaction transaction, DanCourseRunRelation run)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                                 INSERT INTO dan_runs (
                                     run_id, course_id, course_content_hash, definition_id, definition_version,
                                     run_status, started_at_ms, completed_at_ms, invalid_reason, relation_fingerprint
                                 ) VALUES (
                                     $run_id, $course_id, $course_content_hash, $definition_id, $definition_version,
                                     $run_status, $started_at_ms, $completed_at_ms, $invalid_reason, ''
                                 );
                                 """;
            insert.Parameters.AddWithValue("$run_id", format(run.RunId));
            insert.Parameters.AddWithValue("$course_id", format(run.CourseId));
            insert.Parameters.AddWithValue("$course_content_hash", run.CourseContentHash);
            insert.Parameters.AddWithValue("$definition_id", run.DefinitionId.HasValue ? format(run.DefinitionId.Value) : DBNull.Value);
            insert.Parameters.AddWithValue("$definition_version", run.DefinitionVersion);
            insert.Parameters.AddWithValue("$run_status", (int)run.Status);
            insert.Parameters.AddWithValue("$started_at_ms", run.StartedAtMs);
            insert.Parameters.AddWithValue("$completed_at_ms", run.CompletedAtMs.HasValue ? run.CompletedAtMs.Value : DBNull.Value);
            insert.Parameters.AddWithValue("$invalid_reason", run.InvalidReason);
            insert.ExecuteNonQuery();
        }

        private static void updateRunHeader(SqliteConnection connection, SqliteTransaction transaction, DanCourseRunRelation run)
        {
            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = """
                                 UPDATE dan_runs
                                 SET run_status = $run_status,
                                     completed_at_ms = $completed_at_ms,
                                     invalid_reason = $invalid_reason
                                 WHERE run_id = $run_id;
                                 """;
            update.Parameters.AddWithValue("$run_status", (int)run.Status);
            update.Parameters.AddWithValue("$completed_at_ms", run.CompletedAtMs.HasValue ? run.CompletedAtMs.Value : DBNull.Value);
            update.Parameters.AddWithValue("$invalid_reason", run.InvalidReason);
            update.Parameters.AddWithValue("$run_id", format(run.RunId));
            update.ExecuteNonQuery();
        }

        private static StoredRun? readExistingRun(SqliteConnection connection, SqliteTransaction transaction, Guid runId)
        {
            DanCourseRunRelation header;
            string fingerprint = string.Empty;

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = """
                                      SELECT run_id, course_id, course_content_hash, definition_id, definition_version,
                                             run_status, started_at_ms, completed_at_ms, invalid_reason, relation_fingerprint
                                      FROM dan_runs
                                      WHERE run_id = $run_id;
                                      """;
                command.Parameters.AddWithValue("$run_id", format(runId));

                using var reader = command.ExecuteReader();
                if (!reader.Read())
                    return null;

                header = new DanCourseRunRelation
                {
                    RunId = Guid.Parse(reader.GetString(0)),
                    CourseId = Guid.Parse(reader.GetString(1)),
                    CourseContentHash = reader.GetString(2),
                    DefinitionId = reader.IsDBNull(3) ? null : Guid.Parse(reader.GetString(3)),
                    DefinitionVersion = reader.GetInt32(4),
                    Status = (DanCourseRunStatus)reader.GetInt32(5),
                    StartedAtMs = reader.GetInt64(6),
                    CompletedAtMs = reader.IsDBNull(7) ? null : reader.GetInt64(7),
                    InvalidReason = reader.GetString(8),
                };
                fingerprint = reader.GetString(9);
            }

            var tracks = readTracksForRun(connection, transaction, runId);
            header = new DanCourseRunRelation
            {
                RunId = header.RunId,
                CourseId = header.CourseId,
                CourseContentHash = header.CourseContentHash,
                DefinitionId = header.DefinitionId,
                DefinitionVersion = header.DefinitionVersion,
                Status = header.Status,
                StartedAtMs = header.StartedAtMs,
                CompletedAtMs = header.CompletedAtMs,
                InvalidReason = header.InvalidReason,
                Tracks = tracks,
            };

            return new StoredRun(header, fingerprint, tracks);
        }

        private static IReadOnlyList<DanCourseTrackRelation> readTracksForRun(SqliteConnection connection, SqliteTransaction transaction, Guid runId)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                                  SELECT t.run_id, r.run_status, r.course_id, r.relation_fingerprint,
                                         t.track_order, t.beatmap_md5, t.score_id, t.score_hash, t.dan_mode,
                                         t.start_health, t.end_health, t.evaluation_status, t.evidence_json, t.invalid_reason
                                  FROM dan_run_tracks t
                                  JOIN dan_runs r ON r.run_id = t.run_id
                                  WHERE t.run_id = $run_id
                                  ORDER BY t.track_order;
                                  """;
            command.Parameters.AddWithValue("$run_id", format(runId));
            using var reader = command.ExecuteReader();
            var tracks = new List<DanCourseTrackRelation>();

            while (reader.Read())
                tracks.Add(readTrack(reader));

            return tracks;
        }

        private static void refreshFingerprint(SqliteConnection connection, SqliteTransaction transaction, Guid runId)
        {
            StoredRun stored = readExistingRun(connection, transaction, runId)
                               ?? throw new InvalidOperationException($"Run {runId} disappeared while saving its relationships.");
            string fingerprint = createFingerprint(stored.Header, stored.Tracks);

            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = "UPDATE dan_runs SET relation_fingerprint = $fingerprint WHERE run_id = $run_id;";
            update.Parameters.AddWithValue("$fingerprint", fingerprint);
            update.Parameters.AddWithValue("$run_id", format(runId));
            update.ExecuteNonQuery();
        }

        private static void invalidateRun(SqliteConnection connection, SqliteTransaction transaction, Guid runId, string reason)
        {
            string invalidReason = string.IsNullOrWhiteSpace(reason) ? "run_invalid" : reason;

            using (var updateRun = connection.CreateCommand())
            {
                updateRun.Transaction = transaction;
                updateRun.CommandText = """
                                        UPDATE dan_runs
                                        SET run_status = $invalid, invalid_reason = $reason
                                        WHERE run_id = $run_id;
                                        """;
                updateRun.Parameters.AddWithValue("$invalid", (int)DanCourseRunStatus.Invalid);
                updateRun.Parameters.AddWithValue("$reason", invalidReason);
                updateRun.Parameters.AddWithValue("$run_id", format(runId));
                updateRun.ExecuteNonQuery();
            }

            using var updateTracks = connection.CreateCommand();
            updateTracks.Transaction = transaction;
            updateTracks.CommandText = """
                                       UPDATE dan_run_tracks
                                       SET evaluation_status = $invalid,
                                           invalid_reason = CASE
                                               WHEN invalid_reason = '' THEN $reason
                                               ELSE invalid_reason
                                           END
                                       WHERE run_id = $run_id;
                                       """;
            updateTracks.Parameters.AddWithValue("$invalid", (int)DanCourseTrackStatus.Invalid);
            updateTracks.Parameters.AddWithValue("$reason", invalidReason);
            updateTracks.Parameters.AddWithValue("$run_id", format(runId));
            updateTracks.ExecuteNonQuery();

            refreshFingerprint(connection, transaction, runId);
        }

        private static DanCourseTrackRelation readTrack(SqliteDataReader reader)
            => new DanCourseTrackRelation
            {
                RunId = Guid.Parse(reader.GetString(0)),
                RunStatus = (DanCourseRunStatus)reader.GetInt32(1),
                CourseId = Guid.Parse(reader.GetString(2)),
                RunFingerprint = reader.GetString(3),
                Order = reader.GetInt32(4),
                BeatmapMd5 = reader.GetString(5),
                ScoreId = reader.IsDBNull(6) ? null : Guid.Parse(reader.GetString(6)),
                ScoreHash = reader.GetString(7),
                DanMode = reader.IsDBNull(8) ? null : reader.GetInt32(8) != 0,
                StartHealth = reader.GetDouble(9),
                EndHealth = reader.GetDouble(10),
                Status = (DanCourseTrackStatus)reader.GetInt32(11),
                EvidenceJson = reader.GetString(12),
                InvalidReason = reader.GetString(13),
            };

        private static string createFingerprint(DanCourseRunRelation run, IReadOnlyList<DanCourseTrackRelation> tracks)
        {
            // This is only a local persistence consistency key; it does not prove score authenticity or authorize progress.
            var builder = new StringBuilder();
            builder.Append(format(run.CourseId)).Append('|')
                   .Append(run.CourseContentHash).Append('|')
                   .Append(run.DefinitionId.HasValue ? format(run.DefinitionId.Value) : string.Empty).Append('|')
                   .Append(run.DefinitionVersion.ToString(CultureInfo.InvariantCulture)).Append('|')
                   .Append(((int)run.Status).ToString(CultureInfo.InvariantCulture)).Append('|')
                   .Append(run.StartedAtMs.ToString(CultureInfo.InvariantCulture)).Append('|')
                   .Append(run.CompletedAtMs?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append('|')
                   .Append(run.InvalidReason);

            foreach (var track in tracks)
            {
                builder.Append('\n')
                       .Append(track.Order.ToString(CultureInfo.InvariantCulture)).Append('|')
                       .Append(track.BeatmapMd5).Append('|')
                       .Append(track.ScoreId.HasValue ? format(track.ScoreId.Value) : string.Empty).Append('|')
                       .Append(track.ScoreHash).Append('|')
                       .Append(track.DanMode?.ToString() ?? string.Empty).Append('|')
                       .Append(track.StartHealth.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                       .Append(track.EndHealth.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                       .Append(((int)track.Status).ToString(CultureInfo.InvariantCulture)).Append('|')
                       .Append(track.EvidenceJson).Append('|')
                       .Append(track.InvalidReason);
            }

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
        }

        private static string format(Guid id) => id.ToString("N");
    }
}
