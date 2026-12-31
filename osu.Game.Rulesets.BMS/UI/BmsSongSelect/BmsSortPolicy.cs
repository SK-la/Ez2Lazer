// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;
using osu.Framework.Extensions;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    public enum BmsSortMode
    {
        [Description("Title")]
        Title,

        [Description("Level")]
        Level,

        [Description("Artist")]
        Artist,

        [Description("Folder")]
        Folder,

        [Description("Star Rating")]
        StarRating,

        [Description("Clear Lamp")]
        ClearLamp,

        [Description("BPM")]
        Bpm,

        [Description("Notes")]
        NoteCount,
    }

    public sealed class BmsSortPolicy
    {
        public BmsSortMode Mode { get; private set; } = BmsSortMode.Title;

        public BmsChartSort IndexSort => Mode switch
        {
            BmsSortMode.Level => BmsChartSort.Level,
            BmsSortMode.Artist => BmsChartSort.Artist,
            BmsSortMode.Folder => BmsChartSort.Folder,
            _ => BmsChartSort.Title,
        };

        public void SetMode(BmsSortMode mode) => Mode = mode;

        public void CycleNext()
        {
            Mode = (BmsSortMode)(((int)Mode + 1) % Enum.GetValues<BmsSortMode>().Length);
        }

        public IReadOnlyList<BmsBar> Sort(IReadOnlyList<BmsBar> bars) => Sort(bars, null);

        public IReadOnlyList<BmsBar> Sort(IReadOnlyList<BmsBar> bars, BmsBarContext? context)
        {
            var entries = bars
                .Where(static b => b.IsDirectory || b is BmsSongBar or BmsMissingChartBar or BmsSongPackBar)
                .Select(BmsSongSelectEntry.FromBar)
                .ToList();

            EzSongSelectSortDescriptor<BmsSongSelectEntry> descriptor = CreateDescriptor(Mode, context);
            IReadOnlyList<BmsSongSelectEntry> sorted = EzSongSelectQueryPipeline.Sort(entries, descriptor);

            return sorted.Select(static e => e.Bar!).ToList();
        }

        public static EzSongSelectSortDescriptor<BmsSongSelectEntry> CreateDescriptor(BmsSortMode mode, BmsBarContext? context)
        {
            string id = mode.ToString();
            string label = mode.GetDescription();
            BmsSongSelectProviders? providers = context != null ? new BmsSongSelectProviders(context) : null;

            return mode switch
            {
                BmsSortMode.Level => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, static e => e.PlayLevel),
                BmsSortMode.Artist => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByString(id, label, static e => e.Artist),
                BmsSortMode.Folder => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByString(id, label, static e => e.GroupPath),
                BmsSortMode.StarRating => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, e => providers?.ResolveBestStarRating(e) ?? -1, descending: true),
                BmsSortMode.ClearLamp => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, e => providers != null ? (int)providers.ResolveBestLamp(e) : 0, descending: true),
                BmsSortMode.Bpm => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, static e => e.Summary?.Bpm ?? 0),
                BmsSortMode.NoteCount => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByNumber(id, label, static e => e.Summary?.TotalNotes ?? 0),
                _ => EzSongSelectSortDescriptor<BmsSongSelectEntry>.ByString(id, label, static e => e.Title),
            };
        }
    }
}
