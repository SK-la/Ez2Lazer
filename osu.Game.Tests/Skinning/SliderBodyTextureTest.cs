// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using NUnit.Framework;
using osu.Framework.Graphics.Imaging;
using osu.Game.Rulesets.Osu.Skinning;
using osuTK.Graphics;

namespace osu.Game.Tests.Skinning
{
    [TestFixture]
    public class SliderBodyTextureTest
    {
        [Test]
        public void TestMiddleRowAndCentreToEdgeSampling()
        {
            using var bodyStream = createStream(3, 3,
                new Rgba32(255, 255, 0), new Rgba32(255, 255, 0), new Rgba32(255, 255, 0),
                new Rgba32(255, 0, 0), new Rgba32(0, 255, 0), new Rgba32(0, 0, 255),
                new Rgba32(255, 0, 255), new Rgba32(255, 0, 255), new Rgba32(255, 0, 255));

            SliderBodyTexture texture = SliderBodyTexture.FromStreams(bodyStream, null)!;

            assertColour(texture.SampleBody(0), new Color4(1f, 0, 0, 1f));
            assertColour(texture.SampleBody(0.25f), new Color4(0.5f, 0.5f, 0, 1));
            assertColour(texture.SampleBody(0.5f), new Color4(0, 1f, 0, 1f));
            assertColour(texture.SampleBody(1), new Color4(0, 0, 1f, 1f));
        }

        [Test]
        public void TestTintAffectsOnlyBodyRgb()
        {
            using var bodyStream = createStream(1, 1, new Rgba32(204, 153, 102, 128));
            SliderBodyTexture texture = SliderBodyTexture.FromStreams(bodyStream, null)!;

            Color4 actual = texture.ColourAt(0, new Color4(0.5f, 0.25f, 1, 0.1f));

            assertColour(actual, new Color4((204 / 255f) * 0.5f, (153 / 255f) * 0.25f, 102 / 255f, 128 / 255f));
        }

        [Test]
        public void TestOverlayCompositesOverBody()
        {
            using var bodyStream = createStream(1, 1, new Rgba32(0, 0, 255, 128));
            using var overlayStream = createStream(1, 1, new Rgba32(255, 0, 0, 128));
            SliderBodyTexture texture = SliderBodyTexture.FromStreams(bodyStream, overlayStream)!;

            assertColour(texture.ColourAt(0, Color4.White), new Color4(2f / 3, 0, 1f / 3, 0.75f));
        }

        [Test]
        public void TestOverlayWithoutBody()
        {
            using var overlayStream = createStream(1, 1, new Rgba32(25, 50, 75, 128));
            SliderBodyTexture texture = SliderBodyTexture.FromStreams(null, overlayStream)!;

            assertColour(texture.ColourAt(0, Color4.White), new Color4(25 / 255f, 50 / 255f, 75 / 255f, 128 / 255f));
        }

        [Test]
        public void TestNoStreamsReturnsNull()
        {
            Assert.That(SliderBodyTexture.FromStreams(null, null), Is.Null);
        }

        private static MemoryStream createStream(int width, int height, params Rgba32[] pixels)
        {
            using var image = new RgbaImage(width, height, pixels);
            var stream = new MemoryStream();
            ImageCodec.Encode(image, stream, ImageFileFormat.Png);
            stream.Position = 0;
            return stream;
        }

        private static void assertColour(Color4 actual, Color4 expected)
        {
            Assert.That(actual.R, Is.EqualTo(expected.R).Within(0.01f));
            Assert.That(actual.G, Is.EqualTo(expected.G).Within(0.01f));
            Assert.That(actual.B, Is.EqualTo(expected.B).Within(0.01f));
            Assert.That(actual.A, Is.EqualTo(expected.A).Within(0.01f));
        }
    }
}
