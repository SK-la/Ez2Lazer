// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Beatmaps;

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
            Current = BmsKeyMode.Any;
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

            Current = selectedModes.Count == 1 ? toKeyMode(selectedModes.Single()) : BmsKeyMode.Any;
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
