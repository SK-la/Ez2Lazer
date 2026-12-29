// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// #417 step 3: one row of the dedicated song select score leaderboard.
    /// </summary>
    /// <param name="Rank">1-based position in the displayed order.</param>
    /// <param name="Mode">BMS play mode stored on the score.</param>
    /// <param name="Grade">BMS DJ LEVEL computed from the score, not the stored osu <see cref="ScoreInfo.Rank"/>.</param>
    /// <param name="Lamp">The exact clear lamp when available for this score.</param>
    /// <param name="Player">Player name, or empty when unknown.</param>
    /// <param name="Mods">Mod acronyms of the play.</param>
    /// <param name="Score">Total score (EX SCORE for BMS).</param>
    internal readonly record struct BmsScoreLeaderboardRow(int Rank, BmsPlayMode Mode, string Grade, BmsClearLamp? Lamp, string Player, string Mods, long Score);

    /// <summary>
    /// #417 step 3: score lookups and row building for the dedicated song select leaderboard.
    /// Local scores are read the same way as the SCORE DATA panel (by beatmap hash and the BMS ruleset).
    /// Sorting uses the song select wedge sort modes, and the selected-mods filter uses the wedge default exact acronym match.
    /// </summary>
    internal static class BmsScoreLeaderboardQuery
    {
        private const string bms_ruleset_short_name = "bms";

        /// <summary>
        /// The beatmap of the selected chart, detached, or null when it is not in the database.
        /// </summary>
        public static BeatmapInfo? FindBeatmap(RealmAccess? realm, Guid beatmapId, string pathKey, bool byBeatmapId)
        {
            return realm?.Run(r =>
            {
                BeatmapInfo? beatmap;

                if (byBeatmapId)
                {
                    if (beatmapId == Guid.Empty)
                        return null;

                    beatmap = r.Find<BeatmapInfo>(beatmapId);
                }
                else
                {
                    if (string.IsNullOrEmpty(pathKey))
                        return null;

                    var bmsRuleset = r.Find<RulesetInfo>(bms_ruleset_short_name);
                    if (bmsRuleset == null)
                        return null;

                    beatmap = r.All<BeatmapInfo>().FirstOrDefault(b => b.MD5Hash == pathKey && b.Ruleset == bmsRuleset);
                }

                if (beatmap == null || beatmap.Ruleset.ShortName != bms_ruleset_short_name)
                    return null;

                return beatmap.Detach();
            });
        }

        /// <summary>
        /// Locally saved BMS scores of the beatmap, filtered by the selected mods when <paramref name="selectedMods"/> is not null,
        /// and ordered by <paramref name="sorting"/>.
        /// </summary>
        public static List<ScoreInfo> GetLocalScores(RealmAccess? realm, BeatmapInfo beatmap, LeaderboardSortMode sorting, IReadOnlyList<Mod>? selectedMods)
        {
            if (realm == null)
                return new List<ScoreInfo>();

            string hash = beatmap.Hash;

            var scores = realm.Run(r => r.All<ScoreInfo>()
                                         .Where(s => s.BeatmapHash == hash)
                                         .ToArray()
                                         .Where(s => s.Ruleset.ShortName == bms_ruleset_short_name && !s.DeletePending)
                                         .Select(s => s.Detach())
                                         .ToList());

            return SortAndFilter(scores, sorting, selectedMods);
        }

        /// <summary>
        /// Applies the selected-mods filter (exact mod acronym set, as the wedge does by default) and the sort mode.
        /// </summary>
        public static List<ScoreInfo> SortAndFilter(IEnumerable<ScoreInfo> scores, LeaderboardSortMode sorting, IReadOnlyList<Mod>? selectedMods)
        {
            IEnumerable<ScoreInfo> result = scores;

            if (selectedMods != null)
            {
                var selected = selectedMods.Select(m => m.Acronym).ToHashSet();
                result = result.Where(s => selected.SetEquals(s.Mods.Select(m => m.Acronym)));
            }

            return result.OrderByCriteria(sorting).ToList();
        }

        public static List<BmsScoreLeaderboardRow> BuildRows(IReadOnlyList<ScoreInfo> scores)
        {
            var rows = new List<BmsScoreLeaderboardRow>(scores.Count);

            for (int i = 0; i < scores.Count; i++)
            {
                var score = scores[i];
                string mods = string.Join(" ", score.Mods.Select(m => m.Acronym).Where(a => a != "NM"));
                BmsClearLamp? lamp = BmsPlayOutcomeCache.TryGet(score, out var outcome) ? outcome.Lamp : null;

                rows.Add(new BmsScoreLeaderboardRow(
                    Rank: i + 1,
                    Mode: PlayModeOf(score),
                    Grade: GradeOf(score),
                    Lamp: lamp,
                    Player: score.User.Username,
                    Mods: mods,
                    Score: score.TotalScore));
            }

            return rows;
        }

        public static BmsPlayMode PlayModeOf(ScoreInfo score)
            => DrawableBMSRuleset.ResolveStoredMode(score);

        /// <summary>
        /// BMS DJ LEVEL of a score. Uses the EX SCORE rate from the judgement counts, as the SCORE DATA panel does,
        /// and falls back to the score accuracy with the same BMS thresholds. Never uses the stored osu rank.
        /// </summary>
        public static string GradeOf(ScoreInfo score)
        {
            var stats = score.Statistics;
            int perfect = stats.GetValueOrDefault(HitResult.Perfect);
            int great = stats.GetValueOrDefault(HitResult.Great);
            int judged = perfect + great
                                 + stats.GetValueOrDefault(HitResult.Good) + stats.GetValueOrDefault(HitResult.Ok)
                                 + stats.GetValueOrDefault(HitResult.Meh) + stats.GetValueOrDefault(HitResult.Poor)
                                 + stats.GetValueOrDefault(HitResult.Miss);

            double rate = judged > 0 ? (perfect * 2 + great) / (judged * 2d) : score.Accuracy;

            return BmsScoreRankExtensions.FromExRate(Math.Clamp(rate, 0, 1)).GetDisplayName();
        }
    }
}
