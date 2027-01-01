// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Database;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Local play-count and last-played timestamps used by dedicated BMS song select sorting and grouping.
    /// </summary>
    public sealed class BmsPlayStatsSnapshot
    {
        public static BmsPlayStatsSnapshot Empty { get; } = new BmsPlayStatsSnapshot(
            new Dictionary<string, PlayStats>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<Guid, PlayStats>());

        private readonly IReadOnlyDictionary<string, PlayStats> byHash;
        private readonly IReadOnlyDictionary<Guid, PlayStats> byBeatmapId;

        public BmsPlayStatsSnapshot(
            IReadOnlyDictionary<string, PlayStats> byHash,
            IReadOnlyDictionary<Guid, PlayStats> byBeatmapId)
        {
            this.byHash = byHash;
            this.byBeatmapId = byBeatmapId;
        }

        public static BmsPlayStatsSnapshot Load(RealmAccess? realm)
        {
            if (realm == null)
                return Empty;

            return realm.Run(r =>
            {
                var hashStats = new Dictionary<string, PlayStats>(StringComparer.OrdinalIgnoreCase);
                var idStats = new Dictionary<Guid, PlayStats>();

                foreach (ScoreInfo score in r.All<ScoreInfo>())
                {
                    if (score.DeletePending || score.Ruleset.ShortName != BMSRuleset.SHORT_NAME)
                        continue;

                    long playedAt = score.Date.ToUnixTimeMilliseconds();

                    if (!string.IsNullOrEmpty(score.BeatmapHash))
                        hashStats[score.BeatmapHash] = merge(hashStats.GetValueOrDefault(score.BeatmapHash), playedAt);

                    Guid beatmapId = score.BeatmapInfo?.ID ?? Guid.Empty;

                    if (beatmapId != Guid.Empty)
                        idStats[beatmapId] = merge(idStats.GetValueOrDefault(beatmapId), playedAt);
                }

                return new BmsPlayStatsSnapshot(hashStats, idStats);
            });
        }

        public int GetPlayCount(BmsSongSelectEntry entry)
        {
            if (entry.Bar is BmsSongPackBar pack)
            {
                int total = 0;

                foreach (BmsChartSummary difficulty in pack.Difficulties)
                    total += getStats(difficulty).PlayCount;

                return total;
            }

            return entry.Summary != null ? getStats(entry.Summary).PlayCount : 0;
        }

        public long GetLastPlayedUnixMs(BmsSongSelectEntry entry)
        {
            if (entry.Bar is BmsSongPackBar pack)
            {
                long latest = 0;

                foreach (BmsChartSummary difficulty in pack.Difficulties)
                    latest = Math.Max(latest, getStats(difficulty).LastPlayedUnixMs);

                return latest;
            }

            return entry.Summary != null ? getStats(entry.Summary).LastPlayedUnixMs : 0;
        }

        private PlayStats getStats(BmsChartSummary summary)
        {
            PlayStats hashStats = string.IsNullOrEmpty(summary.ContentHash)
                ? default
                : byHash.GetValueOrDefault(summary.ContentHash);
            PlayStats idStats = byBeatmapId.GetValueOrDefault(summary.BeatmapId);

            return new PlayStats(
                Math.Max(hashStats.PlayCount, idStats.PlayCount),
                Math.Max(hashStats.LastPlayedUnixMs, idStats.LastPlayedUnixMs));
        }

        private static PlayStats merge(PlayStats current, long playedAt)
            => new PlayStats(current.PlayCount + 1, Math.Max(current.LastPlayedUnixMs, playedAt));

        public readonly record struct PlayStats(int PlayCount, long LastPlayedUnixMs);
    }
}
