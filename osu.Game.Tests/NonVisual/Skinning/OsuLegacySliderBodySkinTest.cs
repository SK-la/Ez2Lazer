// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Imaging;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Game.Audio;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Skinning.Legacy;
using osu.Game.Skinning;

namespace osu.Game.Tests.NonVisual.Skinning
{
    [TestFixture]
    public class OsuLegacySliderBodySkinTest
    {
        [TestCase("sliderbody.png")]
        [TestCase("sliderbody.jpg")]
        [TestCase("sliderbody.jpeg")]
        [TestCase("sliderbodyoverlay.png")]
        public void TestStripFileProvidesSliderBody(string filename)
        {
            using var skin = new TestSkin(new Dictionary<string, byte[]>
            {
                [filename] = createImageBytes(filename.EndsWith(".png", StringComparison.Ordinal)),
            });
            var transformer = new OsuLegacySkinTransformer(skin);

            Drawable? body = transformer.GetDrawableComponent(new OsuSkinComponentLookup(OsuSkinComponents.SliderBody));

            Assert.That(body, Is.TypeOf<LegacySliderBody>());
            Assert.That(transformer.IsProvidingLegacyResources, Is.True);
        }

        [Test]
        public void TestNoStripLeavesSliderBodyUnavailableWithoutLegacyHitCircle()
        {
            using var skin = new TestSkin(new Dictionary<string, byte[]>());
            var transformer = new OsuLegacySkinTransformer(skin);

            Assert.That(transformer.GetDrawableComponent(new OsuSkinComponentLookup(OsuSkinComponents.SliderBody)), Is.Null);
            Assert.That(transformer.IsProvidingLegacyResources, Is.False);
        }

        [Test]
        public void TestGetStreamReadsFallbackStore()
        {
            const string filename = "sliderbody.png";
            using var skin = new TestSkin(new Dictionary<string, byte[]>
            {
                [filename] = createImageBytes(true),
            });

            using Stream? stream = skin.GetStream(filename);

            Assert.That(stream, Is.Not.Null);
            Assert.That(stream!.CanRead, Is.True);
        }

        private static byte[] createImageBytes(bool png)
        {
            using var image = new RgbaImage(2, 1, new[] { new Rgba32(255, 128, 64), new Rgba32(64, 128, 255) });
            using var stream = new MemoryStream();
            ImageCodec.Encode(image, stream, png ? ImageFileFormat.Png : ImageFileFormat.Jpeg);
            return stream.ToArray();
        }

        private sealed class TestSkin : Skin
        {
            public TestSkin(Dictionary<string, byte[]> files)
                : base(new SkinInfo(), null, new TestResourceStore(files), string.Empty)
            {
            }

            public override Drawable? GetDrawableComponent(ISkinComponentLookup lookup) => null;

            public override Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT) => null;

            public override ISample? GetSample(ISampleInfo sampleInfo) => null;

            public override IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup) => null;
        }

        private sealed class TestResourceStore : IResourceStore<byte[]>
        {
            private readonly Dictionary<string, byte[]> files;

            public TestResourceStore(Dictionary<string, byte[]> files)
            {
                this.files = files;
            }

            public byte[] Get(string name) => files.GetValueOrDefault(name)!;

            public Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(Get(name));

            public Stream GetStream(string name)
                => Get(name) is byte[] data ? new MemoryStream(data, writable: false) : null!;

            public IEnumerable<string> GetAvailableResources() => files.Keys.ToArray();

            public void Dispose()
            {
            }
        }
    }
}
