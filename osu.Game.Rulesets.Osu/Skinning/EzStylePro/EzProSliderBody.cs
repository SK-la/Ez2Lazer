// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using System.Runtime.CompilerServices;
using osu.Framework.Allocation;
using osu.Game.EzOsuGame;
using osu.Game.Rulesets.Osu.Skinning.Legacy;

namespace osu.Game.Rulesets.Osu.Skinning.EzStylePro
{
    public partial class EzProSliderBody : LegacySliderBody
    {
        private static readonly ConditionalWeakTable<EzResourceStore, SliderBodyTextureCache> caches = new ConditionalWeakTable<EzResourceStore, SliderBodyTextureCache>();

        [Resolved(canBeNull: true)]
        private EzResourceStore? resourceStore { get; set; }

        [BackgroundDependencyLoader(true)]
        private void load()
        {
            if (resourceStore != null)
                SetBodyTexture(caches.GetValue(resourceStore, _ => new SliderBodyTextureCache()).Get(resourceStore));
        }

        private sealed class SliderBodyTextureCache
        {
            private readonly object sync = new object();

            private int version = -1;
            private SliderBodyTexture? texture;

            public SliderBodyTexture? Get(EzResourceStore resources)
            {
                lock (sync)
                {
                    while (true)
                    {
                        int resourceVersion = resources.ResourceVersion;

                        if (version == resourceVersion)
                            return texture;

                        using Stream? body = resources.GetEzResourceStream("Slider/Default/sliderbody.png");
                        using Stream? overlay = resources.GetEzResourceStream("Slider/Default/sliderbodyoverlay.png");
                        SliderBodyTexture? loadedTexture = SliderBodyTexture.FromStreams(body, overlay);

                        if (resourceVersion != resources.ResourceVersion)
                            continue;

                        texture = loadedTexture;
                        version = resourceVersion;
                        return texture;
                    }
                }
            }
        }
    }
}
