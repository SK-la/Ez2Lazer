// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using NUnit.Framework;
using osu.Framework.Text;
using osu.Game.EzOsuGame.Fonts;

namespace osu.Game.Tests.EzOsuGame.Fonts
{
    [TestFixture]
    public class EzHarmonyBundledFontProbeTest
    {
        private static readonly string hm_fonts_directory = resolveHarmonyFontsDirectory();

        private static string resolveHarmonyFontsDirectory()
        {
            string candidate = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "ez2lazer-resources", "osu.Game.Resources", "Fonts"));

            if (Directory.Exists(candidate))
                return candidate;

            candidate = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "ez2lazer-resources", "osu.Game.Resources", "Fonts"));
            return Directory.Exists(candidate) ? candidate : string.Empty;
        }

        [Test]
        public void TestHarmonyBundledFontsExistAndLoadWhenPresent()
        {
            if (string.IsNullOrEmpty(hm_fonts_directory))
            {
                Assert.Ignore("Sibling ez2lazer-resources Fonts directory not present.");
                return;
            }

            assertSansUiFont();
            assertSymbolFont();
            assertColorEmojiCompatFont();
            assertColorEmojiFlagsFont();
        }

        private static void assertSansUiFont()
        {
            string path = Path.Combine(hm_fonts_directory, "HarmonyOS_Sans_SC.ttf");
            Assert.That(File.Exists(path), Is.True);

            EzSystemFontFaceInfo info = EzSystemFontFaceInfoReader.Read(path);
            Assert.That(info.IsVariable, Is.True);
            Assert.That(info.HasWeightAxis, Is.True);
            Assert.That(OutlineFont.TryHasAnyCodepoint(path, 0, new[] { 0x41, 0x4E2D }), Is.True);
        }

        private static void assertSymbolFont()
        {
            string path = Path.Combine(hm_fonts_directory, "HMSymbolVF.ttf");
            Assert.That(File.Exists(path), Is.True);

            EzSystemFontFaceInfo info = EzSystemFontFaceInfoReader.Read(path);
            Assert.That(info.IsVariable, Is.True);
            Assert.That(info.HasWeightAxis, Is.True);
            // HM Symbol uses PUA assignments (HarmonyOS icon set), not general Latin/CJK.
            Assert.That(OutlineFont.TryHasAnyCodepoint(path, 0, new[] { 0xF0000, 0xF0001 }), Is.True);
        }

        private static void assertColorEmojiCompatFont()
        {
            string path = Path.Combine(hm_fonts_directory, "HMOSColorEmojiCompat.ttf");
            Assert.That(File.Exists(path), Is.True);

            EzSystemFontFaceInfo info = EzSystemFontFaceInfoReader.Read(path);
            Assert.That(info.IsVariable, Is.False);
            Assert.That(OutlineFont.TryHasAnyCodepoint(path, 0, new[] { 0x1F600, 0x2764, 0x1F389 }), Is.True);
        }

        private static void assertColorEmojiFlagsFont()
        {
            string path = Path.Combine(hm_fonts_directory, "HMOSColorEmojiFlags.ttf");
            Assert.That(File.Exists(path), Is.True);

            EzSystemFontFaceInfo info = EzSystemFontFaceInfoReader.Read(path);
            Assert.That(info.IsVariable, Is.False);
            Assert.That(OutlineFont.TryHasAnyCodepoint(path, 0, new[] { 0x1F1E8, 0x1F1F3, 0x1F1FA, 0x1F1F8 }), Is.True);
        }
    }
}
