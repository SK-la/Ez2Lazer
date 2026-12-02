// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using osu.Framework.Text;

namespace osu.Game.EzOsuGame.Fonts
{
    public readonly record struct EzSystemFontFaceInfo(
        bool IsBold,
        bool IsItalic,
        int WeightClass,
        bool HasWeightAxis,
        float WeightMinimum,
        float WeightDefault,
        float WeightMaximum,
        bool HasItalicAxis,
        float ItalicMinimum,
        float ItalicDefault,
        float ItalicMaximum,
        bool HasSlantAxis,
        float SlantMinimum,
        float SlantDefault,
        float SlantMaximum,
        IReadOnlyDictionary<string, EzSystemFontAxis> Axes)
    {
        public bool IsVariable => Axes != null && Axes.Count > 0;

        public bool SupportsBold => IsBold || HasWeightAxis && WeightMaximum > WeightDefault;

        public bool SupportsItalic => IsItalic || HasItalicAxis && ItalicMaximum > ItalicDefault || HasSlantAxis && SlantMinimum < SlantDefault;

        public bool SupportsUpright => (!IsItalic || HasItalicAxis || HasSlantAxis)
                                       && (!HasItalicAxis || ItalicMinimum <= 0 && ItalicMaximum >= 0)
                                       && (!HasSlantAxis || SlantMinimum <= 0 && SlantMaximum >= 0);

        public bool SupportsBoldItalic => IsBold && IsItalic
                                          || HasWeightAxis && WeightMaximum > WeightDefault && (HasItalicAxis && ItalicMaximum > ItalicDefault || HasSlantAxis && SlantMinimum < SlantDefault);

        public FontVariation CreateVariation(bool bold, bool italic)
            => CreateVariation(bold ? Math.Max(700, WeightDefault) : WeightDefault, italic);

        public FontVariation CreateVariation(double weight, bool italic)
        {
            var axes = Axes.Select(axis => new KeyValuePair<string, double>(axis.Key, axis.Value.Default)).ToList();

            if (HasWeightAxis)
                setAxis(axes, "wght", Math.Clamp(weight, WeightMinimum, WeightMaximum));

            if (HasItalicAxis)
                setAxis(axes, "ital", Math.Clamp(italic ? 1 : 0, ItalicMinimum, ItalicMaximum));

            if (HasSlantAxis)
                setAxis(axes, "slnt", Math.Clamp(italic && !HasItalicAxis ? -12 : 0, SlantMinimum, SlantMaximum));

            return new FontVariation { Axes = axes };
        }

        private static void setAxis(List<KeyValuePair<string, double>> axes, string name, double value)
        {
            int index = axes.FindIndex(axis => axis.Key == name);
            axes[index] = new KeyValuePair<string, double>(name, value);
        }
    }

    public readonly record struct EzSystemFontAxis(float Minimum, float Default, float Maximum);

    public static class EzSystemFontFaceInfoReader
    {
        private const uint ttc_tag = 0x74746366;
        private const uint fvar_tag = 0x66766172;
        private const uint name_tag = 0x6e616d65;

        public static EzSystemFontFaceInfo Read(string path, int faceIndex = 0)
        {
            using var stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);

            long sfntOffset = getSfntOffset(reader, faceIndex);
            var tables = readTables(reader, sfntOffset);
            string subfamily = readSubfamily(reader, tables);
            int weightClass = getWeightClass(subfamily);
            bool isBold = subfamily.Contains("bold", StringComparison.OrdinalIgnoreCase)
                          || subfamily.Contains("demi", StringComparison.OrdinalIgnoreCase)
                          || subfamily.Contains("black", StringComparison.OrdinalIgnoreCase)
                          || subfamily.Contains("heavy", StringComparison.OrdinalIgnoreCase);
            bool isItalic = subfamily.Contains("italic", StringComparison.OrdinalIgnoreCase)
                            || subfamily.Contains("oblique", StringComparison.OrdinalIgnoreCase);

            bool hasWeightAxis = false;
            float weightMinimum = 0;
            float weightDefault = 0;
            float weightMaximum = 0;
            bool hasItalicAxis = false;
            float italicMinimum = 0;
            float italicDefault = 0;
            float italicMaximum = 0;
            bool hasSlantAxis = false;
            float slantMinimum = 0;
            float slantDefault = 0;
            float slantMaximum = 0;
            var axes = new Dictionary<string, EzSystemFontAxis>(StringComparer.Ordinal);

            if (tables.TryGetValue(fvar_tag, out var fvar))
            {
                stream.Position = fvar.Offset + 8;
                ushort axisCount = readUInt16(reader);
                ushort axisSize = readUInt16(reader);
                long axisOffset = fvar.Offset + readUInt16At(reader, fvar.Offset + 4);

                for (int i = 0; i < axisCount; i++)
                {
                    long current = axisOffset + i * axisSize;
                    stream.Position = current;
                    uint tag = readUInt32(reader);
                    float minimum = readFixed(reader);
                    float defaultValue = readFixed(reader);
                    float maximum = readFixed(reader);
                    axes[formatTag(tag)] = new EzSystemFontAxis(minimum, defaultValue, maximum);

                    switch (tag)
                    {
                        case 0x77676874:
                            hasWeightAxis = true;
                            weightMinimum = minimum;
                            weightDefault = defaultValue;
                            weightMaximum = maximum;
                            break;

                        case 0x6974616c:
                            hasItalicAxis = true;
                            italicMinimum = minimum;
                            italicDefault = defaultValue;
                            italicMaximum = maximum;
                            break;

                        case 0x736c6e74:
                            hasSlantAxis = true;
                            slantMinimum = minimum;
                            slantDefault = defaultValue;
                            slantMaximum = maximum;
                            break;
                    }
                }
            }

            return new EzSystemFontFaceInfo(
                isBold,
                isItalic,
                weightClass,
                hasWeightAxis,
                weightMinimum,
                weightDefault,
                weightMaximum,
                hasItalicAxis,
                italicMinimum,
                italicDefault,
                italicMaximum,
                hasSlantAxis,
                slantMinimum,
                slantDefault,
                slantMaximum,
                axes);
        }

        public static int GetFaceCount(string path)
        {
            using var stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);

            if (readUInt32(reader) != ttc_tag)
                return 1;

            stream.Position = 8;
            uint count = readUInt32(reader);
            return count > 0 && count <= int.MaxValue ? (int)count : 1;
        }

        private static long getSfntOffset(BinaryReader reader, int faceIndex)
        {
            reader.BaseStream.Position = 0;

            if (readUInt32(reader) != ttc_tag)
                return faceIndex == 0 ? 0 : throw new ArgumentOutOfRangeException(nameof(faceIndex));

            reader.BaseStream.Position = 8;
            uint fontCount = readUInt32(reader);

            if (faceIndex < 0 || faceIndex >= fontCount)
                throw new ArgumentOutOfRangeException(nameof(faceIndex));

            reader.BaseStream.Position = 12 + faceIndex * 4L;
            return readUInt32(reader);
        }

        private static Dictionary<uint, (long Offset, uint Length)> readTables(BinaryReader reader, long sfntOffset)
        {
            reader.BaseStream.Position = sfntOffset + 4;
            ushort tableCount = readUInt16(reader);
            var tables = new Dictionary<uint, (long Offset, uint Length)>();

            reader.BaseStream.Position = sfntOffset + 12;

            for (int i = 0; i < tableCount; i++)
            {
                uint tag = readUInt32(reader);
                _ = readUInt32(reader);
                uint offset = readUInt32(reader);
                uint length = readUInt32(reader);
                tables[tag] = (offset, length);
            }

            return tables;
        }

        private static string readSubfamily(BinaryReader reader, Dictionary<uint, (long Offset, uint Length)> tables)
        {
            if (!tables.TryGetValue(name_tag, out var name))
                return string.Empty;

            reader.BaseStream.Position = name.Offset;
            _ = readUInt16(reader);
            ushort recordCount = readUInt16(reader);
            ushort stringOffset = readUInt16(reader);
            string? preferred = null;
            string? fallback = null;

            for (int i = 0; i < recordCount; i++)
            {
                ushort platform = readUInt16(reader);
                _ = readUInt16(reader);
                ushort language = readUInt16(reader);
                ushort nameId = readUInt16(reader);
                ushort length = readUInt16(reader);
                ushort offset = readUInt16(reader);

                if (nameId is not (2 or 17))
                    continue;

                long position = name.Offset + stringOffset + offset;

                if (position + length > name.Offset + name.Length)
                    continue;

                long returnPosition = reader.BaseStream.Position;
                reader.BaseStream.Position = position;
                byte[] bytes = reader.ReadBytes(length);
                reader.BaseStream.Position = returnPosition;
                string value = platform is 0 or 3 ? Encoding.BigEndianUnicode.GetString(bytes) : Encoding.Latin1.GetString(bytes);

                if (nameId == 17 && (language == 0x0409 || preferred == null))
                    preferred = value;
                else if (nameId == 2 && (language == 0x0409 || fallback == null))
                    fallback = value;
            }

            return preferred ?? fallback ?? string.Empty;
        }

        private static ushort readUInt16At(BinaryReader reader, long position)
        {
            long originalPosition = reader.BaseStream.Position;
            reader.BaseStream.Position = position;
            ushort result = readUInt16(reader);
            reader.BaseStream.Position = originalPosition;
            return result;
        }

        private static ushort readUInt16(BinaryReader reader)
            => BinaryPrimitives.ReadUInt16BigEndian(reader.ReadBytes(sizeof(ushort)));

        private static uint readUInt32(BinaryReader reader)
            => BinaryPrimitives.ReadUInt32BigEndian(reader.ReadBytes(sizeof(uint)));

        private static float readFixed(BinaryReader reader)
            => BinaryPrimitives.ReadInt32BigEndian(reader.ReadBytes(sizeof(int))) / 65536f;

        private static string formatTag(uint tag)
            => new string(new[]
            {
                (char)((tag >> 24) & 0xff),
                (char)((tag >> 16) & 0xff),
                (char)((tag >> 8) & 0xff),
                (char)(tag & 0xff),
            });

        private static int getWeightClass(string subfamily)
        {
            if (subfamily.Contains("thin", StringComparison.OrdinalIgnoreCase))
                return 100;
            if (subfamily.Contains("extralight", StringComparison.OrdinalIgnoreCase) || subfamily.Contains("ultralight", StringComparison.OrdinalIgnoreCase))
                return 200;
            if (subfamily.Contains("light", StringComparison.OrdinalIgnoreCase))
                return 300;
            if (subfamily.Contains("semibold", StringComparison.OrdinalIgnoreCase) || subfamily.Contains("demibold", StringComparison.OrdinalIgnoreCase))
                return 600;
            if (subfamily.Contains("extrabold", StringComparison.OrdinalIgnoreCase) || subfamily.Contains("ultrabold", StringComparison.OrdinalIgnoreCase))
                return 800;
            if (subfamily.Contains("black", StringComparison.OrdinalIgnoreCase) || subfamily.Contains("heavy", StringComparison.OrdinalIgnoreCase))
                return 900;
            if (subfamily.Contains("bold", StringComparison.OrdinalIgnoreCase))
                return 700;
            if (subfamily.Contains("medium", StringComparison.OrdinalIgnoreCase))
                return 500;

            return 400;
        }
    }
}
