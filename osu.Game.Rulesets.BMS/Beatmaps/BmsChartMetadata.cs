// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Objects.Types;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Display/statistics metadata extracted from a decoded <see cref="BMSBeatmap"/>.
    /// Shared by the local library and Backbeat projections so both present identical BMS information.
    /// </summary>
    public sealed record BmsChartMetadata(
        string Title,
        string Artist,
        string SubTitle,
        string Genre,
        int PlayLevel,
        int Rank,
        double Bpm,
        double Duration,
        int KeyCount,
        int TotalNotes,
        int EndTimeObjectCount,
        string BackgroundFile,
        string PreviewFile,
        bool HasScratch,
        bool HasLongNotes,
        bool HasStopSequence,
        bool HasScrollChanges,
        bool HasBgaLayer,
        int PreviewTime = -1)
    {
        public static BmsChartMetadata Empty { get; } = new(
            string.Empty, string.Empty, string.Empty, string.Empty,
            0, 2, 0, 0, BmsChartKeyCounter.FALLBACK_KEY_COUNT, 0, 0,
            string.Empty, string.Empty, false, false, false, false, false, -1);

        public static BmsChartMetadata FromDecoded(BMSBeatmap decoded)
        {
            double lastObjectTime = decoded.HitObjects.Select(hitObject => hitObject is IHasDuration timedObject ? timedObject.EndTime : hitObject.StartTime)
                                                     .DefaultIfEmpty(0)
                                                     .Max();
            double lastBackgroundTime = decoded.BackgroundSoundEvents.Select(evt => evt.Time).DefaultIfEmpty(0).Max();

            return new BmsChartMetadata(
                Title: decoded.BeatmapInfo.Metadata.Title,
                Artist: decoded.BeatmapInfo.Metadata.Artist,
                SubTitle: decoded.Subtitle,
                Genre: decoded.Genre,
                PlayLevel: decoded.PlayLevel,
                Rank: decoded.Rank,
                Bpm: decoded.BeatmapInfo.BPM,
                Duration: Math.Max(lastObjectTime, lastBackgroundTime),
                KeyCount: decoded.TotalColumns,
                TotalNotes: decoded.HitObjects.OfType<BMSHitObject>().Count(),
                EndTimeObjectCount: decoded.HitObjects.OfType<BMSHoldNote>().Count(),
                BackgroundFile: decoded.BeatmapInfo.Metadata.BackgroundFile,
                PreviewFile: decoded.PreviewFile ?? string.Empty,
                HasScratch: decoded.HasScratch,
                HasLongNotes: decoded.HitObjects.OfType<BMSHoldNote>().Any(),
                HasStopSequence: decoded.StopEvents.Count > 0,
                HasScrollChanges: decoded.ScrollEvents.Count > 0,
                HasBgaLayer: decoded.BgaEvents.Count > 0,
                PreviewTime: decoded.BeatmapInfo.Metadata.PreviewTime);
        }

        /// <summary>Matches <c>BMSBeatmapManager.formatDifficultyName</c> for locally imported charts.</summary>
        public string FormatDifficultyName(string fallbackLabel = "")
        {
            string label = !string.IsNullOrWhiteSpace(SubTitle)
                ? SubTitle.Trim()
                : fallbackLabel.Trim();

            return PlayLevel > 0 ? $"★{PlayLevel} {label}".TrimEnd() : label;
        }

        /// <summary>Matches <c>BMSBeatmapManager.buildTags</c> for locally imported charts.</summary>
        public string BuildFeatureTags()
        {
            var tags = new List<string> { "bms", $"key{Math.Max(1, KeyCount)}" };

            if (HasScratch) tags.Add("scratch");
            if (HasLongNotes) tags.Add("ln");
            if (HasStopSequence) tags.Add("stop");
            if (HasScrollChanges) tags.Add("scroll");
            if (HasBgaLayer) tags.Add("bga");

            return string.Join(' ', tags);
        }
    }
}
