// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Text.Json.Serialization;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.Courses.Models
{
    /// <summary>
    /// Course 一次通关的顶层总成绩汇总，字段口径由 CourseResultAggregator 拍板：
    /// 总分 = 各单曲分数直接求和；总准度 = 合并判定计数（物量加权）按 Mania 规则统一计算。
    /// </summary>
    public sealed class CourseAggregateStatistics
    {
        [JsonPropertyName("totalScore")]
        public long TotalScore { get; set; }

        [JsonPropertyName("overallAccuracy")]
        public double OverallAccuracy { get; set; }

        [JsonPropertyName("rank")]
        public ScoreRank Rank { get; set; }

        /// <summary>末曲余血。</summary>
        [JsonPropertyName("endHealth")]
        public double EndHealth { get; set; }

        /// <summary>全部曲目判定计数合并结果，供总成绩页判定面板直接渲染。</summary>
        [JsonPropertyName("statistics")]
        public Dictionary<HitResult, int> Statistics { get; set; } = new Dictionary<HitResult, int>();

        [JsonPropertyName("maximumStatistics")]
        public Dictionary<HitResult, int> MaximumStatistics { get; set; } = new Dictionary<HitResult, int>();
    }
}
