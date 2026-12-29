// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Screens.Select;

namespace osu.Game.Rulesets.BMS
{
    /// <summary>
    /// Song-select chips for BMS play modes. Indexed charts store lane counts in CircleSize
    /// (5K=6, 7K=8, 9K=9, 10K=12, 14K=16); older rows may still use the player-facing key count.
    /// </summary>
    public static class BmsSongSelectModeFilter
    {
        private static readonly BmsMode[] modes =
        {
            BmsMode.Beat5K,
            BmsMode.SP,
            BmsMode.PMS,
            BmsMode.Beat10K,
            BmsMode.DP,
        };

        public static readonly FilterControlKeyModeItem[] ITEMS =
            modes.Select(mode => new FilterControlKeyModeItem(mode.GetFilterId(), mode.GetDescription())).ToArray();

        public static FilterControlKeyModeOverride CreateOverride(Bindable<string>? persistedSelection) => new FilterControlKeyModeOverride
        {
            Label = "Mode",
            Items = ITEMS,
            PersistedSelection = persistedSelection,
            Apply = apply,
        };

        public static IReadOnlyCollection<int> KeyCountsFor(string modeId)
        {
            foreach (BmsMode mode in modes)
            {
                if (mode.GetFilterId() == modeId)
                    return mode.GetCompatibleKeyCounts();
            }

            return Array.Empty<int>();
        }

        private static void apply(FilterCriteria criteria, IReadOnlyCollection<string> selectedIds)
        {
            if (criteria.RulesetCriteria is BmsFilterCriteria bmsCriteria)
                bmsCriteria.RestrictToSongSelectModes(selectedIds);
        }
    }
}
