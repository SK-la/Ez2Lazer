// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests.Raja
{
    [TestFixture]
    public class BmsRajaBackgroundResolutionTest
    {
        [Test]
        public void TestReadsStageFileAndFallsBackToBackBmp()
        {
            Assert.Multiple(() =>
            {
                Assert.That(read("#TITLE Song\n#STAGEFILE stage.png\n#BACKBMP back.png\n"), Is.EqualTo("stage.png"));
                Assert.That(read("#TITLE Song\n#BACKBMP back.png\n"), Is.EqualTo("back.png"));
                Assert.That(read("#STAGEFILE \n#BACKBMP back.png\n"), Is.EqualTo("back.png"));
                Assert.That(read("#TITLE Song\n#BMP01 chart.bmp\n"), Is.Null);
            });
        }

        [Test]
        public void TestResolvesBackgroundFromAssetPathsLikeLocalFolder()
        {
            string[] paths = { "bg.jpg", "stage.png", "myback.bmp", "sounds/bgm.ogg" };

            Assert.Multiple(() =>
            {
                Assert.That(BMSWorkingBeatmap.ResolveBackgroundFile(paths, null), Is.EqualTo("stage.png"));
                Assert.That(BMSWorkingBeatmap.ResolveBackgroundFile(paths, "missing.png"), Is.EqualTo("stage.png"));
                Assert.That(BMSWorkingBeatmap.ResolveBackgroundFile(paths, "BG.JPG"), Is.EqualTo("bg.jpg"));
                Assert.That(BMSWorkingBeatmap.ResolveBackgroundFile(paths, "sounds/../myback.bmp"), Is.EqualTo("myback.bmp"));
                Assert.That(BMSWorkingBeatmap.ResolveBackgroundFile(new[] { "sounds/bgm.ogg" }, null), Is.Null);
                Assert.That(BMSWorkingBeatmap.ResolveBackgroundFile(new[] { "nested/stage.png" }, null), Is.Null,
                    "local folder fallback only scans the top level");
                Assert.That(BMSWorkingBeatmap.ResolveBackgroundFile(new[] { "nested/stage.png" }, "nested/stage.png"), Is.EqualTo("nested/stage.png"),
                    "a declared path that exists in a subdirectory still resolves");
            });
        }

        [Test]
        public void TestBackgroundPreferenceOrder()
        {
            string[] paths = { "stage.jpg", "stage.png" };

            Assert.That(BMSWorkingBeatmap.ResolveBackgroundFile(paths, null), Is.EqualTo("stage.png"));
        }

        private static string? read(string chart)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(chart));
            return BMSWorkingBeatmap.ReadBackgroundFile(stream);
        }
    }
}
