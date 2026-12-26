// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using NUnit.Framework;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Imaging;
using osu.Framework.Graphics.Textures;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Skinning;
using osu.Game.Rulesets.Osu.Skinning.Legacy;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests
{
    [TestFixture]
    public partial class TestSceneSkinnableSliderBody : OsuSkinnableTestScene
    {
        private DrawableSlider? currentSlider;

        [Test]
        public void TestTextureModes()
        {
            SliderBodyTexture body = createTexture(false);
            SliderBodyTexture bodyAndOverlay = createTexture(true);

            AddStep("show legacy gradient", () => showSlider(null, false));
            assertSliderBody("legacy gradient is present");

            AddStep("show body strip", () => showSlider(body, false));
            assertSliderBody("body strip is present");

            AddStep("show body and overlay strips", () => showSlider(bodyAndOverlay, false));
            assertSliderBody("body and overlay are present");

            AddStep("show Traceable body", () => showSlider(bodyAndOverlay, true));
            AddUntilStep("Traceable clears the body accent alpha", () => currentSlider?.SliderBody?.AccentColour.A == 0);
            AddAssert("Traceable body remains drawable", hasSliderBodySize);
        }

        private void showSlider(SliderBodyTexture? texture, bool traceable)
        {
            if (currentSlider?.Parent is SkinProvidingContainer previousContainer)
                Content.Remove(previousContainer, true);

            var hitObject = new Slider
            {
                StartTime = Time.Current + 1500,
                Position = new Vector2(-100, 0),
                Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(200, 0) }),
            };
            hitObject.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty
            {
                CircleSize = 2,
                SliderTickRate = 3,
            });

            currentSlider = new DrawableSlider(hitObject)
            {
                Anchor = Anchor.Centre,
            };

            if (traceable)
                new OsuModTraceable().ApplyToDrawableHitObject(currentSlider);

            Content.Add(new SkinProvidingContainer(new SliderBodySkin(texture))
            {
                Child = currentSlider,
            });
        }

        private void assertSliderBody(string assertionName)
        {
            AddUntilStep(assertionName, () => currentSlider?.SliderBody is LegacySliderBody);
            AddAssert("slider body has non-zero draw size", hasSliderBodySize);
        }

        private bool hasSliderBodySize()
            => currentSlider?.SliderBody is { DrawWidth: > 0, DrawHeight: > 0 };

        private static SliderBodyTexture createTexture(bool includeOverlay)
        {
            using var bodyImage = new RgbaImage(3, 1, new[]
            {
                new Rgba32(255, 80, 80),
                new Rgba32(80, 255, 80),
                new Rgba32(80, 80, 255),
            });
            using var bodyStream = encode(bodyImage);

            if (!includeOverlay)
                return SliderBodyTexture.FromStreams(bodyStream, null)!;

            using var overlayImage = new RgbaImage(3, 1, new[]
            {
                new Rgba32(255, 255, 255, 100),
                new Rgba32(255, 255, 255, 100),
                new Rgba32(255, 255, 255, 100),
            });
            using var overlayStream = encode(overlayImage);

            return SliderBodyTexture.FromStreams(bodyStream, overlayStream)!;
        }

        private static MemoryStream encode(RgbaImage image)
        {
            var stream = new MemoryStream();
            ImageCodec.Encode(image, stream, ImageFileFormat.Png);
            stream.Position = 0;
            return stream;
        }

        private sealed class SliderBodySkin : ISkin
        {
            private readonly SliderBodyTexture? texture;

            public SliderBodySkin(SliderBodyTexture? texture)
            {
                this.texture = texture;
            }

            public Drawable? GetDrawableComponent(ISkinComponentLookup lookup)
            {
                if (lookup is OsuSkinComponentLookup { Component: OsuSkinComponents.SliderBody })
                    return new LegacySliderBody(texture);

                return null;
            }

            public Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT) => null;

            public ISample? GetSample(ISampleInfo sampleInfo) => null;

            public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup)
                where TLookup : notnull
                where TValue : notnull => null;
        }
    }
}
