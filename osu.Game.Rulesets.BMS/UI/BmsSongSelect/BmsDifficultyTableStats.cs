// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Ownership and Clear Lamp progress statistics for a BMS difficulty table or tier,
    /// backed by the ruleset-agnostic <see cref="EzCollectionProgressSummary"/>.
    /// </summary>
    public sealed class BmsTableProgressSummary
    {
        public EzCollectionProgressSummary Generic { get; }

        public int TotalEntries => Generic.TotalEntries;

        public int OwnedCount => Generic.OwnedCount;

        public int MissingCount => Generic.MissingCount;

        public int DownloadableMissingCount => Generic.DownloadableMissingCount;

        public int ClearedCount => Generic.ClearedCount;

        public int HardClearedCount { get; }

        public int FullComboCount { get; }

        public IReadOnlyDictionary<BmsClearLamp, int> LampCounts { get; }

        public double OwnershipRatio => Generic.OwnershipRatio;

        public double ClearRatio => Generic.ClearRatio;

        private BmsTableProgressSummary(
            EzCollectionProgressSummary generic,
            int hardClearedCount,
            int fullComboCount,
            IReadOnlyDictionary<BmsClearLamp, int> lampCounts)
        {
            Generic = generic;
            HardClearedCount = hardClearedCount;
            FullComboCount = fullComboCount;
            LampCounts = lampCounts;
        }

        public static BmsTableProgressSummary ComputeForLevel(BmsTableLevel level, BmsBarContext context)
            => computeForEntries(level.Entries, context);

        public static BmsTableProgressSummary ComputeForTable(BmsDifficultyTable table, BmsBarContext context)
            => computeForEntries(table.Levels.SelectMany(l => l.Entries), context);

        public string FormatCompactBadge() => Generic.FormatCompactBadge();

        private static BmsTableProgressSummary computeForEntries(IEnumerable<BmsTableEntry> entries, BmsBarContext context)
        {
            var providers = new BmsSongSelectProviders(context);
            var adapted = new List<BmsSongSelectEntry>();

            foreach (BmsTableEntry entry in entries)
            {
                bool owned = tryResolveOwnedChart(entry, context, out BmsChartSummary? summary);
                adapted.Add(BmsSongSelectEntry.FromTableEntry(owned, entry.HasDownloadUrl, summary));
            }

            EzCollectionProgressSummary generic = EzCollectionProgressSummary.Compute(adapted, providers);

            int hardCleared = 0;
            int fullCombo = 0;
            var lampCounts = new Dictionary<BmsClearLamp, int>(generic.ClearRankCounts.Count);

            foreach (var (rank, count) in generic.ClearRankCounts)
            {
                var lamp = (BmsClearLamp)rank;
                lampCounts[lamp] = count;

                if (lamp >= BmsClearLamp.Hard)
                    hardCleared += count;

                if (lamp >= BmsClearLamp.FullCombo)
                    fullCombo += count;
            }

            return new BmsTableProgressSummary(generic, hardCleared, fullCombo, lampCounts);
        }

        private static bool tryResolveOwnedChart(BmsTableEntry entry, BmsBarContext context, out BmsChartSummary? summary)
        {
            if (!string.IsNullOrEmpty(entry.Sha256)
                && context.BeatmapManager.TryGetChartSummaryByContentHash(entry.Sha256, out BmsChartSummary shaSummary))
            {
                summary = shaSummary;
                return true;
            }

            if (!string.IsNullOrEmpty(entry.Md5)
                && context.BeatmapManager.TryGetChartSummaryByContentHash(entry.Md5, out BmsChartSummary md5Summary))
            {
                summary = md5Summary;
                return true;
            }

            if (!string.IsNullOrEmpty(entry.Sha256)
                && context.TryGetBackbeatBundleByContentHash(entry.Sha256, out _))
            {
                summary = null;
                return true;
            }

            if (!string.IsNullOrEmpty(entry.Md5)
                && context.TryGetBackbeatBundleByContentHash(entry.Md5, out _))
            {
                summary = null;
                return true;
            }

            summary = null;
            return false;
        }
    }
}
