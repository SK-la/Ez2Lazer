// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.IO.Stores;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public interface IBmsChartResourceProvider
    {
        Stream OpenChartStream();
        Stream? OpenStream(string path);
        IReadOnlyList<string> GetAvailableResources();
    }

    public sealed class BackbeatBmsChart : IBmsChartResourceProvider
    {
        private readonly byte[] chartData;
        private readonly Func<string, Stream?> openAsset;
        private readonly IEnumerable<string>? availableResources;
        private IReadOnlyList<string>? materializedResources;

        public BackbeatBmsChart(string bundleId, string description, string extension, byte[] chartData, Func<string, Stream?> openAsset, IEnumerable<string>? availableResources = null)
        {
            BundleId = bundleId;
            Description = description;
            Extension = extension;
            this.chartData = chartData;
            this.openAsset = openAsset;
            this.availableResources = availableResources;
        }

        public string BundleId { get; }
        public string Description { get; }
        public string Extension { get; }

        /// <summary>
        /// SHA-256 of the raw chart bytes, verified against the store metadata when opened from the Backbeat store.
        /// This is the primary content identity used by chart caching. Empty when constructed without content hashes.
        /// </summary>
        public string Sha256 { get; init; } = string.Empty;

        /// <summary>
        /// MD5 of the raw chart bytes (difficulty-table identity). It is an alias of the same cached content as
        /// <see cref="Sha256"/> and is only a fallback lookup key when SHA-256 is unavailable.
        /// </summary>
        public string Md5 { get; init; } = string.Empty;

        /// <summary>
        /// Raw chart bytes as stored in the bundle (already decompressed by the Backbeat SDK).
        /// Exposed so library-wide metadata scans can inspect the chart without a second copy.
        /// </summary>
        public ReadOnlyMemory<byte> ChartData => chartData;

        public Stream OpenChartStream() => new MemoryStream(chartData, writable: false);
        public Stream? OpenStream(string path) => openAsset(path);
        public IReadOnlyList<string> GetAvailableResources()
            => materializedResources ??= availableResources as IReadOnlyList<string> ?? availableResources?.ToArray() ?? Array.Empty<string>();
    }

    /// <summary>
    /// Reads assets only from the chart's local folder. It never consults Backbeat or any other bundle.
    /// </summary>
    public sealed class BmsFolderChartResourceProvider : IBmsChartResourceProvider
    {
        private readonly string chartPath;
        private readonly string contentRoot;
        private readonly Lazy<IReadOnlyList<string>> availableResources;

        public BmsFolderChartResourceProvider(string chartPath)
        {
            this.chartPath = Path.GetFullPath(chartPath);
            contentRoot = Path.GetDirectoryName(this.chartPath) ?? throw new ArgumentException("Chart path must have a parent directory.", nameof(chartPath));
            availableResources = new Lazy<IReadOnlyList<string>>(scanAvailableResources, LazyThreadSafetyMode.ExecutionAndPublication);
        }

        public Stream OpenChartStream() => File.OpenRead(chartPath);

        public Stream? OpenStream(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            string normalized = path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
            string candidate;

            try
            {
                candidate = Path.GetFullPath(Path.Combine(contentRoot, normalized));
                string relative = Path.GetRelativePath(contentRoot, candidate);

                if (Path.IsPathRooted(relative)
                    || relative.Equals("..", StringComparison.Ordinal)
                    || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                    return null;
            }
            catch
            {
                return null;
            }

            return File.Exists(candidate) ? File.OpenRead(candidate) : null;
        }

        public IReadOnlyList<string> GetAvailableResources() => availableResources.Value;

        private IReadOnlyList<string> scanAvailableResources()
        {
            if (!Directory.Exists(contentRoot))
                return Array.Empty<string>();

            return Directory.EnumerateFiles(contentRoot, "*", SearchOption.AllDirectories)
                            .Select(path => Path.GetRelativePath(contentRoot, path).Replace('\\', '/'))
                            .ToArray();
        }
    }

    internal sealed class BmsProviderResourceStore : IResourceStore<byte[]>
    {
        private readonly IBmsChartResourceProvider provider;
        private readonly Lazy<NormalizedResourceIndex> normalizedResourceIndex;

        public BmsProviderResourceStore(IBmsChartResourceProvider provider)
        {
            this.provider = provider;
            normalizedResourceIndex = new Lazy<NormalizedResourceIndex>(buildNormalizedResourceIndex, LazyThreadSafetyMode.ExecutionAndPublication);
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
            Stream? stream = openEquivalentPath(name);
            if (stream != null || !BmsAudioResourceResolver.IsAudioFilename(name))
                return stream;

            return BmsAudioResourceResolver.OpenWithExtensionFallback(openEquivalentPath, name);
        }

        public IEnumerable<string> GetAvailableResources() => provider.GetAvailableResources();

        private Stream? openEquivalentPath(string name)
        {
            Stream? exact = provider.OpenStream(name);
            if (exact != null || string.IsNullOrWhiteSpace(name))
                return exact;

            string normalized = name.Replace('\\', '/').TrimStart('/');
            NormalizedResourceIndex resourceIndex = normalizedResourceIndex.Value;

            if (resourceIndex.ByPath.TryGetValue(normalized, out string[]? pathMatches))
            {
                if (pathMatches.Length == 1)
                    return provider.OpenStream(pathMatches[0]);
                if (pathMatches.Length > 1)
                    return null;
            }

            string basename = Path.GetFileName(normalized);
            return resourceIndex.ByBasename.TryGetValue(basename, out string[]? basenameMatches) && basenameMatches.Length == 1
                ? provider.OpenStream(basenameMatches[0])
                : null;
        }

        private NormalizedResourceIndex buildNormalizedResourceIndex()
        {
            string[] paths = provider.GetAvailableResources()
                                     .Select(path => path.Replace('\\', '/').TrimStart('/'))
                                     .ToArray();

            IReadOnlyDictionary<string, string[]> byPath = paths.GroupBy(path => path, StringComparer.OrdinalIgnoreCase)
                                                                .ToDictionary(group => group.Key, group => group.Distinct(StringComparer.Ordinal).ToArray(), StringComparer.OrdinalIgnoreCase);

            IReadOnlyDictionary<string, string[]> byBasename = paths.GroupBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
                                                                    .ToDictionary(group => group.Key, group => group.Distinct(StringComparer.Ordinal).ToArray(), StringComparer.OrdinalIgnoreCase);

            return new NormalizedResourceIndex(byPath, byBasename);
        }

        private sealed class NormalizedResourceIndex
        {
            public readonly IReadOnlyDictionary<string, string[]> ByPath;
            public readonly IReadOnlyDictionary<string, string[]> ByBasename;

            public NormalizedResourceIndex(IReadOnlyDictionary<string, string[]> byPath, IReadOnlyDictionary<string, string[]> byBasename)
            {
                ByPath = byPath;
                ByBasename = byBasename;
            }
        }

        public void Dispose()
        {
        }
    }

    internal static class BmsAudioResourceResolver
    {
        public static bool IsAudioFilename(string? name)
            => BmsFileExtensions.IsAudioPath(name);

        public static Stream? OpenWithExtensionFallback(Func<string, Stream?> open, string name)
        {
            string normalized = name.Replace('\\', '/');
            string extension = Path.GetExtension(normalized);
            string stem = normalized[..^extension.Length];

            foreach (string candidateExtension in BmsFileExtensions.RESOURCE_AUDIO_EXTENSIONS)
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
