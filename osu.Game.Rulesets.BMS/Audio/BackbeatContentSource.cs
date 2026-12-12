// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Game.Beatmaps.ExternalLibraries;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Audio
{
    /// <summary>
    /// Reads Backbeat chart content from the configured shared store using the managed read-only reader.
    /// </summary>
    public interface IBackbeatContentSource
    {
        IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles();

        BackbeatBmsChart? TryOpenChart(string bundleId);
    }

    /// <summary>
    /// Process-wide, lazily opened Backbeat store. Only called when the Backbeat library feature is enabled.
    /// </summary>
    public sealed class BackbeatContentService : IBackbeatContentSource
    {
        public static readonly BackbeatContentService Instance = new BackbeatContentService();

        private static string? manualStoreDirectory;

        static BackbeatContentService()
        {
            BackbeatExternalResourceSource.EnsureRegistered();
        }

        private readonly object gate = new object();
        private IBackbeatStoreReader? reader;

        private BackbeatContentService()
        {
        }

        /// <summary>
        /// Installs a process-wide reader factory. This is intended for app startup and tests; it cannot
        /// replace a reader after the service has already been opened.
        /// </summary>
        public static bool TrySetReaderFactory(Func<IBackbeatStoreReader> factory)
        {
            ArgumentNullException.ThrowIfNull(factory);
            return Instance.setReaderFactory(factory);
        }

        /// <summary>
        /// Installs a reader factory that receives the configured manual store directory.
        /// </summary>
        public static bool TrySetReaderFactory(Func<string?, IBackbeatStoreReader> factory)
        {
            ArgumentNullException.ThrowIfNull(factory);
            return Instance.setReaderFactory(factory);
        }

        public static void SetManualStoreDirectory(string? directory)
        {
            string? normalized = string.IsNullOrWhiteSpace(directory) ? null : Path.GetFullPath(directory.Trim());

            lock (Instance.gate)
            {
                if (string.Equals(manualStoreDirectory, normalized, StringComparison.OrdinalIgnoreCase))
                    return;

                manualStoreDirectory = normalized;
                Instance.reader?.Dispose();
                Instance.reader = null;
            }
        }

        public static bool TryGetStoreLocation(out BackbeatStoreLocation? location, out string? error)
        {
            try
            {
                location = BackbeatStorePathResolver.Resolve(manualStoreDirectory);
                error = location == null ? "Backbeat store was not found." : null;
                return location != null;
            }
            catch (Exception ex)
            {
                location = null;
                error = ex.Message;
                return false;
            }
        }

        private bool setReaderFactory(Func<IBackbeatStoreReader> factory)
        {
            lock (gate)
            {
                if (reader != null)
                    return false;

                readerFactory = factory;
                readerFactoryWithPath = null;
                return true;
            }
        }

        private bool setReaderFactory(Func<string?, IBackbeatStoreReader> factory)
        {
            lock (gate)
            {
                if (reader != null)
                    return false;

                readerFactoryWithPath = factory;
                return true;
            }
        }

        private Func<IBackbeatStoreReader> readerFactory = openConfiguredStore;
        private Func<string?, IBackbeatStoreReader>? readerFactoryWithPath;

        private static IBackbeatStoreReader openConfiguredStore()
        {
            BackbeatStoreLocation? location = BackbeatStorePathResolver.Resolve(manualStoreDirectory);
            if (location == null)
                throw new FileNotFoundException("Backbeat store was not found.");

            return new BackbeatSqliteStoreReader(location.DatabasePath);
        }

        public bool TryGetReader(out IBackbeatStoreReader? value, out string? error)
        {
            lock (gate)
            {
                if (reader != null)
                {
                    value = reader;
                    error = null;
                    return true;
                }

                try
                {
                    reader = readerFactoryWithPath != null
                        ? readerFactoryWithPath(manualStoreDirectory)
                        : readerFactory();
                    value = reader;
                    error = null;
                    return true;
                }
                catch (Exception ex)
                {
                    value = null;
                    error = ex.Message;
                    return false;
                }
            }
        }

        public bool TryGetCollectionReader(out IBackbeatCollectionReader? value, out string? error)
        {
            value = null;

            if (!TryGetReader(out IBackbeatStoreReader? store, out error) || store == null)
                return false;

            value = store as IBackbeatCollectionReader;
            if (value != null)
                return true;

            error = "The active Backbeat reader does not expose collection metadata.";
            return false;
        }

        public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles()
        {
            if (!TryGetReader(out IBackbeatStoreReader? store, out string? error) || store == null)
                throw new InvalidOperationException(error ?? "Backbeat store is unavailable.");

            return store.EnumerateBmsBundles();
        }

        public BackbeatBmsChart? TryOpenChart(string bundleId)
        {
            try
            {
                if (!TryGetReader(out IBackbeatStoreReader? store, out _) || store == null)
                    return null;

                return store.TryOpenChart(bundleId);
            }
            catch (Exception ex)
            {
                Logger.Log($"[Backbeat] Failed to open bundle {bundleId}: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
                return null;
            }
        }

        public bool TryCreateResourceStore(string bundleId, out IResourceStore<byte[]>? store)
        {
            store = null;
            BackbeatBmsChart? chart = TryOpenChart(bundleId);

            if (chart == null)
                return false;

            store = new BackbeatBmsResourceStore(chart, BackbeatVirtualLibrary.GetChartFilename(bundleId, chart.Extension));
            return true;
        }
    }

    /// <summary>
    /// Resource store backed by one Backbeat bundle: the chart filename resolves to decompressed chart
    /// bytes, every other path resolves through the bundle's asset map.
    /// </summary>
    public sealed class BackbeatBmsResourceStore : IAuthoritativeExternalBeatmapResourceStore
    {
        private readonly BackbeatBmsChart chart;
        private readonly string chartFilename;

        public BackbeatBmsResourceStore(BackbeatBmsChart chart, string chartFilename)
        {
            this.chart = chart;
            this.chartFilename = chartFilename;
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
            if (string.IsNullOrWhiteSpace(name))
                return null;

            string normalized = name.Replace('\\', '/').TrimStart('/');

            if (string.Equals(normalized, chartFilename, StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith("/" + chartFilename, StringComparison.OrdinalIgnoreCase))
                return chart.OpenChartStream();

            Stream? asset = chart.OpenStream(normalized);

            if (asset == null && BmsAudioResourceResolver.IsAudioFilename(normalized))
                asset = BmsAudioResourceResolver.OpenWithExtensionFallback(chart.OpenStream, normalized);

            if (asset == null)
            {
                string fileName = Path.GetFileName(normalized);

                if (!string.Equals(fileName, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    asset = chart.OpenStream(fileName);

                    if (asset == null && BmsAudioResourceResolver.IsAudioFilename(fileName))
                        asset = BmsAudioResourceResolver.OpenWithExtensionFallback(chart.OpenStream, fileName);
                }
            }

            return asset;
        }

        public IEnumerable<string> GetAvailableResources() => Array.Empty<string>();

        public void Dispose()
        {
        }
    }

    internal sealed class UnavailableBackbeatResourceStore : IAuthoritativeExternalBeatmapResourceStore
    {
        public static readonly UnavailableBackbeatResourceStore Instance = new UnavailableBackbeatResourceStore();

        private UnavailableBackbeatResourceStore()
        {
        }

        public byte[] Get(string name) => null!;

        public Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<byte[]>(null!);
        }

        public Stream? GetStream(string name) => null;

        public IEnumerable<string> GetAvailableResources() => Array.Empty<string>();

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// Bridges configured Backbeat virtual content roots into osu! resource stores.
    /// </summary>
    public sealed class BackbeatExternalResourceSource : IExternalBeatmapResourceSource
    {
        public static readonly BackbeatExternalResourceSource Instance = new BackbeatExternalResourceSource();

        private static bool registered;

        public static void EnsureRegistered()
        {
            if (registered)
                return;

            ExternalBeatmapResourceSourceRegistry.Register(Instance);
            registered = true;
        }

        private BackbeatExternalResourceSource()
        {
        }

        public bool TryCreateStore(string contentRoot, out IResourceStore<byte[]> store)
        {
            store = null!;

            if (!BackbeatVirtualLibrary.TryGetBundleId(contentRoot, out string bundleId))
                return false;

            if (!BackbeatContentService.Instance.TryCreateResourceStore(bundleId, out IResourceStore<byte[]>? created) || created == null)
                store = UnavailableBackbeatResourceStore.Instance;
            else
                store = created;

            return true;
        }
    }
}
