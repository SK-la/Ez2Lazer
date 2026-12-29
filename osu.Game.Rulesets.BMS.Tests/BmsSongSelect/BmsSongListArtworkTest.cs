// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsSongListArtworkTest
    {
        private string root = string.Empty;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-song-list-artwork-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                Directory.Delete(root, true);
            }
            catch
            {
            }
        }

        [Test]
        public void TestBannerIsPreferredOverStageFile()
        {
            string chart = Path.Combine(root, "chart.bms");
            File.WriteAllText(chart, "#STAGEFILE stage.png\n");
            File.WriteAllBytes(Path.Combine(root, "stage.png"), new byte[] { 1 });
            File.WriteAllBytes(Path.Combine(root, "banner.png"), new byte[] { 1 });

            Assert.That(BmsSongListArtwork.ResolveArtworkPath(chart, root), Is.EqualTo(Path.Combine(root, "banner.png")));
        }

        [Test]
        public void TestStageFileIsUsedWhenThereIsNoBanner()
        {
            string chart = Path.Combine(root, "chart.bms");
            File.WriteAllText(chart, "#STAGEFILE stage.png\n");
            File.WriteAllBytes(Path.Combine(root, "stage.png"), new byte[] { 1 });

            Assert.That(BmsSongListArtwork.ResolveArtworkPath(chart, root), Is.EqualTo(Path.Combine(root, "stage.png")));
        }

        [Test]
        public void TestNoArtworkLeavesThumbnailEmpty()
        {
            string chart = Path.Combine(root, "chart.bms");
            File.WriteAllText(chart, "#TITLE none\n");

            Assert.That(BmsSongListArtwork.ResolveArtworkPath(chart, root), Is.Null);
        }
    }
}
