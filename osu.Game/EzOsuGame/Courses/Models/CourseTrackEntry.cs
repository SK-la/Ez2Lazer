// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text.Json.Serialization;

namespace osu.Game.EzOsuGame.Courses.Models
{
    /// <summary>
    /// 卡组中的单曲条目：MD5 为主索引，附带建卡组时冻结的谱面元数据快照。
    /// </summary>
    public sealed class CourseTrackEntry
    {
        /// <summary>谱面 MD5，卡组内主索引（允许重复曲目吗？由上层编组器约束，存储层不合并）。</summary>
        [JsonPropertyName("beatmapMd5")]
        public string BeatmapMd5 { get; set; } = string.Empty;

        [JsonPropertyName("snapshot")]
        public CourseBeatmapSnapshot Snapshot { get; set; } = new CourseBeatmapSnapshot();
    }
}
