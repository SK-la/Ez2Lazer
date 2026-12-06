// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text.Json.Serialization;

namespace osu.Game.EzOsuGame.Courses.Models
{
    /// <summary>
    /// 谱面元数据快照：建卡组时从本地库冻结，缺曲时作为水合与展示的安全替身来源。
    /// </summary>
    public sealed class CourseBeatmapSnapshot
    {
        [JsonPropertyName("rulesetShortName")]
        public string RulesetShortName { get; set; } = string.Empty;

        [JsonPropertyName("artist")]
        public string Artist { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("author")]
        public string Author { get; set; } = string.Empty;

        [JsonPropertyName("difficultyName")]
        public string DifficultyName { get; set; } = string.Empty;

        [JsonPropertyName("starRating")]
        public double StarRating { get; set; }

        [JsonPropertyName("length")]
        public double Length { get; set; }

        [JsonPropertyName("bpm")]
        public double Bpm { get; set; }
    }
}
