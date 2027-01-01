// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    public enum BmsOwnershipFilter
    {
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_OWNERSHIP_ALL))]
        All = EzSongSelectOwnershipFilter.All,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_OWNERSHIP_OWNED))]
        OwnedOnly = EzSongSelectOwnershipFilter.OwnedOnly,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_OWNERSHIP_UNOWNED))]
        UnownedOnly = EzSongSelectOwnershipFilter.UnownedOnly,
    }

    public enum BmsGroupMode
    {
        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_GROUP_NONE))]
        None,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_CLEAR_LAMP))]
        ClearLamp,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_GROUP_KEY_MODE))]
        KeyCount,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_DIFFICULTY))]
        Level,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_TITLE))]
        Title,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_ARTIST))]
        Artist,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_FOLDER))]
        Folder,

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

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_NOTE))]
        NoteCount,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_BPM))]
        Bpm,

        [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.SONG_SELECT_SORT_STAR_RATING))]
        StarRating,
    }

    /// <summary>
    /// Multi-dimensional filter state for dedicated BMS song select, delegating core evaluation
    /// to <see cref="EzSongSelectFilterState"/> and <see cref="EzSongSelectQueryPipeline"/>.
    /// </summary>
    public sealed class BmsMultiDimensionalFilter
    {
        public BmsOwnershipFilter Ownership { get; set; } = BmsOwnershipFilter.All;

        public BmsClearLamp? MinClearLamp { get; set; }

        public BmsClearLamp? MaxClearLamp { get; set; }

        public bool IsActive =>
            Ownership != BmsOwnershipFilter.All
            || MinClearLamp != null
            || MaxClearLamp != null;

        public void Clear()
        {
            Ownership = BmsOwnershipFilter.All;
            MinClearLamp = null;
            MaxClearLamp = null;
        }

        public BmsMultiDimensionalFilter Clone() => new BmsMultiDimensionalFilter
        {
            Ownership = Ownership,
            MinClearLamp = MinClearLamp,
            MaxClearLamp = MaxClearLamp,
        };

        public EzSongSelectFilterState ToGenericState(BmsBarContext context) => new EzSongSelectFilterState(context.MetricFilter)
        {
            Ownership = (EzSongSelectOwnershipFilter)Ownership,
            MinClearRank = MinClearLamp is BmsClearLamp min ? (int)min : null,
            MaxClearRank = MaxClearLamp is BmsClearLamp max ? (int)max : null,
        };

        public bool MatchesBar(BmsBar bar, BmsBarContext context)
        {
            if (!context.ClassificationFilter.MatchesBar(bar, context))
                return false;

            if (!IsActive && !context.MetricFilter.IsActive)
                return true;

            EzSongSelectFilterState state = ToGenericState(context);
            var providers = new BmsSongSelectProviders(context);

            if (bar is BmsSongPackBar pack)
            {
                if (Ownership == BmsOwnershipFilter.UnownedOnly)
                    return false;

                return pack.Difficulties.Any(diff =>
                    context.ClassificationFilter.MatchesSummary(diff, null, context)
                    && EzSongSelectQueryPipeline.Matches(
                        BmsSongSelectEntry.FromSummary(diff),
                        state,
                        providers,
                        providers));
            }

            return EzSongSelectQueryPipeline.Matches(BmsSongSelectEntry.FromBar(bar), state, providers, providers);
        }
    }

    /// <summary>
    /// BMS-specific extension payload persisted alongside generic <see cref="EzSongSelectFilterPreset{TExtension}"/> fields.
    /// </summary>
    public sealed class BmsFilterPresetExtension
    {
        public BmsKeyMode KeyMode { get; set; } = BmsKeyMode.Any;

        public BmsSortMode SortMode { get; set; } = BmsSortMode.Title;

        public BmsGroupMode GroupMode { get; set; } = BmsGroupMode.None;
    }

    /// <summary>
    /// Serializable filter preset persisted for quick recall in dedicated BMS song select.
    /// </summary>
    public sealed class BmsFilterPreset
    {
        public string Name { get; set; } = string.Empty;

        public string Keyword { get; set; } = string.Empty;

        public BmsKeyMode KeyMode { get; set; } = BmsKeyMode.Any;

        public BmsSortMode SortMode { get; set; } = BmsSortMode.Title;

        public BmsGroupMode GroupMode { get; set; } = BmsGroupMode.None;

        public BmsOwnershipFilter Ownership { get; set; } = BmsOwnershipFilter.All;

        public BmsClearLamp? MinClearLamp { get; set; }

        public BmsClearLamp? MaxClearLamp { get; set; }

        public double? MinStar { get; set; }

        public double? MaxStar { get; set; }

        public double? MinPerformance { get; set; }

        public double? MaxPerformance { get; set; }

        public double? MinBpm { get; set; }

        public double? MaxBpm { get; set; }

        public int? MinNoteCount { get; set; }

        public int? MaxNoteCount { get; set; }

        public double? MinLengthMs { get; set; }

        public double? MaxLengthMs { get; set; }

        public static BmsFilterPreset Capture(string name, BmsBarContext context)
        {
            EzSongSelectFilterState state = context.MultiFilter.ToGenericState(context);
            state.Keyword = context.ListFilterText;

            var generic = EzSongSelectFilterPreset<BmsFilterPresetExtension>.Capture(name, state, new BmsFilterPresetExtension
            {
                KeyMode = context.KeyModeFilter.Current,
                SortMode = context.SortPolicy.Mode,
                GroupMode = context.GroupMode,
            });

            return FromGeneric(generic);
        }

        public EzSongSelectFilterPreset<BmsFilterPresetExtension> ToGeneric() => new EzSongSelectFilterPreset<BmsFilterPresetExtension>
        {
            Name = Name,
            Keyword = Keyword,
            Ownership = (EzSongSelectOwnershipFilter)Ownership,
            MinClearRank = MinClearLamp is BmsClearLamp min ? (int)min : null,
            MaxClearRank = MaxClearLamp is BmsClearLamp max ? (int)max : null,
            MinStar = MinStar,
            MaxStar = MaxStar,
            MinPerformance = MinPerformance,
            MaxPerformance = MaxPerformance,
            MinBpm = MinBpm,
            MaxBpm = MaxBpm,
            MinNoteCount = MinNoteCount,
            MaxNoteCount = MaxNoteCount,
            MinLengthMs = MinLengthMs,
            MaxLengthMs = MaxLengthMs,
            Extension = new BmsFilterPresetExtension
            {
                KeyMode = KeyMode,
                SortMode = SortMode,
                GroupMode = GroupMode,
            },
        };

        public static BmsFilterPreset FromGeneric(EzSongSelectFilterPreset<BmsFilterPresetExtension> generic) => new BmsFilterPreset
        {
            Name = generic.Name,
            Keyword = generic.Keyword,
            KeyMode = generic.Extension?.KeyMode ?? BmsKeyMode.Any,
            SortMode = generic.Extension?.SortMode ?? BmsSortMode.Title,
            GroupMode = generic.Extension?.GroupMode ?? BmsGroupMode.None,
            Ownership = (BmsOwnershipFilter)generic.Ownership,
            MinClearLamp = generic.MinClearRank is int min ? (BmsClearLamp)min : null,
            MaxClearLamp = generic.MaxClearRank is int max ? (BmsClearLamp)max : null,
            MinStar = generic.MinStar,
            MaxStar = generic.MaxStar,
            MinPerformance = generic.MinPerformance,
            MaxPerformance = generic.MaxPerformance,
            MinBpm = generic.MinBpm,
            MaxBpm = generic.MaxBpm,
            MinNoteCount = generic.MinNoteCount,
            MaxNoteCount = generic.MaxNoteCount,
            MinLengthMs = generic.MinLengthMs,
            MaxLengthMs = generic.MaxLengthMs,
        };

        public void ApplyTo(BmsBarContext context)
        {
            var genericState = new EzSongSelectFilterState(context.MetricFilter);
            ToGeneric().ApplyTo(genericState);

            context.KeyModeFilter.SetMode(KeyMode);
            context.SortPolicy.SetMode(SortMode);
            context.GroupMode = GroupMode;
            context.MultiFilter.Ownership = (BmsOwnershipFilter)genericState.Ownership;
            context.MultiFilter.MinClearLamp = genericState.MinClearRank is int min ? (BmsClearLamp)min : null;
            context.MultiFilter.MaxClearLamp = genericState.MaxClearRank is int max ? (BmsClearLamp)max : null;
            context.ListFilterText = Keyword;
        }
    }

    /// <summary>
    /// Persistent preset store for BMS dedicated song select, delegating JSON persistence to
    /// <see cref="EzSongSelectFilterPresetStore{TExtension}"/>.
    /// </summary>
    public sealed class BmsFilterPresetStore
    {
        private readonly EzSongSelectFilterPresetStore<BmsFilterPresetExtension> inner;

        public BmsFilterPresetStore(string filePath)
        {
            inner = new EzSongSelectFilterPresetStore<BmsFilterPresetExtension>(filePath);
        }

        public IReadOnlyList<BmsFilterPreset> LoadAll()
            => inner.LoadAll().Select(BmsFilterPreset.FromGeneric).ToList();

        public void Save(BmsFilterPreset preset)
        {
            ArgumentNullException.ThrowIfNull(preset);
            inner.Save(preset.ToGeneric());
        }

        public bool Delete(string name) => inner.Delete(name);
    }
}
