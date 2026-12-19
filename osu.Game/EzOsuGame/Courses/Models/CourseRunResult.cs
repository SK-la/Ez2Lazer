// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace osu.Game.EzOsuGame.Courses.Models
{
    /// <summary>
    /// Course 一次连打的运行状态。
    /// </summary>
    public enum CourseRunStatus
    {
        InProgress = 0,
        Cleared = 1,
        Failed = 2,
        Aborted = 3,
    }

    /// <summary>
    /// 独立 Course 一次连打的完整存档：持久化于 <c>EzCourses/courses.sqlite</c>，同时兼容历史 JSON 迁移。
    /// </summary>
    public sealed class CourseRunResult
    {
        public const int CURRENT_SCHEMA_VERSION = 1;

        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = CURRENT_SCHEMA_VERSION;

        /// <summary>稳定标识，同时用作 SQLite 主键。</summary>
        [JsonPropertyName("runId")]
        public Guid RunId { get; set; } = Guid.NewGuid();

        /// <summary>段位连打双 Hash 中的 <c>dan_hash</c>，证明组内各单曲归属同一次段位连打。</summary>
        [JsonPropertyName("danHash")]
        public string DanHash { get; set; } = string.Empty;

        [JsonPropertyName("courseId")]
        public Guid CourseId { get; set; }

        /// <summary>通关时的卡组显示名快照（卡组后续改名不影响历史成绩的可读性）。</summary>
        [JsonPropertyName("courseName")]
        public string CourseName { get; set; } = string.Empty;

        /// <summary>通关时卡组的 <see cref="CourseDefinition.ContentHash"/>，用于历史成绩版本对齐。</summary>
        [JsonPropertyName("contentHash")]
        public string ContentHash { get; set; } = string.Empty;

        [JsonPropertyName("date")]
        public DateTimeOffset Date { get; set; }

        /// <summary>本次连打状态；旧版纯通关 JSON 缺省视为 <see cref="CourseRunStatus.Cleared"/>。</summary>
        [JsonPropertyName("status")]
        public CourseRunStatus Status { get; set; } = CourseRunStatus.Cleared;

        /// <summary>失败时的 1 起曲目序号；未失败时为 <see langword="null"/>。</summary>
        [JsonPropertyName("failedTrackIndex")]
        public int? FailedTrackIndex { get; set; }

        /// <summary>开局冻结的环境快照 JSON（参与 <see cref="DanHash"/> 计算）。</summary>
        [JsonPropertyName("environmentSnapshotJson")]
        public string EnvironmentSnapshotJson { get; set; } = string.Empty;

        /// <summary>整局冻结的 Mod 快照 JSON（参与 <see cref="DanHash"/> 计算）。</summary>
        [JsonPropertyName("modsJson")]
        public string ModsJson { get; set; } = string.Empty;

        [JsonPropertyName("aggregate")]
        public CourseAggregateStatistics Aggregate { get; set; } = new CourseAggregateStatistics();

        [JsonPropertyName("trackResults")]
        public List<CourseTrackResult> TrackResults { get; set; } = new List<CourseTrackResult>();

        /// <summary>
        /// 查询期标记（不落盘）：当前卡组 <see cref="CourseDefinition.ContentHash"/> 与通关时不同即视为旧版本。
        /// </summary>
        [JsonIgnore]
        public bool IsOutdatedVersion { get; set; }

        /// <summary>Whether the relationship projection was invalidated by the relation store.</summary>
        [JsonIgnore]
        public bool RelationInvalid { get; set; }

        /// <summary>Diagnostic cause returned by the relation store; never persisted in the Course snapshot.</summary>
        [JsonIgnore]
        public string InvalidReason { get; set; } = string.Empty;
    }
}
