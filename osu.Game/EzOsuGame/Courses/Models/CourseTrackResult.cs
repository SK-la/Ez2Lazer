// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.Courses.Models
{
    /// <summary>
    /// 一次 Course 通关中单曲的成绩明细：判定计数与谱面快照一并冻结，
    /// 由 CourseScoreInfoHydrator 还原为 <see cref="ScoreInfo"/> 渲染。
    /// </summary>
    public sealed class CourseTrackResult
    {
        /// <summary>卡组内的 1 起序号，水合时填入 <see cref="ScoreInfo.Position"/>。</summary>
        [JsonPropertyName("order")]
        public int Order { get; set; }

        [JsonPropertyName("beatmapMd5")]
        public string BeatmapMd5 { get; set; } = string.Empty;

        /// <summary>通关时冻结的谱面元数据快照，缺曲时水合的安全替身来源。</summary>
        [JsonPropertyName("snapshot")]
        public CourseBeatmapSnapshot Snapshot { get; set; } = new CourseBeatmapSnapshot();

        [JsonPropertyName("totalScore")]
        public long TotalScore { get; set; }

        [JsonPropertyName("accuracy")]
        public double Accuracy { get; set; }

        [JsonPropertyName("rank")]
        public ScoreRank Rank { get; set; }

        [JsonPropertyName("maxCombo")]
        public int MaxCombo { get; set; }

        [JsonPropertyName("date")]
        public DateTimeOffset Date { get; set; }

        /// <summary>通关该曲后的余血（跨曲血量继承链的落点，最后一曲即总成绩余血）。</summary>
        [JsonPropertyName("endHealth")]
        public double EndHealth { get; set; }

        [JsonPropertyName("statistics")]
        public Dictionary<HitResult, int> Statistics { get; set; } = new Dictionary<HitResult, int>();

        [JsonPropertyName("maximumStatistics")]
        public Dictionary<HitResult, int> MaximumStatistics { get; set; } = new Dictionary<HitResult, int>();

        /// <summary>
        /// <see cref="ScoreInfo.APIMods"/> 的 JSON 快照（Newtonsoft 形态，与 ScoreInfo 自身的解析路径一致）。
        /// </summary>
        [JsonPropertyName("modsJson")]
        public string ModsJson { get; set; } = string.Empty;
    }
}
