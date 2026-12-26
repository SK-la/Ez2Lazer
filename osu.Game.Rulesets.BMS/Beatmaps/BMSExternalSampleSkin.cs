// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using osu.Game.Audio;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Routes Mania/internal skin samples separately from external BMS keysounds.
    /// <see cref="ConvertHitObjectParser.FileHitSampleInfo"/> is resolved only from the prepared
    /// <see cref="BmsKeysoundManager"/> (external folder). All other samples go to <see cref="Inner"/> only.
    /// </summary>
    public sealed class BMSExternalSampleSkin : ISkin
    {
        private readonly BmsKeysoundManager? keysoundManager;
        private readonly bool useSelectedExternalSource;

        public BMSExternalSampleSkin(ISkin inner, BmsKeysoundManager? keysoundManager = null, bool useSelectedExternalSource = false)
        {
            Inner = inner ?? throw new ArgumentNullException(nameof(inner));
            this.keysoundManager = keysoundManager;
            this.useSelectedExternalSource = useSelectedExternalSource || keysoundManager != null;
        }

        /// <summary>Mania / legacy skin for non-BMS-file samples.</summary>
        public ISkin Inner { get; }

        public Drawable? GetDrawableComponent(ISkinComponentLookup lookup) => Inner.GetDrawableComponent(lookup);

        public Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT) => Inner.GetTexture(componentName, wrapModeS, wrapModeT);

        public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup)
            where TLookup : notnull
            where TValue : notnull => Inner.GetConfig<TLookup, TValue>(lookup);

        public ISample? GetSample(ISampleInfo sampleInfo)
        {
            if (sampleInfo is ConvertHitObjectParser.FileHitSampleInfo fileSample)
            {
                BmsKeysoundManager? manager = keysoundManager ?? BmsRuntimeAudioContext.KeysoundManager;
                var prepared = manager?.GetPreparedSample(fileSample.Filename);
                if (prepared != null)
                    return prepared;

                // File samples belong only to the selected source. Never let another skin or source
                // supply a same-named file when the selected chart bundle does not contain it.
                if (useSelectedExternalSource)
                    return null;

                return Inner.GetSample(sampleInfo);
            }

            return Inner.GetSample(sampleInfo);
        }
    }
}
