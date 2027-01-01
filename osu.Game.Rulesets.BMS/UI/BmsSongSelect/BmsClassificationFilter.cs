// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Classification and range filter for dedicated BMS song select.
    /// Empty multi-select groups match nothing; a fully selected group is unrestricted.
    /// </summary>
    public sealed class BmsClassificationFilter
    {
        public HashSet<BmsChartSourceKind> Sources { get; } = BmsChartClassification.ALL_SOURCES.ToHashSet();

        public HashSet<BmsClearLamp> Lamps { get; } = BmsChartClassification.ALL_LAMPS.ToHashSet();

        public HashSet<BmsChartDifficultyTier> DifficultyTiers { get; } = BmsChartClassification.ALL_DIFFICULTY_TIERS.ToHashSet();

        public bool LevelRangeEnabled { get; set; }

        public int MinLevel { get; set; } = 15;

        public int MaxLevel { get; set; } = 20;

        public bool BpmRangeEnabled { get; set; }

        public double MinBpm { get; set; } = 60;

        public double MaxBpm { get; set; } = 240;

        public bool NpsRangeEnabled { get; set; }

        public double MinNps { get; set; }

        public double MaxNps { get; set; } = 50;

        public bool PeakNpsRangeEnabled { get; set; }

        public double MinPeakNps { get; set; }

        public double MaxPeakNps { get; set; } = 100;

        public bool AreAllSourcesSelected => isFullSet(Sources, BmsChartClassification.ALL_SOURCES);

        public bool AreAllLampsSelected => isFullSet(Lamps, BmsChartClassification.ALL_LAMPS);

        public bool AreAllDifficultyTiersSelected => isFullSet(DifficultyTiers, BmsChartClassification.ALL_DIFFICULTY_TIERS);

        public bool IsActive =>
            !AreAllSourcesSelected
            || !AreAllLampsSelected
            || !AreAllDifficultyTiersSelected
            || LevelRangeEnabled
            || BpmRangeEnabled
            || NpsRangeEnabled
            || PeakNpsRangeEnabled;

        public void SelectAllSources() => replace(Sources, BmsChartClassification.ALL_SOURCES);

        public void DeselectAllSources() => Sources.Clear();

        public void ToggleAllSources()
        {
            if (AreAllSourcesSelected)
                DeselectAllSources();
            else
                SelectAllSources();
        }

        public void SetSourceSelected(BmsChartSourceKind source, bool selected) => setSelected(Sources, source, selected);

        public void SelectAllLamps() => replace(Lamps, BmsChartClassification.ALL_LAMPS);

        public void DeselectAllLamps() => Lamps.Clear();

        public void ToggleAllLamps()
        {
            if (AreAllLampsSelected)
                DeselectAllLamps();
            else
                SelectAllLamps();
        }

        public void SetLampSelected(BmsClearLamp lamp, bool selected) => setSelected(Lamps, lamp, selected);

        public void SelectAllDifficultyTiers() => replace(DifficultyTiers, BmsChartClassification.ALL_DIFFICULTY_TIERS);

        public void DeselectAllDifficultyTiers() => DifficultyTiers.Clear();

        public void ToggleAllDifficultyTiers()
        {
            if (AreAllDifficultyTiersSelected)
                DeselectAllDifficultyTiers();
            else
                SelectAllDifficultyTiers();
        }

        public void SetDifficultyTierSelected(BmsChartDifficultyTier tier, bool selected) => setSelected(DifficultyTiers, tier, selected);

        public void Clear()
        {
            SelectAllSources();
            SelectAllLamps();
            SelectAllDifficultyTiers();
            LevelRangeEnabled = false;
            MinLevel = 15;
            MaxLevel = 20;
            BpmRangeEnabled = false;
            MinBpm = 60;
            MaxBpm = 240;
            NpsRangeEnabled = false;
            MinNps = 0;
            MaxNps = 50;
            PeakNpsRangeEnabled = false;
            MinPeakNps = 0;
            MaxPeakNps = 100;
        }

        public BmsClassificationFilter Clone()
        {
            var clone = new BmsClassificationFilter
            {
                LevelRangeEnabled = LevelRangeEnabled,
                MinLevel = MinLevel,
                MaxLevel = MaxLevel,
                BpmRangeEnabled = BpmRangeEnabled,
                MinBpm = MinBpm,
                MaxBpm = MaxBpm,
                NpsRangeEnabled = NpsRangeEnabled,
                MinNps = MinNps,
                MaxNps = MaxNps,
                PeakNpsRangeEnabled = PeakNpsRangeEnabled,
                MinPeakNps = MinPeakNps,
                MaxPeakNps = MaxPeakNps,
            };

            replace(clone.Sources, Sources);
            replace(clone.Lamps, Lamps);
            replace(clone.DifficultyTiers, DifficultyTiers);
            return clone;
        }

        public bool MatchesBar(BmsBar bar, BmsBarContext context)
        {
            if (bar.IsDirectory)
                return true;

            if (bar is BmsSongPackBar pack)
                return pack.Difficulties.Any(diff => MatchesSummary(diff, null, context));

            if (bar is BmsSongBar song)
                return MatchesSummary(song.Summary, song.BackbeatBundleId, context);

            if (bar is BmsMissingChartBar)
            {
                if (!AreAllSourcesSelected && !Sources.Contains(BmsChartSourceKind.Bms) && !Sources.Contains(BmsChartSourceKind.Course))
                    return false;

                if (!AreAllLampsSelected && !Lamps.Contains(BmsClearLamp.NoPlay))
                    return false;

                if (!AreAllDifficultyTiersSelected && !DifficultyTiers.Contains(BmsChartDifficultyTier.Undetermined))
                    return false;

                return !LevelRangeEnabled && !BpmRangeEnabled && !NpsRangeEnabled && !PeakNpsRangeEnabled && context.KeyModeFilter.AreAllSupportedModesSelected;
            }

            return true;
        }

        public bool MatchesSummary(BmsChartSummary summary, string? backbeatBundleId, BmsBarContext context)
        {
            if (!BmsChartClassification.MatchesSources(BmsChartClassification.ResolveSources(summary, backbeatBundleId, context), Sources))
                return false;

            if (!Lamps.Contains(BmsChartClassification.ResolveLamp(summary, context)))
                return false;

            if (!BmsChartClassification.MatchesKeyMode(summary.KeyCount, context.KeyModeFilter.SelectedModes))
                return false;

            if (!DifficultyTiers.Contains(BmsChartClassification.ResolveDifficultyTier(summary, context)))
                return false;

            if (LevelRangeEnabled && !isInRange(summary.PlayLevel, MinLevel, MaxLevel))
                return false;

            if (BpmRangeEnabled && !isInRange(summary.Bpm, MinBpm, MaxBpm))
                return false;

            if (NpsRangeEnabled && !isInRange(resolveNps(summary, context, peak: false), MinNps, MaxNps))
                return false;

            if (PeakNpsRangeEnabled && !isInRange(resolveNps(summary, context, peak: true), MinPeakNps, MaxPeakNps))
                return false;

            return true;
        }

        private static double resolveNps(BmsChartSummary summary, BmsBarContext context, bool peak)
        {
            if (context.Analytics.TryGet(summary.PathKey, out BmsAnalyticsRecord record))
            {
                double? value = peak ? record.MaxKps : record.AvgKps;
                if (value is double actual && double.IsFinite(actual))
                    return actual;
            }

            return 0;
        }

        private static bool isInRange(double value, double min, double max)
        {
            double lower = Math.Min(min, max);
            double upper = Math.Max(min, max);
            return value >= lower && value <= upper;
        }

        private static bool isFullSet<T>(HashSet<T> selected, IReadOnlyList<T> all)
            where T : notnull
            => selected.Count == all.Count && all.All(selected.Contains);

        private static void replace<T>(HashSet<T> target, IEnumerable<T> values)
        {
            target.Clear();
            target.UnionWith(values);
        }

        private static void setSelected<T>(HashSet<T> target, T value, bool selected)
        {
            if (selected)
                target.Add(value);
            else
                target.Remove(value);
        }
    }
}
