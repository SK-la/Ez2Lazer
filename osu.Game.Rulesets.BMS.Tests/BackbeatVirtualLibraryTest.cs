// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ExternalLibraries;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BackbeatVirtualLibraryTest
    {
        private const string bundle_id = "b-" + "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

        [Test]
        public void TestIdsAreStableAndDistinct()
        {
            Assert.That(BackbeatVirtualLibrary.CreateSetId(bundle_id), Is.EqualTo(BackbeatVirtualLibrary.CreateSetId(bundle_id)));
            Assert.That(BackbeatVirtualLibrary.CreateBeatmapId(bundle_id), Is.EqualTo(BackbeatVirtualLibrary.CreateBeatmapId(bundle_id)));
            Assert.That(BackbeatVirtualLibrary.CreateSetId(bundle_id), Is.Not.EqualTo(BackbeatVirtualLibrary.CreateBeatmapId(bundle_id)));
        }

        [Test]
        public void TestContentRootRoundtripsBundleId()
        {
            string root = Path.Combine(@"E:\data\EzBMS", BackbeatVirtualLibrary.VIRTUAL_DIRECTORY_NAME, bundle_id);

            Assert.That(BackbeatVirtualLibrary.TryGetBundleId(root, out string parsed), Is.True);
            Assert.That(parsed, Is.EqualTo(bundle_id));

            var set = new BeatmapSetInfo { ExternalContentRoot = root, HostingKind = BeatmapSetHostingKind.External };
            Assert.That(BackbeatVirtualLibrary.TryGetBundleId(set, out string fromSet), Is.True);
            Assert.That(fromSet, Is.EqualTo(bundle_id));
        }

        [Test]
        public void TestContentRootRejectsUnrelatedPaths()
        {
            Assert.That(BackbeatVirtualLibrary.TryGetBundleId(@"E:\data\EzBMS\songs", out _), Is.False);
            Assert.That(BackbeatVirtualLibrary.TryGetBundleId(Path.Combine(@"E:\data\EzBMS", BackbeatVirtualLibrary.VIRTUAL_DIRECTORY_NAME, "not-a-bundle"), out _), Is.False);
            Assert.That(BackbeatVirtualLibrary.TryGetBundleId((string?)null, out _), Is.False);
        }

        [Test]
        public void TestChartPathUsesBundleIdAndExtension()
        {
            Assert.That(BackbeatVirtualLibrary.GetChartFilename(bundle_id, ".BME"), Is.EqualTo($"{bundle_id}.bme"));
            Assert.That(BackbeatVirtualLibrary.GetVirtualChartPath(bundle_id, "bms"),
                Is.EqualTo(Path.Combine(BackbeatVirtualLibrary.VIRTUAL_DIRECTORY_NAME, $"{bundle_id}.bms")));
        }

        [Test]
        public void TestResourceStoreResolvesChartAndAssets()
        {
            const string chartText = "#TITLE Backbeat resource test\n#WAV01 kick.wav\n#00111:01\n";
            byte[] assetBytes = { 4, 8, 15, 16, 23, 42 };
            var chart = new BackbeatBmsChart(bundle_id, "Test", "bms", Encoding.UTF8.GetBytes(chartText),
                path => path == "kick.wav" ? new MemoryStream(assetBytes, writable: false) : null);
            var store = new BackbeatBmsResourceStore(chart, BackbeatVirtualLibrary.GetChartFilename(bundle_id, "bms"));

            using (Stream? chartStream = store.GetStream(BackbeatVirtualLibrary.GetChartFilename(bundle_id, "bms")))
            {
                Assert.That(chartStream, Is.Not.Null);
                using var reader = new StreamReader(chartStream!);
                Assert.That(reader.ReadToEnd(), Is.EqualTo(chartText));
            }

            Assert.That(store.Get("kick.wav"), Is.EqualTo(assetBytes));
            Assert.That(store.Get("missing.wav"), Is.Null);
        }

        [Test]
        public void TestBackbeatResourceStoreResolvesWaveAudioToOggButKeepsOtherAssetsExact()
        {
            byte[] audio = { 7, 11, 13 };
            byte[] image = { 17, 19, 23 };
            var chart = new BackbeatBmsChart(bundle_id, "Test", "bms", Array.Empty<byte>(), path => path switch
            {
                "audio/bgm_000.ogg" => new MemoryStream(audio, writable: false),
                "stage.png" => new MemoryStream(image, writable: false),
                _ => null,
            });
            var store = new BackbeatBmsResourceStore(chart, BackbeatVirtualLibrary.GetChartFilename(bundle_id, "bms"));

            using Stream? track = store.GetStream("audio/bgm_000.wav");
            Assert.That(readAll(track!), Is.EqualTo(audio));

            using Stream? background = store.GetStream("stage.png");
            Assert.That(readAll(background!), Is.EqualTo(image));
            Assert.That(store.GetStream("stage.jpg"), Is.Null, "non-audio resources must not get extension substitution");
            Assert.That(store, Is.InstanceOf<IAuthoritativeExternalBeatmapResourceStore>());
        }

        private static byte[] readAll(Stream stream)
        {
            using (stream)
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                return memory.ToArray();
            }
        }
    }
}
