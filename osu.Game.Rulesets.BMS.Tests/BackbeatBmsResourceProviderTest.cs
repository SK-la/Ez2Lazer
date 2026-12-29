// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using NUnit.Framework;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using osu.Game.Audio;
using osu.Game.Skinning;
using osu.Framework.Audio;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Objects.Legacy;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BackbeatBmsResourceProviderTest
    {
        [Test]
        public void TestProviderChartStreamDecodesThroughExistingBmsDecoder()
        {
            const string chart = "#TITLE Backbeat test\n#ARTIST Unit test\n#WAV01 hit.wav\n#00111:01\n";
            var source = new FakeSource(Encoding.UTF8.GetBytes(chart));
            using Stream stream = source.OpenChartStream();
            using var reader = new LineBufferedReader(stream);
            var beatmap = new BMSBeatmapDecoder().Decode(reader) as BMSBeatmap;

            Assert.That(beatmap, Is.Not.Null);
            Assert.That(beatmap!.BeatmapInfo.Metadata.Title, Is.EqualTo("Backbeat test"));
            Assert.That(beatmap.HitObjects.OfType<BMSHitObject>().Any(), Is.True);
        }

        [Test]
        public void TestWorkingBeatmapAndManiaConversionKeepProviderChartObjects()
        {
            const string chart = "#TITLE Backbeat test\n#ARTIST Unit test\n#WAV01 hit.wav\n#00111:01\n";
            var source = new FakeSource(Encoding.UTF8.GetBytes(chart));
            var working = new BMSWorkingBeatmap(
                "backbeat-virtual/chart.bms",
                createUninitialisedAudioManager(),
                renderer: null,
                chartCache: null,
                beatmapInfoOverride: null,
                resourceProvider: source,
                chartDescription: "Backbeat test");

            Assert.That(working.Beatmap.HitObjects.OfType<BMSHitObject>(), Is.Not.Empty,
                "the gameplay WorkingBeatmap must decode hit objects from the Backbeat provider stream");

            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(working.Beatmap);
            Assert.That(converted.HitObjects, Is.Not.Empty,
                "the Mania-compatible playable beatmap must retain the provider chart's hit objects");
        }

        [Test]
        public void TestProviderReturnsResolvedAssetAsStream()
        {
            byte[] expected = { 1, 4, 9, 16 };
            var source = new FakeSource(Array.Empty<byte>(), new Dictionary<string, byte[]>
            {
                ["hit.wav"] = expected,
            });

            using Stream? asset = source.OpenStream("hit.wav");
            using var result = new MemoryStream();
            asset!.CopyTo(result);

            Assert.That(result.ToArray(), Is.EqualTo(expected));
        }

        [Test]
        public void TestAudioStoreFallsBackToMatchingExtension()
        {
            byte[] expected = { 5, 8, 13, 21 };
            var source = new FakeSource(Array.Empty<byte>(), new Dictionary<string, byte[]>
            {
                ["folder/hit.ogg"] = expected,
            });
            var store = new BmsProviderAudioResourceStore(source);

            using Stream? asset = store.GetStream("folder/hit.wav");

            Assert.That(readAll(asset!), Is.EqualTo(expected));
            Assert.That(source.Lookups, Is.EqualTo(new[] { "folder/hit.wav", "folder/hit.flac", "folder/hit.ogg" }));
        }

        [Test]
        public void TestAudioStoreCachesBasenameIndexAcrossFallbackLookups()
        {
            byte[] expected = { 2, 3, 5, 7 };
            var source = new FakeSource(Array.Empty<byte>(), new Dictionary<string, byte[]>
            {
                ["assets/hit.ogg"] = expected,
            });
            using var store = new BmsProviderAudioResourceStore(source);

            using Stream? firstAsset = store.GetStream("first/hit.wav");
            using Stream? secondAsset = store.GetStream("second/hit.wav");

            Assert.That(readAll(firstAsset!), Is.EqualTo(expected));
            Assert.That(readAll(secondAsset!), Is.EqualTo(expected));
            Assert.That(source.AvailableResourceRequests, Is.EqualTo(1), "the path and basename indexes should be created together once");
        }

        [Test]
        public void TestAudioStorePrefersExactExtensionMatch()
        {
            byte[] wav = { 1 };
            byte[] ogg = { 2 };
            var source = new FakeSource(Array.Empty<byte>(), new Dictionary<string, byte[]>
            {
                ["hit.wav"] = wav,
                ["hit.ogg"] = ogg,
            });
            var store = new BmsProviderAudioResourceStore(source);

            using Stream? asset = store.GetStream("hit.wav");

            Assert.That(readAll(asset!), Is.EqualTo(wav));
            Assert.That(source.Lookups, Is.EqualTo(new[] { "hit.wav" }));
        }

        [Test]
        public void TestAudioStoreReturnsMissingWhenNoSupportedExtensionExists()
        {
            var source = new FakeSource(Array.Empty<byte>());
            var store = new BmsProviderAudioResourceStore(source);

            Assert.That(store.GetStream("missing.wav"), Is.Null);
            Assert.That(source.Lookups, Is.EqualTo(new[] { "missing.wav", "missing.flac", "missing.ogg", "missing.mp3" }));
        }

        [Test]
        public void TestMissingProviderAssetDoesNotFallBackToInnerSkin()
        {
            var source = new FakeSource(Encoding.UTF8.GetBytes("#WAV01 missing.wav\\n#00111:01"));
            var working = new BMSWorkingBeatmap(
                "backbeat-virtual/chart.bms",
                createUninitialisedAudioManager(),
                renderer: null,
                chartCache: null,
                beatmapInfoOverride: null,
                resourceProvider: source,
                chartDescription: "Backbeat test");
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeySoundManager();
            TestReflectionHelpers.SetField(working, "<KeySoundManager>k__BackingField", manager);
            var inner = new TrackingSkin();
            var skin = new BMSExternalSampleSkin(inner, manager);

            ISample? result = skin.GetSample(new ConvertHitObjectParser.FileHitSampleInfo("missing.wav", 100));

            Assert.That(result, Is.Null);
            Assert.That(inner.SampleLookups, Is.Empty, "a missing Backbeat asset must not be supplied by the inner/local skin");
        }

        [Test]
        public void TestFolderResourceProviderCannotReadBackbeatProviderAssets()
        {
            string root = Path.Combine(Path.GetTempPath(), "bms-provider-isolation-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string chartPath = Path.Combine(root, "chart.bms");
            File.WriteAllText(chartPath, "#TITLE local");
            var folderProvider = new BmsFolderChartResourceProvider(chartPath);
            var backbeatProvider = new FakeSource(Array.Empty<byte>(), new Dictionary<string, byte[]>
            {
                ["hit.wav"] = new byte[] { 1, 2, 3 },
            });

            try
            {
                using Stream? localAsset = folderProvider.OpenStream("hit.wav");
                using Stream? backbeatAsset = backbeatProvider.OpenStream("hit.wav");

                Assert.That(localAsset, Is.Null);
                Assert.That(backbeatAsset, Is.Not.Null);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Test]
        public void TestFolderProviderStaysInsideItsSelectedFolder()
        {
            string root = Path.Combine(Path.GetTempPath(), "bms-provider-root-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string chartPath = Path.Combine(root, "chart.bms");
            string localPath = Path.Combine(root, "hit.wav");
            byte[] expected = { 7, 11, 13 };

            try
            {
                File.WriteAllText(chartPath, "#TITLE local");
                File.WriteAllBytes(localPath, expected);
                var provider = new BmsFolderChartResourceProvider(chartPath);

                Assert.That(readAll(provider.OpenStream("hit.wav")!), Is.EqualTo(expected));
                Assert.That(provider.OpenStream("../hit.wav"), Is.Null);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        private sealed class TrackingSkin : ISkin
        {
            public List<ISampleInfo> SampleLookups { get; } = new List<ISampleInfo>();
            public Drawable? GetDrawableComponent(ISkinComponentLookup lookup) => null;
            public Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT) => null;
            public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup) where TLookup : notnull where TValue : notnull => null;

            public ISample? GetSample(ISampleInfo sampleInfo)
            {
                SampleLookups.Add(sampleInfo);
                return null;
            }
        }

        private static AudioManager createUninitialisedAudioManager()
        {
#pragma warning disable SYSLIB0050
            return (AudioManager)FormatterServices.GetUninitializedObject(typeof(AudioManager));
#pragma warning restore SYSLIB0050
        }

        private static byte[] readAll(Stream stream)
        {
            using (stream)
            using (var result = new MemoryStream())
            {
                stream.CopyTo(result);
                return result.ToArray();
            }
        }

        private sealed class FakeSource : IBmsChartResourceProvider
        {
            private readonly byte[] chart;
            private readonly Dictionary<string, byte[]> assets;

            public FakeSource(byte[] chart, Dictionary<string, byte[]>? assets = null)
            {
                this.chart = chart;
                this.assets = assets ?? new Dictionary<string, byte[]>();
            }

            public List<string> Lookups { get; } = new List<string>();
            public int AvailableResourceRequests { get; private set; }

            public Stream OpenChartStream() => new MemoryStream(chart, writable: false);

            public Stream? OpenStream(string path)
            {
                Lookups.Add(path);
                return assets.TryGetValue(path, out byte[]? asset) ? new MemoryStream(asset, writable: false) : null;
            }

            public IReadOnlyList<string> GetAvailableResources()
            {
                AvailableResourceRequests++;
                return assets.Keys.ToArray();
            }
        }
    }
}
