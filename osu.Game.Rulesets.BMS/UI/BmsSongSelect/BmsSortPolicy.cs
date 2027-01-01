// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.Overlays;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    public enum BmsSortMode
    {
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_TITLE))]
        Title,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_DIFFICULTY))]
        Level,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_ARTIST))]
        Artist,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_FOLDER))]
        Folder,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_STAR_RATING))]
        StarRating,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_CLEAR_LAMP))]
        ClearLamp,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_BPM))]
        Bpm,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_NOTE))]
        NoteCount,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_PLAY_COUNT))]
        PlayCount,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_LAST_PLAYED))]
        LastPlayed,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_TIME))]
        Length,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_NPS_AVG))]
        NpsAvg,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_NPS_PEAK))]
        NpsPeak,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_HP_TOTAL))]
        HpTotal,
    }

    public sealed class BmsSortPolicy
    {
        public BmsSortMode Mode { get; private set; } = BmsSortMode.Title;

        public SortDirection Direction { get; private set; } = SortDirection.Ascending;

        public BmsChartSort IndexSort => Mode switch
        {
            BmsSortMode.Level => BmsChartSort.Level,
            BmsSortMode.Artist => BmsChartSort.Artist,
            BmsSortMode.Folder => BmsChartSort.Folder,
            _ => BmsChartSort.Title,
        };

        public void SetMode(BmsSortMode mode) => Mode = mode;

        public void SetDirection(SortDirection direction) => Direction = direction;

        public void ToggleDirection()
            => Direction = Direction == SortDirection.Ascending ? SortDirection.Descending : SortDirection.Ascending;

        public void CycleNext() => Mode = BmsSongSelectListCatalog.CycleNext(Mode);

        public IReadOnlyList<BmsBar> Sort(IReadOnlyList<BmsBar> bars) => Sort(bars, null);

        public IReadOnlyList<BmsBar> Sort(IReadOnlyList<BmsBar> bars, BmsBarContext? context)
        {
            var entries = bars.Where(static b => b.IsDirectory || b is BmsSongBar or BmsMissingChartBar or BmsSongPackBar).Select(BmsSongSelectEntry.FromBar).ToList();

            EzSongSelectSortDescriptor<BmsSongSelectEntry> descriptor = CreateDescriptor(Mode, context, Direction);
            IReadOnlyList<BmsSongSelectEntry> sorted = EzSongSelectQueryPipeline.Sort(entries, descriptor);

            return sorted.Select(static e => e.Bar!).ToList();
        }

        public static EzSongSelectSortDescriptor<BmsSongSelectEntry> CreateDescriptor(BmsSortMode mode, BmsBarContext? context)
            => CreateDescriptor(mode, context, SortDirection.Ascending);

        public static EzSongSelectSortDescriptor<BmsSongSelectEntry> CreateDescriptor(
            BmsSortMode mode,
            BmsBarContext? context,
            SortDirection direction,
            BmsPlayStatsSnapshot? playStats = null)
        {
            string id = mode.ToString();
            string label = BmsSongSelectListCatalog.GetLabel(mode).ToString();
            bool descending = direction == SortDirection.Descending;
            BmsSongSelectProviders? providers = context != null ? new BmsSongSelectProviders(context, playStats) : null;

            return mode switch
            {
                BmsSortMode.Level => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, static e => e.PlayLevel, descending),
                BmsSortMode.Artist => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByString(id, label, static e => e.Artist, descending),
                BmsSortMode.Folder => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByString(id, label, static e => e.GroupPath, descending),
                BmsSortMode.StarRating => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, e => providers?.ResolveBestStarRating(e) ?? -1, descending),
                BmsSortMode.ClearLamp => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, e => providers != null ? (int)providers.ResolveBestLamp(e) : 0, descending),
                BmsSortMode.Bpm => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, static e => e.Summary?.Bpm ?? 0, descending),
                BmsSortMode.NoteCount => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, static e => e.Summary?.TotalNotes ?? 0, descending),
                BmsSortMode.PlayCount => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, e => providers?.ResolvePlayCount(e) ?? playStats?.GetPlayCount(e) ?? 0, descending),
                BmsSortMode.LastPlayed => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, e => providers?.ResolveLastPlayedUnixMs(e) ?? playStats?.GetLastPlayedUnixMs(e) ?? 0, descending),
                BmsSortMode.Length => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, e => providers?.ResolveDuration(e) ?? e.Duration, descending),
                BmsSortMode.NpsAvg => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, e => providers?.ResolveNpsAvg(e) ?? 0, descending),
                BmsSortMode.NpsPeak => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, e => providers?.ResolveNpsPeak(e) ?? 0, descending),
                BmsSortMode.HpTotal => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, e => providers?.ResolveHpTotal(e) ?? e.TotalGauge, descending),
                _ => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByString(id, label, static e => e.Title, descending),
            };
        }
    }
}
