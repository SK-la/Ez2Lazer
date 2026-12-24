// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace osu.Game.EzOsuGame.ScriptedSkin
{
    /// <summary>
    /// 标记可配置的属性，会在 EzSkinEditorScreen 中自动生成对应的 UI 控件。
    /// </summary>
    /// <remarks>
    /// 使用此属性标记脚本皮肤中的公共属性，编辑器会自动识别并生成相应的配置界面。
    /// 支持的类型包括：float（滑块）、int（整数滑块）、bool（开关）、Color4（颜色选择器）、enum（下拉框）、
    /// string（文本输入；配置 Options / OptionsDirectory / OptionsMemberName 时自动生成下拉框）。
    /// </remarks>
    /// <example>
    /// <code>
    /// [SkinConfig("Note Scale", min: 0.5f, max: 2.0f, default: 1.0f, description: "调整 Note 的大小")]
    /// public float NoteScale { get; set; } = 1.0f;
    ///
    /// [SkinConfig("Stage", OptionsDirectory = "stages", Description = "切换舞台主题")]
    /// public string Stage { get; set; } = "27 HEROIC VERSE";
    /// </code>
    /// </example>
    [AttributeUsage(AttributeTargets.Property)]
    public class SkinConfigAttribute : Attribute
    {
        /// <summary>
        /// 在 UI 中显示的友好名称。
        /// </summary>
        public string DisplayName { get; }

        /// <summary>
        /// 默认值。
        /// </summary>
        public object? DefaultValue { get; set; }

        /// <summary>
        /// 最小值（仅适用于数值类型）。
        /// </summary>
        public object? Min { get; set; }

        /// <summary>
        /// 最大值（仅适用于数值类型）。
        /// </summary>
        public object? Max { get; set; }

        /// <summary>
        /// 属性的描述信息，会在鼠标悬浮时显示。
        /// </summary>
        public string? Description { get; set; }

        /// <summary>
        /// 固定下拉选项列表（仅适用于 string 类型属性）。
        /// </summary>
        public string[]? Options { get; set; }

        /// <summary>
        /// 相对脚本目录的子目录路径，用于扫描生成下拉选项。
        /// <see cref="OptionsPattern"/> 为空时扫描子目录名，非空时按通配符扫描去扩展名的文件名。
        /// </summary>
        public string? OptionsDirectory { get; set; }

        /// <summary>
        /// 与 <see cref="OptionsDirectory"/> 配合使用的文件匹配模式（例如 <c>"*.png"</c>）。
        /// </summary>
        public string? OptionsPattern { get; set; }

        /// <summary>
        /// 脚本实例上返回 <see cref="IEnumerable{T}"/>（元素为 string）的公共属性或无参方法名，用于动态提供下拉选项。
        /// </summary>
        public string? OptionsMemberName { get; set; }

        /// <summary>
        /// 创建配置属性标记。
        /// </summary>
        /// <param name="displayName">显示名称。</param>
        public SkinConfigAttribute(string displayName)
        {
            DisplayName = displayName;
        }
    }

    /// <summary>
    /// 配置项的元数据，用于在运行时动态生成 UI。
    /// </summary>
    public class ConfigMetadata
    {
        /// <summary>
        /// 属性名称（代码中使用）。
        /// </summary>
        public string PropertyName { get; set; } = string.Empty;

        /// <summary>
        /// 显示名称（UI 中显示）。
        /// </summary>
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>
        /// 属性类型。
        /// </summary>
        public Type PropertyType { get; set; } = typeof(object);

        /// <summary>
        /// 默认值。
        /// </summary>
        public object? DefaultValue { get; set; }

        /// <summary>
        /// 脚本实例上的当前值（未提供实例时回退为 <see cref="DefaultValue"/>）。
        /// </summary>
        public object? CurrentValue { get; set; }

        /// <summary>
        /// 最小值。
        /// </summary>
        public object? Min { get; set; }

        /// <summary>
        /// 最大值。
        /// </summary>
        public object? Max { get; set; }

        /// <summary>
        /// 描述信息。
        /// </summary>
        public string? Description { get; set; }

        /// <summary>
        /// 解析后的下拉选项列表；为空表示非下拉控件。
        /// </summary>
        public IReadOnlyList<string>? Options { get; set; }

        /// <summary>
        /// 从属性和标记中提取元数据。
        /// </summary>
        /// <param name="property">属性信息。</param>
        /// <param name="attribute">配置标记。</param>
        /// <param name="skin">可选的脚本皮肤实例，用于读取当前值与动态选项。</param>
        /// <param name="scriptPath">可选的脚本文件路径，用于解析 <see cref="SkinConfigAttribute.OptionsDirectory"/>。</param>
        /// <returns>配置元数据实例。</returns>
        public static ConfigMetadata FromProperty(PropertyInfo property, SkinConfigAttribute attribute, IScriptedSkin? skin = null, string? scriptPath = null)
        {
            object? currentValue = attribute.DefaultValue;

            if (skin != null && property.CanRead)
            {
                try
                {
                    currentValue = property.GetValue(skin);
                }
                catch
                {
                    currentValue = attribute.DefaultValue;
                }
            }

            return new ConfigMetadata
            {
                PropertyName = property.Name,
                DisplayName = attribute.DisplayName,
                PropertyType = property.PropertyType,
                DefaultValue = attribute.DefaultValue,
                CurrentValue = currentValue,
                Min = attribute.Min,
                Max = attribute.Max,
                Description = attribute.Description,
                Options = resolveOptions(property, attribute, skin, scriptPath),
            };
        }

        private static IReadOnlyList<string>? resolveOptions(PropertyInfo property, SkinConfigAttribute attribute, IScriptedSkin? skin, string? scriptPath)
        {
            if (property.PropertyType.IsEnum)
                return Enum.GetNames(property.PropertyType);

            if (attribute.Options is { Length: > 0 })
                return attribute.Options;

            if (!string.IsNullOrWhiteSpace(attribute.OptionsMemberName) && skin != null)
            {
                var dynamicOptions = readOptionsFromMember(skin, attribute.OptionsMemberName);
                if (dynamicOptions != null)
                    return dynamicOptions;
            }

            if (!string.IsNullOrWhiteSpace(attribute.OptionsDirectory))
                return scanOptionsDirectory(scriptPath, attribute.OptionsDirectory, attribute.OptionsPattern);

            return null;
        }

        private static IReadOnlyList<string>? readOptionsFromMember(IScriptedSkin skin, string memberName)
        {
            try
            {
                var type = skin.GetType();
                var prop = type.GetProperty(memberName, BindingFlags.Public | BindingFlags.Instance);

                if (prop?.CanRead == true && prop.GetValue(skin) is IEnumerable<string> propValues)
                    return propValues.Where(v => !string.IsNullOrEmpty(v)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

                var method = type.GetMethod(memberName, BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);

                if (method != null && method.Invoke(skin, null) is IEnumerable<string> methodValues)
                    return methodValues.Where(v => !string.IsNullOrEmpty(v)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            }
            catch
            {
                // 动态选项提供器异常时不阻塞编辑器面板构建。
            }

            return null;
        }

        private static IReadOnlyList<string> scanOptionsDirectory(string? scriptPath, string relativeDirectory, string? pattern)
        {
            if (string.IsNullOrWhiteSpace(scriptPath))
                return Array.Empty<string>();

            string? scriptDir = Path.GetDirectoryName(scriptPath);
            if (string.IsNullOrEmpty(scriptDir))
                return Array.Empty<string>();

            try
            {
                string normalized = relativeDirectory.Trim().Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                string fullScriptDir = Path.GetFullPath(scriptDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string targetDir = Path.GetFullPath(Path.Combine(fullScriptDir, normalized)).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal;

                bool insideScriptDir = string.Equals(targetDir, fullScriptDir, comparison)
                                       || targetDir.StartsWith(fullScriptDir + Path.DirectorySeparatorChar, comparison);

                if (!insideScriptDir || !Directory.Exists(targetDir))
                    return Array.Empty<string>();

                if (string.IsNullOrWhiteSpace(pattern))
                {
                    return Directory.GetDirectories(targetDir)
                                    .Select(Path.GetFileName)
                                    .Where(name => !string.IsNullOrEmpty(name))
                                    .Select(name => name!)
                                    .Distinct(StringComparer.OrdinalIgnoreCase)
                                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                                    .ToArray();
                }

                return Directory.GetFiles(targetDir, pattern.Trim(), SearchOption.TopDirectoryOnly)
                                .Select(Path.GetFileNameWithoutExtension)
                                .Where(name => !string.IsNullOrEmpty(name))
                                .Select(name => name!)
                                .Distinct(StringComparer.OrdinalIgnoreCase)
                                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                                .ToArray();
            }
            catch (IOException)
            {
                return Array.Empty<string>();
            }
            catch (UnauthorizedAccessException)
            {
                return Array.Empty<string>();
            }
            catch (ArgumentException)
            {
                return Array.Empty<string>();
            }
            catch (NotSupportedException)
            {
                return Array.Empty<string>();
            }
        }
    }
}
