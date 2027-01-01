// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Localization;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    public enum BmsKeyMode
    {
        Any = 0,
        Keys5 = 5,
        Keys7 = 7,
        Keys10 = 10,
        Keys14 = 14,
    }

    public sealed class BmsKeyModeFilter
    {
        private static readonly BmsKeyMode[] cycle =
        {
            BmsKeyMode.Any,
            BmsKeyMode.Keys5,
            BmsKeyMode.Keys7,
            BmsKeyMode.Keys10,
            BmsKeyMode.Keys14,
        };

        private readonly HashSet<BmsMode> selectedModes = BmsChartClassification.SUPPORTED_KEY_MODES.ToHashSet();

        public BmsKeyMode Current { get; private set; } = BmsKeyMode.Any;

        public IReadOnlySet<BmsMode> SelectedModes => selectedModes;

        public bool AreAllSupportedModesSelected =>
            selectedModes.Count == BmsChartClassification.SUPPORTED_KEY_MODES.Length
            && BmsChartClassification.SUPPORTED_KEY_MODES.All(selectedModes.Contains);

        public bool IsRestrictive => !AreAllSupportedModesSelected;

        /// <summary>HUD label derived from the current multi-select, never reporting unrestricted unless every supported mode is selected.</summary>
        public string HudLabel
        {
            get
            {
                if (AreAllSupportedModesSelected)
                    return nameof(BmsKeyMode.Any);

                if (selectedModes.Count == 0)
                    return BmsStrings.SONG_SELECT_KEY_MODE_NONE.ToString();

                if (selectedModes.Count == 1)
                    return hudLabelFor(selectedModes.Single());

                return BmsStrings.SONG_SELECT_KEY_MODE_MIXED.ToString();
            }
        }

        public void SetMode(BmsKeyMode mode)
        {
            Current = mode;
            selectedModes.Clear();

            if (mode == BmsKeyMode.Any)
            {
                selectedModes.UnionWith(BmsChartClassification.SUPPORTED_KEY_MODES);
                return;
            }

            BmsMode? mapped = mode switch
            {
                BmsKeyMode.Keys5 => BmsMode.Beat5K,
                BmsKeyMode.Keys7 => BmsMode.SP,
                BmsKeyMode.Keys10 => BmsMode.Beat10K,
                BmsKeyMode.Keys14 => BmsMode.DP,
                _ => null,
            };

            if (mapped is BmsMode resolved)
                selectedModes.Add(resolved);
        }

        public void CycleNext()
        {
            if (!AreAllSupportedModesSelected && !isSingleCycleMode())
            {
                SetMode(BmsKeyMode.Any);
                return;
            }

            int index = Array.IndexOf(cycle, Current);
            SetMode(cycle[(index + 1) % cycle.Length]);
        }

        public void SelectAllSupportedModes()
        {
            selectedModes.Clear();
            selectedModes.UnionWith(BmsChartClassification.SUPPORTED_KEY_MODES);
            Current = BmsKeyMode.Any;
        }

        public void DeselectAllSupportedModes()
        {
            selectedModes.Clear();
            syncCurrent();
        }

        public void ToggleAllSupportedModes()
        {
            if (AreAllSupportedModesSelected)
                DeselectAllSupportedModes();
            else
                SelectAllSupportedModes();
        }

        public void SetModeSelected(BmsMode mode, bool selected)
        {
            if (selected)
                selectedModes.Add(mode);
            else
                selectedModes.Remove(mode);

            syncCurrent();
        }

        public bool Matches(int keyCount) => BmsChartClassification.MatchesKeyMode(keyCount, selectedModes);

        public IReadOnlyCollection<int>? ToKeyCounts()
        {
            if (AreAllSupportedModesSelected)
                return null;

            if (selectedModes.Count == 0)
                return Array.Empty<int>();

            return selectedModes.SelectMany(mode => mode.GetCompatibleKeyCounts()).Distinct().ToArray();
        }

        private void syncCurrent()
        {
            if (AreAllSupportedModesSelected)
            {
                Current = BmsKeyMode.Any;
                return;
            }

            if (selectedModes.Count == 1)
            {
                BmsKeyMode mapped = toKeyMode(selectedModes.Single());

                if (mapped != BmsKeyMode.Any)
                {
                    Current = mapped;
                    return;
                }
            }

            // Empty, mixed, or PMS-only selections are restrictive; do not keep reporting Any.
            if (Current == BmsKeyMode.Any)
                Current = BmsKeyMode.Keys5;
        }

        private bool isSingleCycleMode()
            => selectedModes.Count == 1
               && Current != BmsKeyMode.Any
               && toKeyMode(selectedModes.Single()) == Current
               && Array.IndexOf(cycle, Current) >= 0;

        private static string hudLabelFor(BmsMode mode) => mode switch
        {
            BmsMode.Beat5K => nameof(BmsKeyMode.Keys5),
            BmsMode.SP => nameof(BmsKeyMode.Keys7),
            BmsMode.PMS => BmsStrings.SONG_SELECT_KEY_MODE_KEYS9.ToString(),
            BmsMode.Beat10K => nameof(BmsKeyMode.Keys10),
            BmsMode.DP => nameof(BmsKeyMode.Keys14),
            _ => mode.ToString(),
        };

        private static BmsKeyMode toKeyMode(BmsMode mode) => mode switch
        {
            BmsMode.Beat5K => BmsKeyMode.Keys5,
            BmsMode.SP => BmsKeyMode.Keys7,
            BmsMode.Beat10K => BmsKeyMode.Keys10,
            BmsMode.DP => BmsKeyMode.Keys14,
            _ => BmsKeyMode.Any,
        };
    }
}
