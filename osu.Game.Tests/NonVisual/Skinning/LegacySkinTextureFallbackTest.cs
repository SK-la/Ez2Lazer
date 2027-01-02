// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using NUnit.Framework;
using NUnit.Framework.Legacy;
using osu.Framework.Audio;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Imaging;
using osu.Framework.IO.Stores;
using osu.Game.Audio;
using osu.Game.Database;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.IO;
using osu.Game.Skinning;
using Moq;

namespace osu.Game.Tests.NonVisual.Skinning
{
    [TestFixture]
    public sealed class LegacySkinTextureFallbackTest
    {
        private static object[][] fallbackTestCases =
        {
            new object[]
            {
                // textures in store
                new[] { "Gameplay/osu/followpoint@2x", "Gameplay/osu/followpoint" },
                // requested component
                "Gameplay/osu/followpoint",
                // returned texture name & scale
                "Gameplay/osu/followpoint@2x", 2
            },
            new object[]
            {
                new[] { "Gameplay/osu/followpoint@2x" },
                "Gameplay/osu/followpoint",
                "Gameplay/osu/followpoint@2x", 2
            },
            new object[]
            {
                new[] { "Gameplay/osu/followpoint" },
                "Gameplay/osu/followpoint",
                "Gameplay/osu/followpoint", 1
            },
            new object[]
            {
                new[] { "Gameplay/osu/followpoint", "followpoint@2x" },
                "Gameplay/osu/followpoint",
                "Gameplay/osu/followpoint", 1
            },
            new object[]
            {
                // Looking up a filename with extension specified should work.
                new[] { "followpoint.png" },
                "followpoint.png",
                "followpoint.png", 1
            },
            new object[]
            {
                // Looking up a filename with extension specified should also work with @2x sprites.
                new[] { "followpoint@2x.png" },
                "followpoint.png",
                "followpoint@2x.png", 2
            },
            new object[]
            {
                // Looking up a path with extension specified should work.
                new[] { "Gameplay/osu/followpoint.png" },
                "Gameplay/osu/followpoint.png",
                "Gameplay/osu/followpoint.png", 1
            },
            new object[]
            {
                // Looking up a path with extension specified should also work with @2x sprites.
                new[] { "Gameplay/osu/followpoint@2x.png" },
                "Gameplay/osu/followpoint.png",
                "Gameplay/osu/followpoint@2x.png", 2
            },
        };

        [TestCaseSource(nameof(fallbackTestCases))]
        public void TestFallbackOrder(string[] filesInStore, string requestedComponent, string expectedTexture, float expectedScale)
        {
            var textureStore = new TestTextureStore(filesInStore);
            var legacySkin = new TestLegacySkin(textureStore);

            var texture = legacySkin.GetTexture(requestedComponent);

            Assert.That(texture, Is.Not.Null);
            ClassicAssert.AreEqual(textureStore.Textures[expectedTexture].Width, texture.Width);
            ClassicAssert.AreEqual(expectedScale, texture.ScaleAdjust);
        }

        [Test]
        public void TestReturnNullOnFallbackFailure()
        {
            var textureStore = new TestTextureStore("sliderb", "hit100");
            var legacySkin = new TestLegacySkin(textureStore);

            var texture = legacySkin.GetTexture("Gameplay/osu/followpoint");

            ClassicAssert.Null(texture);
        }

        [Test]
        public void TestDisallowHighResolutionSprites()
        {
            var textureStore = new TestTextureStore("hitcircle", "hitcircle@2x");
            var legacySkin = new TestLegacySkin(textureStore) { HighResolutionSprites = false };

            var texture = legacySkin.GetTexture("hitcircle");

            Assert.That(texture, Is.Not.Null);
            Assert.That(texture.ScaleAdjust, Is.EqualTo(1));

            var twoTimesTexture = legacySkin.GetTexture("hitcircle@2x");

            Assert.That(twoTimesTexture, Is.Not.Null);
            Assert.That(twoTimesTexture.ScaleAdjust, Is.EqualTo(1));

            ClassicAssert.AreNotEqual(texture, twoTimesTexture);
        }

        [Test]
        public void TestAllowHighResolutionSprites()
        {
            var textureStore = new TestTextureStore("hitcircle", "hitcircle@2x");
            var legacySkin = new TestLegacySkin(textureStore) { HighResolutionSprites = true };

            var texture = legacySkin.GetTexture("hitcircle");

            Assert.That(texture, Is.Not.Null);
            Assert.That(texture.ScaleAdjust, Is.EqualTo(2));

            var twoTimesTexture = legacySkin.GetTexture("hitcircle@2x");

            Assert.That(twoTimesTexture, Is.Not.Null);
            Assert.That(twoTimesTexture.ScaleAdjust, Is.EqualTo(2));

            ClassicAssert.AreEqual(texture, twoTimesTexture);
        }

#nullable enable

        [Test]
        public void TestKeyCountScopedTexturePriorityAndFallback()
        {
            var textureStore = new TestTextureStore("hitcircle", "16k/hitcircle", "mania-key1");
            var skin = new TestLegacySkin(textureStore);
            var scopedSkin = new KeyCountScopedSkin(skin, 16);

            Assert.That(scopedSkin.GetTexture("hitcircle")?.Width, Is.EqualTo(textureStore.Textures["16k/hitcircle"].Width));
            Assert.That(scopedSkin.GetTexture("mania-key1")?.Width, Is.EqualTo(textureStore.Textures["mania-key1"].Width));
        }

        [Test]
        public void TestKeyCountScopedSkinIniOverlaysRootValues()
        {
            var resourceStore = new TestByteResourceStore(new Dictionary<string, byte[]>
            {
                ["skin.ini"] = Encoding.UTF8.GetBytes("[Mania]\nKeys: 16\nColumnWidth: 60\nHitPosition: 400\n"),
                ["16k/skin.ini"] = Encoding.UTF8.GetBytes("[Mania]\nKeys: 16\nHitPosition: 300\n"),
            });

            using var skin = new LegacySkin(new SkinInfo(), null, resourceStore);
            var scopedSkin = new KeyCountScopedSkin(skin, 16);

            var hitPositionLookup = new LegacyManiaSkinConfigurationLookup(16, LegacyManiaSkinConfigurationLookups.HitPosition);
            var columnWidthLookup = new LegacyManiaSkinConfigurationLookup(16, LegacyManiaSkinConfigurationLookups.ColumnWidth, 0);

            Assert.That(skin.GetConfig<LegacyManiaSkinConfigurationLookup, float>(hitPositionLookup)?.Value, Is.EqualTo(128));
            Assert.That(scopedSkin.GetConfig<LegacyManiaSkinConfigurationLookup, float>(hitPositionLookup)?.Value, Is.EqualTo(288));
            Assert.That(scopedSkin.GetConfig<LegacyManiaSkinConfigurationLookup, float>(columnWidthLookup)?.Value, Is.EqualTo(96));
            Assert.That(skin.HasKeyCountScopedConfig(hitPositionLookup, 16), Is.True);
            Assert.That(skin.HasKeyCountScopedConfig(columnWidthLookup, 16), Is.False);
        }

        [Test]
        public void TestKeyCountScopedSkinIniOverridesScriptConfigOnlyForExplicitSettings()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(directory, "16k"));
            string scriptPath = Path.Combine(directory, "Skin.csx");
            File.WriteAllText(scriptPath, string.Empty);
            File.WriteAllText(Path.Combine(directory, "16k", "skin.ini"), "[Mania]\nKeys: 16\nHitPosition: 300\n");

            try
            {
                var skinSource = new Mock<ISkinSource>();
                var resources = new Mock<IStorageResourceProvider>();
                resources.Setup(provider => provider.Renderer).Returns(new DummyRenderer());

                using var skin = new ScriptedSkinWrapper(skinSource.Object, resources.Object, new TestScriptedSkin(), skinInfo: new SkinInfo(), scriptPath: scriptPath);
                var scopedSkin = new KeyCountScopedSkin(skin, 16);
                var hitPositionLookup = new LegacyManiaSkinConfigurationLookup(16, LegacyManiaSkinConfigurationLookups.HitPosition);
                var columnWidthLookup = new LegacyManiaSkinConfigurationLookup(16, LegacyManiaSkinConfigurationLookups.ColumnWidth, 0);

                Assert.That(scopedSkin.GetConfig<LegacyManiaSkinConfigurationLookup, float>(hitPositionLookup)?.Value, Is.EqualTo(288));
                Assert.That(scopedSkin.GetConfig<LegacyManiaSkinConfigurationLookup, float>(columnWidthLookup)?.Value, Is.EqualTo(75));
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        private sealed class TestScriptedSkin : IScriptedSkin
        {
            public string Name => "Test";
            public string Author => "Test";
            public Version Version => new Version(1, 0);

            public void Initialize(ISkinSource baseSkin, IStorageResourceProvider resources)
            {
            }

            public Drawable? GetDrawableComponent(ISkinComponentLookup lookup) => null;

            public Texture? GetTexture(string componentName, WrapMode wrapModeS = default, WrapMode wrapModeT = default) => null;

            public ISample? GetSample(ISampleInfo sampleInfo) => null;

            public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup)
                where TLookup : notnull
                where TValue : notnull
            {
                if (lookup is not LegacyManiaSkinConfigurationLookup maniaLookup)
                    return null;

                float value = maniaLookup.Lookup == LegacyManiaSkinConfigurationLookups.HitPosition ? 100 : 75;
                return SkinUtils.As<TValue>(new Bindable<float>(value));
            }

            public void Dispose()
            {
            }
        }

#nullable disable

        private class TestLegacySkin : LegacySkin
        {
            public bool HighResolutionSprites { get; set; } = true;

            protected override bool AllowHighResolutionSprites => HighResolutionSprites;

            public TestLegacySkin(IResourceStore<TextureUpload> textureStore)
                : base(new SkinInfo(), new TestResourceProvider(textureStore), null, string.Empty)
            {
            }

            private class TestResourceProvider : IStorageResourceProvider
            {
                private readonly IResourceStore<TextureUpload> textureStore;

                public TestResourceProvider(IResourceStore<TextureUpload> textureStore)
                {
                    this.textureStore = textureStore;
                }

                public IRenderer Renderer => new DummyRenderer();
                public AudioManager AudioManager => null;
                public IResourceStore<byte[]> Files => null!;
                public IResourceStore<byte[]> Resources => null!;
                public RealmAccess RealmAccess => null!;
                public IResourceStore<TextureUpload> CreateTextureLoaderStore(IResourceStore<byte[]> underlyingStore) => textureStore;
            }
        }

        private class TestTextureStore : IResourceStore<TextureUpload>
        {
            public readonly Dictionary<string, TextureUpload> Textures;

            public TestTextureStore(params string[] fileNames)
            {
                // use an incrementing width to allow assertion matching on correct textures as they turn from uploads into actual textures.
                int width = 1;
                Textures = fileNames.ToDictionary(fileName => fileName, _ => new TextureUpload(new RgbaImage(width, width++)));
            }

            public TextureUpload Get(string name) => Textures.GetValueOrDefault(name);

            public Task<TextureUpload> GetAsync(string name, CancellationToken cancellationToken = new CancellationToken()) => Task.FromResult(Get(name));

            public Stream GetStream(string name) => throw new NotImplementedException();

            public IEnumerable<string> GetAvailableResources() => throw new NotImplementedException();

            public void Dispose()
            {
            }
        }

        private class TestByteResourceStore : IResourceStore<byte[]>
        {
            private readonly Dictionary<string, byte[]> files;

            public TestByteResourceStore(Dictionary<string, byte[]> files)
            {
                this.files = files;
            }

            public byte[] Get(string name) => files.GetValueOrDefault(name);

            public Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = new CancellationToken()) => Task.FromResult(Get(name));

            public Stream GetStream(string name) => files.TryGetValue(name, out byte[] content) ? new MemoryStream(content, writable: false) : null;

            public IEnumerable<string> GetAvailableResources() => files.Keys;

            public void Dispose()
            {
            }
        }
    }
}
