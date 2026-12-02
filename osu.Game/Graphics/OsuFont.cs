// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using osu.Framework.Graphics.Sprites;

namespace osu.Game.Graphics
{
    public static class OsuFont
    {
        /// <summary>
        /// The default font size.
        /// </summary>
        public const float DEFAULT_FONT_SIZE = 16;

        private static readonly Typeface[] all_typefaces = Enum.GetValues<Typeface>();
        private static readonly Dictionary<Typeface, string> family_overrides = new Dictionary<Typeface, string>();
        private static readonly Dictionary<Typeface, (bool Bold, bool Italic)> style_overrides = new Dictionary<Typeface, (bool Bold, bool Italic)>();

        /// <summary>
        /// Template font styles which should be preferred whenever possible for UI elements.
        /// </summary>
        public static class Style
        {
            /// <summary>
            /// Equivalent to Torus with 32px size and semi-bold weight.
            /// </summary>
            public static FontUsage Title => GetFont(Typeface.TorusAlternate, size: 32, weight: FontWeight.Regular);

            /// <summary>
            /// Default UI typeface with 28px size and regular weight.
            /// </summary>
            public static FontUsage Subtitle => GetFont(size: 28, weight: FontWeight.Regular);

            /// <summary>
            /// Default UI typeface with 22px size and bold weight.
            /// </summary>
            public static FontUsage Heading1 => GetFont(size: 22, weight: FontWeight.Bold);

            /// <summary>
            /// Default UI typeface with 18px size and semi-bold weight.
            /// </summary>
            public static FontUsage Heading2 => GetFont(size: 18, weight: FontWeight.SemiBold);

            /// <summary>
            /// Default UI typeface with 16px size and regular weight.
            /// </summary>
            public static FontUsage Body => GetFont(size: DEFAULT_FONT_SIZE, weight: FontWeight.Regular);

            /// <summary>
            /// Default UI typeface with 14px size and regular weight.
            /// </summary>
            public static FontUsage Caption1 => GetFont(size: 14, weight: FontWeight.Regular);

            /// <summary>
            /// Default UI typeface with 12px size and regular weight.
            /// </summary>
            public static FontUsage Caption2 => GetFont(size: 12, weight: FontWeight.Regular);
        }

        /// <summary>
        /// The default font.
        /// </summary>
        public static FontUsage Default => GetFont(weight: FontWeight.Regular);

        /// <summary>
        /// Font face for numeric display.
        /// </summary>
        public static FontUsage Numeric => GetFont(Typeface.Venera, weight: FontWeight.Bold);

        /// <summary>
        /// Default font face for UI and game elements.
        /// </summary>
        public static FontUsage Torus => GetFont(Typeface.Torus, weight: FontWeight.Regular);

        /// <summary>
        /// Default font face with alternate character set for headings and flair text.
        /// </summary>
        public static FontUsage TorusAlternate => GetFont(Typeface.TorusAlternate, weight: FontWeight.Regular);

        public static FontUsage Inter => GetFont(Typeface.Inter, weight: FontWeight.Regular);

        /// <summary>
        /// Remap a built-in <see cref="Typeface"/> to an alternate <see cref="FontUsage"/> family id
        /// (e.g. a registered system outline font). Pass null/empty to clear.
        /// </summary>
        public static void SetFamilyOverride(Typeface typeface, string familyName)
        {
            if (string.IsNullOrWhiteSpace(familyName))
                family_overrides.Remove(typeface);
            else
                family_overrides[typeface] = familyName;
        }

        public static void ClearFamilyOverrides() => family_overrides.Clear();

        public static void ClearFontStyleOverrides() => style_overrides.Clear();

        public static bool HasFamilyOverride(Typeface typeface) => family_overrides.ContainsKey(typeface);

        public static void SetFontStyleOverride(Typeface typeface, bool bold, bool italic)
        {
            if (bold || italic)
                style_overrides[typeface] = (bold, italic);
            else
                style_overrides.Remove(typeface);
        }

        internal static bool TryGetTypeface(string family, out Typeface typeface)
        {
            foreach (Typeface candidate in all_typefaces)
            {
                if (GetFamilyString(candidate) == family)
                {
                    typeface = candidate;
                    return true;
                }
            }

            typeface = default;
            return false;
        }

        /// <summary>
        /// Retrieves a <see cref="FontUsage"/>.
        /// </summary>
        public static FontUsage GetFont(Typeface typeface = Typeface.Torus, float size = DEFAULT_FONT_SIZE, FontWeight weight = FontWeight.Regular, bool italics = false, bool fixedWidth = false)
        {
            string familyString = GetFamilyString(typeface);

            if (style_overrides.TryGetValue(typeface, out var style))
            {
                if (style.Bold && weight < FontWeight.Bold)
                    weight = FontWeight.Bold;

                italics |= style.Italic;
            }

            string weightString = GetWeightString(familyString, weight);

            return new FontUsage(familyString, size, weightString, getItalics(typeface, italics), fixedWidth);
        }

        private static bool getItalics(Typeface typeface, bool italicsRequested)
        {
            return italicsRequested && (family_overrides.ContainsKey(typeface)
                                        || style_overrides.TryGetValue(typeface, out var style) && style.Italic);
        }

        /// <summary>
        /// Retrieves the string representation of a <see cref="Typeface"/>.
        /// </summary>
        public static string GetFamilyString(Typeface typeface)
        {
            if (family_overrides.TryGetValue(typeface, out string overrideFamily))
                return overrideFamily;

            return getBuiltInFamilyString(typeface);
        }

        internal static FontUsage GetBuiltInFont(Typeface typeface, float size, FontWeight weight, bool italics = false, bool fixedWidth = false)
        {
            string family = getBuiltInFamilyString(typeface);
            return new FontUsage(family, size, GetWeightString(family, weight), italics, fixedWidth);
        }

        private static string getBuiltInFamilyString(Typeface typeface)
        {
            switch (typeface)
            {
                case Typeface.Venera:
                    return @"Venera";

                case Typeface.Torus:
                    return @"Torus";

                case Typeface.TorusAlternate:
                    return @"Torus-Alternate";

                case Typeface.Inter:
                    return @"Inter";
            }

            return null;
        }

        /// <summary>
        /// Retrieves the string representation of a <see cref="FontWeight"/>.
        /// </summary>
        public static string GetWeightString(string family, FontWeight weight)
        {
            // Preserve Torus's existing Medium appearance with the bundled Regular outline instance.
            if ((family == @"Torus" || family == @"Torus-Alternate") && weight == FontWeight.Medium)
                weight = FontWeight.Regular;

            return weight.ToString();
        }
    }

    public static class OsuFontExtensions
    {
        public static FontUsage With(this FontUsage usage, Typeface? typeface = null, float? size = null, FontWeight? weight = null, bool? italics = null, bool? fixedWidth = null)
        {
            if (typeface == null && OsuFont.TryGetTypeface(usage.Family, out Typeface usageTypeface))
                typeface = usageTypeface;

            if (typeface != null)
            {
                FontWeight effectiveWeight = weight ?? (Enum.TryParse(usage.Weight, out FontWeight parsedWeight) ? parsedWeight : FontWeight.Medium);
                return OsuFont.GetFont(typeface.Value, size ?? usage.Size, effectiveWeight, italics ?? usage.Italics, fixedWidth ?? usage.FixedWidth);
            }

            string familyString = usage.Family;
            string weightString = weight != null ? OsuFont.GetWeightString(familyString, weight.Value) : usage.Weight;

            return usage.With(familyString, size, weightString, italics, fixedWidth);
        }
    }

    public enum Typeface
    {
        Venera,
        Torus,

        [Description("Torus (alternate)")]
        TorusAlternate,
        Inter,
    }

    public enum FontWeight
    {
        Light = 300,
        Regular = 400,
        Medium = 500,
        SemiBold = 600,
        Bold = 700,
        Black = 900
    }
}
