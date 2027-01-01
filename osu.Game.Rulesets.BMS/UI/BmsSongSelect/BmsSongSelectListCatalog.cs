// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Rulesets.BMS.Localization;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Curated dedicated BMS song select sort/group options, with preset labels and icons.
    /// </summary>
    public static class BmsSongSelectListCatalog
    {
        public const int QUICK_SLOT_COUNT = 5;

        public static readonly BmsSortMode[] DROPDOWN_ORDER =
        {
            BmsSortMode.Title,
            BmsSortMode.Artist,
            BmsSortMode.Folder,
            BmsSortMode.PlayCount,
            BmsSortMode.LastPlayed,
            BmsSortMode.Length,
            BmsSortMode.Level,
            BmsSortMode.NpsAvg,
            BmsSortMode.NpsPeak,
            BmsSortMode.HpTotal,
            BmsSortMode.NoteCount,
            BmsSortMode.Bpm,
            BmsSortMode.ClearLamp,
            BmsSortMode.StarRating,
        };

        public static readonly BmsSortMode[] DEFAULT_QUICK_SLOTS =
        {
            BmsSortMode.Title,
            BmsSortMode.Artist,
            BmsSortMode.Folder,
            BmsSortMode.Level,
            BmsSortMode.ClearLamp,
        };

        public static LocalisableString GetLabel(BmsSortMode mode) => mode switch
        {
            BmsSortMode.Artist => BmsStrings.SONG_SELECT_SORT_ARTIST,
            BmsSortMode.Folder => BmsStrings.SONG_SELECT_SORT_FOLDER,
            BmsSortMode.PlayCount => BmsStrings.SONG_SELECT_SORT_PLAY_COUNT,
            BmsSortMode.LastPlayed => BmsStrings.SONG_SELECT_SORT_LAST_PLAYED,
            BmsSortMode.Length => BmsStrings.SONG_SELECT_SORT_TIME,
            BmsSortMode.Level => BmsStrings.SONG_SELECT_SORT_DIFFICULTY,
            BmsSortMode.NpsAvg => BmsStrings.SONG_SELECT_SORT_NPS_AVG,
            BmsSortMode.NpsPeak => BmsStrings.SONG_SELECT_SORT_NPS_PEAK,
            BmsSortMode.HpTotal => BmsStrings.SONG_SELECT_SORT_HP_TOTAL,
            BmsSortMode.NoteCount => BmsStrings.SONG_SELECT_SORT_NOTE,
            BmsSortMode.Bpm => BmsStrings.SONG_SELECT_SORT_BPM,
            BmsSortMode.ClearLamp => BmsStrings.SONG_SELECT_SORT_CLEAR_LAMP,
            BmsSortMode.StarRating => BmsStrings.SONG_SELECT_SORT_STAR_RATING,
            _ => BmsStrings.SONG_SELECT_SORT_TITLE,
        };

        public static IconUsage GetIcon(BmsSortMode mode) => mode switch
        {
            BmsSortMode.Artist => FontAwesome.Solid.User,
            BmsSortMode.Folder => FontAwesome.Solid.Folder,
            BmsSortMode.PlayCount => FontAwesome.Solid.Redo,
            BmsSortMode.LastPlayed => FontAwesome.Solid.Clock,
            BmsSortMode.Length => FontAwesome.Solid.HourglassHalf,
            BmsSortMode.Level => FontAwesome.Solid.TachometerAlt,
            BmsSortMode.NpsAvg => FontAwesome.Solid.ChartLine,
            BmsSortMode.NpsPeak => FontAwesome.Solid.ChartArea,
            BmsSortMode.HpTotal => FontAwesome.Solid.Heartbeat,
            BmsSortMode.NoteCount => FontAwesome.Solid.Music,
            BmsSortMode.Bpm => FontAwesome.Solid.Drum,
            BmsSortMode.ClearLamp => FontAwesome.Solid.Lightbulb,
            BmsSortMode.StarRating => FontAwesome.Solid.Star,
            _ => FontAwesome.Solid.Font,
        };

        public static BmsGroupMode ToGroupMode(BmsSortMode mode) => mode switch
        {
            BmsSortMode.Artist => BmsGroupMode.Artist,
            BmsSortMode.Folder => BmsGroupMode.Folder,
            BmsSortMode.PlayCount => BmsGroupMode.PlayCount,
            BmsSortMode.LastPlayed => BmsGroupMode.LastPlayed,
            BmsSortMode.Length => BmsGroupMode.Length,
            BmsSortMode.Level => BmsGroupMode.Level,
            BmsSortMode.NpsAvg => BmsGroupMode.NpsAvg,
            BmsSortMode.NpsPeak => BmsGroupMode.NpsPeak,
            BmsSortMode.HpTotal => BmsGroupMode.HpTotal,
            BmsSortMode.NoteCount => BmsGroupMode.NoteCount,
            BmsSortMode.Bpm => BmsGroupMode.Bpm,
            BmsSortMode.ClearLamp => BmsGroupMode.ClearLamp,
            BmsSortMode.StarRating => BmsGroupMode.StarRating,
            _ => BmsGroupMode.Title,
        };

        public static BmsSortMode CycleNext(BmsSortMode current)
        {
            int index = Array.IndexOf(DROPDOWN_ORDER, current);
            int next = index < 0 ? 0 : (index + 1) % DROPDOWN_ORDER.Length;
            return DROPDOWN_ORDER[next];
        }

        public static void ApplyListOption(BmsBarContext context, BmsSortMode mode)
        {
            context.SortPolicy.SetMode(mode);
            context.GroupMode = ToGroupMode(mode);
        }
    }
}
