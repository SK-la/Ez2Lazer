// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Backing store used to resolve a BMS chart and its assets.
    /// </summary>
    public enum BmsChartSourceKind
    {
        File,
        Backbeat,
    }

    /// <summary>
    /// Stable reference to a chart independent of whether its bytes are file- or store-backed.
    /// </summary>
    public sealed record BmsChartSourceReference
    {
        private BmsChartSourceReference(BmsChartSourceKind kind, string key, string? chartPath, string? bundleId, string? chartSha256, string? fileName)
        {
            Kind = kind;
            Key = key;
            ChartPath = chartPath;
            BundleId = bundleId;
            ChartSha256 = chartSha256;
            FileName = fileName;
        }

        /// <summary>
        /// Gets the backing store kind.
        /// </summary>
        public BmsChartSourceKind Kind { get; }

        /// <summary>
        /// Gets the stable source-specific key.
        /// </summary>
        public string Key { get; }

        /// <summary>
        /// Gets the filesystem path for file-backed charts.
        /// </summary>
        public string? ChartPath { get; }

        /// <summary>
        /// Gets the filename shown for this chart.
        /// </summary>
        public string? FileName { get; }

        /// <summary>
        /// Gets the Backbeat bundle identifier for store-backed charts.
        /// </summary>
        public string? BundleId { get; }

        /// <summary>
        /// Gets the SHA-256 of the stored chart contents.
        /// </summary>
        public string? ChartSha256 { get; }

        /// <summary>
        /// Gets the deterministic local beatmap identifier for this source.
        /// </summary>
        public Guid BeatmapId => Kind switch
        {
            BmsChartSourceKind.File => BmsChartIdentity.CreateBeatmapId(ChartPath!),
            BmsChartSourceKind.Backbeat => BmsChartIdentity.CreateBeatmapId($"backbeat:bundle:{BundleId}"),
            _ => throw new ArgumentOutOfRangeException(),
        };

        /// <summary>
        /// Gets the deterministic local set identifier for this source.
        /// </summary>
        public Guid SetId => Kind switch
        {
            BmsChartSourceKind.File => BmsChartIdentity.CreateSetId(Path.GetDirectoryName(ChartPath!) ?? string.Empty),
            BmsChartSourceKind.Backbeat => BmsChartIdentity.CreateSetId($"backbeat:bundle:{BundleId}"),
            _ => throw new ArgumentOutOfRangeException(),
        };

        /// <summary>
        /// Gets the hash used to associate local score records with this source.
        /// </summary>
        public string ScoreHash => Kind switch
        {
            BmsChartSourceKind.File => BmsPathKeys.ComputeRealmFileHash(ChartPath!),
            BmsChartSourceKind.Backbeat => $"backbeat:bundle:{BundleId}",
            _ => throw new ArgumentOutOfRangeException(),
        };

        /// <summary>
        /// Creates a file-backed chart reference.
        /// </summary>
        public static BmsChartSourceReference ForFile(string chartPath)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(chartPath);
            return new BmsChartSourceReference(BmsChartSourceKind.File, chartPath, chartPath, null, null, Path.GetFileName(chartPath));
        }

        /// <summary>
        /// Creates a reference to a chart bundle in Backbeat.
        /// </summary>
        public static BmsChartSourceReference ForBackbeatBundle(string bundleId, string chartSha256, string fileName)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(bundleId);
            ArgumentException.ThrowIfNullOrWhiteSpace(chartSha256);

            string normalizedSha256 = chartSha256.Trim().ToLowerInvariant();
            string key = $"backbeat:bundle:{bundleId}";

            return new BmsChartSourceReference(
                BmsChartSourceKind.Backbeat,
                key,
                null,
                bundleId,
                normalizedSha256,
                fileName);
        }

        /// <summary>
        /// Creates the deterministic beatmap identifier for a Backbeat bundle.
        /// </summary>
        public static Guid CreateBackbeatBeatmapId(string bundleId)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(bundleId);
            return BmsChartIdentity.CreateBeatmapId($"backbeat:bundle:{bundleId}");
        }

        /// <summary>
        /// Creates the source-scoped score hash for a Backbeat bundle.
        /// </summary>
        public static string CreateBackbeatScoreHash(string bundleId)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(bundleId);
            return $"backbeat:bundle:{bundleId}";
        }
    }
}
