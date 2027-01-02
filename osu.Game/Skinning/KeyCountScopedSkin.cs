// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using osu.Game.Audio;

namespace osu.Game.Skinning
{
    /// <inheritdoc cref="ISkin" />
    /// <remarks>Applies key-count-specific resources and configuration lookups for one beatmap.</remarks>
    public sealed class KeyCountScopedSkin : ISkin
    {
        private readonly ISkin source;
        private readonly int keyCount;

        /// <summary>
        /// Creates a skin view for the provided key count.
        /// </summary>
        /// <param name="source">The skin to query.</param>
        /// <param name="keyCount">The total number of keys in the current beatmap.</param>
        public KeyCountScopedSkin(ISkin source, int keyCount)
        {
            this.source = source;
            this.keyCount = keyCount;
        }

        public Drawable? GetDrawableComponent(ISkinComponentLookup lookup)
            => source switch
            {
                LegacySkin legacy => legacy.GetDrawableComponentForKeyCount(lookup, keyCount),
                ScriptedSkinWrapper scripted => scripted.GetDrawableComponentForKeyCount(lookup, keyCount),
                _ => source.GetDrawableComponent(lookup),
            };

        public Texture? GetTexture(string componentName) => GetTexture(componentName, default, default);

        public Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT)
            => source switch
            {
                LegacySkin legacy => legacy.GetTextureForKeyCount(componentName, keyCount, wrapModeS, wrapModeT),
                ScriptedSkinWrapper scripted => scripted.GetTextureForKeyCount(componentName, keyCount, wrapModeS, wrapModeT),
                _ => source.GetTexture(componentName, wrapModeS, wrapModeT),
            };

        public ISample? GetSample(ISampleInfo sampleInfo)
            => source switch
            {
                LegacySkin legacy => legacy.GetSampleForKeyCount(sampleInfo, keyCount),
                ScriptedSkinWrapper scripted => scripted.GetSampleForKeyCount(sampleInfo, keyCount),
                _ => source.GetSample(sampleInfo),
            };

        public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup)
            where TLookup : notnull
            where TValue : notnull
            => source switch
            {
                LegacySkin legacy => legacy.GetConfigForKeyCount<TLookup, TValue>(lookup, keyCount),
                ScriptedSkinWrapper scripted => scripted.GetConfigForKeyCount<TLookup, TValue>(lookup, keyCount),
                _ => source.GetConfig<TLookup, TValue>(lookup),
            };
    }
}
