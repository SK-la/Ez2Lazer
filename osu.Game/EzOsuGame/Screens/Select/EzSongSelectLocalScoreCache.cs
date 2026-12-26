// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Database;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using Realms;

namespace osu.Game.EzOsuGame.Screens.Select
{
    /// <summary>
    /// 对应 IIDX 街机语义的本地通关灯档位（数值越大优先级越高）。
    /// </summary>
    public enum EzIidxClearLamp
    {
        NoPlay = 0,
        Failed = 1,
        AssistClear = 2,
        EasyClear = 3,
        Clear = 4,
        HardClear = 5,
        ExHardClear = 6,
        FullCombo = 7,
    }

    /// <summary>
    /// 选歌列表单谱面的本地最佳成绩摘要（零 Realm 托管引用，可供滚动列表 O(1) 读取）。
    /// </summary>
    public readonly record struct EzSongSelectLocalScoreSummary(
        EzIidxClearLamp BestLamp,
        ScoreRank BestRank,
        int BestExScore,
        int MaxExScore,
        string BestDjLevel,
        double BestAccuracy,
        int? BestMissCount,
        int PlayCount,
        double DjPointContribution);

    /// <summary>
    /// 当前规则集下的本地玩家总览摘要。
    /// </summary>
    public readonly record struct EzSongSelectPlayerSummary(
        int TotalDjPoint,
        int PlayedCharts,
        int ClearedCharts,
        int FullComboCharts,
        int AaaCharts);

    /// <summary>
    /// 按规则集与用户 ID 缓存本地最佳成绩、Clear Lamp、EX Score 与 DJ Point，
    /// 避免选歌列表滚动与重绘期间每行查询 Realm。
    /// </summary>
    public sealed class EzSongSelectLocalScoreCache
    {
        private string? cachedRulesetShortName;
        private int cachedLocalUserId = int.MinValue;
        private Dictionary<Guid, EzSongSelectLocalScoreSummary>? byBeatmapId;
        private EzSongSelectPlayerSummary playerSummary;

        /// <summary>
        /// 清空内存缓存（从游玩或结算返回时调用）。
        /// </summary>
        public void Invalidate()
        {
            cachedRulesetShortName = null;
            cachedLocalUserId = int.MinValue;
            byBeatmapId = null;
            playerSummary = default;
        }

        /// <summary>
        /// 获取指定谱面的本地最佳成绩摘要。
        /// </summary>
        public EzSongSelectLocalScoreSummary? GetBestScore(RealmAccess realm, string? rulesetShortName, int localUserId, Guid beatmapId)
        {
            ensureLoaded(realm, rulesetShortName, localUserId);
            return byBeatmapId != null && byBeatmapId.TryGetValue(beatmapId, out var summary) ? summary : null;
        }

        /// <summary>
        /// 获取当前规则集下的玩家统计摘要。
        /// </summary>
        public EzSongSelectPlayerSummary GetPlayerSummary(RealmAccess realm, string? rulesetShortName, int localUserId)
        {
            ensureLoaded(realm, rulesetShortName, localUserId);
            return playerSummary;
        }

        private void ensureLoaded(RealmAccess realm, string? rulesetShortName, int localUserId)
        {
            string normalizedRuleset = rulesetShortName ?? string.Empty;

            if (byBeatmapId != null
                && cachedLocalUserId == localUserId
                && string.Equals(cachedRulesetShortName, normalizedRuleset, StringComparison.Ordinal))
            {
                return;
            }

            cachedRulesetShortName = normalizedRuleset;
            cachedLocalUserId = localUserId;

            if (string.IsNullOrEmpty(normalizedRuleset))
            {
                byBeatmapId = new Dictionary<Guid, EzSongSelectLocalScoreSummary>();
                playerSummary = default;
                return;
            }

            (Dictionary<Guid, EzSongSelectLocalScoreSummary> map, EzSongSelectPlayerSummary summary) = realm.Run(r =>
            {
                var scores = r.GetAllLocalScoresForUser(localUserId)
                              .Filter($@"{nameof(ScoreInfo.Ruleset)}.{nameof(RulesetInfo.ShortName)} == $0", normalizedRuleset);

                return BuildFromScores(scores);
            });

            byBeatmapId = map;
            playerSummary = summary;
        }

        /// <summary>
        /// 从成绩序列聚合每张谱面的最佳 Lamp / EX Score / DJ Level 及玩家汇总（纯函数，便于单元测试）。
        /// </summary>
        public static (Dictionary<Guid, EzSongSelectLocalScoreSummary> ByBeatmapId, EzSongSelectPlayerSummary Summary) BuildFromScores(IEnumerable<ScoreInfo> scores)
        {
            var accumulators = new Dictionary<Guid, BeatmapScoreAccumulator>();

            foreach (var score in scores)
            {
                if (score.BeatmapInfo == null)
                    continue;

                Guid id = score.BeatmapInfo.ID;

                if (!accumulators.TryGetValue(id, out var acc))
                {
                    acc = new BeatmapScoreAccumulator();
                    accumulators[id] = acc;
                }

                acc.Apply(score);
            }

            var result = new Dictionary<Guid, EzSongSelectLocalScoreSummary>(accumulators.Count);
            double totalDjPoint = 0;
            int cleared = 0;
            int fullCombo = 0;
            int aaa = 0;

            foreach (var (id, acc) in accumulators)
            {
                var summary = acc.Build();
                result[id] = summary;

                totalDjPoint += summary.DjPointContribution;

                if (summary.BestLamp >= EzIidxClearLamp.AssistClear)
                    cleared++;

                if (summary.BestLamp >= EzIidxClearLamp.FullCombo)
                    fullCombo++;

                if (string.Equals(summary.BestDjLevel, "AAA", StringComparison.Ordinal))
                    aaa++;
            }

            return (result, new EzSongSelectPlayerSummary(
                TotalDjPoint: (int)Math.Round(totalDjPoint),
                PlayedCharts: result.Count,
                ClearedCharts: cleared,
                FullComboCharts: fullCombo,
                AaaCharts: aaa));
        }

        /// <summary>
        /// 计算单条成绩对应的 EX Score（与 IIDX 结算组件保持一致：<c>2 * Perfect + Great</c>）。
        /// </summary>
        public static int ComputeExScore(IScoreInfo score)
        {
            int pgreat = getStat(score.Statistics, HitResult.Perfect);
            int great = getStat(score.Statistics, HitResult.Great);
            return (pgreat * 2) + great;
        }

        /// <summary>
        /// 计算单条成绩对应的理论满分 EX Score。
        /// </summary>
        public static int ComputeMaxExScore(IScoreInfo score)
        {
            int total = getTotalNotes(score);
            return total > 0 ? total * 2 : 0;
        }

        /// <summary>
        /// 按 EX Score 比例计算 IIDX DJ Level（AAA–F）。
        /// </summary>
        public static string ComputeDjLevel(double exRate)
        {
            if (exRate >= 8.0 / 9.0) return "AAA";
            if (exRate >= 7.0 / 9.0) return "AA";
            if (exRate >= 6.0 / 9.0) return "A";
            if (exRate >= 5.0 / 9.0) return "B";
            if (exRate >= 4.0 / 9.0) return "C";
            if (exRate >= 3.0 / 9.0) return "D";
            if (exRate >= 2.0 / 9.0) return "E";
            return "F";
        }

        /// <summary>
        /// 计算单条成绩对应的 IIDX Clear Lamp（口径与 <c>Iidx33ScoreHelper</c> 对齐）。
        /// </summary>
        public static EzIidxClearLamp ComputeClearLamp(ScoreInfo score)
        {
            if (score.Rank == ScoreRank.F)
                return EzIidxClearLamp.Failed;

            if (isFullCombo(score))
                return EzIidxClearLamp.FullCombo;

            var acronyms = score.APIMods.Select(m => m.Acronym.ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);

            if (acronyms.Contains("HR") || acronyms.Contains("EXH"))
                return EzIidxClearLamp.ExHardClear;

            if (acronyms.Contains("SD") || acronyms.Contains("PF"))
                return EzIidxClearLamp.HardClear;

            if (acronyms.Contains("EZ"))
                return EzIidxClearLamp.EasyClear;

            if (acronyms.Contains("NF"))
                return EzIidxClearLamp.AssistClear;

            return EzIidxClearLamp.Clear;
        }

        /// <summary>
        /// 计算单条成绩对应的失误数（Bad + Poor / Miss）。
        /// </summary>
        public static int ComputeMissCount(IScoreInfo score) =>
            getStat(score.Statistics, HitResult.Meh)
            + getStat(score.Statistics, HitResult.Miss)
            + getStat(score.Statistics, HitResult.Poor);

        private static int getStat(IReadOnlyDictionary<HitResult, int> stats, HitResult key) =>
            stats.TryGetValue(key, out int value) ? value : 0;

        private static int getTotalNotes(IScoreInfo score)
        {
            int sum = getStat(score.Statistics, HitResult.Perfect)
                      + getStat(score.Statistics, HitResult.Great)
                      + getStat(score.Statistics, HitResult.Good)
                      + getStat(score.Statistics, HitResult.Ok)
                      + getStat(score.Statistics, HitResult.Meh)
                      + getStat(score.Statistics, HitResult.Miss);

            if (sum > 0)
                return sum;

            int maxSum = 0;

            foreach (var pair in score.MaximumStatistics)
                maxSum += pair.Value;

            return maxSum;
        }

        private static bool isFullCombo(ScoreInfo score)
        {
            if (score.Rank == ScoreRank.F || getTotalNotes(score) <= 0)
                return false;

            foreach (var (hitResult, count) in score.Statistics)
            {
                if (count > 0 && hitResult.BreaksCombo())
                    return false;
            }

            return true;
        }

        private static double computeDjPoint(EzIidxClearLamp lamp, string djLevel, int exScore)
        {
            double lampBonus = lamp switch
            {
                EzIidxClearLamp.FullCombo => 30,
                EzIidxClearLamp.ExHardClear => 25,
                EzIidxClearLamp.HardClear => 20,
                EzIidxClearLamp.Clear => 10,
                EzIidxClearLamp.EasyClear => 5,
                _ => 0,
            };

            double levelBonus = djLevel switch
            {
                "AAA" => 30,
                "AA" => 20,
                "A" => 10,
                _ => 0,
            };

            return ((exScore * (100.0 + lampBonus + levelBonus)) / 10000.0);
        }

        private sealed class BeatmapScoreAccumulator
        {
            private EzIidxClearLamp bestLamp = EzIidxClearLamp.NoPlay;
            private ScoreRank bestRank = ScoreRank.D;
            private bool hasRank;
            private int bestExScore;
            private int maxExScore;
            private double bestExRate;
            private double bestAccuracy;
            private int? bestMissCount;
            private int playCount;

            public void Apply(ScoreInfo score)
            {
                playCount++;

                var lamp = ComputeClearLamp(score);
                if (lamp > bestLamp)
                    bestLamp = lamp;

                if (!hasRank || score.Rank > bestRank)
                {
                    bestRank = score.Rank;
                    hasRank = true;
                }

                int ex = ComputeExScore(score);
                int maxEx = ComputeMaxExScore(score);

                if (ex > bestExScore || (ex == bestExScore && maxEx > maxExScore))
                {
                    bestExScore = ex;
                    maxExScore = maxEx;
                }

                double rate = maxEx > 0 ? (double)ex / maxEx : score.Accuracy;
                if (rate > bestExRate)
                    bestExRate = rate;

                if (score.Accuracy > bestAccuracy)
                    bestAccuracy = score.Accuracy;

                if (lamp >= EzIidxClearLamp.EasyClear)
                {
                    int miss = ComputeMissCount(score);
                    if (!bestMissCount.HasValue || miss < bestMissCount.Value)
                        bestMissCount = miss;
                }
            }

            public EzSongSelectLocalScoreSummary Build()
            {
                string djLevel = ComputeDjLevel(bestExRate);
                double djPoint = computeDjPoint(bestLamp, djLevel, bestExScore);

                return new EzSongSelectLocalScoreSummary(
                    BestLamp: bestLamp,
                    BestRank: hasRank ? bestRank : ScoreRank.D,
                    BestExScore: bestExScore,
                    MaxExScore: maxExScore,
                    BestDjLevel: djLevel,
                    BestAccuracy: bestAccuracy,
                    BestMissCount: bestMissCount,
                    PlayCount: playCount,
                    DjPointContribution: djPoint);
            }
        }
    }
}
