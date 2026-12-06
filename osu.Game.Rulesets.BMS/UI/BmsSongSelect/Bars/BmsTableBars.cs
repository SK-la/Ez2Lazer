// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars
{
    public interface IBmsDifficultyTableProvider
    {
        IReadOnlyList<BmsBar> GetTables();
    }

    public sealed class BmsEmptyDifficultyTableProvider : IBmsDifficultyTableProvider
    {
        public IReadOnlyList<BmsBar> GetTables() => Array.Empty<BmsBar>();
    }

    public sealed class BmsDifficultyTableRegistry : IBmsDifficultyTableProvider
    {
        private readonly BmsDifficultyTableStore store;

        public BmsDifficultyTableRegistry(BmsDifficultyTableStore store)
        {
            this.store = store;
        }

        public IReadOnlyList<BmsBar> GetTables()
            => store.GetTables().Select(t => (BmsBar)new BmsTableBar(t)).ToList();
    }

    internal sealed class BmsBackbeatDifficultyTableRegistry : IBmsDifficultyTableProvider
    {
        private readonly BmsBackbeatStoreRepository store;

        public BmsBackbeatDifficultyTableRegistry(BmsBackbeatStoreRepository store)
        {
            this.store = store;
        }

        public IReadOnlyList<BmsBar> GetTables()
        {
            return store.GetDifficultyTableHeaders()
                        .Select(header => (BmsBar)new BmsBackbeatTableBar(store, header))
                        .ToList();
        }
    }

    internal sealed class BmsBackbeatTableBar : BmsDirectoryBar
    {
        private readonly BmsBackbeatStoreRepository store;
        private readonly BmsBackbeatDifficultyTableHeader header;

        public BmsBackbeatTableBar(BmsBackbeatStoreRepository store, BmsBackbeatDifficultyTableHeader header)
        {
            this.store = store;
            this.header = header;
            Title = header.Name;
        }

        public override string Title { get; }

        public override string Subtitle => "Backbeat";

        public override bool IsSortable => false;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
        {
            if (LoadTable() is not { } table)
                return Array.Empty<BmsBar>();

            return new BmsTableBar(table).GetChildren(context);
        }

        internal BmsDifficultyTable? LoadTable()
        {
            BmsBackbeatDifficultyTable? sourceTable = store.GetDifficultyTable(header.Url);

            if (sourceTable == null)
                return null;

            var table = new BmsDifficultyTable
            {
                Name = sourceTable.Name,
                Url = sourceTable.Url,
                Tag = "Backbeat",
                SourcePath = sourceTable.Url,
                Levels = sourceTable.Levels
                                        .Select(level => new BmsTableLevel
                                        {
                                            Name = level.Name,
                                            Entries = level.Charts.Select(chart => new BmsTableEntry
                                            {
                                                Sha256 = chart.Bundle.ChartSha256,
                                                Title = chart.Description,
                                                Level = level.Name,
                                                BackbeatBundleId = chart.Bundle.Id,
                                            }).ToList(),
                                        })
                                        .ToList(),
            };
            return table;
        }
    }

    public sealed class BmsTableBar : BmsDirectoryBar
    {
        public BmsDifficultyTable Table { get; }

        public BmsTableBar(BmsDifficultyTable table)
        {
            Table = table;
            Title = table.Name;
        }

        public override string Title { get; }

        public override string Subtitle => Table.Tag;

        public override bool IsSortable => false;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
            => Table.Levels.Select(level => (BmsBar)new BmsHashBar(Table, level)).ToList();
    }

    public sealed class BmsHashBar : BmsDirectoryBar
    {
        public BmsDifficultyTable Table { get; }

        public BmsTableLevel Level { get; }

        public BmsHashBar(BmsDifficultyTable table, BmsTableLevel level)
        {
            Table = table;
            Level = level;
            Title = level.Name;
        }

        public override string Title { get; }

        public override string Subtitle => $"{Level.Entries.Count} charts";

        public override bool IsSortable => true;

        public override IReadOnlyList<BmsBar> GetChildren(BmsBarContext context)
        {
            var bars = new List<BmsBar>(Level.Entries.Count);

            foreach (BmsTableEntry entry in Level.Entries)
            {
                if (tryResolve(context, entry, out BmsChartSummary summary))
                    bars.Add(new BmsSongBar(summary));
                else
                    bars.Add(new BmsMissingChartBar(entry, Level.Name));
            }

            return bars;
        }

        private static bool tryResolve(BmsBarContext context, BmsTableEntry entry, out BmsChartSummary summary)
        {
            summary = null!;

            if (context.LibrarySourceMode == BmsLibrarySourceMode.Backbeat
                && context.BackbeatStore != null)
            {
                BmsBackbeatBundle? bundle = null;

                if (!string.IsNullOrWhiteSpace(entry.BackbeatBundleId)
                    && context.BackbeatStore.TryGetBundle(entry.BackbeatBundleId, out BmsBackbeatBundle byBundleId))
                    bundle = byBundleId;
                else if (!string.IsNullOrWhiteSpace(entry.Sha256)
                         && context.BackbeatStore.TryGetBundleForChartId($"sha256/{entry.Sha256}", out BmsBackbeatBundle bySha256))
                    bundle = bySha256;
                else if (!string.IsNullOrWhiteSpace(entry.Md5)
                         && context.BackbeatStore.TryGetBundleForChartId($"md5/{entry.Md5}", out BmsBackbeatBundle byMd5))
                    bundle = byMd5;

                if (bundle == null)
                    return false;

                summary = BmsBackbeatChartSummaryFactory.FromBundle(bundle, entry.Title, entry.Level);
                return true;
            }

            if (!string.IsNullOrEmpty(entry.Sha256)
                && context.BeatmapManager.TryGetChartSummaryByContentHash(entry.Sha256, out summary))
                return true;

            if (!string.IsNullOrEmpty(entry.Md5)
                && context.BeatmapManager.TryGetChartSummaryByContentHash(entry.Md5, out summary))
                return true;

            return false;
        }
    }

    public sealed class BmsMissingChartBar : BmsBar
    {
        public BmsTableEntry Entry { get; }

        public string TableLevel { get; }

        public BmsMissingChartBar(BmsTableEntry entry, string tableLevel)
        {
            Entry = entry;
            TableLevel = tableLevel;
            Title = string.IsNullOrWhiteSpace(entry.Title) ? entry.PreferredHash : entry.Title;

            string status = entry.HasDownloadUrl ? "未导入 · 可下载" : "未导入";
            Subtitle = string.IsNullOrWhiteSpace(entry.Artist) ? status : $"{entry.Artist} / {status}";
        }

        public override string Title { get; }

        public override string Subtitle { get; }
    }

    public sealed class BmsGradeBar : BmsSelectableBar
    {
        public BmsGradeBar(string courseName)
        {
            Title = courseName;
        }

        public override string Title { get; }
    }
}
