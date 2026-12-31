// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using osu.Game.EzOsuGame.Analysis;

namespace osu.Game.EzOsuGame.Screens.Select
{
    /// <summary>
    /// Ruleset-agnostic song-select filter state combining keyword search, ownership,
    /// clear-status rank range, and unified <see cref="EzChartMetricFilter"/> bounds.
    /// </summary>
    public sealed class EzSongSelectFilterState
    {
        /// <summary>Case-insensitive substring matched against title and artist.</summary>
        public string Keyword { get; set; } = string.Empty;

        /// <summary>Ownership filter mode.</summary>
        public EzSongSelectOwnershipFilter Ownership { get; set; } = EzSongSelectOwnershipFilter.All;

        /// <summary>Minimum clear-status rank (inclusive), if set.</summary>
        public int? MinClearRank { get; set; }

        /// <summary>Maximum clear-status rank (inclusive), if set.</summary>
        public int? MaxClearRank { get; set; }

        /// <summary>Unified numeric chart metric range filter.</summary>
        public EzChartMetricFilter Metrics { get; }

        /// <summary>Creates a new filter state, optionally sharing an existing <see cref="EzChartMetricFilter"/>.</summary>
        public EzSongSelectFilterState(EzChartMetricFilter? metrics = null)
        {
            Metrics = metrics ?? new EzChartMetricFilter();
        }

        /// <summary>Whether any filter criterion is currently active.</summary>
        public bool IsActive =>
            !string.IsNullOrWhiteSpace(Keyword)
            || Ownership != EzSongSelectOwnershipFilter.All
            || MinClearRank != null
            || MaxClearRank != null
            || Metrics.IsActive;

        /// <summary>Resets all generic filter criteria.</summary>
        public void Clear()
        {
            Keyword = string.Empty;
            Ownership = EzSongSelectOwnershipFilter.All;
            MinClearRank = null;
            MaxClearRank = null;
            Metrics.Clear();
        }

        /// <summary>Returns a deep copy of this filter state.</summary>
        public EzSongSelectFilterState Clone() => new EzSongSelectFilterState(Metrics.Clone())
        {
            Keyword = Keyword,
            Ownership = Ownership,
            MinClearRank = MinClearRank,
            MaxClearRank = MaxClearRank,
        };
    }

    /// <summary>
    /// Serializable song-select filter preset with an optional ruleset-specific extension payload.
    /// </summary>
    /// <typeparam name="TExtension">Ruleset-specific extension payload type.</typeparam>
    public sealed class EzSongSelectFilterPreset<TExtension>
    {
        /// <summary>Display name of the preset.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Saved keyword filter.</summary>
        public string Keyword { get; set; } = string.Empty;

        /// <summary>Saved ownership filter.</summary>
        public EzSongSelectOwnershipFilter Ownership { get; set; } = EzSongSelectOwnershipFilter.All;

        /// <summary>Saved minimum clear-status rank.</summary>
        public int? MinClearRank { get; set; }

        /// <summary>Saved maximum clear-status rank.</summary>
        public int? MaxClearRank { get; set; }

        /// <summary>Saved minimum star rating.</summary>
        public double? MinStar { get; set; }

        /// <summary>Saved maximum star rating.</summary>
        public double? MaxStar { get; set; }

        /// <summary>Saved minimum performance points.</summary>
        public double? MinPerformance { get; set; }

        /// <summary>Saved maximum performance points.</summary>
        public double? MaxPerformance { get; set; }

        /// <summary>Saved minimum BPM.</summary>
        public double? MinBpm { get; set; }

        /// <summary>Saved maximum BPM.</summary>
        public double? MaxBpm { get; set; }

        /// <summary>Saved minimum note count.</summary>
        public int? MinNoteCount { get; set; }

        /// <summary>Saved maximum note count.</summary>
        public int? MaxNoteCount { get; set; }

        /// <summary>Saved minimum chart length in milliseconds.</summary>
        public double? MinLengthMs { get; set; }

        /// <summary>Saved maximum chart length in milliseconds.</summary>
        public double? MaxLengthMs { get; set; }

        /// <summary>Optional ruleset-specific preset settings.</summary>
        public TExtension? Extension { get; set; }

        /// <summary>Captures a preset from <paramref name="state"/> and an optional ruleset extension.</summary>
        public static EzSongSelectFilterPreset<TExtension> Capture(string name, EzSongSelectFilterState state, TExtension? extension = default) => new EzSongSelectFilterPreset<TExtension>
        {
            Name = name.Trim(),
            Keyword = state.Keyword,
            Ownership = state.Ownership,
            MinClearRank = state.MinClearRank,
            MaxClearRank = state.MaxClearRank,
            MinStar = state.Metrics.MinStar,
            MaxStar = state.Metrics.MaxStar,
            MinPerformance = state.Metrics.MinPerformance,
            MaxPerformance = state.Metrics.MaxPerformance,
            MinBpm = state.Metrics.MinBpm,
            MaxBpm = state.Metrics.MaxBpm,
            MinNoteCount = state.Metrics.MinNoteCount,
            MaxNoteCount = state.Metrics.MaxNoteCount,
            MinLengthMs = state.Metrics.MinLengthMs,
            MaxLengthMs = state.Metrics.MaxLengthMs,
            Extension = extension,
        };

        /// <summary>Applies the generic filter fields of this preset onto <paramref name="state"/>.</summary>
        public void ApplyTo(EzSongSelectFilterState state)
        {
            state.Keyword = Keyword;
            state.Ownership = Ownership;
            state.MinClearRank = MinClearRank;
            state.MaxClearRank = MaxClearRank;
            state.Metrics.MinStar = MinStar;
            state.Metrics.MaxStar = MaxStar;
            state.Metrics.MinPerformance = MinPerformance;
            state.Metrics.MaxPerformance = MaxPerformance;
            state.Metrics.MinBpm = MinBpm;
            state.Metrics.MaxBpm = MaxBpm;
            state.Metrics.MinNoteCount = MinNoteCount;
            state.Metrics.MaxNoteCount = MaxNoteCount;
            state.Metrics.MinLengthMs = MinLengthMs;
            state.Metrics.MaxLengthMs = MaxLengthMs;
        }
    }

    internal static class EzSongSelectFilterPresetJson
    {
        internal static readonly JsonSerializerOptions OPTIONS = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() },
        };
    }

    /// <summary>
    /// JSON-backed persistent store for <see cref="EzSongSelectFilterPreset{TExtension}"/>.
    /// </summary>
    /// <typeparam name="TExtension">Ruleset-specific extension payload type.</typeparam>
    public sealed class EzSongSelectFilterPresetStore<TExtension>
    {
        private readonly string filePath;

        /// <summary>Creates a preset store backed by <paramref name="filePath"/>.</summary>
        public EzSongSelectFilterPresetStore(string filePath)
        {
            this.filePath = filePath;
        }

        /// <summary>Loads all persisted presets, returning an empty list if none exist or JSON is malformed.</summary>
        public IReadOnlyList<EzSongSelectFilterPreset<TExtension>> LoadAll()
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return Array.Empty<EzSongSelectFilterPreset<TExtension>>();

            try
            {
                string json = File.ReadAllText(filePath);
                return JsonSerializer.Deserialize<List<EzSongSelectFilterPreset<TExtension>>>(json, EzSongSelectFilterPresetJson.OPTIONS)
                       ?? new List<EzSongSelectFilterPreset<TExtension>>();
            }
            catch
            {
                return Array.Empty<EzSongSelectFilterPreset<TExtension>>();
            }
        }

        /// <summary>Saves or overwrites a preset matched case-insensitively by <see cref="EzSongSelectFilterPreset{TExtension}.Name"/>.</summary>
        public void Save(EzSongSelectFilterPreset<TExtension> preset)
        {
            ArgumentNullException.ThrowIfNull(preset);

            if (string.IsNullOrWhiteSpace(preset.Name))
                throw new ArgumentException("Preset name must not be empty.", nameof(preset));

            var presets = loadAllStrict().ToList();
            int existing = presets.FindIndex(p => string.Equals(p.Name, preset.Name, StringComparison.OrdinalIgnoreCase));

            if (existing >= 0)
                presets[existing] = preset;
            else
                presets.Add(preset);

            writeAll(presets);
        }

        /// <summary>Deletes the preset with the specified name. Returns true if an entry was removed.</summary>
        public bool Delete(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;

            var presets = loadAllStrict().ToList();
            int removed = presets.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

            if (removed == 0)
                return false;

            writeAll(presets);
            return true;
        }

        /// <summary>
        /// Loads presets for a mutation. Unlike <see cref="LoadAll"/>, an existing file that cannot be read or parsed
        /// throws <see cref="InvalidDataException"/> so <see cref="Save"/> and <see cref="Delete"/> do not replace it.
        /// </summary>
        private List<EzSongSelectFilterPreset<TExtension>> loadAllStrict()
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return new List<EzSongSelectFilterPreset<TExtension>>();

            try
            {
                string json = File.ReadAllText(filePath);
                return JsonSerializer.Deserialize<List<EzSongSelectFilterPreset<TExtension>>>(json, EzSongSelectFilterPresetJson.OPTIONS)
                       ?? throw new InvalidDataException("Preset file does not contain a preset list.");
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
            {
                throw new InvalidDataException("Preset file could not be read.", e);
            }
        }

        private void writeAll(List<EzSongSelectFilterPreset<TExtension>> presets)
        {
            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string json = JsonSerializer.Serialize(presets, EzSongSelectFilterPresetJson.OPTIONS);
            string tempPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

            try
            {
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, filePath, overwrite: true);
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath))
                        File.Delete(tempPath);
                }
                catch
                {
                }

                throw;
            }
        }
    }
}
