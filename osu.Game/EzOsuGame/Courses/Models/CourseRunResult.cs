// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace osu.Game.EzOsuGame.Courses.Models
{
    /// <summary>
    /// 独立 Course 一次通关的完整存档：存于 <c>EzCourses/Results/&lt;run-guid&gt;.json</c>，不写入单曲 Realm。
    /// </summary>
    public sealed class CourseRunResult
    {
        public const int CURRENT_SCHEMA_VERSION = 1;

        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = CURRENT_SCHEMA_VERSION;

        /// <summary>稳定标识，同时用作文件名。</summary>
        [JsonPropertyName("runId")]
        public Guid RunId { get; set; } = Guid.NewGuid();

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

        [JsonPropertyName("aggregate")]
        public CourseAggregateStatistics Aggregate { get; set; } = new CourseAggregateStatistics();

        [JsonPropertyName("trackResults")]
        public List<CourseTrackResult> TrackResults { get; set; } = new List<CourseTrackResult>();

        /// <summary>
        /// 查询期标记（不落盘）：当前卡组 <see cref="CourseDefinition.ContentHash"/> 与通关时不同即视为旧版本。
        /// </summary>
        [JsonIgnore]
        public bool IsOutdatedVersion { get; set; }
    }
}
