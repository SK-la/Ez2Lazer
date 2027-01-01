// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using Microsoft.Data.Sqlite;
using osu.Framework.Logging;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering
{
    /// <summary>
    /// Evaluates the dedicated song-select filter/favourite SQL commands against the Backbeat chart pool.
    /// The Backbeat index has no filter database of its own, so the charts of the active pool are projected
    /// into an in-memory database with the same song / score / information layout the local commands use.
    /// </summary>
    internal sealed class BmsBackbeatCommandQuery
    {
        private readonly Lock sync = new Lock();
        private readonly Dictionary<string, BmsBackbeatIndexedBundle> bundlesByKey = new Dictionary<string, BmsBackbeatIndexedBundle>(StringComparer.OrdinalIgnoreCase);
        private SqliteConnection? connection;
        private string? builtRevision;

        /// <summary>Returns the Backbeat charts matching <paramref name="whereClause"/>, ordered by content key.</summary>
        public IReadOnlyList<BmsBackbeatIndexedBundle> Execute(IReadOnlyList<BmsBackbeatIndexedBundle> bundles, string whereClause, IReadOnlyCollection<int>? keyCounts, BmsBarContext context)
        {
            lock (sync)
            {
                try
                {
                    ensureBuilt(bundles, context);

                    if (connection == null)
                        return Array.Empty<BmsBackbeatIndexedBundle>();

                    using var cmd = connection.CreateCommand();
                    var keyCondition = new List<string>();

                    if (keyCounts is { Count: > 0 })
                    {
                        int index = 0;

                        foreach (int keyCount in keyCounts)
                        {
                            string parameterName = $"$key{index++}";
                            keyCondition.Add(parameterName);
                            cmd.Parameters.AddWithValue(parameterName, keyCount);
                        }
                    }

                    string keySql = keyCondition.Count == 0 ? string.Empty : $" AND song.mode IN ({string.Join(", ", keyCondition)})";
                    cmd.CommandText = $@"
WITH custom AS (
    {BmsFilterSchema.SelectDistinctSha256(whereClause.Contains("scorelog.", StringComparison.OrdinalIgnoreCase))}{whereClause}
)
SELECT custom.sha256
FROM custom
INNER JOIN song ON custom.sha256 = song.sha256
WHERE 1 = 1
{keySql}
ORDER BY custom.sha256;";

                    var result = new List<BmsBackbeatIndexedBundle>();
                    var seen = new HashSet<string>(StringComparer.Ordinal);

                    using var reader = cmd.ExecuteReader();

                    while (reader.Read())
                    {
                        string key = reader.GetString(0);

                        if (bundlesByKey.TryGetValue(key, out BmsBackbeatIndexedBundle? bundle) && seen.Add(bundle.BundleId))
                            result.Add(bundle);
                    }

                    return result;
                }
                catch (SqliteException ex)
                {
                    Logger.Log($"[BMS] Backbeat SQL filter failed: {ex.Message} | WHERE {whereClause}", LoggingTarget.Runtime, LogLevel.Important);
                    return Array.Empty<BmsBackbeatIndexedBundle>();
                }
            }
        }

        private void ensureBuilt(IReadOnlyList<BmsBackbeatIndexedBundle> bundles, BmsBarContext context)
        {
            string revision = computeRevision(bundles, context);

            if (connection != null && revision == builtRevision)
                return;

            connection?.Dispose();
            connection = null;
            builtRevision = null;

            try
            {
                connection = new SqliteConnection("Data Source=:memory:");
                connection.Open();
                bundlesByKey.Clear();

                execute(BmsFilterSchema.CREATE_SONG);
                execute(BmsFilterSchema.CREATE_SCORE);
                execute(BmsFilterSchema.CREATE_SCORELOG);
                execute(BmsFilterSchema.CREATE_INFORMATION);

                using var transaction = connection.BeginTransaction();

                using var songCmd = connection.CreateCommand();
                songCmd.Transaction = transaction;
                songCmd.CommandText = @"
    INSERT OR REPLACE INTO song (md5, sha256, title, subtitle, genre, artist, subartist, path, folder, parent, level, difficulty, mode, notes, favorite, maxbpm, minbpm, length, date, adddate)
    VALUES ($md5, $sha256, $title, '', '', $artist, '', $path, '', '', $level, 0, $mode, $notes, 0, $bpm, $bpm, $length, 0, $adddate);";

                using var scoreCmd = connection.CreateCommand();
                scoreCmd.Transaction = transaction;
                scoreCmd.CommandText = @"
    INSERT OR REPLACE INTO score (sha256, mode, clear, playcount, clearcount, epg, lpg, egr, lgr, egd, lgd, ebd, lbd, epr, lpr, ems, lms, notes, combo, minbp, avgjudge, date)
    VALUES ($sha256, $mode, $clear, $playcount, $clearcount, $pg, $pg, $gr, $gr, 0, 0, 0, 0, 0, 0, 0, 0, $notes, 0, $minbp, 2147483647, 0);";

                using var infoCmd = connection.CreateCommand();
                infoCmd.Transaction = transaction;
                infoCmd.CommandText = @"
    INSERT OR REPLACE INTO information (sha256, n, ln, s, ls, total, density, peakdensity, enddensity, mainbpm)
    VALUES ($sha256, $notes, 0, 0, 0, 0, $density, $peakdensity, $enddensity, $bpm);";

                foreach (BmsBackbeatIndexedBundle bundle in bundles)
                {
                    string key = contentKey(bundle);

                    if (!bundlesByKey.TryAdd(key, bundle))
                        continue;

                    BmsChartSummary summary = bundle.ToChartSummary();
                    bool hasLamp = context.LampStore.TryGetRecord(summary.BeatmapId, out BmsLampRecord lamp);
                    int notes = hasLamp && lamp.TotalNotes > 0 ? lamp.TotalNotes : 1;

                    songCmd.Parameters.Clear();
                    songCmd.Parameters.AddWithValue("$md5", bundle.Md5);
                    songCmd.Parameters.AddWithValue("$sha256", key);
                    songCmd.Parameters.AddWithValue("$title", bundle.Title);
                    songCmd.Parameters.AddWithValue("$artist", bundle.Artist);
                    songCmd.Parameters.AddWithValue("$path", summary.FileName);
                    songCmd.Parameters.AddWithValue("$level", bundle.PlayLevel);
                    songCmd.Parameters.AddWithValue("$mode", bundle.KeyCount);
                    songCmd.Parameters.AddWithValue("$notes", notes);
                    songCmd.Parameters.AddWithValue("$bpm", (int)Math.Round(summary.Bpm));
                    songCmd.Parameters.AddWithValue("$length", (int)Math.Round(summary.Duration));
                    songCmd.Parameters.AddWithValue("$adddate", bundle.UpdatedUtcTicks <= 0 ? 0 : new DateTimeOffset(bundle.UpdatedUtcTicks, TimeSpan.Zero).ToUnixTimeSeconds());
                    songCmd.ExecuteNonQuery();

                    scoreCmd.Parameters.Clear();
                    scoreCmd.Parameters.AddWithValue("$sha256", key);
                    scoreCmd.Parameters.AddWithValue("$mode", bundle.KeyCount);
                    scoreCmd.Parameters.AddWithValue("$clear", hasLamp ? (int)lamp.Lamp : (int)BmsClearLamp.NoPlay);
                    scoreCmd.Parameters.AddWithValue("$playcount", hasLamp ? 1 : 0);
                    scoreCmd.Parameters.AddWithValue("$clearcount", hasLamp && lamp.Lamp >= BmsClearLamp.Normal ? 1 : 0);
                    scoreCmd.Parameters.AddWithValue("$pg", hasLamp ? lamp.PerfectGreatCount : 0);
                    scoreCmd.Parameters.AddWithValue("$gr", hasLamp ? lamp.GreatCount : 0);
                    scoreCmd.Parameters.AddWithValue("$notes", notes);
                    scoreCmd.Parameters.AddWithValue("$minbp", hasLamp ? (lamp.MinBp >= 0 ? lamp.MinBp : lamp.MissCount + lamp.BadCount) : 0);
                    scoreCmd.ExecuteNonQuery();

                    double density = 0;
                    double peakDensity = 0;
                    double endDensity = 0;

                    if (context.Analytics.TryGet(summary.PathKey, out var analytics))
                    {
                        density = analytics.AvgKps ?? 0;
                        peakDensity = analytics.MaxKps ?? 0;
                        endDensity = analytics.SunnySR ?? 0;
                    }

                    infoCmd.Parameters.Clear();
                    infoCmd.Parameters.AddWithValue("$sha256", key);
                    infoCmd.Parameters.AddWithValue("$notes", notes);
                    infoCmd.Parameters.AddWithValue("$density", density);
                    infoCmd.Parameters.AddWithValue("$peakdensity", peakDensity);
                    infoCmd.Parameters.AddWithValue("$enddensity", endDensity);
                    infoCmd.Parameters.AddWithValue("$bpm", summary.Bpm);
                    infoCmd.ExecuteNonQuery();
                }

                transaction.Commit();
                builtRevision = revision;
            }
            catch
            {
                // Drop the incomplete projection so a failed rebuild does not keep a half-built database alive.
                connection?.Dispose();
                connection = null;
                bundlesByKey.Clear();
                throw;
            }
        }

        private static string contentKey(BmsBackbeatIndexedBundle bundle)
        {
            if (!string.IsNullOrEmpty(bundle.Sha256))
                return bundle.Sha256;

            if (!string.IsNullOrEmpty(bundle.Md5))
                return bundle.Md5;

            return $"backbeat:{bundle.BundleId}";
        }

        private static string computeRevision(IReadOnlyList<BmsBackbeatIndexedBundle> bundles, BmsBarContext context)
        {
            var hash = new HashCode();
            hash.Add(bundles.Count);

            foreach (BmsBackbeatIndexedBundle bundle in bundles)
            {
                hash.Add(bundle.BundleId, StringComparer.Ordinal);
                hash.Add(bundle.Revision, StringComparer.Ordinal);
                BmsChartSummary summary = bundle.ToChartSummary();

                if (context.LampStore.TryGetRecord(summary.BeatmapId, out BmsLampRecord lamp))
                {
                    hash.Add(lamp.Lamp);
                    hash.Add(lamp.UpdatedAtUnixMs);
                }

                if (context.Analytics.TryGet(summary.PathKey, out var analytics))
                {
                    hash.Add(analytics.AvgKps);
                    hash.Add(analytics.MaxKps);
                    hash.Add(analytics.SunnySR);
                }
            }

            return hash.ToHashCode().ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private void execute(string sql)
        {
            using var cmd = connection!.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
    }
}
