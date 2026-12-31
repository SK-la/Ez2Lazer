// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Extensions;
using osu.Framework.Localisation;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Localization;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsSettingsLocalizationTest
    {
        private static readonly string[] settings_keys =
        {
            nameof(BmsStrings.SETTINGS_REFRESH_LIBRARY),
            nameof(BmsStrings.SETTINGS_REFRESH_LIBRARY_TOOLTIP),
            nameof(BmsStrings.SETTINGS_LIBRARY_REFRESH_BUSY),
            nameof(BmsStrings.SETTINGS_LIBRARY_PATH_UNAVAILABLE),
            nameof(BmsStrings.SONG_SELECT_ADD_LIBRARY_PATH_FIRST),
        };

        [TestCase("zh-CN")]
        [TestCase("zh-TW")]
        [TestCase("en-US")]
        public void TestSettingsStringsAreLocalised(string culture)
        {
            CultureInfo previous = CultureInfo.CurrentUICulture;

            try
            {
                CultureInfo.CurrentUICulture = new CultureInfo(culture);

                var fields = typeof(BmsStrings).GetFields(BindingFlags.Public | BindingFlags.Static)
                                               .Where(f => f.FieldType == typeof(LocalisableString)
                                                           && (f.Name.StartsWith("SETTINGS_", StringComparison.Ordinal) || settings_keys.Contains(f.Name)))
                                               .ToArray();

                Assert.That(fields.Select(f => f.Name), Is.SupersetOf(settings_keys));

                foreach (var field in fields)
                    assertLocalised((LocalisableString)field.GetValue(null)!, field.Name, culture);

                foreach (var type in new[] { typeof(BmsPlayMode), typeof(BmsLongNoteMode), typeof(BMSGameplayRoute) })
                {
                    foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
                    {
                        var description = field.GetCustomAttribute<LocalisableDescriptionAttribute>();
                        Assert.That(description, Is.Not.Null, $"{type.Name}.{field.Name}");
                        assertLocalised(((Enum)field.GetValue(null)!).GetLocalisableDescription(),
                            type == typeof(BmsPlayMode)
                                ? (field.Name == nameof(BmsPlayMode.LR2) ? nameof(BmsStrings.SETTINGS_ENUM_LR2) : nameof(BmsStrings.SETTINGS_ENUM_IIDX))
                                : $"{type.Name}.{field.Name}", culture);
                    }
                }

                Assert.That(BmsStrings.SETTINGS_REFRESH_LIBRARY.ToString(),
                    Is.EqualTo(culture.StartsWith("zh", StringComparison.Ordinal) ? "刷新 BMS 曲库 / 重建索引" : "Refresh BMS library / rebuild index"));
                Assert.That(BmsStrings.SETTINGS_REFRESH_LIBRARY_TOOLTIP.ToString(),
                    Is.Not.EqualTo(BmsStrings.SETTINGS_REFRESH_LIBRARY.ToString()));
            }
            finally
            {
                CultureInfo.CurrentUICulture = previous;
            }
        }

        [TestCase("zh-CN")]
        [TestCase("zh-TW")]
        [TestCase("en-US")]
        public void TestJudgementAndGaugeOptionsKeepEnglishDescriptions(string culture)
        {
            CultureInfo previous = CultureInfo.CurrentUICulture;

            try
            {
                CultureInfo.CurrentUICulture = new CultureInfo(culture);

                var expected = new Dictionary<Enum, string>
                {
                    [BmsJudgementOverride.ChartRank] = "Chart rank",
                    [BmsJudgementOverride.Easy] = "Easy",
                    [BmsJudgementOverride.Normal] = "Normal",
                    [BmsJudgementOverride.Hard] = "Hard",
                    [BmsJudgementOverride.ExHard] = "Ex-Hard",
                    [BmsGaugeSelection.Easy] = "Easy",
                    [BmsGaugeSelection.Normal] = "Normal",
                    [BmsGaugeSelection.Hard] = "Hard",
                    [BmsGaugeSelection.ExHard] = "Ex-Hard",
                    [BmsGaugeSelection.LightAssistEasy] = "Assist Easy",
                    [BmsGaugeSelection.Hazard] = "Hazard",
                    [BmsGaugeSelection.Class] = "Class",
                    [BmsGaugeSelection.ExClass] = "Ex-Class",
                    [BmsGaugeSelection.ExHardClass] = "Ex-Hard Class",
                };

                foreach (var type in new[] { typeof(BmsJudgementOverride), typeof(BmsGaugeSelection) })
                {
                    foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
                    {
                        string key = $"{type.Name}.{field.Name}";
                        var value = (Enum)field.GetValue(null)!;

                        Assert.That(expected.ContainsKey(value), Is.True, key);
                        Assert.That(field.GetCustomAttribute<LocalisableDescriptionAttribute>(), Is.Null, key);
                        Assert.That(field.GetCustomAttribute<System.ComponentModel.DescriptionAttribute>()?.Description, Is.EqualTo(expected[value]), key);
                        Assert.That(value.GetLocalisableDescription().ToString(), Is.EqualTo(expected[value]), key);
                    }
                }
            }
            finally
            {
                CultureInfo.CurrentUICulture = previous;
            }
        }

        private static void assertLocalised(LocalisableString value, string key, string culture)
        {
            CultureInfo current = CultureInfo.CurrentUICulture;

            try
            {
                CultureInfo.CurrentUICulture = new CultureInfo("zh-CN");
                string chinese = value.ToString();
                CultureInfo.CurrentUICulture = new CultureInfo("en-US");
                string english = value.ToString();

                Assert.That(string.IsNullOrWhiteSpace(chinese), Is.False, $"{key} (zh)");
                Assert.That(string.IsNullOrWhiteSpace(english), Is.False, $"{key} (en)");

                // Proper names and the existing default collection name are identical in both languages.
                string[] invariantKeys =
                {
                    nameof(BmsStrings.SETTINGS_DEFAULT_COLLECTION_NAME),
                    nameof(BmsStrings.SETTINGS_ENUM_LR2),
                    nameof(BmsStrings.SETTINGS_ENUM_IIDX),
                };

                if (!invariantKeys.Contains(key))
                    Assert.That(chinese, Is.Not.EqualTo(english), $"{key} should provide distinct Chinese and English translations.");

                CultureInfo.CurrentUICulture = current;
                string rendered = value.ToString();
                Assert.That(rendered, Is.EqualTo(culture.StartsWith("zh", StringComparison.Ordinal) ? chinese : english), key);
            }
            finally
            {
                CultureInfo.CurrentUICulture = current;
            }
        }
    }
}
