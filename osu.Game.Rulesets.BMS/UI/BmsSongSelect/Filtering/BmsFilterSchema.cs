// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using Microsoft.Data.Sqlite;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering
{
    /// <summary>
    /// SQLite layouts aligned with beatoraja song / score / scorelog / information tables
    /// so <c>folder/default.json</c> WHERE clauses resolve without missing columns.
    /// </summary>
    internal static class BmsFilterSchema
    {
        public const string CREATE_SONG = @"
CREATE TABLE IF NOT EXISTS song (
    md5 TEXT,
    sha256 TEXT PRIMARY KEY,
    title TEXT,
    subtitle TEXT,
    genre TEXT,
    artist TEXT,
    subartist TEXT,
    path TEXT,
    folder TEXT,
    parent TEXT,
    level INTEGER,
    difficulty INTEGER,
    mode INTEGER,
    notes INTEGER,
    favorite INTEGER,
    maxbpm INTEGER,
    minbpm INTEGER,
    length INTEGER,
    date INTEGER,
    adddate INTEGER
);
CREATE INDEX IF NOT EXISTS idx_song_mode_sha256 ON song(mode, sha256);";

        public const string CREATE_SCORE = @"
CREATE TABLE IF NOT EXISTS score (
    sha256 TEXT PRIMARY KEY,
    mode INTEGER,
    clear INTEGER,
    playcount INTEGER,
    clearcount INTEGER,
    epg INTEGER,
    lpg INTEGER,
    egr INTEGER,
    lgr INTEGER,
    egd INTEGER,
    lgd INTEGER,
    ebd INTEGER,
    lbd INTEGER,
    epr INTEGER,
    lpr INTEGER,
    ems INTEGER,
    lms INTEGER,
    notes INTEGER,
    combo INTEGER,
    minbp INTEGER,
    avgjudge INTEGER,
    date INTEGER
);
CREATE INDEX IF NOT EXISTS idx_score_clear_sha256 ON score(clear, sha256);
CREATE INDEX IF NOT EXISTS idx_score_playcount_sha256 ON score(playcount, sha256);";

        public const string CREATE_SCORELOG = @"
CREATE TABLE IF NOT EXISTS scorelog (
    sha256 TEXT,
    mode INTEGER,
    clear INTEGER,
    playcount INTEGER,
    clearcount INTEGER,
    epg INTEGER,
    lpg INTEGER,
    egr INTEGER,
    lgr INTEGER,
    notes INTEGER,
    combo INTEGER,
    minbp INTEGER,
    date INTEGER
);";

        public const string CREATE_INFORMATION = @"
CREATE TABLE IF NOT EXISTS information (
    sha256 TEXT PRIMARY KEY,
    n INTEGER,
    ln INTEGER,
    s INTEGER,
    ls INTEGER,
    total REAL,
    density REAL,
    peakdensity REAL,
    enddensity REAL,
    mainbpm REAL
);";

        public static bool HasRequiredTables(SqliteConnection connection)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('song', 'score', 'scorelog', 'information');";
            return Convert.ToInt32(command.ExecuteScalar()) == 4;
        }

        /// <summary>
        /// Mirrors beatoraja song database accessor join shape.
        /// Note: This query template intentionally ends with "WHERE " to allow dynamic condition appending.
        /// </summary>
        public static string SelectDistinctSha256(bool includeScoreLog)
        {
            string scoreLogJoin = includeScoreLog ? "LEFT OUTER JOIN scorelog ON score.sha256 = scorelog.sha256" : string.Empty;

            return $@"
SELECT DISTINCT song.sha256
FROM song
LEFT OUTER JOIN information ON song.sha256 = information.sha256
LEFT OUTER JOIN score ON song.sha256 = score.sha256
{scoreLogJoin}
WHERE ";
        }
    }
}
