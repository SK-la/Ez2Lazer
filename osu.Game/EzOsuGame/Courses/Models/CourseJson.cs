// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace osu.Game.EzOsuGame.Courses.Models
{
    /// <summary>
    /// Course 系模型的统一 JSON 序列化入口：System.Text.Json + 枚举按名存储，
    /// 避免跨版本枚举数值漂移污染历史存档。
    /// </summary>
    internal static class CourseJson
    {
        private static readonly JsonSerializerOptions options = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter() },
        };

        /// <summary>
        /// 解析存档 JSON；空白内容与反序列化结果为 <see langword="null"/>（如字面量 <c>null</c> 文件）
        /// 一律抛 <see cref="JsonException"/>，交由调用方按损坏文件跳过记日志，
        /// 不得静默回退为默认实例产生随机标识的幽灵对象。
        /// </summary>
        public static T Parse<T>(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new JsonException("文件内容为空白。");

            return JsonSerializer.Deserialize<T>(json, options) ?? throw new JsonException("文件内容反序列化结果为 null。");
        }

        public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, options);
    }
}
