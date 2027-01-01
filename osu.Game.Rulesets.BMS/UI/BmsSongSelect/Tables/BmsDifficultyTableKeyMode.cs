// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;
using osu.Framework.Extensions;
using osu.Framework.Localisation;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Localization;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables
{
    /// <summary>Key-mode buckets used to group difficulty tables in the dedicated song-select table popup.</summary>
    public enum BmsDifficultyTableKeyMode
    {
        [Description("4K")]
        FourKey = 0,

        [Description("5 (+ 1)K")]
        FivePlusOne = 1,

        [Description("6K")]
        SixKey = 2,

        [Description("7 (+ 1)K")]
        SevenPlusOne = 3,

        [Description("9K")]
        NineKey = 4,

        [Description("10 (+ 2)K")]
        TenPlusTwo = 5,

        [Description("14 (+ 2)K")]
        FourteenPlusTwo = 6,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_TABLE_KEY_OTHER))]
        Other = 7,
    }

    /// <summary>Infers the key-mode bucket of a difficulty table from catalog metadata, names and resolved charts.</summary>
    public static class BmsDifficultyTableKeyModeResolver
    {
        public static readonly BmsDifficultyTableKeyMode[] DISPLAY_ORDER =
        {
            BmsDifficultyTableKeyMode.FourKey,
            BmsDifficultyTableKeyMode.FivePlusOne,
            BmsDifficultyTableKeyMode.SixKey,
            BmsDifficultyTableKeyMode.SevenPlusOne,
            BmsDifficultyTableKeyMode.NineKey,
            BmsDifficultyTableKeyMode.TenPlusTwo,
            BmsDifficultyTableKeyMode.FourteenPlusTwo,
            BmsDifficultyTableKeyMode.Other,
        };

        public static LocalisableString GetLabel(BmsDifficultyTableKeyMode mode) => mode.GetLocalisableDescription();

        public static BmsDifficultyTableKeyMode Infer(BmsDifficultyTable table, BmsBarContext? context = null)
        {
            if (tryFromCatalog(table, out var catalogMode))
                return catalogMode;

            if (tryFromText($"{table.Name} {table.Tag} {table.Url} {table.SourcePath}", out var namedMode))
                return namedMode;

            if (context != null && tryFromResolvedCharts(table, context, out var chartMode))
                return chartMode;

            return BmsDifficultyTableKeyMode.SevenPlusOne;
        }

        public static BmsDifficultyTableKeyMode FromKeyCount(int keyCount) => keyCount switch
        {
            4 => BmsDifficultyTableKeyMode.FourKey,
            5 => BmsDifficultyTableKeyMode.FivePlusOne,
            6 => BmsDifficultyTableKeyMode.SixKey,
            7 or 8 => BmsDifficultyTableKeyMode.SevenPlusOne,
            9 => BmsDifficultyTableKeyMode.NineKey,
            10 or 12 => BmsDifficultyTableKeyMode.TenPlusTwo,
            14 or 16 => BmsDifficultyTableKeyMode.FourteenPlusTwo,
            _ => BmsDifficultyTableKeyMode.Other,
        };

        private static bool tryFromCatalog(BmsDifficultyTable table, out BmsDifficultyTableKeyMode mode)
        {
            mode = BmsDifficultyTableKeyMode.SevenPlusOne;

            try
            {
                foreach (BmsBuiltinTableCatalogEntry entry in BmsBuiltinTableCatalog.Load())
                {
                    bool urlMatch = !string.IsNullOrWhiteSpace(table.Url)
                                    && string.Equals(entry.Url, table.Url, StringComparison.OrdinalIgnoreCase);
                    bool nameMatch = !string.IsNullOrWhiteSpace(table.Name)
                                     && string.Equals(entry.Name, table.Name, StringComparison.OrdinalIgnoreCase);

                    if (!urlMatch && !nameMatch)
                        continue;

                    mode = fromCatalogGroup(entry.Group);
                    return true;
                }
            }
            catch (Exception)
            {
                // Catalog lookup is optional; name and chart heuristics still apply.
            }

            return false;
        }

        private static BmsDifficultyTableKeyMode fromCatalogGroup(string group) => group.Trim().ToUpperInvariant() switch
        {
            "SP" or "7K" => BmsDifficultyTableKeyMode.SevenPlusOne,
            "DP" or "14K" => BmsDifficultyTableKeyMode.FourteenPlusTwo,
            "PMS" or "9K" => BmsDifficultyTableKeyMode.NineKey,
            "5K" => BmsDifficultyTableKeyMode.FivePlusOne,
            "4K" => BmsDifficultyTableKeyMode.FourKey,
            "6K" => BmsDifficultyTableKeyMode.SixKey,
            "10K" => BmsDifficultyTableKeyMode.TenPlusTwo,
            _ => BmsDifficultyTableKeyMode.Other,
        };

        private static bool tryFromText(string text, out BmsDifficultyTableKeyMode mode)
        {
            string value = text.ToUpperInvariant();

            if (containsToken(value, "24K") || containsToken(value, "48K"))
            {
                mode = BmsDifficultyTableKeyMode.Other;
                return true;
            }

            if (containsToken(value, "14K") || containsToken(value, "14+2") || containsToken(value, "DP"))
            {
                mode = BmsDifficultyTableKeyMode.FourteenPlusTwo;
                return true;
            }

            if (containsToken(value, "10K") || containsToken(value, "10+2"))
            {
                mode = BmsDifficultyTableKeyMode.TenPlusTwo;
                return true;
            }

            if (containsToken(value, "9K") || containsToken(value, "PMS"))
            {
                mode = BmsDifficultyTableKeyMode.NineKey;
                return true;
            }

            if (containsToken(value, "7UE") || containsToken(value, "7K") || containsToken(value, "7+1"))
            {
                mode = BmsDifficultyTableKeyMode.SevenPlusOne;
                return true;
            }

            if (containsToken(value, "6UE") || containsToken(value, "6K"))
            {
                mode = BmsDifficultyTableKeyMode.SixKey;
                return true;
            }

            if (containsToken(value, "5UE") || containsToken(value, "5K") || containsToken(value, "5+1"))
            {
                mode = BmsDifficultyTableKeyMode.FivePlusOne;
                return true;
            }

            if (containsToken(value, "4UE") || containsToken(value, "4K"))
            {
                mode = BmsDifficultyTableKeyMode.FourKey;
                return true;
            }

            mode = BmsDifficultyTableKeyMode.SevenPlusOne;
            return false;
        }

        private static bool containsToken(string haystack, string token)
        {
            int index = 0;

            while ((index = haystack.IndexOf(token, index, StringComparison.Ordinal)) >= 0)
            {
                bool startOk = index == 0 || !char.IsLetterOrDigit(haystack[index - 1]);
                int end = index + token.Length;
                bool endOk = end >= haystack.Length || !char.IsLetterOrDigit(haystack[end]);

                if (startOk && endOk)
                    return true;

                index++;
            }

            return false;
        }

        private static bool tryFromResolvedCharts(BmsDifficultyTable table, BmsBarContext context, out BmsDifficultyTableKeyMode mode)
        {
            var counts = new Dictionary<BmsDifficultyTableKeyMode, int>();
            int resolved = 0;

            foreach (BmsTableLevel level in table.Levels)
            {
                foreach (BmsTableEntry entry in level.Entries)
                {
                    if (!context.ActiveSource.HasChartForTableEntry(entry, out BmsChartSummary? summary) || summary == null)
                        continue;

                    var keyMode = FromKeyCount(summary.KeyCount);
                    counts[keyMode] = counts.GetValueOrDefault(keyMode) + 1;
                    resolved++;

                    if (resolved >= 12)
                        break;
                }

                if (resolved >= 12)
                    break;
            }

            if (counts.Count == 0)
            {
                mode = BmsDifficultyTableKeyMode.SevenPlusOne;
                return false;
            }

            mode = counts.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).First().Key;
            return true;
        }
    }
}
