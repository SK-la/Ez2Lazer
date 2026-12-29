// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Scoring;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BMS
{
    /// <summary>
    /// Local score lookups for BMS beatmaps indexed by their path key and content hash.
    /// </summary>
    internal static class BmsLocalScoreQueries
    {
        private const string bms_ruleset_short_name = BMSRuleset.SHORT_NAME;

        /// <summary>
        /// Looks up the best local BMS score by stable chart content hash (<see cref="BeatmapInfo.Hash"/>),
        /// independent of file path.
        /// </summary>
        public static ScoreInfo? GetBestLocalScoreByContentHash(RealmAccess realm, string contentHash)
        {
            if (string.IsNullOrEmpty(contentHash))
                return null;

            return realm.Run(r =>
            {
                ScoreInfo? best = r.All<ScoreInfo>()
                                   .Where(s => s.BeatmapHash == contentHash)
                                   .ToArray()
                                   .Where(s => s.Ruleset.ShortName == bms_ruleset_short_name && !s.DeletePending)
                                   .OrderByDescending(s => s.TotalScore)
                                   .FirstOrDefault();
                return best?.Detach();
            });
        }

        public static List<ScoreInfo> GetTopLocalScoresByContentHash(RealmAccess realm, string contentHash, int take = 5)
        {
            if (string.IsNullOrEmpty(contentHash))
                return new List<ScoreInfo>();

            return realm.Run(r => r.All<ScoreInfo>()
                                   .Where(s => s.BeatmapHash == contentHash)
                                   .ToArray()
                                   .Where(s => s.Ruleset.ShortName == bms_ruleset_short_name && !s.DeletePending)
                                   .OrderByDescending(s => s.TotalScore)
                                   .Take(take)
                                   .Select(s => s.Detach())
                                   .ToList());
        }

        public static int CountLocalScoresByContentHash(RealmAccess? realm, string contentHash)
        {
            if (realm == null || string.IsNullOrEmpty(contentHash))
                return 0;

            return realm.Run(r => r.All<ScoreInfo>()
                                   .Where(s => s.BeatmapHash == contentHash)
                                   .ToArray()
                                   .Count(s => s.Ruleset.ShortName == bms_ruleset_short_name && !s.DeletePending));
        }

        public static string? GetContentHashForBeatmapId(RealmAccess? realm, Guid beatmapId)
        {
            if (realm == null || beatmapId == Guid.Empty)
                return null;

            return realm.Run(r => r.Find<BeatmapInfo>(beatmapId)?.Hash);
        }

        public static ScoreInfo? GetBestLocalScore(RealmAccess realm, string beatmapPathKey)
        {
            if (string.IsNullOrEmpty(beatmapPathKey))
                return null;

            return realm.Run(r =>
            {
                var bmsRuleset = r.Find<RulesetInfo>(bms_ruleset_short_name);
                if (bmsRuleset == null)
                    return null;

                BeatmapInfo? bm = r.All<BeatmapInfo>()
                                   .FirstOrDefault(b => b.MD5Hash == beatmapPathKey && b.Ruleset == bmsRuleset);

                ScoreInfo? best = bm == null
                    ? null
                    : r.All<ScoreInfo>()
                       .Where(s => s.BeatmapHash == bm.Hash)
                       .ToArray()
                       .Where(s => s.Ruleset.ShortName == bms_ruleset_short_name && !s.DeletePending)
                       .OrderByDescending(s => s.TotalScore)
                       .FirstOrDefault();
                return best?.Detach();
            });
        }

        public static ScoreInfo? GetBestLocalScoreForBeatmapId(RealmAccess realm, Guid beatmapId)
        {
            if (beatmapId == Guid.Empty)
                return null;

            return realm.Run(r =>
            {
                BeatmapInfo? beatmap = r.Find<BeatmapInfo>(beatmapId);
                if (beatmap == null || beatmap.Ruleset.ShortName != bms_ruleset_short_name)
                    return null;

                ScoreInfo? best = r.All<ScoreInfo>()
                                   .Where(s => s.BeatmapHash == beatmap.Hash)
                                   .ToArray()
                                   .Where(s => s.Ruleset.ShortName == bms_ruleset_short_name && !s.DeletePending)
                                   .OrderByDescending(s => s.TotalScore)
                                   .FirstOrDefault();
                return best?.Detach();
            });
        }

        public static List<ScoreInfo> GetTopLocalScores(RealmAccess realm, string beatmapPathKey, int take = 5)
        {
            if (string.IsNullOrEmpty(beatmapPathKey))
                return new List<ScoreInfo>();

            return realm.Run(r =>
            {
                var bmsRuleset = r.Find<RulesetInfo>(bms_ruleset_short_name);
                if (bmsRuleset == null)
                    return new List<ScoreInfo>();

                BeatmapInfo? bm = r.All<BeatmapInfo>()
                                   .FirstOrDefault(b => b.MD5Hash == beatmapPathKey && b.Ruleset == bmsRuleset);
                if (bm == null)
                    return new List<ScoreInfo>();

                return r.All<ScoreInfo>()
                        .Where(s => s.BeatmapHash == bm.Hash)
                        .ToArray()
                        .Where(s => s.Ruleset.ShortName == bms_ruleset_short_name && !s.DeletePending)
                        .OrderByDescending(s => s.TotalScore)
                        .Take(take)
                        .Select(s => s.Detach())
                        .ToList();
            });
        }

        /// <summary>
        /// Number of locally saved (not deleted) BMS scores for the chart with the given path key.
        /// Returns 0 when the realm is unavailable.
        /// </summary>
        public static int CountLocalScores(RealmAccess? realm, string beatmapPathKey)
        {
            if (realm == null || string.IsNullOrEmpty(beatmapPathKey))
                return 0;

            return realm.Run(r =>
            {
                var bmsRuleset = r.Find<RulesetInfo>(bms_ruleset_short_name);
                if (bmsRuleset == null)
                    return 0;

                BeatmapInfo? bm = r.All<BeatmapInfo>()
                                   .FirstOrDefault(b => b.MD5Hash == beatmapPathKey && b.Ruleset == bmsRuleset);
                if (bm == null)
                    return 0;

                return r.All<ScoreInfo>()
                        .Where(s => s.BeatmapHash == bm.Hash)
                        .ToArray()
                        .Count(s => s.Ruleset.ShortName == bms_ruleset_short_name && !s.DeletePending);
            });
        }

        /// <summary>
        /// Number of locally saved (not deleted) BMS scores for the beatmap with the given id (used for Backbeat charts).
        /// Returns 0 when the realm is unavailable.
        /// </summary>
        public static int CountLocalScoresForBeatmapId(RealmAccess? realm, Guid beatmapId)
        {
            if (realm == null || beatmapId == Guid.Empty)
                return 0;

            return realm.Run(r =>
            {
                BeatmapInfo? beatmap = r.Find<BeatmapInfo>(beatmapId);
                if (beatmap == null || beatmap.Ruleset.ShortName != bms_ruleset_short_name)
                    return 0;

                return r.All<ScoreInfo>()
                        .Where(s => s.BeatmapHash == beatmap.Hash)
                        .ToArray()
                        .Count(s => s.Ruleset.ShortName == bms_ruleset_short_name && !s.DeletePending);
            });
        }
    }

    /// <summary>
    /// Clear lamp colours for BMS song select; maps osu <see cref="ScoreRank"/> to lamp hues (not BMS lamp tier names).
    /// </summary>
    internal static class BmsClearLampColour
    {
        public static Color4 ForBestScore(ScoreInfo? best)
        {
            if (best == null)
                return no_play;

            return ForRank(best.Rank);
        }

        public static Color4 ForRank(ScoreRank rank)
        {
            switch (rank)
            {
                case ScoreRank.F:
                    return new Color4(0.92f, 0.22f, 0.22f, 1f);

                case ScoreRank.D:
                    return new Color4(0.55f, 0.38f, 0.28f, 1f);

                case ScoreRank.C:
                    return new Color4(0.28f, 0.48f, 0.92f, 1f);

                case ScoreRank.B:
                    return new Color4(0.32f, 0.78f, 0.42f, 1f);

                case ScoreRank.A:
                    return new Color4(0.95f, 0.86f, 0.22f, 1f);

                case ScoreRank.S:
                case ScoreRank.SH:
                    return new Color4(1f, 0.62f, 0.12f, 1f);

                case ScoreRank.X:
                case ScoreRank.XH:
                    return new Color4(0.22f, 0.92f, 0.92f, 1f);

                default:
                    return new Color4(0.5f, 0.5f, 0.5f, 1f);
            }
        }

        private static readonly Color4 no_play = new Color4(0.25f, 0.25f, 0.25f, 1f);
    }
}
