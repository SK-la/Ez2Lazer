// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Database;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering
{
    internal readonly record struct BmsSongRow(
        string Md5,
        string Sha256,
        string Title,
        string Subtitle,
        string Genre,
        string Artist,
        string Subartist,
        string Path,
        string Folder,
        int Level,
        int Difficulty,
        int Mode,
        int Notes,
        int Favorite,
        int MaxBpm,
        int MinBpm,
        int Length);

    internal readonly record struct BmsScoreRow(
        string Sha256,
        int Mode,
        int Clear,
        int Playcount,
        int Clearcount,
        int Epg,
        int Lpg,
        int Egr,
        int Lgr,
        int Notes,
        int Combo,
        int Minbp);

    internal static class BmsScoreSchemaBuilder
    {
        internal static int ComputeMinBp(IReadOnlyDictionary<HitResult, int> statistics)
            => statistics.GetValueOrDefault(HitResult.Meh)
               + statistics.GetValueOrDefault(HitResult.Miss)
               + statistics.GetValueOrDefault(HitResult.Poor);

        internal static int GetCombo(ScoreInfo? score)
            => score?.MaxCombo ?? 0;

        public static (
            IReadOnlyList<BmsSongRow> songs,
            IReadOnlyList<BmsScoreRow> scores,
            IReadOnlyList<BmsInformationRow> informations)
            Build(
                IEnumerable<BMSChartCache> charts,
                IReadOnlyDictionary<Guid, BmsLampRecord> lampsByBeatmapId,
                RealmAccess realm,
                BmsAnalyticsSqliteRepository? analytics)
        {
            var songs = new List<BmsSongRow>();
            var scores = new List<BmsScoreRow>();
            var informations = new List<BmsInformationRow>();

            // song/score/information are keyed by content sha256, so duplicate content (the same chart
            // copied into several folders or tables) collapses to one row; later entries win.
            var songIndices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var scoreIndices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var informationIndices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var chart in charts)
            {
                string pathKey = string.IsNullOrEmpty(chart.Md5Hash)
                    ? BmsPathKeys.ComputeChartPathKey(chart.FullPath)
                    : chart.Md5Hash;

                string sha256 = !string.IsNullOrEmpty(chart.ContentSha256)
                    ? chart.ContentSha256
                    : pathKey;
                string md5 = !string.IsNullOrEmpty(chart.ContentMd5)
                    ? chart.ContentMd5
                    : pathKey.Length >= 32
                        ? pathKey[..32]
                        : pathKey;

                replaceOrAdd(songs, songIndices, sha256, new BmsSongRow(
                    md5,
                    sha256,
                    chart.Title,
                    chart.SubTitle,
                    chart.Genre,
                    chart.Artist,
                    chart.SubArtist,
                    chart.FileName,
                    chart.FolderPath,
                    chart.PlayLevel,
                    chart.Rank,
                    chart.KeyCount,
                    Math.Max(1, chart.TotalNotes),
                    0,
                    (int)Math.Round(chart.MaxBpm > 0 ? chart.MaxBpm : chart.Bpm),
                    (int)Math.Round(chart.MinBpm),
                    (int)Math.Round(chart.Duration)));

                replaceOrAdd(scores, scoreIndices, sha256, buildScoreRow(chart, sha256, pathKey, lampsByBeatmapId, realm));

                BmsInformationRow information = BmsInformationBuilder.Build(chart, sha256, realm, analytics);
                replaceOrAdd(informations, informationIndices, information.Sha256, information);
            }

            return (songs, scores, informations);
        }

        private static void replaceOrAdd<T>(List<T> rows, Dictionary<string, int> indices, string key, T row)
        {
            if (indices.TryGetValue(key, out int existing))
            {
                rows[existing] = row;
                return;
            }

            indices[key] = rows.Count;
            rows.Add(row);
        }

        private static BmsScoreRow buildScoreRow(
            BMSChartCache chart,
            string contentSha256,
            string pathKey,
            IReadOnlyDictionary<Guid, BmsLampRecord> lampsByBeatmapId,
            RealmAccess realm)
        {
            int clear = (int)BmsClearLamp.NoPlay;
            int playcount = 0;
            int clearcount = 0;
            int epg = 0, lpg = 0, egr = 0, lgr = 0;
            int notes = Math.Max(1, chart.TotalNotes);
            int combo = 0;
            int minbp = 0;

            var best = BmsLocalScoreQueries.GetBestLocalScore(realm, pathKey);

            if (best != null)
            {
                playcount = 1;
                epg = best.Statistics.GetValueOrDefault(HitResult.Perfect);
                egr = best.Statistics.GetValueOrDefault(HitResult.Great);
                lgr = best.Statistics.GetValueOrDefault(HitResult.Good);
                lpg = epg;
                minbp = ComputeMinBp(best.Statistics);
                combo = GetCombo(best);
                clear = best.Accuracy >= 0.95 ? (int)BmsClearLamp.Normal : (int)BmsClearLamp.Failed;
                if (clear >= (int)BmsClearLamp.Normal)
                    clearcount = 1;
            }

            Guid beatmapId = BmsChartIdentity.CreateBeatmapId(chart.FullPath);

            if (lampsByBeatmapId.TryGetValue(beatmapId, out var lamp))
            {
                clear = (int)lamp.Lamp;
                playcount = Math.Max(playcount, 1);
                lpg = lamp.PerfectGreatCount;
                epg = lamp.PerfectGreatCount;
                egr = lamp.GreatCount;
                lgr = lamp.GoodCount;
                if (lamp.MinBp >= 0)
                    minbp = lamp.MinBp;
                else if (best == null)
                    minbp = lamp.MissCount + lamp.BadCount;
                if (clear >= (int)BmsClearLamp.Normal)
                    clearcount = 1;
            }

            return new BmsScoreRow(contentSha256, chart.KeyCount, clear, playcount, clearcount, epg, lpg, egr, lgr, notes, combo, minbp);
        }
    }
}
