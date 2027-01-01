// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using Microsoft.Data.Sqlite;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    /// <summary>
    /// Declares the five Course/Dan tables stored inside the shared <c>ez-local-profile.sqlite</c> database
    /// (schema v5). Pure SQLite: does not alter Realm schema or duplicate full score records.
    /// </summary>
    internal static class EzCourseDanSchema
    {
        public static void Ensure(SqliteConnection connection)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                              CREATE TABLE IF NOT EXISTS dan_definitions (
                                  definition_id TEXT PRIMARY KEY NOT NULL,
                                  kind INTEGER NOT NULL DEFAULT 0,
                                  name TEXT NOT NULL,
                                  description TEXT NOT NULL DEFAULT '',
                                  tracks_json TEXT NOT NULL,
                                  environment_json TEXT NOT NULL DEFAULT '',
                                  intermission_policy INTEGER NOT NULL DEFAULT 0,
                                  intermission_countdown_sec INTEGER NOT NULL DEFAULT 0,
                                  rule_version INTEGER NOT NULL DEFAULT 1,
                                  content_version TEXT NOT NULL,
                                  cover_beatmap_md5 TEXT NOT NULL DEFAULT '',
                                  requirements_json TEXT NOT NULL DEFAULT '',
                                  created_at_ms INTEGER NOT NULL,
                                  updated_at_ms INTEGER NOT NULL
                              );
                              CREATE INDEX IF NOT EXISTS idx_dan_definitions_kind_updated
                                  ON dan_definitions(kind, updated_at_ms DESC);
                              CREATE INDEX IF NOT EXISTS idx_dan_definitions_content_version
                                  ON dan_definitions(content_version);

                              CREATE TABLE IF NOT EXISTS dan_runs (
                                  run_id TEXT PRIMARY KEY NOT NULL,
                                  definition_id TEXT NOT NULL,
                                  definition_content_version TEXT NOT NULL,
                                  rule_version INTEGER NOT NULL DEFAULT 1,
                                  run_status INTEGER NOT NULL,
                                  started_at_ms INTEGER NOT NULL,
                                  completed_at_ms INTEGER NULL,
                                  current_track_index INTEGER NOT NULL DEFAULT 0,
                                  initial_health REAL NOT NULL DEFAULT 1.0,
                                  final_health REAL NOT NULL DEFAULT 0.0,
                                  overall_accuracy REAL NULL,
                                  achieved_grade TEXT NOT NULL DEFAULT '',
                                  environment_json TEXT NOT NULL DEFAULT '',
                                  invalid_reason TEXT NOT NULL DEFAULT '',
                                  relation_fingerprint TEXT NOT NULL DEFAULT ''
                              );
                              CREATE INDEX IF NOT EXISTS idx_dan_runs_definition_started
                                  ON dan_runs(definition_id, started_at_ms DESC);
                              CREATE INDEX IF NOT EXISTS idx_dan_runs_status_started
                                  ON dan_runs(run_status, started_at_ms DESC);

                              CREATE TABLE IF NOT EXISTS dan_run_tracks (
                                  run_id TEXT NOT NULL,
                                  track_order INTEGER NOT NULL,
                                  beatmap_md5 TEXT NOT NULL,
                                  beatmap_id TEXT NULL,
                                  ruleset_short_name TEXT NOT NULL DEFAULT '',
                                  score_id TEXT NULL,
                                  score_hash TEXT NOT NULL DEFAULT '',
                                  start_health REAL NOT NULL,
                                  end_health REAL NOT NULL,
                                  evaluation_status INTEGER NOT NULL,
                                  accuracy REAL NULL,
                                  max_combo INTEGER NULL,
                                  environment_json TEXT NOT NULL DEFAULT '',
                                  evidence_json TEXT NOT NULL DEFAULT '',
                                  invalid_reason TEXT NOT NULL DEFAULT '',
                                  PRIMARY KEY (run_id, track_order),
                                  FOREIGN KEY (run_id) REFERENCES dan_runs(run_id) ON DELETE CASCADE
                              );
                              CREATE INDEX IF NOT EXISTS idx_dan_run_tracks_score_id
                                  ON dan_run_tracks(score_id) WHERE score_id IS NOT NULL;
                              CREATE INDEX IF NOT EXISTS idx_dan_run_tracks_beatmap_md5
                                  ON dan_run_tracks(beatmap_md5);

                              CREATE TABLE IF NOT EXISTS player_dan_progress (
                                  player_key TEXT NOT NULL,
                                  definition_id TEXT NOT NULL,
                                  rule_version INTEGER NOT NULL DEFAULT 1,
                                  unlocked INTEGER NOT NULL DEFAULT 0,
                                  highest_grade TEXT NOT NULL DEFAULT '',
                                  highest_grade_rank INTEGER NOT NULL DEFAULT 0,
                                  best_run_id TEXT NULL,
                                  unlocked_at_ms INTEGER NULL,
                                  updated_at_ms INTEGER NOT NULL,
                                  badge_id TEXT NOT NULL DEFAULT '',
                                  PRIMARY KEY (player_key, definition_id)
                              );
                              CREATE INDEX IF NOT EXISTS idx_player_dan_progress_player
                                  ON player_dan_progress(player_key, unlocked, updated_at_ms DESC);

                              CREATE TABLE IF NOT EXISTS dan_badges (
                                  player_key TEXT NOT NULL,
                                  badge_id TEXT NOT NULL,
                                  definition_id TEXT NOT NULL,
                                  grade TEXT NOT NULL DEFAULT '',
                                  display_name TEXT NOT NULL DEFAULT '',
                                  display_state INTEGER NOT NULL DEFAULT 0,
                                  awarded_run_id TEXT NULL,
                                  awarded_at_ms INTEGER NULL,
                                  updated_at_ms INTEGER NOT NULL,
                                  metadata_json TEXT NOT NULL DEFAULT '',
                                  PRIMARY KEY (player_key, badge_id)
                              );
                              CREATE INDEX IF NOT EXISTS idx_dan_badges_player_definition
                                  ON dan_badges(player_key, definition_id);
                              CREATE INDEX IF NOT EXISTS idx_dan_badges_player_state
                                  ON dan_badges(player_key, display_state);
                              """;
            cmd.ExecuteNonQuery();
        }
    }
}
