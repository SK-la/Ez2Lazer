// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Extensions;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    /// <summary>
    /// Course 总成绩聚合器：把一次通关全部曲目的明细聚合成 <see cref="CourseAggregateStatistics"/>。
    /// </summary>
    /// <remarks>
    /// 拍板口径：
    /// <list type="bullet">
    /// <item><b>总分</b> = 各单曲分数直接求和（无跨曲奖励项）；</item>
    /// <item><b>总准度</b> = 合并全部曲目判定计数，只取 <see cref="HitResultExtensions.AffectsAccuracy"/>
    /// 的判定按 Mania 规则权重（物量加权）统一计算，不按各曲自己的判定档拆算；
    /// 分母优先按 MaximumStatistics 的准确率判定权重汇总，缺 MaximumStatistics 时回退物量 × 满分权重；</item>
    /// <item><b>综合评级</b> = 总准度套用 Mania 评级阈值（0.95/0.90/0.80/0.70）与 S→X 细分；
    /// 使用标准阈值而非用户自定义 S/A 门槛，保证历史成绩聚合结果不随设置漂移；</item>
    /// <item><b>最终余血</b> = 末曲（按 <see cref="CourseTrackResult.Order"/> 排序）的 <c>EndHealth</c>。</item>
    /// </list>
    /// </remarks>
    public static class CourseResultAggregator
    {
        /// <summary>Mania 判定权重的满分值（<see cref="HitResult.Perfect"/> 为 305，对齐 ManiaScoreProcessor.GetBaseScoreForResult）。</summary>
        private const int max_base_weight = 305;

        /// <summary>Mania 评级阈值（对齐 ScoreProcessor 的 accuracy_cutoff_x/s/a/b/c 常量）。</summary>
        private const double accuracy_cutoff_s = 0.95;
        private const double accuracy_cutoff_a = 0.90;
        private const double accuracy_cutoff_b = 0.80;
        private const double accuracy_cutoff_c = 0.70;

        public static CourseRunResult Aggregate(CourseDefinition definition, IReadOnlyList<CourseTrackResult> trackResults, DateTimeOffset date, Guid? runId = null)
        {
            var ordered = trackResults.OrderBy(t => t.Order).ToList();

            long totalScore = 0;
            double weightedBase = 0;
            int accuracyJudgementCount = 0;
            long maximumBaseScore = 0;
            var mergedStatistics = new Dictionary<HitResult, int>();
            var mergedMaximumStatistics = new Dictionary<HitResult, int>();

            foreach (var track in ordered)
            {
                totalScore += track.TotalScore;
                mergeInto(mergedStatistics, track.Statistics);
                mergeInto(mergedMaximumStatistics, track.MaximumStatistics);
            }

            // 分子只累计影响准确率的判定（IgnoreHit / IgnoreMiss / Poor / 奖励项不参与）。
            foreach (var (result, count) in mergedStatistics)
            {
                if (!result.AffectsAccuracy())
                    continue;

                weightedBase += count * (double)baseScoreWeight(result);
                accuracyJudgementCount += count;
            }

            // 分母优先按 MaximumStatistics 的准确率判定权重汇总（对齐 ScoreProcessor 的 currentMaximumBaseScore），
            // 存档缺 MaximumStatistics 时才回退为「准确率物量 × Mania 满分权重」。
            foreach (var (result, count) in mergedMaximumStatistics)
            {
                if (!result.AffectsAccuracy())
                    continue;

                maximumBaseScore += count * (long)baseScoreWeight(result);
            }

            double accuracy = maximumBaseScore > 0
                ? weightedBase / maximumBaseScore
                : accuracyJudgementCount > 0
                    ? weightedBase / (accuracyJudgementCount * (double)max_base_weight)
                    : 0;

            var run = new CourseRunResult
            {
                RunId = runId ?? Guid.NewGuid(),
                CourseId = definition.CourseId,
                CourseName = definition.Name,
                ContentHash = definition.ContentHash,
                Date = date,
                TrackResults = ordered,
                Aggregate = new CourseAggregateStatistics
                {
                    TotalScore = totalScore,
                    OverallAccuracy = accuracy,
                    Rank = rankFromAccuracy(accuracy, mergedStatistics),
                    EndHealth = ordered.Count > 0 ? ordered[^1].EndHealth : 0,
                    Statistics = mergedStatistics,
                    MaximumStatistics = mergedMaximumStatistics,
                },
            };

            return run;
        }

        private static void mergeInto(Dictionary<HitResult, int> target, IReadOnlyDictionary<HitResult, int> source)
        {
            foreach (var (result, count) in source)
            {
                if (count == 0)
                    continue;

                target[result] = target.GetValueOrDefault(result) + count;
            }
        }

        /// <summary>
        /// Mania 的判定基础分权重（对齐 ManiaScoreProcessor.GetBaseScoreForResult 与基类 ScoreProcessor）。
        /// 仅统计影响准确率的判定；Miss 与 Ignore 系为 0。
        /// </summary>
        private static int baseScoreWeight(HitResult result)
        {
            switch (result)
            {
                default:
                    return 0;

                case HitResult.SmallTickHit:
                    return 10;

                case HitResult.LargeTickHit:
                    return 30;

                case HitResult.SliderTailHit:
                    return 150;

                case HitResult.Meh:
                    return 50;

                case HitResult.Ok:
                    return 100;

                case HitResult.Good:
                    return 200;

                // Mania 覆写：Perfect（300g）基础分 305。
                case HitResult.Perfect:
                    return 305;

                case HitResult.Great:
                    return 300;
            }
        }

        private static ScoreRank rankFromAccuracy(double accuracy, IReadOnlyDictionary<HitResult, int> mergedStatistics)
        {
            if (accuracy >= accuracy_cutoff_s)
            {
                // S→X 细分对齐 ManiaScoreProcessor.RankFromScore：出现任何非 Perfect/Great 判定即保持 S。
                bool anyImperfect = mergedStatistics.GetValueOrDefault(HitResult.Good) > 0
                                    || mergedStatistics.GetValueOrDefault(HitResult.Ok) > 0
                                    || mergedStatistics.GetValueOrDefault(HitResult.Meh) > 0
                                    || mergedStatistics.GetValueOrDefault(HitResult.Miss) > 0;

                return anyImperfect ? ScoreRank.S : ScoreRank.X;
            }

            if (accuracy >= accuracy_cutoff_a)
                return ScoreRank.A;

            if (accuracy >= accuracy_cutoff_b)
                return ScoreRank.B;

            if (accuracy >= accuracy_cutoff_c)
                return ScoreRank.C;

            return ScoreRank.D;
        }
    }
}
