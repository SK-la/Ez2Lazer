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
    /// Course 单曲在两阶段入库事务中的状态。
    /// </summary>
    public enum CourseTrackState
    {
        Pending = 0,
        Passed = 1,
        Failed = 2,
        ImportFailed = 3,
    }

    public static class CourseTrackStateExtensions
    {
        public static string ToDbValue(this CourseTrackState state) => state switch
        {
            CourseTrackState.Pending => "pending",
            CourseTrackState.Passed => "passed",
            CourseTrackState.Failed => "failed",
            CourseTrackState.ImportFailed => "import_failed",
            _ => "pending",
        };

        public static CourseTrackState ParseDbValue(string? value) => value?.Trim().ToLowerInvariant() switch
        {
            "pending" => CourseTrackState.Pending,
            "passed" => CourseTrackState.Passed,
            "failed" => CourseTrackState.Failed,
            "import_failed" => CourseTrackState.ImportFailed,
            _ => CourseTrackState.Passed,
        };
    }

    /// <summary>
    /// 一次 Course 连打中单曲的成绩明细：判定计数与谱面快照一并冻结，
    /// 由 CourseScoreInfoHydrator 还原为 <see cref="ScoreInfo"/> 渲染，同时持有主 Realm 关联字段与双 Hash。
    /// </summary>
    public sealed class CourseTrackResult
    {
        /// <summary>卡组内的 1 起序号，水合时填入 <see cref="ScoreInfo.Position"/>。</summary>
        [JsonPropertyName("order")]
        public int Order { get; set; }

        [JsonPropertyName("beatmapMd5")]
        public string BeatmapMd5 { get; set; } = string.Empty;

        /// <summary>关联的主 Realm <see cref="ScoreInfo.ID"/>；旧版 JSON 迁移成绩无回放时为 <see langword="null"/>。</summary>
        [JsonPropertyName("scoreId")]
        public Guid? ScoreId { get; set; }

        /// <summary>关联的主 Realm <see cref="ScoreInfo.Hash"/>，用于双 Hash 校验。</summary>
        [JsonPropertyName("scoreHash")]
        public string ScoreHash { get; set; } = string.Empty;

        /// <summary>所属连打的 <c>dan_hash</c>，随单曲转 <see cref="CourseTrackState.Passed"/> 或整局结束同步刷新。</summary>
        [JsonPropertyName("danHash")]
        public string DanHash { get; set; } = string.Empty;

        /// <summary>单曲入库状态；旧版纯通关 JSON 缺省视为 <see cref="CourseTrackState.Passed"/>。</summary>
        [JsonPropertyName("state")]
        public CourseTrackState State { get; set; } = CourseTrackState.Passed;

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

        /// <summary>进入该曲时的血量（跨曲血量继承链的起点）。</summary>
        [JsonPropertyName("startHealth")]
        public double StartHealth { get; set; } = 1.0;

        /// <summary>通关该曲后的余血（跨曲血量继承链的落点，最后一曲即总成绩余血）。</summary>
        [JsonPropertyName("endHealth")]
        public double EndHealth { get; set; }

        /// <summary>段位专用血量记录（如 IIDX Dan 血条末值）；未启用时可为 <see langword="null"/>。</summary>
        [JsonPropertyName("danHealth")]
        public double? DanHealth { get; set; }

        [JsonPropertyName("statistics")]
        public Dictionary<HitResult, int> Statistics { get; set; } = new Dictionary<HitResult, int>();

        [JsonPropertyName("maximumStatistics")]
        public Dictionary<HitResult, int> MaximumStatistics { get; set; } = new Dictionary<HitResult, int>();

        /// <summary>
        /// <see cref="ScoreInfo.APIMods"/> 的 JSON 快照（Newtonsoft 形态，与 ScoreInfo 自身的解析路径一致）。
        /// </summary>
        [JsonPropertyName("modsJson")]
        public string ModsJson { get; set; } = string.Empty;

        /// <summary>Relation-store invalidation cause; diagnostic-only and never persisted in Course snapshots.</summary>
        [JsonIgnore]
        public string InvalidReason { get; set; } = string.Empty;
    }
}
