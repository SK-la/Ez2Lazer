// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Texture cache for dedicated song-list artwork, owned by the song-select shell.
    /// <see cref="LargeTextureStore"/> hands out reference-counted wrappers and releases the GPU texture
    /// when the last sprite using it is disposed, so scrolling a large library does not keep every
    /// banner that has been shown. Both local folders and Backbeat bundles resolve their artwork through
    /// the same <see cref="BmsArtworkResolver"/> and read image bytes from an <see cref="IBmsChartResourceProvider"/>.
    /// </summary>
    internal sealed class BmsSongListArtworkTextures : IDisposable
    {
        private readonly LargeTextureStore store;
        private readonly IBackbeatContentSource contentSource;
        private readonly Lock providerLock = new Lock();
        private readonly Lock storeLock = new Lock();
        private readonly Dictionary<string, IBmsChartResourceProvider> providers = new Dictionary<string, IBmsChartResourceProvider>(StringComparer.Ordinal);
        private readonly Dictionary<string, (string SourceKey, string RelativePath)?> resolvedArtwork = new Dictionary<string, (string, string)?>(StringComparer.Ordinal);
        private bool disposed;

        public BmsSongListArtworkTextures(IRenderer renderer)
            : this(renderer, BackbeatContentService.INSTANCE)
        {
        }

        public BmsSongListArtworkTextures(IRenderer renderer, IBackbeatContentSource contentSource)
        {
            this.contentSource = contentSource;
            store = new LargeTextureStore(renderer, new TextureLoaderStore(new ProviderImageStore(this)));
        }

        /// <summary>
        /// Loads artwork for a local chart path or a Backbeat bundle. Resolution and stream opening happen on
        /// the caller thread (the song list's background loader component), never on the UI update thread.
        /// </summary>
        public Texture? GetArtwork(string? chartPath, string? folderPath, string? backbeatBundleId)
        {
            lock (storeLock)
            {
                if (disposed)
                    return null;
            }

            string cacheKey = backbeatBundleId != null
                ? "bb:" + backbeatBundleId
                : "local:" + (folderPath ?? string.Empty) + "|" + (chartPath ?? string.Empty);

            try
            {
                (string SourceKey, string RelativePath)? target = resolveCached(cacheKey, chartPath, folderPath, backbeatBundleId);

                if (target == null)
                    return null;

                string storeKey = target.Value.SourceKey + "\n" + target.Value.RelativePath;

                lock (storeLock)
                    return disposed ? null : store.Get(storeKey);
            }
            catch
            {
                return null;
            }
        }

        private (string SourceKey, string RelativePath)? resolveCached(string cacheKey, string? chartPath, string? folderPath, string? backbeatBundleId)
        {
            lock (providerLock)
            {
                if (resolvedArtwork.TryGetValue(cacheKey, out (string SourceKey, string RelativePath)? cached))
                    return cached;

                (string SourceKey, string RelativePath)? resolved = resolveUncached(chartPath, folderPath, backbeatBundleId);

                resolvedArtwork[cacheKey] = resolved;
                return resolved;
            }
        }

        private (string SourceKey, string RelativePath)? resolveUncached(string? chartPath, string? folderPath, string? backbeatBundleId)
        {
            if (backbeatBundleId != null)
            {
                string sourceKey = "bb:" + backbeatBundleId;
                IBmsChartResourceProvider? provider = getOrCreateProvider(sourceKey, () => contentSource.TryOpenChart(backbeatBundleId));

                if (provider == null)
                    return null;

                string? relative = BmsArtworkResolver.ResolveListArtwork(provider);
                return relative == null ? null : (sourceKey, relative);
            }

            string? folder = folderPath;

            if (string.IsNullOrWhiteSpace(folder) && !string.IsNullOrWhiteSpace(chartPath))
                folder = Path.GetDirectoryName(chartPath);

            if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(chartPath) || !Directory.Exists(folder) || !File.Exists(chartPath))
                return null;

            string fullChart = Path.GetFullPath(chartPath);
            string localSourceKey = "local:" + fullChart;
            IBmsChartResourceProvider localProvider = getOrCreateProvider(localSourceKey, () => new BmsFolderChartResourceProvider(fullChart))!;
            string? localRelative = BmsArtworkResolver.ResolveListArtwork(localProvider);

            return localRelative == null ? null : (localSourceKey, localRelative);
        }

        private IBmsChartResourceProvider? getOrCreateProvider(string sourceKey, Func<IBmsChartResourceProvider?> factory)
        {
            lock (providerLock)
            {
                if (providers.TryGetValue(sourceKey, out IBmsChartResourceProvider? existing))
                    return existing;

                IBmsChartResourceProvider? created = factory();

                if (created != null)
                {
                    // Keep bounded so browsing thousands of bundles never pins unbounded provider instances.
                    if (providers.Count >= 1024)
                    {
                        var stale = new HashSet<string>(providers.Keys.Take(256), StringComparer.Ordinal);

                        foreach (string staleKey in stale)
                            providers.Remove(staleKey);

                        foreach (string key in resolvedArtwork.Where(kv => kv.Value is { } v && stale.Contains(v.SourceKey)).Select(kv => kv.Key).ToArray())
                            resolvedArtwork.Remove(key);
                    }

                    providers[sourceKey] = created;
                }

                return created;
            }
        }

        private IBmsChartResourceProvider? getRegisteredProvider(string sourceKey)
        {
            lock (providerLock)
                return providers.TryGetValue(sourceKey, out IBmsChartResourceProvider? provider) ? provider : null;
        }

        /// <summary>Opens artwork by its absolute file path (kept for compatibility).</summary>
        public Texture? Get(string path)
        {
            lock (storeLock)
            {
                if (disposed)
                    return null;
            }

            try
            {
                return string.IsNullOrWhiteSpace(path) ? null : GetArtwork(path, Path.GetDirectoryName(path), null);
            }
            catch
            {
                return null;
            }
        }

        public void Dispose()
        {
            lock (storeLock)
            {
                if (disposed)
                    return;

                disposed = true;
                store.Dispose();
            }
        }

        /// <summary>
        /// Streams bytes from the already-resolved provider instead of the disk. Every name passed to
        /// <see cref="LargeTextureStore"/> is an opaque cache key whose stream is produced by the matching provider.
        /// </summary>
        private sealed class ProviderImageStore : IResourceStore<byte[]>
        {
            private readonly BmsSongListArtworkTextures owner;

            public ProviderImageStore(BmsSongListArtworkTextures owner)
            {
                this.owner = owner;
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
                int separator = name.IndexOf('\n');
                if (separator <= 0 || separator == name.Length - 1)
                    return null;

                string sourceKey = name[..separator];
                string relativePath = name[(separator + 1)..];
                IBmsChartResourceProvider? provider = owner.getRegisteredProvider(sourceKey);

                if (provider == null)
                    return null;

                try
                {
                    Stream? stream = provider.OpenStream(relativePath);

                    if (stream == null)
                        return null;

                    // Buffer into a seekable memory stream so image decoders can read freely.
                    using (stream)
                    {
                        var buffer = new MemoryStream();
                        stream.CopyTo(buffer);
                        buffer.Position = 0;
                        return buffer;
                    }
                }
                catch
                {
                    return null;
                }
            }

            public IEnumerable<string> GetAvailableResources() => Array.Empty<string>();

            public void Dispose()
            {
            }
        }
    }
}
