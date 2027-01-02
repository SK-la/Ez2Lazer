// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using NUnit.Framework;
using osu.Game.Beatmaps;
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

        [TestCase("Backbeat", true)]
        [TestCase("BMS", true)]
        [TestCase("Mania", false)]
        public void TestHashFallbackRequiresBackbeatSource(string source, bool expected)
        {
            var beatmap = new BeatmapInfo(
                new RulesetInfo { ShortName = "bms", Name = "BMS" },
                new BeatmapDifficulty(),
                new BeatmapMetadata { Source = source })
            {
                Hash = bundle_id,
            };

            Assert.That(BackbeatVirtualLibrary.TryGetBundleId(beatmap, out string parsed), Is.EqualTo(expected));

            if (expected)
                Assert.That(parsed, Is.EqualTo(bundle_id));
            else
                Assert.That(parsed, Is.Empty);
        }
    }
}
