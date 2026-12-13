// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars
{
    public interface IBmsDifficultyTableProvider
    {
        IReadOnlyList<BmsTableBar> GetTables();
    }

    public sealed class BmsEmptyDifficultyTableProvider : IBmsDifficultyTableProvider
    {
        public IReadOnlyList<BmsTableBar> GetTables() => Array.Empty<BmsTableBar>();
    }

    public sealed class BmsDifficultyTableRegistry : IBmsDifficultyTableProvider
    {
        private readonly BmsDifficultyTableStore store;

        public BmsDifficultyTableRegistry(BmsDifficultyTableStore store)
        {
            this.store = store;
        }

        public IReadOnlyList<BmsTableBar> GetTables()
            => store.GetTables().Select(t => new BmsTableBar(t)).ToList();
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
                bars.Add(resolve(context, entry, Level.Name));

            return bars;
        }

        private static BmsBar resolve(BmsBarContext context, BmsTableEntry entry, string levelName)
        {
            if (!string.IsNullOrEmpty(entry.Sha256)
                && context.BeatmapManager.TryGetChartSummaryByContentHash(entry.Sha256, out BmsChartSummary summary))
                return new BmsSongBar(summary);

            if (!string.IsNullOrEmpty(entry.Md5)
                && context.BeatmapManager.TryGetChartSummaryByContentHash(entry.Md5, out summary))
                return new BmsSongBar(summary);

            if (!string.IsNullOrEmpty(entry.Sha256)
                && context.TryGetBackbeatBundleByContentHash(entry.Sha256, out BackbeatBundleEntry bundle))
                return BmsBackbeatLibraryBar.CreateSongBarForDifficultyTable(bundle, context);

            if (!string.IsNullOrEmpty(entry.Md5)
                && context.TryGetBackbeatBundleByContentHash(entry.Md5, out bundle))
                return BmsBackbeatLibraryBar.CreateSongBarForDifficultyTable(bundle, context);

            return new BmsMissingChartBar(entry, levelName);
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
