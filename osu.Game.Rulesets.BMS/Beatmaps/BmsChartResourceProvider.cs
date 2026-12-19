// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.IO.Stores;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public interface IBmsChartResourceProvider
    {
        Stream OpenChartStream();
        Stream? OpenStream(string path);
    }

    /// <summary>
    /// Optional capability for providers backed by a virtual asset map: exposes the available asset paths
    /// so background resolution and text-encoding evidence can mirror a local chart folder.
    /// </summary>
    public interface IBmsChartAssetIndex
    {
        IReadOnlyCollection<string> AssetPaths { get; }
    }

    public sealed class BackbeatBmsChart : IBmsChartResourceProvider, IBmsChartAssetIndex
    {
        private readonly byte[] chartData;
        private readonly Func<string, Stream?> openAsset;

        public BackbeatBmsChart(string bundleId, string description, string extension, byte[] chartData, Func<string, Stream?> openAsset,
                                IReadOnlyCollection<string>? assetPaths = null)
        {
            BundleId = bundleId;
            Description = description;
            Extension = extension;
            this.chartData = chartData;
            this.openAsset = openAsset;
            AssetPaths = assetPaths ?? Array.Empty<string>();
        }

        public string BundleId { get; }
        public string Description { get; }
        public string Extension { get; }
        public IReadOnlyCollection<string> AssetPaths { get; }

        /// <summary>
        /// Raw chart bytes as stored in the bundle (already decompressed by the Backbeat SDK).
        /// Exposed so library-wide metadata scans can inspect the chart without a second copy.
        /// </summary>
        public ReadOnlyMemory<byte> ChartData => chartData;

        public Stream OpenChartStream() => new MemoryStream(chartData, writable: false);
        public Stream? OpenStream(string path) => openAsset(path);
    }

    internal sealed class BmsProviderResourceStore : IResourceStore<byte[]>
    {
        private readonly IBmsChartResourceProvider provider;

        public BmsProviderResourceStore(IBmsChartResourceProvider provider)
        {
            this.provider = provider;
        }

        public byte[] Get(string name)
        {
            using Stream? stream = GetStream(name);
            if (stream == null)
                return null!;

            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }

        public Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Get(name));
        }

        public Stream? GetStream(string name)
        {
            Stream? stream = provider.OpenStream(name);
            if (stream != null || !BmsAudioResourceResolver.IsAudioFilename(name))
                return stream;

            return BmsAudioResourceResolver.OpenWithExtensionFallback(provider.OpenStream, name);
        }

        public IEnumerable<string> GetAvailableResources() => Array.Empty<string>();

        public void Dispose()
        {
        }
    }

    internal static class BmsAudioResourceResolver
    {
        private static readonly string[] audio_extensions = { ".wav", ".flac", ".ogg", ".mp3" };

        public static bool IsAudioFilename(string? name)
            => !string.IsNullOrWhiteSpace(name) && audio_extensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);

        public static Stream? OpenWithExtensionFallback(Func<string, Stream?> open, string name)
        {
            string normalized = name.Replace('\\', '/');
            string extension = Path.GetExtension(normalized);
            string stem = normalized[..^extension.Length];

            foreach (string candidateExtension in audio_extensions)
            {
                if (candidateExtension.Equals(extension, StringComparison.OrdinalIgnoreCase))
                    continue;

                Stream? stream = open(stem + candidateExtension);
                if (stream != null)
                    return stream;
            }

            return null;
        }
    }

    public sealed class BmsProviderAudioResourceStore : IResourceStore<byte[]>
    {
        private readonly BmsProviderResourceStore inner;

        public BmsProviderAudioResourceStore(IBmsChartResourceProvider provider)
        {
            inner = new BmsProviderResourceStore(provider);
        }

        public byte[] Get(string name) => inner.Get(name);

        public Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default) => inner.GetAsync(name, cancellationToken);

        public Stream? GetStream(string name) => inner.GetStream(name);

        public IEnumerable<string> GetAvailableResources() => inner.GetAvailableResources();

        public void Dispose() => inner.Dispose();
    }
}
