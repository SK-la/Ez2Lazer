// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using NUnit.Framework;
using osu.Game.EzOsuGame.Fonts;

namespace osu.Game.Tests.EzOsuGame.Fonts
{
    [TestFixture]
    public class EzSystemEmojiFaceTest
    {
        [Test]
        public void TestCbdtHarmonyEmojiPassesSystemOutlineProbeWithLocalFramework()
        {
            string? path = resolveResourceFont("HMOSColorEmojiCompat.ttf");

            if (path == null)
                Assert.Ignore("Sibling ez2lazer-resources HMOSColorEmojiCompat.ttf not present.");

            Assert.That(EzSystemEmojiFace.IsOutlineUsable(path, 0), Is.True);
            Assert.That(EzSystemEmojiFace.TryCreateListEntry(path, 0), Is.Not.Null);
            Assert.That(EzSystemEmojiFace.TryCreateEntry(path, 0), Is.Not.Null);
        }

        [Test]
        public void TestMonochromeNotoEmojiPassesSystemProbeWhenPresent()
        {
            string? path = resolveResourceFont("NotoEmoji-Regular.ttf");

            if (path == null)
                Assert.Ignore("Sibling ez2lazer-resources NotoEmoji-Regular.ttf not present.");

            Assert.That(EzSystemEmojiFace.IsOutlineUsable(path, 0), Is.True);
            Assert.That(EzSystemEmojiFace.TryCreateEntry(path, 0), Is.Not.Null);
        }

        private static string? resolveResourceFont(string fileName)
        {
            foreach (string baseDir in new[]
                     {
                         Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "ez2lazer-resources", "osu.Game.Resources", "Fonts")),
                         Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "ez2lazer-resources", "osu.Game.Resources", "Fonts")),
                     })
            {
                string path = Path.Combine(baseDir, fileName);

                if (File.Exists(path))
                    return path;
            }

            return null;
        }
    }
}
