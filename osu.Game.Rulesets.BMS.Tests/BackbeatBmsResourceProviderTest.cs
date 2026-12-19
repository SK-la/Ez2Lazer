// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using NUnit.Framework;
using osu.Framework.Audio;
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
        public void TestWorkingBeatmapProviderUsesAssetReferenceEncodingEvidence()
        {
            var bytes = new List<byte>();
            bytes.AddRange(Encoding.ASCII.GetBytes("#TITLE "));
            bytes.AddRange(new byte[] { 0x93, 0x8C, 0x95, 0xFB });
            bytes.AddRange(Encoding.ASCII.GetBytes("\n#WAV01 "));
            bytes.AddRange(new byte[] { 0x89, 0xB9 });
            bytes.AddRange(Encoding.ASCII.GetBytes(".wav\n#00111:01\n"));

            var provider = new BackbeatBmsChart(
                "b-" + new string('a', 64),
                "Test",
                "bms",
                bytes.ToArray(),
                _ => null,
                new[] { "音.wav" });
            var working = new BMSWorkingBeatmap(
                "backbeat-virtual/chart.bms",
                createUninitialisedAudioManager(),
                renderer: null,
                chartCache: null,
                beatmapInfoOverride: null,
                resourceProvider: provider,
                chartDescription: null);

            Assert.That(working.Beatmap.BeatmapInfo.Metadata.Title, Is.EqualTo("東方"));
            Assert.That(working.Beatmap.HitObjects.OfType<BMSHitObject>(), Is.Not.Empty);
        }

        [Test]
        public void TestLocalFileAndBackbeatProviderDecodeIdenticalBeatmaps()
        {
            var bytes = new List<byte>();
            bytes.AddRange(Encoding.ASCII.GetBytes("#TITLE "));
            bytes.AddRange(new byte[] { 0x93, 0x8C, 0x95, 0xFB });
            bytes.AddRange(Encoding.ASCII.GetBytes("\n#ARTIST "));
            bytes.AddRange(new byte[] { 0x89, 0xB9 });
            bytes.AddRange(Encoding.ASCII.GetBytes("\n#BPM 150\n#WAV01 "));
            bytes.AddRange(new byte[] { 0x89, 0xB9 });
            bytes.AddRange(Encoding.ASCII.GetBytes(".wav\n#00111:01\n#00112:0100\n"));
            byte[] chartBytes = bytes.ToArray();

            string folder = Path.Combine(Path.GetTempPath(), "bms-provider-parity-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string chartPath = Path.Combine(folder, "chart.bms");
                File.WriteAllBytes(chartPath, chartBytes);
                File.WriteAllBytes(Path.Combine(folder, "音.wav"), new byte[] { 0 });
                string[] assetPaths = Directory.EnumerateFiles(folder)
                                                .Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/'))
                                                .ToArray();
                AudioManager audio = createUninitialisedAudioManager();

                var local = new BMSWorkingBeatmap(chartPath, audio);
                var provider = new BackbeatBmsChart(
                    "b-" + new string('a', 64),
                    "Test",
                    "bms",
                    chartBytes,
                    _ => null,
                    assetPaths);
                var remote = new BMSWorkingBeatmap(
                    "backbeat-virtual/chart.bms",
                    audio,
                    renderer: null,
                    chartCache: null,
                    beatmapInfoOverride: null,
                    resourceProvider: provider,
                    chartDescription: null);

                Assert.Multiple(() =>
                {
                    Assert.That(remote.Beatmap.BeatmapInfo.Metadata.Title, Is.EqualTo(local.Beatmap.BeatmapInfo.Metadata.Title));
                    Assert.That(remote.Beatmap.BeatmapInfo.Metadata.Artist, Is.EqualTo(local.Beatmap.BeatmapInfo.Metadata.Artist));
                    Assert.That(remote.Beatmap.HitObjects.OfType<BMSNote>().Select(note => (note.Column, note.StartTime)),
                        Is.EqualTo(local.Beatmap.HitObjects.OfType<BMSNote>().Select(note => (note.Column, note.StartTime))));
                });
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch
                {
                    // Temp folder cleanup is best effort on Windows.
                }
            }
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
