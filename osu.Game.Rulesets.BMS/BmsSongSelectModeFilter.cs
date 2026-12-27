// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;
using osu.Game.Screens.Select;

namespace osu.Game.Rulesets.BMS
{
    /// <summary>
    /// Song-select chips for BMS play modes. Indexed charts store lane counts in CircleSize
    /// (5K=6, 7K=8, 9K=9, 10K=12, 14K=16); older rows may still use the player-facing key count.
    /// </summary>
    public static class BmsSongSelectModeFilter
    {
        public static readonly FilterControlKeyModeItem[] ITEMS =
        {
            new FilterControlKeyModeItem("5k", "5K"),
            new FilterControlKeyModeItem("7k", "7K"),
            new FilterControlKeyModeItem("9k", "9K"),
            new FilterControlKeyModeItem("10k", "10K"),
            new FilterControlKeyModeItem("14k", "14K"),
        };

        public static FilterControlKeyModeOverride CreateOverride(Bindable<string>? persistedSelection) => new FilterControlKeyModeOverride
        {
            Label = "Mode",
            Items = ITEMS,
            PersistedSelection = persistedSelection,
            Apply = apply,
        };

        public static IReadOnlyCollection<int> KeyCountsFor(string modeId) => modeId switch
        {
            "5k" => new[] { 5, 6 },
            "7k" => new[] { 7, 8 },
            "9k" => new[] { 9 },
            "10k" => new[] { 10, 12 },
            "14k" => new[] { 14, 16 },
            _ => Array.Empty<int>(),
        };

        private static void apply(FilterCriteria criteria, IReadOnlyCollection<string> selectedIds)
        {
            if (criteria.RulesetCriteria is BmsFilterCriteria bmsCriteria)
                bmsCriteria.RestrictToSongSelectModes(selectedIds);
        }
    }
}
