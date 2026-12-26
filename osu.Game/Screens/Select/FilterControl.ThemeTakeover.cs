// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Graphics.Containers;
using osu.Game.Collections;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Overlays;
using osu.Game.Screens.Select.Filter;

namespace osu.Game.Screens.Select
{
    public sealed partial class FilterControl
    {
        private Container? wedgeBackgroundContainer;

        internal void SetThemeTakeoverVisualHidden(bool hidden)
        {
            if (wedgeBackgroundContainer != null)
                wedgeBackgroundContainer.Alpha = hidden ? 0f : 1f;
        }

        internal string CurrentSearchText => searchTextBox?.Current.Value ?? string.Empty;

        internal SortMode CurrentSortMode
        {
            get => sortDropdown?.Current.Value ?? SortMode.Title;
            set
            {
                if (sortDropdown != null && sortDropdown.Items.Contains(value))
                    sortDropdown.Current.Value = value;
            }
        }

        internal SortDirection CurrentSortDirection
        {
            get => sortDirection?.Value ?? SortDirection.Ascending;
            set
            {
                if (sortDirection != null)
                    sortDirection.Value = value;
            }
        }

        internal GroupMode CurrentGroupMode
        {
            get => groupDropdown?.Current.Value?.Value ?? GroupMode.None;
            set
            {
                if (groupDropdown == null)
                    return;

                var target = groupDropdown.Items.FirstOrDefault(i => i.Value == value);
                if (target != null)
                    groupDropdown.Current.Value = target;
            }
        }

        internal string CurrentCollectionFilter
        {
            get => configCollectionFilter.Value ?? string.Empty;
            set => configCollectionFilter.Value = value ?? string.Empty;
        }

        internal IReadOnlyList<int> CurrentKeyModeFilter
        {
            get => csSelector == null || ruleset == null
                ? Array.Empty<int>()
                : EzKeyModeSelector.GetSelectedModeValues(ruleset.Value.OnlineID, csSelector.SelectedModeIds);
            set
            {
                if (ezConfig == null || ruleset == null)
                    return;

                int rulesetId = ruleset.Value.OnlineID;
                if (rulesetId == 1)
                    return;

                var validModes = new HashSet<int>(EzKeyModeSelector.GetModesForRuleset(rulesetId));
                var nextIds = new HashSet<string>();

                if (value != null)
                {
                    foreach (int mode in value)
                    {
                        if (validModes.Contains(mode))
                            nextIds.Add(mode.ToString());
                    }
                }

                var byRuleset = EzSelectCsModePersistence.Parse(ezConfig.Get<string>(Ez2Setting.EzSelectCsMode));

                if (nextIds.Count == 0)
                    byRuleset.Remove(rulesetId);
                else
                    byRuleset[rulesetId] = nextIds;

                byRuleset.Remove(EzSelectCsModePersistence.legacy_ruleset_key);
                ezConfig.SetValue(Ez2Setting.EzSelectCsMode, EzSelectCsModePersistence.Serialize(byRuleset));
            }
        }

        internal IReadOnlyList<string> GetCollectionNames() => realm.Run(r =>
            r.All<BeatmapCollection>()
             .OrderBy(c => c.Name)
             .AsEnumerable()
             .Select(c => c.Name)
             .Where(n => !string.IsNullOrWhiteSpace(n))
             .ToArray());
    }
}
