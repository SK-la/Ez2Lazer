// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.ScriptedSkin
{
    /// <summary>
    /// 脚本皮肤配置编辑器，动态生成 [SkinConfig] 属性的 UI 控件。
    /// </summary>
    public partial class ScriptedSkinConfigEditor : Container
    {
        private IScriptedSkin? scriptedSkin;
        private string? scriptPath;
        private FillFlowContainer? configControlsContainer;
        private readonly Dictionary<string, object?> pendingChanges = new Dictionary<string, object?>();

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        public ScriptedSkinConfigEditor()
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
        }

        /// <summary>
        /// 设置要编辑的脚本皮肤实例。
        /// </summary>
        public void SetSkin(IScriptedSkin skin) => SetSkin(skin, scriptPath: null);

        /// <summary>
        /// 设置要编辑的脚本皮肤实例及脚本路径（用于目录选项扫描）。
        /// </summary>
        public void SetSkin(IScriptedSkin skin, string? scriptPath)
        {
            scriptedSkin = skin;
            this.scriptPath = scriptPath;
            BuildConfigUI();
        }

        /// <summary>
        /// 构建配置 UI，扫描所有 [SkinConfig] 属性并生成对应控件。
        /// </summary>
        public void BuildConfigUI()
        {
            Clear();

            if (scriptedSkin == null)
            {
                Add(createNoSkinMessage());
                return;
            }

            // 获取所有带 [SkinConfig] 标记的属性
            var configProperties = getConfigProperties();

            if (!configProperties.Any())
            {
                Add(createNoConfigMessage());
                return;
            }

            // 直接由外层侧栏 OsuScrollContainer 负责滚动，避免嵌套固定高度裁剪或抢滚轮。
            configControlsContainer = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 8),
                Padding = new MarginPadding { Vertical = 4 },
            };

            // 为每个配置属性创建控件
            foreach (var property in configProperties)
            {
                var attribute = property.GetCustomAttribute<SkinConfigAttribute>();
                if (attribute == null)
                    continue;

                var metadata = ConfigMetadata.FromProperty(property, attribute, scriptedSkin, scriptPath);
                var control = ConfigControlFactory.CreateControl(metadata, value =>
                {
                    pendingChanges[metadata.PropertyName] = value;
                    applyPendingChanges();
                });

                configControlsContainer.Add(control);
            }

            Add(configControlsContainer);
        }

        /// <summary>
        /// 应用待处理的更改到脚本皮肤，并通知实现 <see cref="IScriptedSkinConfigAware"/> 的脚本。
        /// </summary>
        private void applyPendingChanges()
        {
            if (scriptedSkin == null)
                return;

            var type = scriptedSkin.GetType();
            var applied = new List<(string PropertyName, object? Value)>();

            foreach (var kvp in pendingChanges)
            {
                var property = type.GetProperty(kvp.Key);

                if (property != null && property.CanWrite)
                {
                    try
                    {
                        property.SetValue(scriptedSkin, kvp.Value);
                        applied.Add((kvp.Key, kvp.Value));
                    }
                    catch (Exception ex)
                    {
                        Framework.Logging.Logger.Log($"Failed to set property '{kvp.Key}': {ex.Message}",
                            Framework.Logging.LoggingTarget.Runtime,
                            Framework.Logging.LogLevel.Error);
                    }
                }
            }

            // 清除已应用的更改
            pendingChanges.Clear();

            if (applied.Count == 0 || scriptedSkin is not IScriptedSkinConfigAware aware)
                return;

            foreach (var change in applied)
            {
                try
                {
                    aware.OnConfigChanged(change.PropertyName, change.Value);
                }
                catch (Exception ex)
                {
                    Framework.Logging.Logger.Log($"Error in scripted skin OnConfigChanged('{change.PropertyName}'): {ex.Message}",
                        Framework.Logging.LoggingTarget.Runtime,
                        Framework.Logging.LogLevel.Error);
                }
            }
        }

        /// <summary>
        /// 获取所有带 [SkinConfig] 标记的属性。
        /// </summary>
        private IEnumerable<PropertyInfo> getConfigProperties()
        {
            if (scriptedSkin == null)
                return Enumerable.Empty<PropertyInfo>();

            var type = scriptedSkin.GetType();
            return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                       .Where(p => p.GetCustomAttribute<SkinConfigAttribute>() != null
                                   && p.GetCustomAttribute<ObsoleteAttribute>() == null);
        }

        private Container createNoSkinMessage()
        {
            return new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 100,
                Child = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Text = "No scripted skin loaded",
                    Font = OsuFont.Default.With(size: 16),
                    Colour = Color4.Gray,
                }
            };
        }

        private Container createNoConfigMessage()
        {
            return new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 100,
                Child = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Text = "No configurable properties found\nAdd [SkinConfig] attributes to your script",
                    Font = OsuFont.Default.With(size: 14),
                    Colour = Color4.Gray,
                }
            };
        }
    }
}
