// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Database;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    public sealed class BmsBarContext
    {
        public required BMSBeatmapManager BeatmapManager { get; init; }

        public required BmsFolderTree FolderTree { get; init; }

        public required BmsSqlSongQuery SqlQuery { get; init; }

        public required string FilterDatabasePath { get; init; }

        public required BmsAnalyticsSqliteRepository Analytics { get; init; }

        public required BmsLampStore LampStore { get; init; }

        public required RealmAccess Realm { get; init; }

        /// <summary>
        /// Read-only Backbeat content. <see langword="null"/> hides the Backbeat source from the library.
        /// </summary>
        public IBackbeatContentSource? BackbeatContentSource { get; init; }

        /// <summary>
        /// Maps Backbeat bundle ids to the key count of their projected beatmap; ids without a projection are absent.
        /// </summary>
        public Func<IReadOnlyCollection<string>, IReadOnlyDictionary<string, int>>? BackbeatKeyCountLookup { get; init; }

        /// <summary>
        /// Text typed into the search box while a list is open. Sources that filter before paging apply it themselves.
        /// </summary>
        public string ListFilterText { get; set; } = string.Empty;

        public BmsRajaKeyModeFilter KeyModeFilter { get; } = new BmsRajaKeyModeFilter();

        public BmsSortPolicy SortPolicy { get; } = new BmsSortPolicy();

        public bool ShowInvisibleCharts { get; set; }

        public IReadOnlyList<BmsRajaSearchEntry> SearchHistory { get; internal set; } = Array.Empty<BmsRajaSearchEntry>();
    }

    public readonly record struct BmsRajaSearchEntry(string Query, DateTime AddedAt);
}
