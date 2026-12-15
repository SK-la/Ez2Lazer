// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics.Textures;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.Mania;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsBeatmapAudioResolverTest
    {
        [Test]
        public void TestReturnsNullForNonExternalSet()
        {
            var info = new BeatmapInfo(new BMSRuleset().RulesetInfo)
            {
                BeatmapSet = new BeatmapSetInfo(),
            };

            Assert.That(BmsBeatmapAudioResolver.TryPrepare(new TestWorkingBeatmap(info), null!, preloadKeysounds: false), Is.Null);
        }

        [Test]
        public void TestReturnsNullForNonBmsRuleset()
        {
            var info = new BeatmapInfo
            {
                Ruleset = new ManiaRuleset().RulesetInfo,
                BeatmapSet = new BeatmapSetInfo
                {
                    HostingKind = BeatmapSetHostingKind.External,
                    ExternalContentRoot = @"C:\fake\bms",
                },
            };

            Assert.That(BmsBeatmapAudioResolver.TryPrepare(new TestWorkingBeatmap(info), null!, preloadKeysounds: false), Is.Null);
        }

        [Test]
        public void TestResolvesExternalFolderForDiskSet()
        {
            string folder = Path.Combine(Path.GetTempPath(), "ez2lazer-bms-resolver-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                var set = new BeatmapSetInfo
                {
                    HostingKind = BeatmapSetHostingKind.External,
                    ExternalContentRoot = folder,
                };

                Assert.That(BmsBeatmapAudioResolver.TryResolveContentSource(set, out string resolvedFolder, out var provider), Is.True);
                Assert.That(resolvedFolder, Is.EqualTo(folder));
                Assert.That(provider, Is.Null);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void TestDoesNotResolveNonExternalSet()
        {
            Assert.That(BmsBeatmapAudioResolver.TryResolveContentSource(new BeatmapSetInfo(), out _, out _), Is.False);
            Assert.That(BmsBeatmapAudioResolver.TryResolveContentSource((BeatmapSetInfo?)null, out _, out _), Is.False);
        }

        [Test]
        public void TestResolvesSetlessBackbeatBeatmapFromInjectedSource()
        {
            const string bundle_id = "b-0000000000000000000000000000000000000000000000000000000000000001";
            var info = new BeatmapInfo(new BMSRuleset().RulesetInfo)
            {
                Hash = bundle_id,
                BeatmapSet = null,
                Metadata =
                {
                    Source = "Backbeat",
                    Tags = BackbeatVirtualLibrary.CreateTag(bundle_id, 6, "kcv2"),
                },
            };
            var source = new FakeBackbeatSource();

            Assert.That(BmsBeatmapAudioResolver.TryResolveContentSource(info, source, out string folder, out var provider), Is.True);
            Assert.That(folder, Is.Empty);
            Assert.That(provider, Is.SameAs(source.Chart));
            Assert.That(source.OpenedBundleId, Is.EqualTo(bundle_id));
        }

        private sealed class FakeBackbeatSource : IBackbeatContentSource
        {
            public BackbeatBmsChart Chart { get; } = new BackbeatBmsChart("", "", "bms", Array.Empty<byte>(), _ => null);

            public string? OpenedBundleId { get; private set; }

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles() => Array.Empty<BackbeatBundleEntry>();

            public BackbeatBmsChart TryOpenChart(string bundleId)
            {
                OpenedBundleId = bundleId;
                return Chart;
            }
        }

        private class TestWorkingBeatmap : WorkingBeatmap
        {
            public TestWorkingBeatmap(BeatmapInfo beatmapInfo)
                : base(beatmapInfo, null)
            {
            }

            protected override IBeatmap GetBeatmap() => new BMSBeatmap { BeatmapInfo = BeatmapInfo };

            protected override Track GetBeatmapTrack() => null!;

            protected override ISkin GetSkin() => null!;

            public override Texture? GetBackground() => null;

            public override Stream? GetStream(string storagePath) => null;
        }
    }
}
