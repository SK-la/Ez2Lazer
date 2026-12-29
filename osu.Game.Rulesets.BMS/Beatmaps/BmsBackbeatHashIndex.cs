// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Audio;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public sealed class BmsBackbeatHashIndex
    {
        private readonly object sync = new object();
        private readonly BMSBeatmapManager? beatmapManager;
        private IBackbeatContentSource? source;
        private Dictionary<string, string> bundleBySha256 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, string> bundleByMd5 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public BmsBackbeatHashIndex()
        {
        }

        public BmsBackbeatHashIndex(BMSBeatmapManager beatmapManager, IBackbeatContentSource? source)
        {
            this.beatmapManager = beatmapManager;
            this.source = source;
        }

        public void SetSource(IBackbeatContentSource? contentSource)
        {
            lock (sync)
                source = contentSource;

            Refresh();
        }

        public void Refresh()
        {
            IBackbeatContentSource? contentSource;
            lock (sync)
                contentSource = source;

            var localSha256 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var localMd5 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int offset = 0; beatmapManager != null && offset < beatmapManager.ChartCount; offset += 500)
            {
                foreach (BMSChartCache chart in beatmapManager!.GetChartPage(offset, 500))
                {
                    if (BmsContentHash.LooksLikeSha256(chart.ContentSha256))
                        localSha256.Add(chart.ContentSha256);
                    if (BmsContentHash.LooksLikeMd5(chart.ContentMd5))
                        localMd5.Add(chart.ContentMd5);
                }
            }

            var bySha256 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var byMd5 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (contentSource != null)
            {
                IReadOnlyList<BackbeatBundleEntry> bundles;
                try
                {
                    bundles = contentSource.EnumerateBmsBundles();
                }
                catch
                {
                    bundles = Array.Empty<BackbeatBundleEntry>();
                }

                foreach (BackbeatBundleEntry bundle in bundles.OrderBy(entry => entry.BundleId, StringComparer.Ordinal))
                {
                    if (string.IsNullOrWhiteSpace(bundle.BundleId))
                        continue;

                    BackbeatBmsChart? chart;
                    try
                    {
                        chart = contentSource.TryOpenChart(bundle.BundleId);
                    }
                    catch
                    {
                        continue;
                    }

                    if (chart == null || chart.ChartData.IsEmpty)
                        continue;

                    BmsContentHashes hashes = BmsContentHash.ComputeBytes(chart.ChartData.Span);
                    if (BmsContentHash.LooksLikeSha256(hashes.Sha256) && !localSha256.Contains(hashes.Sha256))
                        bySha256.TryAdd(hashes.Sha256, bundle.BundleId);
                    if (BmsContentHash.LooksLikeMd5(hashes.Md5) && !localMd5.Contains(hashes.Md5))
                        byMd5.TryAdd(hashes.Md5, bundle.BundleId);
                }
            }

            lock (sync)
            {
                bundleBySha256 = bySha256;
                bundleByMd5 = byMd5;
            }
        }

        public bool TryGetBundleId(string hash, out string bundleId)
        {
            lock (sync)
            {
                if (BmsContentHash.LooksLikeSha256(hash))
                    return bundleBySha256.TryGetValue(hash, out bundleId!);
                if (BmsContentHash.LooksLikeMd5(hash))
                    return bundleByMd5.TryGetValue(hash, out bundleId!);
            }

            bundleId = string.Empty;
            return false;
        }
    }
}
