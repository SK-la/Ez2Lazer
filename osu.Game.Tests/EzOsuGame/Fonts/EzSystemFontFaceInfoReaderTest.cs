// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Fonts;
using osu.Game.Graphics;

namespace osu.Game.Tests.EzOsuGame.Fonts
{
    [TestFixture]
    public class EzSystemFontFaceInfoReaderTest
    {
        [Test]
        public void TestStaticSubfamilyName()
        {
            using var host = new TemporaryNativeStorage("ez-font-face-info-static");
            string path = host.GetStorageForDirectory(".").GetFullPath("font.ttf");
            File.WriteAllBytes(path, createFont("Bold Italic"));

            EzSystemFontFaceInfo info = EzSystemFontFaceInfoReader.Read(path);

            Assert.That(info.IsBold, Is.True);
            Assert.That(info.IsItalic, Is.True);
            Assert.That(info.IsVariable, Is.False);
        }

        [Test]
        public void TestDefaultFaceInfoIsNotVariable()
            => Assert.That(default(EzSystemFontFaceInfo).IsVariable, Is.False);

        [Test]
        public void TestVariableStyleAxes()
        {
            using var host = new TemporaryNativeStorage("ez-font-face-info-variable");
            string path = host.GetStorageForDirectory(".").GetFullPath("font.ttf");
            File.WriteAllBytes(path, createFont(
                "Regular",
                ("wght", 100, 400, 900),
                ("ital", 0, 0, 1),
                ("slnt", -12, 0, 0),
                ("opsz", 8, 14, 72)));

            EzSystemFontFaceInfo info = EzSystemFontFaceInfoReader.Read(path);
            var axes = info.CreateVariation(bold: true, italic: true).Axes!.ToDictionary(axis => axis.Key, axis => axis.Value);

            Assert.That(info.SupportsBold, Is.True);
            Assert.That(info.SupportsItalic, Is.True);
            Assert.That(info.SupportsBoldItalic, Is.True);
            Assert.That(axes["wght"], Is.EqualTo(700));
            Assert.That(axes["ital"], Is.EqualTo(1));
            Assert.That(axes["opsz"], Is.EqualTo(14));
        }

        [Test]
        public void TestStyleLookupIdsMatchFontUsageNames()
        {
            const string root = "EzSys-Gameplay";

            Assert.That(EzSystemFontVariantRegistry.GetLookupId(root, FontWeight.Regular, italic: false),
                Is.EqualTo(new FontUsage(root, 18, FontWeight.Regular.ToString()).FontName));
            Assert.That(EzSystemFontVariantRegistry.GetLookupId(root, FontWeight.Bold, italic: false),
                Is.EqualTo(new FontUsage(root, 18, FontWeight.Bold.ToString()).FontName));
            Assert.That(EzSystemFontVariantRegistry.GetLookupId(root, FontWeight.Regular, italic: true),
                Is.EqualTo(new FontUsage(root, 18, FontWeight.Regular.ToString(), italics: true).FontName));
            Assert.That(EzSystemFontVariantRegistry.GetLookupId(root, FontWeight.Bold, italic: true),
                Is.EqualTo(new FontUsage(root, 18, FontWeight.Bold.ToString(), italics: true).FontName));
        }

        private static byte[] createFont(string subfamily, params (string Tag, float Minimum, float Default, float Maximum)[] axes)
        {
            byte[] subfamilyBytes = Encoding.BigEndianUnicode.GetBytes(subfamily);
            int nameLength = 18 + subfamilyBytes.Length;
            int fvarOffset = 44 + nameLength;
            int fvarLength = 16 + axes.Length * 20;
            byte[] data = new byte[fvarOffset + fvarLength];

            writeUInt32(data, 0, 0x00010000);
            writeUInt16(data, 4, 2);
            writeUInt32(data, 12, 0x6e616d65);
            writeUInt32(data, 20, 44);
            writeUInt32(data, 24, (uint)nameLength);
            writeUInt32(data, 28, 0x66766172);
            writeUInt32(data, 36, (uint)fvarOffset);
            writeUInt32(data, 40, (uint)fvarLength);

            writeUInt16(data, 44, 0);
            writeUInt16(data, 46, 1);
            writeUInt16(data, 48, 18);
            writeUInt16(data, 50, 3);
            writeUInt16(data, 52, 1);
            writeUInt16(data, 54, 0x0409);
            writeUInt16(data, 56, 2);
            writeUInt16(data, 58, (ushort)subfamilyBytes.Length);
            writeUInt16(data, 60, 0);
            subfamilyBytes.CopyTo(data, 62);

            writeUInt16(data, fvarOffset, 1);
            writeUInt16(data, fvarOffset + 4, 16);
            writeUInt16(data, fvarOffset + 8, (ushort)axes.Length);
            writeUInt16(data, fvarOffset + 10, 20);

            for (int i = 0; i < axes.Length; i++)
            {
                var axis = axes[i];
                int offset = fvarOffset + 16 + i * 20;
                writeUInt32(data, offset, Encoding.ASCII.GetBytes(axis.Tag).Aggregate(0u, (value, b) => (value << 8) | b));
                writeFixed(data, offset + 4, axis.Minimum);
                writeFixed(data, offset + 8, axis.Default);
                writeFixed(data, offset + 12, axis.Maximum);
            }

            return data;
        }

        private static void writeFixed(byte[] data, int offset, float value)
            => writeUInt32(data, offset, unchecked((uint)Math.Round(value * 65536)));

        private static void writeUInt16(byte[] data, int offset, ushort value)
            => BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(offset), value);

        private static void writeUInt32(byte[] data, int offset, uint value)
            => BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset), value);
    }
}
