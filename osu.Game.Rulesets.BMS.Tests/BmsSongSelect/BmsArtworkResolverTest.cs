// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsArtworkResolverTest
    {
        [Test]
        public void TestDeclaredBannerBeatsStageFile()
        {
            var provider = createProvider("#BANNER jacket.png\n#STAGEFILE stage.png\n",
                ("jacket.png", 1), ("stage.png", 1));

            Assert.That(BmsArtworkResolver.ResolveListArtwork(provider), Is.EqualTo("jacket.png"));
        }

        [Test]
        public void TestBannerFilenameBeatsStageFile()
        {
            var provider = createProvider("#STAGEFILE stage.png\n",
                ("stage.png", 1), ("banner.jpg", 1));

            Assert.That(BmsArtworkResolver.ResolveListArtwork(provider), Is.EqualTo("banner.jpg"));
        }

        [Test]
        public void TestStageFileExtensionFallbackFindsStoredJpg()
        {
            var provider = createProvider("#STAGEFILE title.bmp\n",
                ("TITLE.JPG", 1));

            Assert.That(BmsArtworkResolver.ResolveListArtwork(provider), Is.EqualTo("TITLE.JPG"));
            Assert.That(BmsArtworkResolver.ResolveStageBackground(provider), Is.EqualTo("TITLE.JPG"));
        }

        [Test]
        public void TestStageBackgroundFallsBackToBgFilenameWhenUndeclared()
        {
            var provider = createProvider("#TITLE no bg header\n",
                ("keysound.wav", 1), ("bg.png", 1));

            Assert.That(BmsArtworkResolver.ResolveStageBackground(provider), Is.EqualTo("bg.png"));
        }

        [Test]
        public void TestEmptyDeclaredStageBackgroundFallsBackToChartHeaders()
        {
            var provider = createProvider("#STAGEFILE stage.png\n", ("stage.png", 1));

            Assert.That(BmsArtworkResolver.ResolveStageBackground(provider, " "), Is.EqualTo("stage.png"));
        }

        [Test]
        public void TestStageBackgroundFallsBackToBannerWhenOnlyBannerExists()
        {
            var provider = createProvider("#BANNER cover.png\n",
                ("cover.png", 1));

            Assert.That(BmsArtworkResolver.ResolveStageBackground(provider), Is.EqualTo("cover.png"));
        }

        [Test]
        public void TestBackslashAndCaseInsensitivePathsMatch()
        {
            var provider = createProvider("#STAGEFILE Images\\Stage.BMP\n",
                ("images/stage.bmp", 1));

            Assert.That(BmsArtworkResolver.ResolveStageBackground(provider), Is.EqualTo("images/stage.bmp"));
        }

        [Test]
        public void TestIndexedArtworkResolutionWorksThroughListArtworkCache()
        {
            // Non-local bundle with no local folder still resolves through the shared provider resolver.
            var provider = createProvider("#TITLE x\n#STAGEFILE img.png\n", ("img.png", 1));
            Assert.That(BmsArtworkResolver.ResolveListArtwork(provider), Is.EqualTo("img.png"));
        }

        private static BackbeatBmsChart createProvider(string chartText, params (string Path, int Content)[] files)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(chartText);
            var assets = new Dictionary<string, byte[]>(StringComparer.Ordinal);

            foreach ((string path, int seed) in files)
                assets[path] = new byte[] { (byte)seed };

            return new BackbeatBmsChart("b-0000000000000000000000000000000000000000000000000000000000000001", "test", "bms", bytes,
                path => assets.TryGetValue(path, out byte[]? data) ? new MemoryStream(data) : null,
                files.Select(f => f.Path));
        }
    }
}
