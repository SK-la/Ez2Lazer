// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Extensions;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Adapts a BMS song-select bar or chart summary to the ruleset-agnostic <see cref="IEzSongSelectEntry"/> contract.
    /// </summary>
    public sealed class BmsSongSelectEntry : IEzSongSelectEntry
    {
        public BmsBar? Bar { get; }

        public BmsChartSummary? Summary { get; }

        public string Title { get; }

        public string Artist { get; }

        public string GroupPath { get; }

        public int PlayLevel { get; }

        public int KeyCount { get; }

        public double Duration { get; }

        public double TotalGauge { get; }

        public bool IsOwned { get; }

        public bool HasDownloadSource { get; }

        public bool IsDirectory { get; }

        private BmsSongSelectEntry(
            BmsBar? bar,
            BmsChartSummary? summary,
            string title,
            string artist,
            string groupPath,
            int playLevel,
            int keyCount,
            bool isOwned,
            bool hasDownloadSource,
            bool isDirectory,
            double duration = 0,
            double totalGauge = 0)
        {
            Bar = bar;
            Summary = summary;
            Title = title;
            Artist = artist;
            GroupPath = groupPath;
            PlayLevel = playLevel;
            KeyCount = keyCount;
            IsOwned = isOwned;
            HasDownloadSource = hasDownloadSource;
            IsDirectory = isDirectory;
            Duration = duration;
            TotalGauge = totalGauge;
        }

        /// <summary>
        /// Folder grouping and folder sorting use the folder that contains the chart's own folder (the chart pool),
        /// because each chart normally lives in its own song folder.
        /// </summary>
        private static string chartPoolPath(string? folderPath)
        {
            if (string.IsNullOrWhiteSpace(folderPath))
                return string.Empty;

            string normalised = BmsFolderKeys.NormaliseFolderPath(folderPath);
            string parent = BmsFolderKeys.GetParentPath(normalised);
            return string.IsNullOrEmpty(parent) ? normalised : parent;
        }

        public static BmsSongSelectEntry FromBar(BmsBar bar) => bar switch
        {
            BmsSongBar song => FromSummary(song.Summary, song),
            BmsSongPackBar pack when pack.Difficulties.Count > 0 => new BmsSongSelectEntry(
                pack,
                pack.Difficulties[0],
                pack.Title,
                pack.Difficulties[0].Artist,
                chartPoolPath(pack.FolderPath),
                pack.Difficulties[0].PlayLevel,
                pack.Difficulties[0].KeyCount,
                isOwned: true,
                hasDownloadSource: false,
                isDirectory: false,
                pack.Difficulties[0].Duration,
                pack.Difficulties[0].TotalGauge),
            BmsMissingChartBar missing => new BmsSongSelectEntry(
                missing,
                null,
                missing.Title,
                missing.Entry.Artist,
                string.Empty,
                0,
                0,
                isOwned: false,
                hasDownloadSource: missing.Entry.HasDownloadUrl,
                isDirectory: false),
            _ => new BmsSongSelectEntry(
                bar,
                null,
                bar.Title,
                bar.Subtitle,
                string.Empty,
                0,
                0,
                isOwned: true,
                hasDownloadSource: false,
                isDirectory: bar.IsDirectory),
        };

        public static BmsSongSelectEntry FromSummary(BmsChartSummary summary, BmsBar? bar = null) => new BmsSongSelectEntry(
            bar,
            summary,
            summary.Title,
            summary.Artist,
            chartPoolPath(summary.FolderPath),
            summary.PlayLevel,
            summary.KeyCount,
            isOwned: true,
            hasDownloadSource: false,
            isDirectory: false,
            summary.Duration,
            summary.TotalGauge);

        public static BmsSongSelectEntry FromTableEntry(bool isOwned, bool hasDownloadSource, BmsChartSummary? summary = null) => new BmsSongSelectEntry(
            null,
            summary,
            summary?.Title ?? string.Empty,
            summary?.Artist ?? string.Empty,
            chartPoolPath(summary?.FolderPath),
            summary?.PlayLevel ?? 0,
            summary?.KeyCount ?? 0,
            isOwned: isOwned,
            hasDownloadSource: hasDownloadSource,
            isDirectory: false,
            summary?.Duration ?? 0,
            summary?.TotalGauge ?? 0);
    }

    /// <summary>
    /// BMS implementation of the generic <see cref="IEzSongSelectMetricsProvider{TItem}"/> and
    /// <see cref="IEzSongSelectClearStatusProvider{TItem}"/> extension points.
    /// </summary>
    public sealed class BmsSongSelectProviders :
        IEzSongSelectMetricsProvider<BmsSongSelectEntry>,
        IEzSongSelectClearStatusProvider<BmsSongSelectEntry>
    {
        private readonly BmsBarContext context;
        private readonly BmsPlayStatsSnapshot playStats;

        public BmsSongSelectProviders(BmsBarContext context, BmsPlayStatsSnapshot? playStats = null)
        {
            this.context = context;
            this.playStats = playStats ?? BmsPlayStatsSnapshot.Load(context.Realm);
        }

        public EzSongSelectMetrics GetMetrics(BmsSongSelectEntry item)
        {
            if (item.Summary is not BmsChartSummary summary)
                return default;

            double? star = null;
            double? pp = null;

            if (context.Analytics.TryGet(summary.PathKey, out BmsAnalyticsRecord record))
            {
                star = record.SunnySR;
                pp = record.Pp;
            }

            double? bpm = summary.Bpm > 0 ? summary.Bpm : null;
            int? notes = summary.TotalNotes > 0 ? summary.TotalNotes : null;

            return new EzSongSelectMetrics(star, pp, bpm, notes);
        }

        public EzSongSelectClearStatus GetClearStatus(BmsSongSelectEntry item)
        {
            BmsClearLamp lamp = ResolveBestLamp(item);
            return new EzSongSelectClearStatus((int)lamp, lamp.GetDescription(), lamp.IsClear());
        }

        public BmsClearLamp ResolveBestLamp(BmsSongSelectEntry item)
        {
            if (item.Bar is BmsSongPackBar pack)
            {
                BmsClearLamp best = BmsClearLamp.NoPlay;

                foreach (var diff in pack.Difficulties)
                {
                    BmsClearLamp lamp = context.LampStore.GetLamp(diff.BeatmapId);
                    if (lamp > best)
                        best = lamp;
                }

                return best;
            }

            return item.Summary != null
                ? context.LampStore.GetLamp(item.Summary.BeatmapId)
                : BmsClearLamp.NoPlay;
        }

        public double ResolveBestStarRating(BmsSongSelectEntry item)
        {
            if (item.Bar is BmsSongPackBar pack)
            {
                double best = -1;

                foreach (var diff in pack.Difficulties)
                {
                    if (context.Analytics.TryGet(diff.PathKey, out BmsAnalyticsRecord rec) && rec.SunnySR is double sr && double.IsFinite(sr) && sr > best)
                        best = sr;
                }

                return best;
            }

            if (item.Summary != null
                && context.Analytics.TryGet(item.Summary.PathKey, out BmsAnalyticsRecord record)
                && record.SunnySR is double singleSr
                && double.IsFinite(singleSr))
            {
                return singleSr;
            }

            return -1;
        }

        public int ResolvePlayCount(BmsSongSelectEntry item) => playStats.GetPlayCount(item);

        public long ResolveLastPlayedUnixMs(BmsSongSelectEntry item)
        {
            long lastPlayed = playStats.GetLastPlayedUnixMs(item);

            if (lastPlayed > 0)
                return lastPlayed;

            if (item.Bar is BmsSongPackBar pack)
            {
                long latest = 0;

                foreach (var diff in pack.Difficulties)
                {
                    if (context.LampStore.TryGetRecord(diff.BeatmapId, out var record))
                        latest = Math.Max(latest, record.UpdatedAtUnixMs);
                }

                return latest;
            }

            return item.Summary != null && context.LampStore.TryGetRecord(item.Summary.BeatmapId, out var lamp)
                ? lamp.UpdatedAtUnixMs
                : 0;
        }

        public double ResolveDuration(BmsSongSelectEntry item)
        {
            if (item.Bar is BmsSongPackBar pack)
                return pack.Difficulties.Count > 0 ? pack.Difficulties.Max(static d => d.Duration) : 0;

            return item.Duration;
        }

        public double ResolveHpTotal(BmsSongSelectEntry item)
        {
            if (item.Bar is BmsSongPackBar pack)
                return pack.Difficulties.Count > 0 ? pack.Difficulties.Max(static d => d.TotalGauge) : 0;

            return item.TotalGauge;
        }

        public double ResolveNpsAvg(BmsSongSelectEntry item) => resolveAnalytics(item, static record => record.AvgKps);

        public double ResolveNpsPeak(BmsSongSelectEntry item) => resolveAnalytics(item, static record => record.MaxKps);

        private double resolveAnalytics(BmsSongSelectEntry item, Func<BmsAnalyticsRecord, double?> selector)
        {
            if (item.Bar is BmsSongPackBar pack)
            {
                double best = 0;

                foreach (var diff in pack.Difficulties)
                {
                    if (context.Analytics.TryGet(diff.PathKey, out BmsAnalyticsRecord rec) && selector(rec) is double value && double.IsFinite(value) && value > best)
                        best = value;
                }

                return best;
            }

            if (item.Summary != null
                && context.Analytics.TryGet(item.Summary.PathKey, out BmsAnalyticsRecord record)
                && selector(record) is double single
                && double.IsFinite(single))
            {
                return single;
            }

            return 0;
        }
    }

    /// <summary>
    /// Adapts BMS difficulty tables to the generic <see cref="IEzSongSelectCollectionSource{TCollection,TEntry}"/> extension point.
    /// </summary>
    public sealed class BmsTableCollectionSource : IEzSongSelectCollectionSource<BmsTableBar, BmsBar>
    {
        private readonly IBmsDifficultyTableProvider provider;
        private readonly BmsBarContext context;

        public BmsTableCollectionSource(IBmsDifficultyTableProvider provider, BmsBarContext context)
        {
            this.provider = provider;
            this.context = context;
        }

        public IReadOnlyList<BmsTableBar> GetCollections() => provider.GetTables();

        public IReadOnlyList<BmsBar> GetEntries(BmsTableBar collection) => collection.GetChildren(context);
    }
}
