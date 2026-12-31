// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.LocalProfile;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    /// <summary>
    /// Repository for Course/Dan definitions, runs, track-to-score associations, player progress, and badges
    /// stored inside <c>ez-local-profile.sqlite</c>.
    /// </summary>
    /// <remarks>
    /// Score association is maintained strictly in SQLite via <c>dan_run_tracks.score_id</c> and <c>score_hash</c>,
    /// without altering the Realm schema or duplicating full score payloads.
    /// </remarks>
    public sealed class EzCourseDanStore
    {
        private static readonly JsonSerializerOptions json_options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };

        private readonly EzLocalProfileDatabase database;

        public EzCourseDanStore(EzLocalProfileDatabase database)
        {
            this.database = database ?? throw new ArgumentNullException(nameof(database));
        }

        #region Definitions

        public CourseDefinition SaveDefinition(CourseDefinition definition)
        {
            ArgumentNullException.ThrowIfNull(definition);

            if (definition.Id == Guid.Empty)
                throw new ArgumentException("Definition Id must be non-empty.", nameof(definition));

            if (string.IsNullOrWhiteSpace(definition.Name))
                throw new ArgumentException("Definition Name must be non-empty.", nameof(definition));

            var normalisedTracks = normaliseTracks(definition.Tracks);
            string contentVersion = CourseContentHash.Compute(normalisedTracks);
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long createdAtMs = definition.CreatedAtMs > 0 ? definition.CreatedAtMs : nowMs;
            long updatedAtMs = definition.UpdatedAtMs > 0 ? definition.UpdatedAtMs : nowMs;

            var saved = new CourseDefinition
            {
                Id = definition.Id,
                Kind = definition.Kind,
                Name = definition.Name.Trim(),
                Description = definition.Description ?? string.Empty,
                Tracks = normalisedTracks,
                Environment = definition.Environment,
                IntermissionPolicy = definition.IntermissionPolicy,
                IntermissionCountdownSeconds = Math.Max(0, definition.IntermissionCountdownSeconds),
                RuleVersion = Math.Max(1, definition.RuleVersion),
                ContentVersion = contentVersion,
                CoverBeatmapMd5 = (definition.CoverBeatmapMd5 ?? string.Empty).Trim().ToLowerInvariant(),
                RequirementsJson = definition.RequirementsJson ?? string.Empty,
                CreatedAtMs = createdAtMs,
                UpdatedAtMs = updatedAtMs,
            };

            string tracksJson = JsonSerializer.Serialize(saved.Tracks, json_options);
            string envJson = saved.Environment != null
                ? JsonSerializer.Serialize(saved.Environment, json_options)
                : string.Empty;

            long persistedCreatedAtMs = createdAtMs;

            database.Write((connection, transaction) =>
            {
                using var cmd = connection.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = """
                                  INSERT INTO dan_definitions (
                                      definition_id, kind, name, description, tracks_json, environment_json,
                                      intermission_policy, intermission_countdown_sec, rule_version, content_version,
                                      cover_beatmap_md5, requirements_json, created_at_ms, updated_at_ms
                                  )
                                  VALUES (
                                      $definition_id, $kind, $name, $description, $tracks_json, $environment_json,
                                      $intermission_policy, $intermission_countdown_sec, $rule_version, $content_version,
                                      $cover_beatmap_md5, $requirements_json, $created_at_ms, $updated_at_ms
                                  )
                                  ON CONFLICT(definition_id) DO UPDATE SET
                                      kind = excluded.kind,
                                      name = excluded.name,
                                      description = excluded.description,
                                      tracks_json = excluded.tracks_json,
                                      environment_json = excluded.environment_json,
                                      intermission_policy = excluded.intermission_policy,
                                      intermission_countdown_sec = excluded.intermission_countdown_sec,
                                      rule_version = excluded.rule_version,
                                      content_version = excluded.content_version,
                                      cover_beatmap_md5 = excluded.cover_beatmap_md5,
                                      requirements_json = excluded.requirements_json,
                                      updated_at_ms = excluded.updated_at_ms
                                  RETURNING created_at_ms;
                                  """;
                cmd.Parameters.AddWithValue("$definition_id", formatGuid(saved.Id));
                cmd.Parameters.AddWithValue("$kind", (int)saved.Kind);
                cmd.Parameters.AddWithValue("$name", saved.Name);
                cmd.Parameters.AddWithValue("$description", saved.Description);
                cmd.Parameters.AddWithValue("$tracks_json", tracksJson);
                cmd.Parameters.AddWithValue("$environment_json", envJson);
                cmd.Parameters.AddWithValue("$intermission_policy", (int)saved.IntermissionPolicy);
                cmd.Parameters.AddWithValue("$intermission_countdown_sec", saved.IntermissionCountdownSeconds);
                cmd.Parameters.AddWithValue("$rule_version", saved.RuleVersion);
                cmd.Parameters.AddWithValue("$content_version", saved.ContentVersion);
                cmd.Parameters.AddWithValue("$cover_beatmap_md5", saved.CoverBeatmapMd5);
                cmd.Parameters.AddWithValue("$requirements_json", saved.RequirementsJson);
                cmd.Parameters.AddWithValue("$created_at_ms", saved.CreatedAtMs);
                cmd.Parameters.AddWithValue("$updated_at_ms", saved.UpdatedAtMs);
                object? returned = cmd.ExecuteScalar();
                if (returned is long existingCreatedAtMs)
                    persistedCreatedAtMs = existingCreatedAtMs;
            });

            if (persistedCreatedAtMs != saved.CreatedAtMs)
            {
                saved = new CourseDefinition
                {
                    Id = saved.Id,
                    Kind = saved.Kind,
                    Name = saved.Name,
                    Description = saved.Description,
                    Tracks = saved.Tracks,
                    Environment = saved.Environment,
                    IntermissionPolicy = saved.IntermissionPolicy,
                    IntermissionCountdownSeconds = saved.IntermissionCountdownSeconds,
                    RuleVersion = saved.RuleVersion,
                    ContentVersion = saved.ContentVersion,
                    CoverBeatmapMd5 = saved.CoverBeatmapMd5,
                    RequirementsJson = saved.RequirementsJson,
                    CreatedAtMs = persistedCreatedAtMs,
                    UpdatedAtMs = saved.UpdatedAtMs,
                };
            }

            return saved;
        }

        public CourseDefinition? GetDefinition(Guid definitionId)
        {
            if (definitionId == Guid.Empty)
                return null;

            return database.Read(connection =>
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = """
                                  SELECT definition_id, kind, name, description, tracks_json, environment_json,
                                         intermission_policy, intermission_countdown_sec, rule_version, content_version,
                                         cover_beatmap_md5, requirements_json, created_at_ms, updated_at_ms
                                  FROM dan_definitions
                                  WHERE definition_id = $definition_id;
                                  """;
                cmd.Parameters.AddWithValue("$definition_id", formatGuid(definitionId));

                using var reader = cmd.ExecuteReader();
                return reader.Read() ? readDefinition(reader) : null;
            });
        }

        public IReadOnlyList<CourseDefinition> ListDefinitions(CourseDefinitionKind? kind = null)
        {
            return database.Read<IReadOnlyList<CourseDefinition>>(connection =>
            {
                using var cmd = connection.CreateCommand();

                if (kind.HasValue)
                {
                    cmd.CommandText = """
                                      SELECT definition_id, kind, name, description, tracks_json, environment_json,
                                             intermission_policy, intermission_countdown_sec, rule_version, content_version,
                                             cover_beatmap_md5, requirements_json, created_at_ms, updated_at_ms
                                      FROM dan_definitions
                                      WHERE kind = $kind
                                      ORDER BY updated_at_ms DESC, definition_id ASC;
                                      """;
                    cmd.Parameters.AddWithValue("$kind", (int)kind.Value);
                }
                else
                {
                    cmd.CommandText = """
                                      SELECT definition_id, kind, name, description, tracks_json, environment_json,
                                             intermission_policy, intermission_countdown_sec, rule_version, content_version,
                                             cover_beatmap_md5, requirements_json, created_at_ms, updated_at_ms
                                      FROM dan_definitions
                                      ORDER BY updated_at_ms DESC, definition_id ASC;
                                      """;
                }

                using var reader = cmd.ExecuteReader();
                var list = new List<CourseDefinition>();

                while (reader.Read())
                    list.Add(readDefinition(reader));

                return list;
            });
        }

        public bool DeleteDefinition(Guid definitionId)
        {
            if (definitionId == Guid.Empty)
                return false;

            return database.Write((connection, transaction) =>
            {
                using var cmd = connection.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = "DELETE FROM dan_definitions WHERE definition_id = $definition_id;";
                cmd.Parameters.AddWithValue("$definition_id", formatGuid(definitionId));
                return cmd.ExecuteNonQuery() > 0;
            });
        }

        #endregion

        #region Runs & Tracks

        public CourseRunRecord SaveRun(CourseRunRecord run)
        {
            ArgumentNullException.ThrowIfNull(run);

            if (run.RunId == Guid.Empty)
                throw new ArgumentException("RunId must be non-empty.", nameof(run));

            if (run.DefinitionId == Guid.Empty)
                throw new ArgumentException("DefinitionId must be non-empty.", nameof(run));

            var orderedTracks = new List<CourseRunTrackRecord>(run.Tracks.Count);
            var seenOrders = new HashSet<int>();
            var seenScoreIds = new HashSet<Guid>();

            foreach (var track in run.Tracks.OrderBy(t => t.TrackOrder))
            {
                if (track.RunId != Guid.Empty && track.RunId != run.RunId)
                    throw new ArgumentException($"Track order {track.TrackOrder} references a different RunId.", nameof(run));

                if (track.TrackOrder < 0)
                    throw new ArgumentException("TrackOrder must be non-negative.", nameof(run));

                if (!seenOrders.Add(track.TrackOrder))
                    throw new ArgumentException($"Duplicate TrackOrder {track.TrackOrder} in run {run.RunId}.", nameof(run));

                if (track.ScoreId.HasValue)
                {
                    if (track.ScoreId.Value == Guid.Empty)
                        throw new ArgumentException("Track ScoreId must not be Guid.Empty when specified.", nameof(run));

                    if (!seenScoreIds.Add(track.ScoreId.Value))
                        throw new ArgumentException($"Duplicate ScoreId {track.ScoreId.Value} in run {run.RunId}.", nameof(run));
                }

                orderedTracks.Add(new CourseRunTrackRecord
                {
                    RunId = run.RunId,
                    TrackOrder = track.TrackOrder,
                    BeatmapMd5 = (track.BeatmapMd5 ?? string.Empty).Trim().ToLowerInvariant(),
                    BeatmapId = track.BeatmapId,
                    RulesetShortName = (track.RulesetShortName ?? string.Empty).Trim(),
                    ScoreId = track.ScoreId,
                    ScoreHash = (track.ScoreHash ?? string.Empty).Trim(),
                    StartHealth = track.StartHealth,
                    EndHealth = track.EndHealth,
                    Status = track.Status,
                    Accuracy = track.Accuracy,
                    MaxCombo = track.MaxCombo,
                    EnvironmentJson = track.EnvironmentJson ?? string.Empty,
                    EvidenceJson = track.EvidenceJson ?? string.Empty,
                    InvalidReason = track.InvalidReason ?? string.Empty,
                });
            }

            var normalisedRun = new CourseRunRecord
            {
                RunId = run.RunId,
                DefinitionId = run.DefinitionId,
                DefinitionContentVersion = (run.DefinitionContentVersion ?? string.Empty).Trim(),
                RuleVersion = Math.Max(1, run.RuleVersion),
                Status = run.Status,
                StartedAtMs = run.StartedAtMs,
                CompletedAtMs = run.CompletedAtMs,
                CurrentTrackIndex = Math.Max(0, run.CurrentTrackIndex),
                InitialHealth = run.InitialHealth,
                FinalHealth = run.FinalHealth,
                OverallAccuracy = run.OverallAccuracy,
                AchievedGrade = run.AchievedGrade ?? string.Empty,
                EnvironmentJson = run.EnvironmentJson ?? string.Empty,
                InvalidReason = run.InvalidReason ?? string.Empty,
                Tracks = orderedTracks,
            };

            string fingerprint = ComputeRunFingerprint(normalisedRun);
            var persisted = new CourseRunRecord
            {
                RunId = normalisedRun.RunId,
                DefinitionId = normalisedRun.DefinitionId,
                DefinitionContentVersion = normalisedRun.DefinitionContentVersion,
                RuleVersion = normalisedRun.RuleVersion,
                Status = normalisedRun.Status,
                StartedAtMs = normalisedRun.StartedAtMs,
                CompletedAtMs = normalisedRun.CompletedAtMs,
                CurrentTrackIndex = normalisedRun.CurrentTrackIndex,
                InitialHealth = normalisedRun.InitialHealth,
                FinalHealth = normalisedRun.FinalHealth,
                OverallAccuracy = normalisedRun.OverallAccuracy,
                AchievedGrade = normalisedRun.AchievedGrade,
                EnvironmentJson = normalisedRun.EnvironmentJson,
                InvalidReason = normalisedRun.InvalidReason,
                RelationFingerprint = fingerprint,
                Tracks = orderedTracks,
            };

            database.Write((connection, transaction) =>
            {
                using (var upsertRun = connection.CreateCommand())
                {
                    upsertRun.Transaction = transaction;
                    upsertRun.CommandText = """
                                            INSERT INTO dan_runs (
                                                run_id, definition_id, definition_content_version, rule_version,
                                                run_status, started_at_ms, completed_at_ms, current_track_index,
                                                initial_health, final_health, overall_accuracy, achieved_grade,
                                                environment_json, invalid_reason, relation_fingerprint
                                            )
                                            VALUES (
                                                $run_id, $definition_id, $definition_content_version, $rule_version,
                                                $run_status, $started_at_ms, $completed_at_ms, $current_track_index,
                                                $initial_health, $final_health, $overall_accuracy, $achieved_grade,
                                                $environment_json, $invalid_reason, $relation_fingerprint
                                            )
                                            ON CONFLICT(run_id) DO UPDATE SET
                                                definition_id = excluded.definition_id,
                                                definition_content_version = excluded.definition_content_version,
                                                rule_version = excluded.rule_version,
                                                run_status = excluded.run_status,
                                                started_at_ms = excluded.started_at_ms,
                                                completed_at_ms = excluded.completed_at_ms,
                                                current_track_index = excluded.current_track_index,
                                                initial_health = excluded.initial_health,
                                                final_health = excluded.final_health,
                                                overall_accuracy = excluded.overall_accuracy,
                                                achieved_grade = excluded.achieved_grade,
                                                environment_json = excluded.environment_json,
                                                invalid_reason = excluded.invalid_reason,
                                                relation_fingerprint = excluded.relation_fingerprint;
                                            """;
                    upsertRun.Parameters.AddWithValue("$run_id", formatGuid(persisted.RunId));
                    upsertRun.Parameters.AddWithValue("$definition_id", formatGuid(persisted.DefinitionId));
                    upsertRun.Parameters.AddWithValue("$definition_content_version", persisted.DefinitionContentVersion);
                    upsertRun.Parameters.AddWithValue("$rule_version", persisted.RuleVersion);
                    upsertRun.Parameters.AddWithValue("$run_status", (int)persisted.Status);
                    upsertRun.Parameters.AddWithValue("$started_at_ms", persisted.StartedAtMs);
                    upsertRun.Parameters.AddWithValue("$completed_at_ms", (object?)persisted.CompletedAtMs ?? DBNull.Value);
                    upsertRun.Parameters.AddWithValue("$current_track_index", persisted.CurrentTrackIndex);
                    upsertRun.Parameters.AddWithValue("$initial_health", persisted.InitialHealth);
                    upsertRun.Parameters.AddWithValue("$final_health", persisted.FinalHealth);
                    upsertRun.Parameters.AddWithValue("$overall_accuracy", (object?)persisted.OverallAccuracy ?? DBNull.Value);
                    upsertRun.Parameters.AddWithValue("$achieved_grade", persisted.AchievedGrade);
                    upsertRun.Parameters.AddWithValue("$environment_json", persisted.EnvironmentJson);
                    upsertRun.Parameters.AddWithValue("$invalid_reason", persisted.InvalidReason);
                    upsertRun.Parameters.AddWithValue("$relation_fingerprint", persisted.RelationFingerprint);
                    upsertRun.ExecuteNonQuery();
                }

                using (var deleteTracks = connection.CreateCommand())
                {
                    deleteTracks.Transaction = transaction;
                    deleteTracks.CommandText = "DELETE FROM dan_run_tracks WHERE run_id = $run_id;";
                    deleteTracks.Parameters.AddWithValue("$run_id", formatGuid(persisted.RunId));
                    deleteTracks.ExecuteNonQuery();
                }

                foreach (var track in orderedTracks)
                {
                    using var insertTrack = connection.CreateCommand();
                    insertTrack.Transaction = transaction;
                    insertTrack.CommandText = """
                                              INSERT INTO dan_run_tracks (
                                                  run_id, track_order, beatmap_md5, beatmap_id, ruleset_short_name,
                                                  score_id, score_hash, start_health, end_health, evaluation_status,
                                                  accuracy, max_combo, environment_json, evidence_json, invalid_reason
                                              )
                                              VALUES (
                                                  $run_id, $track_order, $beatmap_md5, $beatmap_id, $ruleset_short_name,
                                                  $score_id, $score_hash, $start_health, $end_health, $evaluation_status,
                                                  $accuracy, $max_combo, $environment_json, $evidence_json, $invalid_reason
                                              );
                                              """;
                    insertTrack.Parameters.AddWithValue("$run_id", formatGuid(track.RunId));
                    insertTrack.Parameters.AddWithValue("$track_order", track.TrackOrder);
                    insertTrack.Parameters.AddWithValue("$beatmap_md5", track.BeatmapMd5);
                    insertTrack.Parameters.AddWithValue("$beatmap_id", track.BeatmapId.HasValue ? formatGuid(track.BeatmapId.Value) : DBNull.Value);
                    insertTrack.Parameters.AddWithValue("$ruleset_short_name", track.RulesetShortName);
                    insertTrack.Parameters.AddWithValue("$score_id", track.ScoreId.HasValue ? formatGuid(track.ScoreId.Value) : DBNull.Value);
                    insertTrack.Parameters.AddWithValue("$score_hash", track.ScoreHash);
                    insertTrack.Parameters.AddWithValue("$start_health", track.StartHealth);
                    insertTrack.Parameters.AddWithValue("$end_health", track.EndHealth);
                    insertTrack.Parameters.AddWithValue("$evaluation_status", (int)track.Status);
                    insertTrack.Parameters.AddWithValue("$accuracy", (object?)track.Accuracy ?? DBNull.Value);
                    insertTrack.Parameters.AddWithValue("$max_combo", (object?)track.MaxCombo ?? DBNull.Value);
                    insertTrack.Parameters.AddWithValue("$environment_json", track.EnvironmentJson);
                    insertTrack.Parameters.AddWithValue("$evidence_json", track.EvidenceJson);
                    insertTrack.Parameters.AddWithValue("$invalid_reason", track.InvalidReason);
                    insertTrack.ExecuteNonQuery();
                }
            });

            return persisted;
        }

        public CourseRunRecord? GetRun(Guid runId)
        {
            if (runId == Guid.Empty)
                return null;

            return database.Read(connection => readRun(connection, runId));
        }

        public IReadOnlyList<CourseRunRecord> ListRuns(Guid? definitionId = null, CourseRunStatus? status = null, int? limit = null)
        {
            return database.Read<IReadOnlyList<CourseRunRecord>>(connection =>
            {
                var conditions = new List<string>();
                using var cmd = connection.CreateCommand();

                if (definitionId.HasValue)
                {
                    conditions.Add("definition_id = $definition_id");
                    cmd.Parameters.AddWithValue("$definition_id", formatGuid(definitionId.Value));
                }

                if (status.HasValue)
                {
                    conditions.Add("run_status = $run_status");
                    cmd.Parameters.AddWithValue("$run_status", (int)status.Value);
                }

                var sql = new StringBuilder();
                sql.Append("""
                           SELECT run_id, definition_id, definition_content_version, rule_version,
                                  run_status, started_at_ms, completed_at_ms, current_track_index,
                                  initial_health, final_health, overall_accuracy, achieved_grade,
                                  environment_json, invalid_reason, relation_fingerprint
                           FROM dan_runs
                           """);

                if (conditions.Count > 0)
                    sql.Append(" WHERE ").Append(string.Join(" AND ", conditions));

                sql.Append(" ORDER BY started_at_ms DESC, run_id ASC");

                if (limit.HasValue && limit.Value > 0)
                {
                    sql.Append(" LIMIT $limit");
                    cmd.Parameters.AddWithValue("$limit", limit.Value);
                }

                sql.Append(';');
                cmd.CommandText = sql.ToString();

                var headers = new List<CourseRunRecord>();

                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                        headers.Add(readRunHeader(reader));
                }

                if (headers.Count == 0)
                    return Array.Empty<CourseRunRecord>();

                var tracksByRun = readTracksForRuns(connection, headers.Select(h => h.RunId).ToArray());
                var results = new List<CourseRunRecord>(headers.Count);

                foreach (var header in headers)
                {
                    tracksByRun.TryGetValue(header.RunId, out var tracks);
                    results.Add(withTracks(header, tracks ?? Array.Empty<CourseRunTrackRecord>()));
                }

                return results;
            });
        }

        public bool DeleteRun(Guid runId)
        {
            if (runId == Guid.Empty)
                return false;

            return database.Write((connection, transaction) =>
            {
                using var cmd = connection.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = "DELETE FROM dan_runs WHERE run_id = $run_id;";
                cmd.Parameters.AddWithValue("$run_id", formatGuid(runId));
                return cmd.ExecuteNonQuery() > 0;
            });
        }

        public static string ComputeRunFingerprint(CourseRunRecord run)
        {
            ArgumentNullException.ThrowIfNull(run);

            var builder = new StringBuilder();
            builder.Append(formatGuid(run.RunId)).Append('|')
                   .Append(formatGuid(run.DefinitionId)).Append('|')
                   .Append(run.DefinitionContentVersion).Append('|')
                   .Append(run.RuleVersion.ToString(CultureInfo.InvariantCulture)).Append('|')
                   .Append(((int)run.Status).ToString(CultureInfo.InvariantCulture)).Append('|')
                   .Append(run.StartedAtMs.ToString(CultureInfo.InvariantCulture)).Append('|')
                   .Append(run.CompletedAtMs?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append('|')
                   .Append(run.CurrentTrackIndex.ToString(CultureInfo.InvariantCulture)).Append('|')
                   .Append(run.InitialHealth.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                   .Append(run.FinalHealth.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                   .Append(run.OverallAccuracy?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty).Append('|')
                   .Append(run.AchievedGrade).Append('|')
                   .Append(run.EnvironmentJson).Append('|')
                   .Append(run.InvalidReason);

            foreach (var track in run.Tracks.OrderBy(t => t.TrackOrder))
            {
                builder.Append('\n')
                       .Append(track.TrackOrder.ToString(CultureInfo.InvariantCulture)).Append('|')
                       .Append(track.BeatmapMd5).Append('|')
                       .Append(track.BeatmapId.HasValue ? formatGuid(track.BeatmapId.Value) : string.Empty).Append('|')
                       .Append(track.RulesetShortName).Append('|')
                       .Append(track.ScoreId.HasValue ? formatGuid(track.ScoreId.Value) : string.Empty).Append('|')
                       .Append(track.ScoreHash).Append('|')
                       .Append(track.StartHealth.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                       .Append(track.EndHealth.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                       .Append(((int)track.Status).ToString(CultureInfo.InvariantCulture)).Append('|')
                       .Append(track.Accuracy?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty).Append('|')
                       .Append(track.MaxCombo?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append('|')
                       .Append(track.EnvironmentJson).Append('|')
                       .Append(track.EvidenceJson).Append('|')
                       .Append(track.InvalidReason);
            }

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
        }

        public static bool VerifyRunFingerprint(CourseRunRecord run)
        {
            ArgumentNullException.ThrowIfNull(run);

            if (string.IsNullOrEmpty(run.RelationFingerprint))
                return false;

            return string.Equals(run.RelationFingerprint, ComputeRunFingerprint(run), StringComparison.Ordinal);
        }

        #endregion

        #region Pure-SQLite Score Associations

        /// <summary>
        /// Checks via <c>dan_run_tracks</c> whether the given <c>ScoreInfo.ID</c> belongs to any recorded Course/Dan run.
        /// </summary>
        public bool IsDanScore(Guid scoreId)
        {
            if (scoreId == Guid.Empty)
                return false;

            return database.Read(connection =>
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "SELECT 1 FROM dan_run_tracks WHERE score_id = $score_id LIMIT 1;";
                cmd.Parameters.AddWithValue("$score_id", formatGuid(scoreId));
                return cmd.ExecuteScalar() != null;
            });
        }

        /// <summary>
        /// Batch-checks which score IDs belong to any recorded Course/Dan run without per-score queries.
        /// </summary>
        public HashSet<Guid> GetDanScoreIds(IEnumerable<Guid> scoreIds)
        {
            ArgumentNullException.ThrowIfNull(scoreIds);

            var unique = scoreIds.Where(id => id != Guid.Empty).Distinct().ToArray();
            if (unique.Length == 0)
                return new HashSet<Guid>();

            return database.Read(connection =>
            {
                var matched = new HashSet<Guid>();
                const int chunk_size = 500;

                for (int offset = 0; offset < unique.Length; offset += chunk_size)
                {
                    int count = Math.Min(chunk_size, unique.Length - offset);
                    using var cmd = connection.CreateCommand();
                    var placeholders = new string[count];

                    for (int i = 0; i < count; i++)
                    {
                        string paramName = $"$id{i}";
                        placeholders[i] = paramName;
                        cmd.Parameters.AddWithValue(paramName, formatGuid(unique[offset + i]));
                    }

                    cmd.CommandText = $"SELECT DISTINCT score_id FROM dan_run_tracks WHERE score_id IN ({string.Join(",", placeholders)});";

                    using var reader = cmd.ExecuteReader();
                    while (reader.Read())
                    {
                        if (!reader.IsDBNull(0) && Guid.TryParse(reader.GetString(0), out var id))
                            matched.Add(id);
                    }
                }

                return matched;
            });
        }

        /// <summary>
        /// Returns all Course/Dan run associations for a <c>ScoreInfo.ID</c>, gracefully handling deleted definitions.
        /// </summary>
        public IReadOnlyList<CourseScoreAssociation> GetScoreAssociations(Guid scoreId)
        {
            if (scoreId == Guid.Empty)
                return Array.Empty<CourseScoreAssociation>();

            return database.Read<IReadOnlyList<CourseScoreAssociation>>(connection =>
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = """
                                  SELECT t.score_id, t.score_hash, t.run_id, r.definition_id,
                                         d.kind, d.name, d.content_version,
                                         t.track_order, r.run_status, t.evaluation_status,
                                         r.started_at_ms, r.completed_at_ms, r.definition_content_version
                                  FROM dan_run_tracks t
                                  JOIN dan_runs r ON r.run_id = t.run_id
                                  LEFT JOIN dan_definitions d ON d.definition_id = r.definition_id
                                  WHERE t.score_id = $score_id
                                  ORDER BY r.started_at_ms DESC, t.track_order ASC;
                                  """;
                cmd.Parameters.AddWithValue("$score_id", formatGuid(scoreId));

                using var reader = cmd.ExecuteReader();
                var results = new List<CourseScoreAssociation>();

                while (reader.Read())
                {
                    bool definitionDeleted = reader.IsDBNull(4);
                    string currentContentVersion = reader.IsDBNull(6) ? string.Empty : reader.GetString(6);
                    string runContentVersion = reader.GetString(12);

                    results.Add(new CourseScoreAssociation
                    {
                        ScoreId = Guid.Parse(reader.GetString(0)),
                        ScoreHash = reader.GetString(1),
                        RunId = Guid.Parse(reader.GetString(2)),
                        DefinitionId = Guid.Parse(reader.GetString(3)),
                        DefinitionKind = definitionDeleted ? null : (CourseDefinitionKind)reader.GetInt32(4),
                        DefinitionName = reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
                        DefinitionDeleted = definitionDeleted,
                        TrackOrder = reader.GetInt32(7),
                        RunStatus = (CourseRunStatus)reader.GetInt32(8),
                        TrackStatus = (CourseTrackEvaluationStatus)reader.GetInt32(9),
                        StartedAtMs = reader.GetInt64(10),
                        CompletedAtMs = reader.IsDBNull(11) ? null : reader.GetInt64(11),
                        IsOutdatedVersion = definitionDeleted || !string.Equals(currentContentVersion, runContentVersion, StringComparison.Ordinal),
                    });
                }

                return results;
            });
        }

        /// <summary>
        /// Reconciles a stored run's linked track scores against an external score lookup (e.g. Realm)
        /// without throwing or mutating when beatmaps or scores have been deleted.
        /// </summary>
        public CourseRunScoreVerification ReconcileScoreAvailability(Guid runId, Func<Guid, CourseScoreLookupResult?> scoreLookup)
        {
            ArgumentNullException.ThrowIfNull(scoreLookup);

            var run = GetRun(runId);
            if (run == null)
            {
                return new CourseRunScoreVerification
                {
                    RunId = runId,
                    RunExists = false,
                    FingerprintValid = false,
                    Tracks = Array.Empty<CourseTrackScoreVerification>(),
                    AllLinkedTracksVerified = false,
                };
            }

            bool fingerprintValid = VerifyRunFingerprint(run);
            var trackVerifications = new List<CourseTrackScoreVerification>(run.Tracks.Count);
            bool allLinkedVerified = fingerprintValid;

            foreach (var track in run.Tracks)
            {
                if (!track.ScoreId.HasValue)
                {
                    trackVerifications.Add(new CourseTrackScoreVerification
                    {
                        TrackOrder = track.TrackOrder,
                        ScoreId = null,
                        ScoreExists = false,
                        BeatmapExists = false,
                        HashMatches = false,
                        BeatmapMatches = false,
                    });
                    continue;
                }

                var liveScore = scoreLookup(track.ScoreId.Value);
                bool scoreExists = liveScore != null;
                bool beatmapExists = liveScore?.BeatmapExists ?? false;
                bool hashMatches = liveScore != null
                                   && !string.IsNullOrEmpty(track.ScoreHash)
                                   && string.Equals(track.ScoreHash, liveScore.ScoreHash.Trim(), StringComparison.OrdinalIgnoreCase);
                bool beatmapMatches = liveScore != null
                                      && !string.IsNullOrEmpty(track.BeatmapMd5)
                                      && string.Equals(track.BeatmapMd5, liveScore.BeatmapMd5.Trim(), StringComparison.OrdinalIgnoreCase);

                var item = new CourseTrackScoreVerification
                {
                    TrackOrder = track.TrackOrder,
                    ScoreId = track.ScoreId,
                    ScoreExists = scoreExists,
                    BeatmapExists = beatmapExists,
                    HashMatches = hashMatches,
                    BeatmapMatches = beatmapMatches,
                };

                if (!item.IsVerified)
                    allLinkedVerified = false;

                trackVerifications.Add(item);
            }

            return new CourseRunScoreVerification
            {
                RunId = runId,
                RunExists = true,
                FingerprintValid = fingerprintValid,
                Tracks = trackVerifications,
                AllLinkedTracksVerified = allLinkedVerified,
            };
        }

        #endregion

        #region Player Dan Progress

        public PlayerDanProgressRecord UpsertPlayerProgress(PlayerDanProgressRecord progress)
        {
            ArgumentNullException.ThrowIfNull(progress);

            if (string.IsNullOrWhiteSpace(progress.PlayerKey))
                throw new ArgumentException("PlayerKey must be non-empty.", nameof(progress));

            if (progress.DefinitionId == Guid.Empty)
                throw new ArgumentException("DefinitionId must be non-empty.", nameof(progress));

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var saved = new PlayerDanProgressRecord
            {
                PlayerKey = progress.PlayerKey.Trim(),
                DefinitionId = progress.DefinitionId,
                RuleVersion = Math.Max(1, progress.RuleVersion),
                Unlocked = progress.Unlocked,
                HighestGrade = progress.HighestGrade ?? string.Empty,
                HighestGradeRank = progress.HighestGradeRank,
                BestRunId = progress.BestRunId,
                UnlockedAtMs = progress.UnlockedAtMs,
                UpdatedAtMs = progress.UpdatedAtMs > 0 ? progress.UpdatedAtMs : nowMs,
                BadgeId = progress.BadgeId ?? string.Empty,
            };

            database.Write((connection, transaction) =>
            {
                using var cmd = connection.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = """
                                  INSERT INTO player_dan_progress (
                                      player_key, definition_id, rule_version, unlocked,
                                      highest_grade, highest_grade_rank, best_run_id,
                                      unlocked_at_ms, updated_at_ms, badge_id
                                  )
                                  VALUES (
                                      $player_key, $definition_id, $rule_version, $unlocked,
                                      $highest_grade, $highest_grade_rank, $best_run_id,
                                      $unlocked_at_ms, $updated_at_ms, $badge_id
                                  )
                                  ON CONFLICT(player_key, definition_id) DO UPDATE SET
                                      rule_version = excluded.rule_version,
                                      unlocked = excluded.unlocked,
                                      highest_grade = excluded.highest_grade,
                                      highest_grade_rank = excluded.highest_grade_rank,
                                      best_run_id = excluded.best_run_id,
                                      unlocked_at_ms = excluded.unlocked_at_ms,
                                      updated_at_ms = excluded.updated_at_ms,
                                      badge_id = excluded.badge_id;
                                  """;
                cmd.Parameters.AddWithValue("$player_key", saved.PlayerKey);
                cmd.Parameters.AddWithValue("$definition_id", formatGuid(saved.DefinitionId));
                cmd.Parameters.AddWithValue("$rule_version", saved.RuleVersion);
                cmd.Parameters.AddWithValue("$unlocked", saved.Unlocked ? 1 : 0);
                cmd.Parameters.AddWithValue("$highest_grade", saved.HighestGrade);
                cmd.Parameters.AddWithValue("$highest_grade_rank", saved.HighestGradeRank);
                cmd.Parameters.AddWithValue("$best_run_id", saved.BestRunId.HasValue ? formatGuid(saved.BestRunId.Value) : DBNull.Value);
                cmd.Parameters.AddWithValue("$unlocked_at_ms", (object?)saved.UnlockedAtMs ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$updated_at_ms", saved.UpdatedAtMs);
                cmd.Parameters.AddWithValue("$badge_id", saved.BadgeId);
                cmd.ExecuteNonQuery();
            });

            return saved;
        }

        public PlayerDanProgressRecord? GetPlayerProgress(string playerKey, Guid definitionId)
        {
            if (string.IsNullOrWhiteSpace(playerKey) || definitionId == Guid.Empty)
                return null;

            return database.Read(connection =>
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = """
                                  SELECT player_key, definition_id, rule_version, unlocked,
                                         highest_grade, highest_grade_rank, best_run_id,
                                         unlocked_at_ms, updated_at_ms, badge_id
                                  FROM player_dan_progress
                                  WHERE player_key = $player_key AND definition_id = $definition_id;
                                  """;
                cmd.Parameters.AddWithValue("$player_key", playerKey.Trim());
                cmd.Parameters.AddWithValue("$definition_id", formatGuid(definitionId));

                using var reader = cmd.ExecuteReader();
                return reader.Read() ? readProgress(reader) : null;
            });
        }

        public IReadOnlyList<PlayerDanProgressRecord> ListPlayerProgress(string playerKey, bool unlockedOnly = false)
        {
            if (string.IsNullOrWhiteSpace(playerKey))
                return Array.Empty<PlayerDanProgressRecord>();

            return database.Read<IReadOnlyList<PlayerDanProgressRecord>>(connection =>
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = unlockedOnly
                    ? """
                      SELECT player_key, definition_id, rule_version, unlocked,
                             highest_grade, highest_grade_rank, best_run_id,
                             unlocked_at_ms, updated_at_ms, badge_id
                      FROM player_dan_progress
                      WHERE player_key = $player_key AND unlocked = 1
                      ORDER BY updated_at_ms DESC, definition_id ASC;
                      """
                    : """
                      SELECT player_key, definition_id, rule_version, unlocked,
                             highest_grade, highest_grade_rank, best_run_id,
                             unlocked_at_ms, updated_at_ms, badge_id
                      FROM player_dan_progress
                      WHERE player_key = $player_key
                      ORDER BY updated_at_ms DESC, definition_id ASC;
                      """;
                cmd.Parameters.AddWithValue("$player_key", playerKey.Trim());

                using var reader = cmd.ExecuteReader();
                var list = new List<PlayerDanProgressRecord>();

                while (reader.Read())
                    list.Add(readProgress(reader));

                return list;
            });
        }

        public bool DeletePlayerProgress(string playerKey, Guid definitionId)
        {
            if (string.IsNullOrWhiteSpace(playerKey) || definitionId == Guid.Empty)
                return false;

            return database.Write((connection, transaction) =>
            {
                using var cmd = connection.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = "DELETE FROM player_dan_progress WHERE player_key = $player_key AND definition_id = $definition_id;";
                cmd.Parameters.AddWithValue("$player_key", playerKey.Trim());
                cmd.Parameters.AddWithValue("$definition_id", formatGuid(definitionId));
                return cmd.ExecuteNonQuery() > 0;
            });
        }

        #endregion

        #region Dan Badges

        public DanBadgeRecord UpsertBadge(DanBadgeRecord badge)
        {
            ArgumentNullException.ThrowIfNull(badge);

            if (string.IsNullOrWhiteSpace(badge.PlayerKey))
                throw new ArgumentException("PlayerKey must be non-empty.", nameof(badge));

            if (string.IsNullOrWhiteSpace(badge.BadgeId))
                throw new ArgumentException("BadgeId must be non-empty.", nameof(badge));

            if (badge.DefinitionId == Guid.Empty)
                throw new ArgumentException("DefinitionId must be non-empty.", nameof(badge));

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var saved = new DanBadgeRecord
            {
                BadgeId = badge.BadgeId.Trim(),
                PlayerKey = badge.PlayerKey.Trim(),
                DefinitionId = badge.DefinitionId,
                Grade = badge.Grade ?? string.Empty,
                DisplayName = badge.DisplayName ?? string.Empty,
                DisplayState = badge.DisplayState,
                AwardedRunId = badge.AwardedRunId,
                AwardedAtMs = badge.AwardedAtMs,
                UpdatedAtMs = badge.UpdatedAtMs > 0 ? badge.UpdatedAtMs : nowMs,
                MetadataJson = badge.MetadataJson ?? string.Empty,
            };

            database.Write((connection, transaction) =>
            {
                using var cmd = connection.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = """
                                  INSERT INTO dan_badges (
                                      player_key, badge_id, definition_id, grade, display_name,
                                      display_state, awarded_run_id, awarded_at_ms, updated_at_ms, metadata_json
                                  )
                                  VALUES (
                                      $player_key, $badge_id, $definition_id, $grade, $display_name,
                                      $display_state, $awarded_run_id, $awarded_at_ms, $updated_at_ms, $metadata_json
                                  )
                                  ON CONFLICT(player_key, badge_id) DO UPDATE SET
                                      definition_id = excluded.definition_id,
                                      grade = excluded.grade,
                                      display_name = excluded.display_name,
                                      display_state = excluded.display_state,
                                      awarded_run_id = excluded.awarded_run_id,
                                      awarded_at_ms = excluded.awarded_at_ms,
                                      updated_at_ms = excluded.updated_at_ms,
                                      metadata_json = excluded.metadata_json;
                                  """;
                cmd.Parameters.AddWithValue("$player_key", saved.PlayerKey);
                cmd.Parameters.AddWithValue("$badge_id", saved.BadgeId);
                cmd.Parameters.AddWithValue("$definition_id", formatGuid(saved.DefinitionId));
                cmd.Parameters.AddWithValue("$grade", saved.Grade);
                cmd.Parameters.AddWithValue("$display_name", saved.DisplayName);
                cmd.Parameters.AddWithValue("$display_state", (int)saved.DisplayState);
                cmd.Parameters.AddWithValue("$awarded_run_id", saved.AwardedRunId.HasValue ? formatGuid(saved.AwardedRunId.Value) : DBNull.Value);
                cmd.Parameters.AddWithValue("$awarded_at_ms", (object?)saved.AwardedAtMs ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$updated_at_ms", saved.UpdatedAtMs);
                cmd.Parameters.AddWithValue("$metadata_json", saved.MetadataJson);
                cmd.ExecuteNonQuery();
            });

            return saved;
        }

        public DanBadgeRecord? GetBadge(string playerKey, string badgeId)
        {
            if (string.IsNullOrWhiteSpace(playerKey) || string.IsNullOrWhiteSpace(badgeId))
                return null;

            return database.Read(connection =>
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = """
                                  SELECT player_key, badge_id, definition_id, grade, display_name,
                                         display_state, awarded_run_id, awarded_at_ms, updated_at_ms, metadata_json
                                  FROM dan_badges
                                  WHERE player_key = $player_key AND badge_id = $badge_id;
                                  """;
                cmd.Parameters.AddWithValue("$player_key", playerKey.Trim());
                cmd.Parameters.AddWithValue("$badge_id", badgeId.Trim());

                using var reader = cmd.ExecuteReader();
                return reader.Read() ? readBadge(reader) : null;
            });
        }

        public IReadOnlyList<DanBadgeRecord> ListBadges(string playerKey, Guid? definitionId = null, DanBadgeDisplayState? state = null)
        {
            if (string.IsNullOrWhiteSpace(playerKey))
                return Array.Empty<DanBadgeRecord>();

            return database.Read<IReadOnlyList<DanBadgeRecord>>(connection =>
            {
                using var cmd = connection.CreateCommand();
                var conditions = new List<string> { "player_key = $player_key" };
                cmd.Parameters.AddWithValue("$player_key", playerKey.Trim());

                if (definitionId.HasValue)
                {
                    conditions.Add("definition_id = $definition_id");
                    cmd.Parameters.AddWithValue("$definition_id", formatGuid(definitionId.Value));
                }

                if (state.HasValue)
                {
                    conditions.Add("display_state = $display_state");
                    cmd.Parameters.AddWithValue("$display_state", (int)state.Value);
                }

                cmd.CommandText = $"""
                                   SELECT player_key, badge_id, definition_id, grade, display_name,
                                          display_state, awarded_run_id, awarded_at_ms, updated_at_ms, metadata_json
                                   FROM dan_badges
                                   WHERE {string.Join(" AND ", conditions)}
                                   ORDER BY updated_at_ms DESC, badge_id ASC;
                                   """;

                using var reader = cmd.ExecuteReader();
                var list = new List<DanBadgeRecord>();

                while (reader.Read())
                    list.Add(readBadge(reader));

                return list;
            });
        }

        public bool DeleteBadge(string playerKey, string badgeId)
        {
            if (string.IsNullOrWhiteSpace(playerKey) || string.IsNullOrWhiteSpace(badgeId))
                return false;

            return database.Write((connection, transaction) =>
            {
                using var cmd = connection.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = "DELETE FROM dan_badges WHERE player_key = $player_key AND badge_id = $badge_id;";
                cmd.Parameters.AddWithValue("$player_key", playerKey.Trim());
                cmd.Parameters.AddWithValue("$badge_id", badgeId.Trim());
                return cmd.ExecuteNonQuery() > 0;
            });
        }

        #endregion

        #region Helpers


        private static IReadOnlyList<CourseTrackEntry> normaliseTracks(IReadOnlyList<CourseTrackEntry> tracks)
        {
            if (tracks == null || tracks.Count == 0)
                throw new ArgumentException("A Course/Dan definition must contain at least one track.", nameof(tracks));

            var ordered = tracks.OrderBy(t => t.Order).ToArray();
            var result = new CourseTrackEntry[ordered.Length];

            for (int i = 0; i < ordered.Length; i++)
            {
                var source = ordered[i];
                string md5 = (source.BeatmapMd5 ?? string.Empty).Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(md5))
                    throw new ArgumentException($"Track at index {i} must specify a non-empty BeatmapMd5.", nameof(tracks));

                result[i] = new CourseTrackEntry
                {
                    Order = i,
                    BeatmapMd5 = md5,
                    BeatmapId = source.BeatmapId,
                    RulesetShortName = (source.RulesetShortName ?? string.Empty).Trim(),
                    TitleSnapshot = source.TitleSnapshot ?? string.Empty,
                    ArtistSnapshot = source.ArtistSnapshot ?? string.Empty,
                    DifficultyNameSnapshot = source.DifficultyNameSnapshot ?? string.Empty,
                    MapperSnapshot = source.MapperSnapshot ?? string.Empty,
                    KeyCount = Math.Max(0, source.KeyCount),
                    MinAccuracy = source.MinAccuracy,
                    ExtraRequirementsJson = source.ExtraRequirementsJson ?? string.Empty,
                };
            }

            return result;
        }

        private static CourseDefinition readDefinition(SqliteDataReader reader)
        {
            string tracksJson = reader.GetString(4);
            string envJson = reader.GetString(5);

            var tracks = JsonSerializer.Deserialize<List<CourseTrackEntry>>(tracksJson, json_options) ?? new List<CourseTrackEntry>();
            var env = string.IsNullOrWhiteSpace(envJson)
                ? null
                : JsonSerializer.Deserialize<CourseEnvironmentSnapshot>(envJson, json_options);

            return new CourseDefinition
            {
                Id = Guid.Parse(reader.GetString(0)),
                Kind = (CourseDefinitionKind)reader.GetInt32(1),
                Name = reader.GetString(2),
                Description = reader.GetString(3),
                Tracks = tracks,
                Environment = env,
                IntermissionPolicy = (CourseIntermissionPolicy)reader.GetInt32(6),
                IntermissionCountdownSeconds = reader.GetInt32(7),
                RuleVersion = reader.GetInt32(8),
                ContentVersion = reader.GetString(9),
                CoverBeatmapMd5 = reader.GetString(10),
                RequirementsJson = reader.GetString(11),
                CreatedAtMs = reader.GetInt64(12),
                UpdatedAtMs = reader.GetInt64(13),
            };
        }

        private static CourseRunRecord? readRun(SqliteConnection connection, Guid runId)
        {
            CourseRunRecord? header;

            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = """
                                  SELECT run_id, definition_id, definition_content_version, rule_version,
                                         run_status, started_at_ms, completed_at_ms, current_track_index,
                                         initial_health, final_health, overall_accuracy, achieved_grade,
                                         environment_json, invalid_reason, relation_fingerprint
                                  FROM dan_runs
                                  WHERE run_id = $run_id;
                                  """;
                cmd.Parameters.AddWithValue("$run_id", formatGuid(runId));

                using var reader = cmd.ExecuteReader();
                if (!reader.Read())
                    return null;

                header = readRunHeader(reader);
            }

            var tracksByRun = readTracksForRuns(connection, new[] { runId });
            tracksByRun.TryGetValue(runId, out var tracks);
            return withTracks(header, tracks ?? Array.Empty<CourseRunTrackRecord>());
        }

        private static CourseRunRecord readRunHeader(SqliteDataReader reader) => new CourseRunRecord
        {
            RunId = Guid.Parse(reader.GetString(0)),
            DefinitionId = Guid.Parse(reader.GetString(1)),
            DefinitionContentVersion = reader.GetString(2),
            RuleVersion = reader.GetInt32(3),
            Status = (CourseRunStatus)reader.GetInt32(4),
            StartedAtMs = reader.GetInt64(5),
            CompletedAtMs = reader.IsDBNull(6) ? null : reader.GetInt64(6),
            CurrentTrackIndex = reader.GetInt32(7),
            InitialHealth = reader.GetDouble(8),
            FinalHealth = reader.GetDouble(9),
            OverallAccuracy = reader.IsDBNull(10) ? null : reader.GetDouble(10),
            AchievedGrade = reader.GetString(11),
            EnvironmentJson = reader.GetString(12),
            InvalidReason = reader.GetString(13),
            RelationFingerprint = reader.GetString(14),
        };

        private static Dictionary<Guid, IReadOnlyList<CourseRunTrackRecord>> readTracksForRuns(SqliteConnection connection, Guid[] runIds)
        {
            var grouped = new Dictionary<Guid, List<CourseRunTrackRecord>>();
            const int chunk_size = 500;

            for (int offset = 0; offset < runIds.Length; offset += chunk_size)
            {
                int count = Math.Min(chunk_size, runIds.Length - offset);
                using var cmd = connection.CreateCommand();
                var placeholders = new string[count];

                for (int i = 0; i < count; i++)
                {
                    string paramName = $"$r{i}";
                    placeholders[i] = paramName;
                    cmd.Parameters.AddWithValue(paramName, formatGuid(runIds[offset + i]));
                }

                cmd.CommandText = $"""
                                   SELECT run_id, track_order, beatmap_md5, beatmap_id, ruleset_short_name,
                                          score_id, score_hash, start_health, end_health, evaluation_status,
                                          accuracy, max_combo, environment_json, evidence_json, invalid_reason
                                   FROM dan_run_tracks
                                   WHERE run_id IN ({string.Join(",", placeholders)})
                                   ORDER BY run_id ASC, track_order ASC;
                                   """;

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    var track = new CourseRunTrackRecord
                    {
                        RunId = Guid.Parse(reader.GetString(0)),
                        TrackOrder = reader.GetInt32(1),
                        BeatmapMd5 = reader.GetString(2),
                        BeatmapId = reader.IsDBNull(3) ? null : Guid.Parse(reader.GetString(3)),
                        RulesetShortName = reader.GetString(4),
                        ScoreId = reader.IsDBNull(5) ? null : Guid.Parse(reader.GetString(5)),
                        ScoreHash = reader.GetString(6),
                        StartHealth = reader.GetDouble(7),
                        EndHealth = reader.GetDouble(8),
                        Status = (CourseTrackEvaluationStatus)reader.GetInt32(9),
                        Accuracy = reader.IsDBNull(10) ? null : reader.GetDouble(10),
                        MaxCombo = reader.IsDBNull(11) ? null : reader.GetInt32(11),
                        EnvironmentJson = reader.GetString(12),
                        EvidenceJson = reader.GetString(13),
                        InvalidReason = reader.GetString(14),
                    };

                    if (!grouped.TryGetValue(track.RunId, out var list))
                    {
                        list = new List<CourseRunTrackRecord>();
                        grouped[track.RunId] = list;
                    }

                    list.Add(track);
                }
            }

            return grouped.ToDictionary(kvp => kvp.Key, kvp => (IReadOnlyList<CourseRunTrackRecord>)kvp.Value);
        }

        private static CourseRunRecord withTracks(CourseRunRecord header, IReadOnlyList<CourseRunTrackRecord> tracks) => new CourseRunRecord
        {
            RunId = header.RunId,
            DefinitionId = header.DefinitionId,
            DefinitionContentVersion = header.DefinitionContentVersion,
            RuleVersion = header.RuleVersion,
            Status = header.Status,
            StartedAtMs = header.StartedAtMs,
            CompletedAtMs = header.CompletedAtMs,
            CurrentTrackIndex = header.CurrentTrackIndex,
            InitialHealth = header.InitialHealth,
            FinalHealth = header.FinalHealth,
            OverallAccuracy = header.OverallAccuracy,
            AchievedGrade = header.AchievedGrade,
            EnvironmentJson = header.EnvironmentJson,
            InvalidReason = header.InvalidReason,
            RelationFingerprint = header.RelationFingerprint,
            Tracks = tracks,
        };

        private static PlayerDanProgressRecord readProgress(SqliteDataReader reader) => new PlayerDanProgressRecord
        {
            PlayerKey = reader.GetString(0),
            DefinitionId = Guid.Parse(reader.GetString(1)),
            RuleVersion = reader.GetInt32(2),
            Unlocked = reader.GetInt32(3) != 0,
            HighestGrade = reader.GetString(4),
            HighestGradeRank = reader.GetInt32(5),
            BestRunId = reader.IsDBNull(6) ? null : Guid.Parse(reader.GetString(6)),
            UnlockedAtMs = reader.IsDBNull(7) ? null : reader.GetInt64(7),
            UpdatedAtMs = reader.GetInt64(8),
            BadgeId = reader.GetString(9),
        };

        private static DanBadgeRecord readBadge(SqliteDataReader reader) => new DanBadgeRecord
        {
            PlayerKey = reader.GetString(0),
            BadgeId = reader.GetString(1),
            DefinitionId = Guid.Parse(reader.GetString(2)),
            Grade = reader.GetString(3),
            DisplayName = reader.GetString(4),
            DisplayState = (DanBadgeDisplayState)reader.GetInt32(5),
            AwardedRunId = reader.IsDBNull(6) ? null : Guid.Parse(reader.GetString(6)),
            AwardedAtMs = reader.IsDBNull(7) ? null : reader.GetInt64(7),
            UpdatedAtMs = reader.GetInt64(8),
            MetadataJson = reader.GetString(9),
        };

        private static string formatGuid(Guid id) => id.ToString("N");

        #endregion
    }
}
