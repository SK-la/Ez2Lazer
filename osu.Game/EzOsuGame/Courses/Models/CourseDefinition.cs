// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace osu.Game.EzOsuGame.Courses.Models
{
    /// <summary>
    /// 独立 Course（固定顺序卡组）的定义：一个卡组一个文件，存于 <c>EzCourses/Definitions/&lt;course-guid&gt;.json</c>。
    /// </summary>
    /// <remarks>
    /// <see cref="ContentHash"/> 仅由有序曲目（MD5 + 规则集）决定，改名称 / 备注 / 封面不改变版本；
    /// 版本比对交给 CourseContentHash.Compute，此处只持久化计算结果。
    /// </remarks>
    public sealed class CourseDefinition
    {
        public const int CURRENT_SCHEMA_VERSION = 1;

        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = CURRENT_SCHEMA_VERSION;

        /// <summary>稳定标识，同时用作文件名。</summary>
        [JsonPropertyName("courseId")]
        public Guid CourseId { get; set; } = Guid.NewGuid();

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        /// <summary>备注，纯展示用途，不参与内容哈希。</summary>
        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;

        /// <summary>卡组固定游玩环境预设；null = 跟随全局（兼容存量卡组），不参与内容哈希。</summary>
        [JsonPropertyName("danPreset")]
        public CourseDanPreset? DanPreset { get; set; }

        /// <summary>组内封面引用（指向 <see cref="Tracks"/> 中某一曲的 MD5）；空表示无封面。</summary>
        [JsonPropertyName("coverBeatmapMd5")]
        public string? CoverBeatmapMd5 { get; set; }

        /// <summary>建卡组 / 改曲目时的版本哈希，用于把历史成绩与卡组版本对齐。</summary>
        [JsonPropertyName("contentHash")]
        public string ContentHash { get; set; } = string.Empty;

        [JsonPropertyName("tracks")]
        public List<CourseTrackEntry> Tracks { get; set; } = new List<CourseTrackEntry>();
    }
}
