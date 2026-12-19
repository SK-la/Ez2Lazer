// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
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

        private static string? read(string chart)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(chart));
            return BMSWorkingBeatmap.ReadBackgroundFile(stream);
        }
    }
}
