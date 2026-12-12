// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Audio;
using osu.Framework.IO.Stores;
using osu.Game.Beatmaps.ExternalLibraries;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Mania.Beatmaps;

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
        public void TestExternalResourceRegistryReturnsRegisteredStore()
        {
            const string contentRoot = "C:/library/virtual-test/bundle-1";
            byte[] audio = { 2, 3, 5, 7 };
            var source = new FakeExternalSource(contentRoot, new Dictionary<string, byte[]>
            {
                ["sound/bgm_000.ogg"] = audio,
            });
            ExternalBeatmapResourceSourceRegistry.Register(source);

            try
            {
                var store = ExternalBeatmapResourceSourceRegistry.TryCreateStore(contentRoot);

                Assert.That(store, Is.SameAs(source.Store));
                Assert.That(store, Is.InstanceOf<IAuthoritativeExternalBeatmapResourceStore>());

                using Stream? track = store!.GetStream("sound/bgm_000.ogg");
                Assert.That(readAll(track!), Is.EqualTo(audio));
                Assert.That(store.GetStream("sound/missing.ogg"), Is.Null);
            }
            finally
            {
                ExternalBeatmapResourceSourceRegistry.Unregister(source);
            }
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

        private sealed class FakeExternalSource : IExternalBeatmapResourceSource
        {
            private readonly string contentRoot;

            public FakeExternalSource(string contentRoot, Dictionary<string, byte[]> assets)
            {
                this.contentRoot = contentRoot;
                Store = new FakeAuthoritativeStore(assets);
            }

            public IResourceStore<byte[]> Store { get; }

            public bool TryCreateStore(string root, out IResourceStore<byte[]> store)
            {
                store = Store;
                return string.Equals(root, contentRoot, StringComparison.OrdinalIgnoreCase);
            }
        }

        private sealed class FakeAuthoritativeStore : IAuthoritativeExternalBeatmapResourceStore
        {
            private readonly Dictionary<string, byte[]> assets;

            public FakeAuthoritativeStore(Dictionary<string, byte[]> assets) => this.assets = assets;

            public byte[] Get(string name) => assets.GetValueOrDefault(name)!;

            public Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(Get(name));
            }

            public Stream? GetStream(string name)
                => assets.TryGetValue(name, out byte[]? bytes) ? new MemoryStream(bytes, writable: false) : null;

            public IEnumerable<string> GetAvailableResources() => assets.Keys;

            public void Dispose()
            {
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

            public Stream OpenChartStream() => new MemoryStream(chart, writable: false);

            public Stream? OpenStream(string path)
            {
                Lookups.Add(path);
                return assets.TryGetValue(path, out byte[]? asset) ? new MemoryStream(asset, writable: false) : null;
            }
        }
    }
}
