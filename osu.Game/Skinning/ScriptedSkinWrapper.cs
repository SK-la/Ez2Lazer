// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading.Tasks;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using osu.Framework.Logging;
using osu.Game.Audio;
using osu.Game.Extensions;
using osu.Framework.IO.Stores;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.IO;
using osu.Game.Rulesets;

namespace osu.Game.Skinning
{
    /// <summary>
    /// 将 IScriptedSkin 包装为标准的 Skin 对象，以便与现有的皮肤系统兼容。
    /// </summary>
    /// <remarks>
    /// 此包装器实现了 Skin 的所有抽象方法，并将调用委托给底层的 IScriptedSkin 实例。
    /// 这使得脚本皮肤可以无缝集成到现有的皮肤选择和管理系统中。
    /// </remarks>
    public class ScriptedSkinWrapper : Skin
    {
        private readonly IScriptedSkin scriptedSkin;
        private readonly LegacySkin? legacyConfigurationSkin;

        /// <param name="skinSource">皮肤源（用于回退）。</param>
        /// <param name="resources">资源提供者。</param>
        /// <param name="scriptedSkin">底层脚本皮肤实例。</param>
        /// <param name="scriptRunner">脚本执行器（用于热重载）。</param>
        /// <param name="skinInfo">可选的原始皮肤信息，用于保留脚本皮肤的 Protected 等元数据。</param>
        /// <param name="scriptPath">脚本文件路径。</param>
        public ScriptedSkinWrapper(ISkinSource skinSource,
                                   IStorageResourceProvider resources,
                                   IScriptedSkin scriptedSkin,
                                   SandboxedScriptRunner? scriptRunner = null,
                                   SkinInfo? skinInfo = null,
                                   string? scriptPath = null)
            : base(createInfoForScriptedSkin(scriptedSkin, skinInfo), resources, createScriptDirectoryStore(scriptPath))
        {
            this.scriptedSkin = scriptedSkin;
            if (scriptedSkin is not SkinScriptedSkinAdapter { UnderlyingSkin: LegacySkin })
                legacyConfigurationSkin = new LegacySkin(SkinInfo.Value, null, createScriptDirectoryStore(scriptPath));

            ScriptRunner = scriptRunner ?? new SandboxedScriptRunner();
            ScriptPath = scriptPath;

            // 初始化脚本皮肤
            try
            {
                scriptedSkin.Initialize(skinSource, resources);
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to initialize scripted skin '{scriptedSkin.Name}': {ex.Message}", LoggingTarget.Runtime, LogLevel.Error);
            }
        }

        private static IResourceStore<byte[]>? createScriptDirectoryStore(string? scriptPath)
        {
            if (string.IsNullOrEmpty(scriptPath))
                return null;

            return ScriptedSkinCompilation.CreateDirectoryResourceStore(scriptPath);
        }

        /// <summary>
        /// 为脚本皮肤创建 SkinInfo。
        /// </summary>
        private static SkinInfo createInfoForScriptedSkin(IScriptedSkin skin, SkinInfo? skinInfo)
        {
            if (skinInfo != null)
                return skinInfo;

            bool isProtected = false;

            var protectedProperty = skin.GetType().GetProperty("Protected");
            if (protectedProperty?.PropertyType == typeof(bool) && protectedProperty.GetValue(skin) is bool protectedValue)
                isProtected = protectedValue;

            return new SkinInfo
            {
                ID = Guid.NewGuid(), // 脚本皮肤使用动态生成的 ID
                Name = $"{skin.Name} [Scripted]",
                Creator = skin.Author,
                Protected = isProtected,
                InstantiationInfo = typeof(ScriptedSkinWrapper).GetInvariantInstantiationInfo(),
            };
        }

        /// <summary>
        /// 获取用于加载后续脚本文件的脚本执行器。
        /// </summary>
        public SandboxedScriptRunner ScriptRunner { get; }

        /// <summary>
        /// 获取脚本皮肤的脚本路径（如果可用）。
        /// </summary>
        public string? ScriptPath { get; }

        public override Drawable? GetDrawableComponent(ISkinComponentLookup lookup)
        {
            try
            {
                return scriptedSkin.GetDrawableComponent(lookup);
            }
            catch (Exception ex)
            {
                Logger.Log($"Error in scripted skin GetDrawableComponent: {ex.Message}", LoggingTarget.Runtime, LogLevel.Error);
                return null;
            }
        }

        public override Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT)
        {
            try
            {
                return scriptedSkin.GetTexture(componentName, wrapModeS, wrapModeT);
            }
            catch (Exception ex)
            {
                Logger.Log($"Error in scripted skin GetTexture: {ex.Message}", LoggingTarget.Runtime, LogLevel.Error);
                return null;
            }
        }

        public override ISample? GetSample(ISampleInfo sampleInfo)
        {
            try
            {
                return scriptedSkin.GetSample(sampleInfo);
            }
            catch (Exception ex)
            {
                Logger.Log($"Error in scripted skin GetSample: {ex.Message}", LoggingTarget.Runtime, LogLevel.Error);
                return null;
            }
        }

        public override IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup)
        {
            try
            {
                return scriptedSkin.GetConfig<TLookup, TValue>(lookup);
            }
            catch (Exception ex)
            {
                Logger.Log($"Error in scripted skin GetConfig: {ex.Message}", LoggingTarget.Runtime, LogLevel.Error);
                return null;
            }
        }

        internal Texture? GetTextureForKeyCount(string componentName, int keyCount, WrapMode wrapModeS, WrapMode wrapModeT)
        {
            if (scriptedSkin is SkinScriptedSkinAdapter adapter && adapter.UnderlyingSkin is LegacySkin legacySkin)
                return legacySkin.GetTextureForKeyCount(componentName, keyCount, wrapModeS, wrapModeT);

            return Textures?.Get($"{keyCount}k/{componentName}", wrapModeS, wrapModeT)
                   ?? GetTexture(componentName, wrapModeS, wrapModeT)
                   ?? Textures?.Get(componentName, wrapModeS, wrapModeT);
        }

        internal ISample? GetSampleForKeyCount(ISampleInfo sampleInfo, int keyCount)
        {
            if (scriptedSkin is SkinScriptedSkinAdapter adapter && adapter.UnderlyingSkin is LegacySkin legacySkin)
                return legacySkin.GetSampleForKeyCount(sampleInfo, keyCount);

            foreach (string lookup in sampleInfo.LookupNames)
            {
                ISample? sample = GetSampleFromSkinFiles(keyCount, lookup, sampleInfo.IsHitsound);

                if (sample != null)
                    return sample;

                int separatorIndex = lookup.LastIndexOf('/');
                string fallbackName = separatorIndex < 0 ? lookup : lookup[(separatorIndex + 1)..];
                if (fallbackName == lookup)
                    continue;

                sample = GetSampleFromSkinFiles(keyCount, fallbackName, sampleInfo.IsHitsound);

                if (sample != null)
                    return sample;
            }

            ISample? scriptedSample = GetSample(sampleInfo);

            if (scriptedSample != null)
                return scriptedSample;

            foreach (string lookup in sampleInfo.LookupNames)
            {
                ISample? sample = GetSampleFromSkinFiles(lookup, sampleInfo.IsHitsound);

                if (sample != null)
                    return sample;

                int separatorIndex = lookup.LastIndexOf('/');
                string fallbackName = separatorIndex < 0 ? lookup : lookup[(separatorIndex + 1)..];
                if (fallbackName == lookup)
                    continue;

                sample = GetSampleFromSkinFiles(fallbackName, sampleInfo.IsHitsound);

                if (sample != null)
                    return sample;
            }

            return null;
        }

        internal IBindable<TValue>? GetConfigForKeyCount<TLookup, TValue>(TLookup lookup, int keyCount)
            where TLookup : notnull
            where TValue : notnull
        {
            if (scriptedSkin is SkinScriptedSkinAdapter adapter && adapter.UnderlyingSkin is LegacySkin legacySkin)
                return legacySkin.GetConfigForKeyCount<TLookup, TValue>(lookup, keyCount);

            if (legacyConfigurationSkin is { } legacyConfiguration && legacyConfiguration.HasKeyCountScopedConfig(lookup, keyCount))
                return legacyConfiguration.GetConfigForKeyCount<TLookup, TValue>(lookup, keyCount);

            return GetConfig<TLookup, TValue>(lookup) ?? legacyConfigurationSkin?.GetConfigForKeyCount<TLookup, TValue>(lookup, keyCount);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                try
                {
                    scriptedSkin.Dispose();
                }
                catch (Exception ex)
                {
                    Logger.Log($"Error disposing scripted skin: {ex.Message}", LoggingTarget.Runtime, LogLevel.Error);
                }

                legacyConfigurationSkin?.Dispose();
            }

            base.Dispose(isDisposing);
        }

        /// <summary>
        /// 获取底层的脚本皮肤实例（用于编辑器等高级功能）。
        /// </summary>
        public IScriptedSkin GetScriptedSkin() => scriptedSkin;

        /// <summary>
        /// 当脚本皮肤实现 <see cref="IScriptedSongSelectSkin"/> 时创建整屏选歌界面；否则返回 null。
        /// </summary>
        public ScriptedSongSelectScreen? CreateSongSelectScreen(RulesetInfo? ruleset)
            => IScriptedSongSelectSkin.TryCreateScreen(this, ruleset);

        /// <summary>
        /// 重新加载脚本（用于热重载）。
        /// </summary>
        /// <remarks>
        /// Wrapper instances cannot replace their underlying scripted skin in-place.
        /// Use <see cref="SkinManager.ReloadCurrentScriptedSkinIfActive"/> or <see cref="SkinManager.TriggerScriptReload"/> instead.
        /// </remarks>
        [Obsolete("Use SkinManager.ReloadCurrentScriptedSkinIfActive() to rebuild the wrapper after script changes.")]
        public Task<bool> ReloadAsync(string scriptPath)
        {
            Logger.Log("ScriptedSkinWrapper.ReloadAsync is obsolete; use SkinManager.ReloadCurrentScriptedSkinIfActive().", LoggingTarget.Runtime, LogLevel.Important);
            return Task.FromResult(false);
        }
    }
}
