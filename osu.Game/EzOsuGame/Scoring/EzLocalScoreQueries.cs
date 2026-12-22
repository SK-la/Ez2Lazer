// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.Scoring
{
    public static class EzLocalScoreQueries
    {
        private static readonly LeaderboardModImpactUnit default_mod_impact_unit = LeaderboardModImpactUnit.CreateDefault();

        /// <summary>Legacy cosmetic Mod whitelist for <see cref="GameplayModsMatch"/>.</summary>
        public static readonly HashSet<Type> COSMETIC_GHOST_MOD_TYPES = new HashSet<Type>
        {
            typeof(ModClassic),
            typeof(ModScoreV2),
            typeof(ModAccuracyChallenge),
            typeof(ModDifficultyAdjust),
            typeof(ModFailCondition),
            typeof(ModMirror),
            typeof(ModNoFail),
            typeof(ModPerfect),
        };

        /// <summary>
        /// 返回当前谱面规则集下的本地成绩（含无 <c>.osr</c> 元数据但磁盘有 replay 的项）。
        /// 能否构建时间线由 EzScoreTimelineBuilder.TryBuild（GetScore().Replay 门槛）过滤。
        /// </summary>
        public static List<ScoreInfo> GetLocalScoresWithReplay(RealmAccess realm, BeatmapInfo beatmap, RulesetInfo ruleset)
        {
            ArgumentNullException.ThrowIfNull(beatmap);
            ArgumentNullException.ThrowIfNull(ruleset);

            return realm.Run(r =>
            {
                var liveBeatmap = r.Find<BeatmapInfo>(beatmap.ID);

                if (liveBeatmap == null)
                    return new List<ScoreInfo>();

                // 与选歌界面一致：走 BeatmapInfo.Scores 关联，避免 BeatmapHash 字段不一致时漏成绩。
                return liveBeatmap.Scores
                                  .AsEnumerable()
                                  .Where(s => s.Ruleset.ShortName == ruleset.ShortName && !s.DeletePending)
                                  .Select(s => s.Detach())
                                  .ToList();
            });
        }

        public static IEnumerable<ScoreInfo> FilterByMods(IEnumerable<ScoreInfo> scores, Mod[] currentMods, EzScoreModFilter filter)
            => FilterByMods(scores, currentMods, filter, default_mod_impact_unit);

        internal static IEnumerable<ScoreInfo> FilterByMods(
            IEnumerable<ScoreInfo> scores,
            Mod[] currentMods,
            EzScoreModFilter filter,
            LeaderboardModImpactUnit modImpactUnit)
        {
            if (filter == EzScoreModFilter.Any)
                return scores;

            return scores.Where(s => modImpactUnit.ModsMatch(s.Mods, currentMods, LeaderboardModFilter.All));
        }

        public static bool ModsMatch(Mod[] left, Mod[] right) => modsMatch(left, right);

        /// <summary>
        /// 成绩列表「只看当前 Mod」的本地过滤口径：未选中 Mod 时只留无 Mod 成绩，否则 acronym 集合完全相等。
        /// </summary>
        /// <remarks>
        /// 与 <c>LeaderboardManager</c> 的 Local 分支一致。
        /// </remarks>
        public static bool MatchesExactMods(Mod[] scoreMods, IReadOnlyList<Mod> selectedMods)
        {
            if (selectedMods.Count == 0)
                return scoreMods.Length == 0;

            return selectedMods.Select(m => m.Acronym).ToHashSet().SetEquals(scoreMods.Select(m => m.Acronym));
        }

        public static bool JudgeModeMatches(int scoreJudgeMode, EzEnumJudgeMode? selectedJudgeMode, LeaderboardModFilter filter)
        {
            if (!filter.HasFlag(LeaderboardModFilter.Difficulty) || selectedJudgeMode == null)
                return true;

            int effectiveScoreMode = scoreJudgeMode < 0 ? (int)EzEnumJudgeMode.Lazer : scoreJudgeMode;
            return effectiveScoreMode == (int)selectedJudgeMode.Value;
        }

        /// <summary>Legacy acronym-only Mod matching helper.</summary>
        public static bool GameplayModsMatch(Mod[] left, Mod[] right)
        {
            static bool isIgnored(Mod mod) =>
                mod is UnknownMod || COSMETIC_GHOST_MOD_TYPES.Any(type => type.IsInstanceOfType(mod));

            static IEnumerable<string> gameplayAcronyms(Mod[] mods) =>
                mods.Where(mod => !isIgnored(mod))
                    .OrderBy(mod => mod.Acronym)
                    .Select(mod => mod.Acronym);

            return gameplayAcronyms(left).SequenceEqual(gameplayAcronyms(right));
        }

        public static ScoreInfo? PickBest(IEnumerable<ScoreInfo> scores, EzScoreRaceMetric metric)
        {
            if (metric == EzScoreRaceMetric.TheoreticalMaxScore)
                return null;

            var ordered = EzScoreRaceMetricOrdering.ApplyMetricOrdering(
                scores,
                metric,
                s => s.TotalScore,
                s => s.Accuracy,
                s => s.MaxCombo,
                GetMissCount);

            if (metric == EzScoreRaceMetric.TotalScore)
                return ordered.ThenByDescending(s => s.Date).FirstOrDefault();

            return ordered.FirstOrDefault();
        }

        public static List<ScoreInfo> GetTopByTotalScore(IEnumerable<ScoreInfo> scores, int take)
        {
            return scores.OrderByDescending(s => s.TotalScore)
                         .ThenByDescending(s => s.Date)
                         .Take(take)
                         .ToList();
        }

        /// <summary>
        /// 角逐 ghost 候选：先按 Mod 过滤，再取 Top N（禁止先 Top 再 Filter）。
        /// </summary>
        public static List<ScoreInfo> SelectGhostCandidates(
            IEnumerable<ScoreInfo> scores,
            Mod[] currentMods,
            EzScoreModFilter modFilter,
            int maxEntries)
            => SelectGhostCandidates(scores, currentMods, modFilter, maxEntries, default_mod_impact_unit);

        internal static List<ScoreInfo> SelectGhostCandidates(
            IEnumerable<ScoreInfo> scores,
            Mod[] currentMods,
            EzScoreModFilter modFilter,
            int maxEntries,
            LeaderboardModImpactUnit modImpactUnit)
        {
            var filtered = FilterByMods(scores, currentMods, modFilter, modImpactUnit);
            return GetTopByTotalScore(filtered, maxEntries);
        }

        /// <summary>
        /// 用于 metadata / timeline 缓存键的 Mod 指纹（SameAsCurrent 时含非例外 Mod 及其设置，Any 时为 "*"）。
        /// </summary>
        public static string GetModFilterCacheFingerprint(EzScoreModFilter modFilter, Mod[] currentMods)
            => GetModFilterCacheFingerprint(modFilter, currentMods, default_mod_impact_unit);

        internal static string GetModFilterCacheFingerprint(
            EzScoreModFilter modFilter,
            Mod[] currentMods,
            LeaderboardModImpactUnit modImpactUnit)
        {
            if (modFilter == EzScoreModFilter.Any)
                return "*";

            return modImpactUnit.GetFingerprint(currentMods, LeaderboardModFilter.All);
        }

        public static int GetMissCount(ScoreInfo score)
        {
            return score.Statistics.Where(kv => kv.Key.IsMiss()).Sum(kv => kv.Value);
        }

        private static bool modsMatch(Mod[] left, Mod[] right)
        {
            static IEnumerable<string> acronyms(Mod[] mods) => mods.OrderBy(m => m.Acronym).Select(m => m.Acronym);

            return acronyms(left).SequenceEqual(acronyms(right));
        }
    }
}
