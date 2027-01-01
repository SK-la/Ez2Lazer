// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using System.Text;
using osu.Framework.Extensions;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Groups song-select bars by the active dedicated list option, delegating grouping logic to
    /// <see cref="EzSongSelectQueryPipeline.Group{TItem}"/>.
    /// </summary>
    public static class BmsBarGrouper
    {
        public static IReadOnlyList<BmsBar> Group(IReadOnlyList<BmsBar> bars, BmsGroupMode mode, BmsBarContext context)
        {
            if (mode == BmsGroupMode.None || bars.Count == 0)
                return bars;

            var directories = bars.Where(static b => b.IsDirectory).ToList();
            var entries = bars.Where(static b => !b.IsDirectory && b is not BmsSectionLabelBar).Select(BmsSongSelectEntry.FromBar).ToList();

            if (entries.Count == 0)
                return bars;

            EzSongSelectGroupDescriptor<BmsSongSelectEntry> descriptor = CreateDescriptor(mode, context);
            IReadOnlyList<EzSongSelectGroup<BmsSongSelectEntry>> groups = EzSongSelectQueryPipeline.Group(entries, descriptor);

            var result = new List<BmsBar>(bars.Count + groups.Count);
            result.AddRange(directories);

            foreach (var group in groups)
            {
                result.Add(new BmsSectionLabelBar(group.Label));

                foreach (var entry in group.Items)
                    result.Add(entry.Bar!);
            }

            return result;
        }

        public static EzSongSelectGroupDescriptor<BmsSongSelectEntry> CreateDescriptor(BmsGroupMode mode, BmsBarContext context, BmsPlayStatsSnapshot? playStats = null)
        {
            var providers = new BmsSongSelectProviders(context, playStats);

            return new EzSongSelectGroupDescriptor<BmsSongSelectEntry>(
                mode.ToString(),
                mode.GetDescription(),
                entry =>
                {
                    if (!entry.IsOwned)
                        return (int.MaxValue, "UNOWNED");

                    return mode switch
                    {
                        BmsGroupMode.ClearLamp => createLampKey(providers.GetClearStatus(entry)),
                        BmsGroupMode.KeyCount => entry.KeyCount > 0 ? (entry.KeyCount, $"{entry.KeyCount}K") : (int.MaxValue, "OTHER"),
                        BmsGroupMode.Level => entry.PlayLevel > 0 ? (entry.PlayLevel, $"LV.{entry.PlayLevel}") : (int.MaxValue, "LV.-"),
                        BmsGroupMode.Title => createTitleKey(entry.Title),
                        BmsGroupMode.Artist => createTextKey(entry.Artist, "UNKNOWN ARTIST"),
                        BmsGroupMode.Folder => createTextKey(entry.GroupPath, "UNKNOWN FOLDER"),
                        BmsGroupMode.PlayCount => createPlayCountKey(providers.ResolvePlayCount(entry)),
                        BmsGroupMode.LastPlayed => createLastPlayedKey(providers.ResolveLastPlayedUnixMs(entry)),
                        BmsGroupMode.Length => createLengthKey(providers.ResolveDuration(entry)),
                        BmsGroupMode.NpsAvg => createNpsKey(providers.ResolveNpsAvg(entry)),
                        BmsGroupMode.NpsPeak => createNpsKey(providers.ResolveNpsPeak(entry)),
                        BmsGroupMode.HpTotal => createHpKey(providers.ResolveHpTotal(entry)),
                        BmsGroupMode.NoteCount => createNoteKey(entry.Summary?.TotalNotes ?? 0),
                        BmsGroupMode.Bpm => createBpmKey(entry.Summary?.Bpm ?? 0),
                        BmsGroupMode.StarRating => createStarKey(providers.ResolveBestStarRating(entry)),
                        _ => (0, string.Empty),
                    };
                });
        }

        private static (int Order, string Label) createLampKey(EzSongSelectClearStatus status)
            => (-status.Rank, status.Label.ToUpperInvariant());

        private static (int Order, string Label) createTitleKey(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
                return (int.MaxValue, "#");

            string trimmed = title.Trim();

            if (!Rune.TryGetRuneAt(trimmed, 0, out Rune first))
                return (int.MaxValue - 1, "#");

            if (first.IsAscii && char.IsAsciiLetter((char)first.Value))
            {
                char letter = char.ToUpperInvariant((char)first.Value);
                return (letter, letter.ToString());
            }

            // Han titles join the Latin letter groups by their pinyin initial, independent of the UI language.
            if (isHan(first) && tryGetPinyinInitial(first, out char initial))
                return (initial, initial.ToString());

            return (int.MaxValue - 1, "#");
        }

        private const string pinyin_initials = "ABCDEFGHJKLMNOPQRSTWXYZ";

        // One character per initial, carrying the first pinyin syllable of that initial. The list stays ascending
        // under the zh-CN collation, which the A-Z bucketing relies on.
        private static readonly string[] pinyin_initial_probes =
        {
            "阿", "八", "擦", "搭", "婀", "发", "旮", "哈", "击", "喀", "拉",
            "妈", "那", "哦", "趴", "七", "然", "撒", "他", "挖", "西", "压", "匝",
        };

        private static readonly CompareInfo pinyin_compare_info = CultureInfo.GetCultureInfo("zh-CN").CompareInfo;

        private static bool tryGetPinyinInitial(Rune rune, out char letter)
        {
            string text = rune.ToString();
            int matched = -1;

            for (int i = 0; i < pinyin_initial_probes.Length; i++)
            {
                if (pinyin_compare_info.Compare(text, pinyin_initial_probes[i], CompareOptions.IgnoreCase) < 0)
                    break;

                matched = i;
            }

            letter = matched < 0 ? '\0' : pinyin_initials[matched];
            return matched >= 0;
        }

        private static bool isHan(Rune rune)
        {
            int value = rune.Value;

            return value is >= 0x3400 and <= 0x4DBF
                   or >= 0x4E00 and <= 0x9FFF
                   or >= 0xF900 and <= 0xFAFF
                   or >= 0x20000 and <= 0x3FFFF;
        }

        private static (int Order, string Label) createTextKey(string value, string fallback)
        {
            string label = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim().ToUpperInvariant();
            return (0, label);
        }

        private static (int Order, string Label) createPlayCountKey(int playCount) => playCount switch
        {
            <= 0 => (0, "0"),
            < 5 => (1, "1-4"),
            < 20 => (2, "5-19"),
            _ => (3, "20+"),
        };

        private static (int Order, string Label) createLastPlayedKey(long unixMs)
        {
            if (unixMs <= 0)
                return (2, "NEVER");

            long ageMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - unixMs;
            return ageMs <= TimeSpan.FromDays(7).TotalMilliseconds ? (0, "RECENT") : (1, "EARLIER");
        }

        private static (int Order, string Label) createLengthKey(double durationMs) => durationMs switch
        {
            <= 0 => (int.MaxValue, "UNKNOWN"),
            < 120_000 => (0, "< 2:00"),
            < 240_000 => (1, "2:00-4:00"),
            _ => (2, "4:00+"),
        };

        private static (int Order, string Label) createNpsKey(double nps) => nps switch
        {
            <= 0 => (int.MaxValue, "UNKNOWN"),
            < 8 => (0, "< 8"),
            < 16 => (1, "8-16"),
            _ => (2, "16+"),
        };

        private static (int Order, string Label) createHpKey(double total) => total switch
        {
            <= 0 => (int.MaxValue, "UNKNOWN"),
            < 200 => (0, "< 200"),
            < 300 => (1, "200-299"),
            _ => (2, "300+"),
        };

        private static (int Order, string Label) createNoteKey(int notes) => notes switch
        {
            <= 0 => (int.MaxValue, "UNKNOWN"),
            < 500 => (0, "< 500"),
            < 1000 => (1, "500-999"),
            < 2000 => (2, "1000-1999"),
            _ => (3, "2000+"),
        };

        private static (int Order, string Label) createBpmKey(double bpm) => bpm switch
        {
            <= 0 => (int.MaxValue, "UNKNOWN"),
            < 120 => (0, "< 120"),
            < 160 => (1, "120-159"),
            < 200 => (2, "160-199"),
            _ => (3, "200+"),
        };

        private static (int Order, string Label) createStarKey(double star) => star switch
        {
            < 0 => (int.MaxValue, "UNKNOWN"),
            < 4 => (0, "< 4"),
            < 7 => (1, "4-7"),
            _ => (2, "7+"),
        };
    }
}
