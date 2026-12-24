// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using osu.Framework.Graphics.Sprites;
using osu.Game.EzOsuGame.Fonts;

namespace osu.Game.Graphics
{
    public static class OsuFont
    {
        /// <summary>
        /// The default font size.
        /// </summary>
        public const float DEFAULT_FONT_SIZE = 16;

        private static readonly Typeface[] all_typefaces = { Typeface.Numeric, Typeface.UiDefault, Typeface.TitleAlternate, Typeface.Inter };
        private static readonly Dictionary<Typeface, string> family_overrides = new Dictionary<Typeface, string>();
        private static readonly Dictionary<Typeface, (bool Bold, bool Italic)> style_overrides = new Dictionary<Typeface, (bool Bold, bool Italic)>();

        /// <summary>
        /// Template font styles which should be preferred whenever possible for UI elements.
        /// </summary>
        public static class Style
        {
            /// <summary>
            /// Title alternate typeface with 32px size and regular weight.
            /// </summary>
            public static FontUsage Title => GetFont(Typeface.TitleAlternate, size: 32, weight: FontWeight.Regular);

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

            /// <summary>
            /// Default UI typeface with 14px size and medium weight.
            /// </summary>
            public static FontUsage Tab => GetFont(size: 14, weight: FontWeight.Medium);
        }

        /// <summary>
        /// The default font.
        /// </summary>
        public static FontUsage Default => GetFont(weight: FontWeight.Regular);

        /// <summary>
        /// Font face for numeric display.
        /// </summary>
        public static FontUsage Numeric => GetFont(Typeface.Numeric, weight: FontWeight.Bold);

        /// <summary>
        /// Default font face for UI and game elements.
        /// </summary>
        public static FontUsage UiDefault => GetFont(Typeface.UiDefault, weight: FontWeight.Regular);

        /// <summary>
        /// Backwards-compatible font API for rulesets built before the semantic typeface names were introduced.
        /// </summary>
        [Obsolete("Use UiDefault instead.")]
        public static FontUsage Torus => UiDefault;

        /// <summary>
        /// Default font face with alternate character set for headings and flair text.
        /// </summary>
        public static FontUsage TitleAlternate => GetFont(Typeface.TitleAlternate, weight: FontWeight.Regular);

        /// <summary>
        /// Backwards-compatible font API for rulesets built before the semantic typeface names were introduced.
        /// </summary>
        [Obsolete("Use TitleAlternate instead.")]
        public static FontUsage TorusAlternate => TitleAlternate;

        /// <summary>
        /// Backwards-compatible system font API for rulesets built before the semantic typeface names were introduced.
        /// </summary>
        [Obsolete("Use a system font family directly instead.")]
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
        public static FontUsage GetFont(Typeface typeface = Typeface.UiDefault, float size = DEFAULT_FONT_SIZE, FontWeight weight = FontWeight.Regular, bool italics = false, bool fixedWidth = false)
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
            if (!italicsRequested)
                return false;

            if (!family_overrides.ContainsKey(typeface) && isBundledBuiltIn(typeface))
                return true;

            return family_overrides.ContainsKey(typeface)
                   || style_overrides.TryGetValue(typeface, out var style) && style.Italic;
        }

        private static bool isBundledBuiltIn(Typeface typeface)
        {
            string family = getBuiltInFamilyString(typeface);

            return family == EzUiFontIds.BUNDLED_UI_DEFAULT
                   || family == EzUiFontIds.BUNDLED_TITLE_ALTERNATE
                   || family == EzUiFontIds.BUNDLED_NUMERIC;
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
            return new FontUsage(family, size, GetWeightString(family, weight), getItalics(typeface, italics), fixedWidth);
        }

        private static string getBuiltInFamilyString(Typeface typeface)
        {
            switch (typeface)
            {
                case Typeface.Numeric:
                    return EzUiFontIds.BUNDLED_NUMERIC;

                case Typeface.TitleAlternate:
                    return EzUiFontIds.BUNDLED_TITLE_ALTERNATE;

                case Typeface.Inter:
                    return "Inter";

                case Typeface.UiDefault:
                default:
                    return EzUiFontIds.BUNDLED_UI_DEFAULT;
            }
        }

        /// <summary>
        /// Retrieves the string representation of a <see cref="FontWeight"/>.
        /// </summary>
        public static string GetWeightString(string family, FontWeight weight) => weight.ToString();
    }

    public static class OsuFontExtensions
    {
        public static FontUsage With(this FontUsage usage, Typeface? typeface = null, float? size = null, FontWeight? weight = null, bool? italics = null, bool? fixedWidth = null)
        {
            if (typeface == null && OsuFont.TryGetTypeface(usage.Family, out Typeface usageTypeface))
                typeface = usageTypeface;

            if (typeface != null)
            {
                FontWeight effectiveWeight = weight ?? (Enum.TryParse(usage.Weight, out FontWeight parsedWeight) ? parsedWeight : FontWeight.Regular);
                return OsuFont.GetFont(typeface.Value, size ?? usage.Size, effectiveWeight, italics ?? usage.Italics, fixedWidth ?? usage.FixedWidth);
            }

            string familyString = usage.Family;
            string weightString = weight != null ? OsuFont.GetWeightString(familyString, weight.Value) : usage.Weight;

            return usage.With(familyString, size, weightString, italics, fixedWidth);
        }
    }

    public enum Typeface
    {
        Numeric,

        [Obsolete("Use Numeric instead.")]
        Venera = Numeric,

        UiDefault,

        [Obsolete("Use UiDefault instead.")]
        Torus = UiDefault,

        [Description("Title (alternate)")]
        TitleAlternate,

        [Obsolete("Use TitleAlternate instead.")]
        TorusAlternate = TitleAlternate,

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
