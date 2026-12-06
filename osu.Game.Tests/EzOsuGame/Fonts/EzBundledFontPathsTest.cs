// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.EzOsuGame.Fonts;

namespace osu.Game.Tests.EzOsuGame.Fonts
{
    [TestFixture]
    public class EzBundledFontPathsTest
    {
        private static readonly string fonts_directory = resolveFontsDirectory();

        private static string resolveFontsDirectory()
        {
            string candidate = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "ez2lazer-resources", "osu.Game.Resources", "Fonts"));

            if (Directory.Exists(candidate))
                return candidate;

            candidate = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "ez2lazer-resources", "osu.Game.Resources", "Fonts"));
            return Directory.Exists(candidate) ? candidate : string.Empty;
        }

        [Test]
        public void TestCatalogMatchesSiblingResourcesWhenPresent()
        {
            if (string.IsNullOrEmpty(fonts_directory))
                Assert.Ignore("Sibling ez2lazer-resources Fonts directory not present.");

            var expectedTtf = Directory.GetFiles(fonts_directory, "*.ttf", SearchOption.TopDirectoryOnly)
                                       .Select(Path.GetFileNameWithoutExtension)
                                       .ToHashSet(StringComparer.OrdinalIgnoreCase);

            string[] catalogPaths = new[]
            {
                EzBundledFontPaths.HARMONY_SANS_SC,
                EzBundledFontPaths.HARMONY_SYMBOL_VF,
            }.Concat(EzBundledFontPaths.PACKAGED_OUTLINE_FALLBACKS).ToArray();

            foreach (string resourcePath in catalogPaths)
            {
                string fileName = Path.GetFileName(resourcePath);
                Assert.That(expectedTtf.Contains(fileName), Is.True, $"Catalog references missing TTF {fileName}");
            }

            // Guard against stale upstream paths.
            Assert.That(catalogPaths.Any(p => p.Contains("Inter/", StringComparison.Ordinal)), Is.False);
            Assert.That(catalogPaths.Any(p => p.Contains("Noto/", StringComparison.Ordinal)), Is.False);
            Assert.That(catalogPaths.Any(p => p.Contains("Emoji/", StringComparison.Ordinal)), Is.False);
            Assert.That(catalogPaths.Any(p => p.Contains("NotoColorEmoji", StringComparison.OrdinalIgnoreCase)), Is.False);
        }

        [Test]
        public void TestHarmonyColorEmojiCompatPassesUiOutlineProbeWithLocalFramework()
        {
            if (string.IsNullOrEmpty(fonts_directory))
                Assert.Ignore("Sibling ez2lazer-resources Fonts directory not present.");

            string path = Path.Combine(fonts_directory, "HMOSColorEmojiCompat.ttf");

            if (!File.Exists(path))
                Assert.Ignore("HMOSColorEmojiCompat.ttf not present.");

            Assert.That(EzOutlineFontProbe.CanRenderProbeEmojiFromFile(path), Is.True);
            Assert.That(EzSystemEmojiFace.TryCreateListEntry(path, 0, "HarmonyOS Color Emoji (随包)"), Is.Not.Null);
            Assert.That(EzSystemEmojiFace.TryCreateEntry(path, 0), Is.Not.Null);
        }
    }
}
