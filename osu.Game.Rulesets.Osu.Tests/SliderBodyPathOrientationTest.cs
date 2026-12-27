// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using NUnit.Framework;
using osu.Framework.Graphics.Imaging;
using osu.Game.Rulesets.Osu.Skinning;
using osu.Game.Rulesets.Osu.Skinning.Legacy;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Tests
{
    [TestFixture]
    public partial class SliderBodyPathOrientationTest
    {
        [Test]
        public void TestFirstStripPixelMapsToSliderCentre()
        {
            using var bodyStream = createStream(new Rgba32(255, 0, 0), new Rgba32(0, 0, 255));
            var path = new TestLegacyDrawableSliderPath
            {
                BodyTexture = SliderBodyTexture.FromStreams(bodyStream, null),
                AccentColour = Color4.White,
            };

            assertColour(path.Sample(1), new Color4(1f, 0f, 0f, 1f));
            assertColour(path.Sample(0), new Color4(0f, 0f, 1f, 1f));
        }

        private static MemoryStream createStream(params Rgba32[] pixels)
        {
            using var image = new RgbaImage(pixels.Length, 1, pixels);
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

        private partial class TestLegacyDrawableSliderPath : LegacyDrawableSliderPath
        {
            public Color4 Sample(float position) => ColourAt(position);
        }
    }
}
