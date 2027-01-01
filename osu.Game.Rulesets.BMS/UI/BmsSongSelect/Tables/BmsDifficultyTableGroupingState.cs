// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text.Json;
using System.Text.Json.Serialization;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables
{
    /// <summary>
    /// Dedicated song-select difficulty-table grouping: enable flag plus per-table and per-level selection.
    /// Unknown tables default to fully selected so newly imported tables appear until the user hides them.
    /// </summary>
    public sealed class BmsDifficultyTableGroupingState
    {
        private static readonly JsonSerializerOptions json_options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        private readonly Dictionary<string, TableSelection> tables = new Dictionary<string, TableSelection>(StringComparer.OrdinalIgnoreCase);

        public bool Enabled { get; set; } = true;

        public static string GetTableKey(BmsDifficultyTable table)
        {
            if (!string.IsNullOrWhiteSpace(table.SourcePath))
                return table.SourcePath;

            if (!string.IsNullOrWhiteSpace(table.Url))
                return table.Url;

            return table.Name;
        }

        public bool IsTableSelected(BmsDifficultyTable table)
        {
            if (!tables.TryGetValue(GetTableKey(table), out TableSelection? selection))
                return true;

            return selection.Selected && GetSelectedLevelNames(table).Count > 0;
        }

        public bool IsLevelSelected(BmsDifficultyTable table, string levelName)
        {
            if (!tables.TryGetValue(GetTableKey(table), out TableSelection? selection))
                return true;

            if (!selection.Selected)
                return false;

            return selection.Levels == null || selection.Levels.Contains(levelName);
        }

        public bool AreAllLevelsSelected(BmsDifficultyTable table)
            => table.Levels.Count > 0 && table.Levels.All(level => IsLevelSelected(table, level.Name));

        public IReadOnlyList<string> GetSelectedLevelNames(BmsDifficultyTable table)
            => table.Levels.Where(level => IsLevelSelected(table, level.Name)).Select(level => level.Name).ToList();

        public void SetEnabled(bool enabled)
        {
            if (Enabled == enabled)
                return;

            Enabled = enabled;
        }

        public void SetLevelSelected(BmsDifficultyTable table, string levelName, bool selected)
        {
            var selection = getOrCreate(table);
            var selectedLevels = currentSelectedLevels(table, selection);

            if (selected)
                selectedLevels.Add(levelName);
            else
                selectedLevels.Remove(levelName);

            applySelectedLevels(table, selection, selectedLevels);
        }

        public void SelectAllLevels(BmsDifficultyTable table)
        {
            var selection = getOrCreate(table);
            selection.Selected = true;
            selection.Levels = null;
        }

        public void DeselectAllLevels(BmsDifficultyTable table)
        {
            var selection = getOrCreate(table);
            selection.Selected = false;
            selection.Levels = new HashSet<string>(StringComparer.Ordinal);
        }

        public void ToggleAllLevels(BmsDifficultyTable table)
        {
            if (AreAllLevelsSelected(table))
                DeselectAllLevels(table);
            else
                SelectAllLevels(table);
        }

        public BmsDifficultyTable? FilterTable(BmsDifficultyTable table)
        {
            if (!Enabled || !IsTableSelected(table))
                return null;

            var levels = table.Levels
                              .Where(level => IsLevelSelected(table, level.Name) && level.Entries.Count > 0)
                              .ToList();

            if (levels.Count == 0)
                return null;

            return new BmsDifficultyTable
            {
                Name = table.Name,
                Url = table.Url,
                Tag = table.Tag,
                SourcePath = table.SourcePath,
                Levels = levels,
            };
        }

        public IReadOnlyList<BmsTableBar> GetVisibleTableBars(IEnumerable<BmsTableBar> tableBars)
        {
            if (!Enabled)
                return Array.Empty<BmsTableBar>();

            var visible = new List<BmsTableBar>();

            foreach (BmsTableBar tableBar in tableBars)
            {
                BmsDifficultyTable? filtered = FilterTable(tableBar.Table);

                if (filtered != null)
                    visible.Add(new BmsTableBar(filtered));
            }

            return visible;
        }

        public void Load(string path)
        {
            tables.Clear();
            Enabled = true;

            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;

            try
            {
                var persisted = JsonSerializer.Deserialize<PersistedState>(File.ReadAllText(path), json_options);

                if (persisted == null)
                    return;

                Enabled = persisted.Enabled;

                if (persisted.Tables == null)
                    return;

                foreach (var pair in persisted.Tables)
                {
                    tables[pair.Key] = new TableSelection
                    {
                        Selected = pair.Value.Selected,
                        Levels = pair.Value.Levels == null
                            ? null
                            : new HashSet<string>(pair.Value.Levels, StringComparer.Ordinal),
                    };
                }
            }
            catch (Exception)
            {
                tables.Clear();
                Enabled = true;
            }
        }

        public void Save(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            string? directory = Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var persisted = new PersistedState
            {
                Enabled = Enabled,
                Tables = tables.ToDictionary(
                    pair => pair.Key,
                    pair => new PersistedTableSelection
                    {
                        Selected = pair.Value.Selected,
                        Levels = pair.Value.Levels?.OrderBy(level => level, StringComparer.Ordinal).ToList(),
                    },
                    StringComparer.OrdinalIgnoreCase),
            };

            File.WriteAllText(path, JsonSerializer.Serialize(persisted, json_options));
        }

        private TableSelection getOrCreate(BmsDifficultyTable table)
        {
            string key = GetTableKey(table);

            if (!tables.TryGetValue(key, out TableSelection? selection))
            {
                selection = new TableSelection { Selected = true };
                tables[key] = selection;
            }

            return selection;
        }

        private static HashSet<string> currentSelectedLevels(BmsDifficultyTable table, TableSelection selection)
        {
            if (!selection.Selected)
                return new HashSet<string>(StringComparer.Ordinal);

            if (selection.Levels == null)
                return table.Levels.Select(level => level.Name).ToHashSet(StringComparer.Ordinal);

            return new HashSet<string>(selection.Levels, StringComparer.Ordinal);
        }

        private static void applySelectedLevels(BmsDifficultyTable table, TableSelection selection, HashSet<string> selectedLevels)
        {
            if (selectedLevels.Count == 0)
            {
                selection.Selected = false;
                selection.Levels = new HashSet<string>(StringComparer.Ordinal);
                return;
            }

            selection.Selected = true;
            selection.Levels = selectedLevels.Count == table.Levels.Count
                               && table.Levels.All(level => selectedLevels.Contains(level.Name))
                ? null
                : selectedLevels;
        }

        private sealed class TableSelection
        {
            public bool Selected { get; set; } = true;

            public HashSet<string>? Levels { get; set; }
        }

        private sealed class PersistedState
        {
            public bool Enabled { get; set; } = true;

            public Dictionary<string, PersistedTableSelection>? Tables { get; set; }
        }

        private sealed class PersistedTableSelection
        {
            public bool Selected { get; set; } = true;

            public List<string>? Levels { get; set; }
        }
    }
}
