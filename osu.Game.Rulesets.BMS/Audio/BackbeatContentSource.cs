// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Logging;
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
    /// Optional capability: reads lightweight chart metadata for a batch of bundles without constructing beatmaps.
    /// </summary>
    public interface IBackbeatChartMetadataSource
    {
        IReadOnlyDictionary<string, BmsChartMetadata> ReadChartMetadata(IReadOnlyCollection<string> bundleIds);
    }

    /// <summary>
    /// Process-wide, lazily opened Backbeat store. Only called when the Backbeat library feature is enabled.
    /// </summary>
    public sealed class BackbeatContentService : IBackbeatContentSource, IBackbeatChartMetadataSource
    {
        public static readonly BackbeatContentService INSTANCE = new BackbeatContentService();

        private static string? manualStoreDirectory;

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
            return INSTANCE.setReaderFactory(factory);
        }

        /// <summary>
        /// Installs a reader factory that receives the configured manual store directory.
        /// </summary>
        public static bool TrySetReaderFactory(Func<string?, IBackbeatStoreReader> factory)
        {
            ArgumentNullException.ThrowIfNull(factory);
            return INSTANCE.setReaderFactory(factory);
        }

        public static void SetManualStoreDirectory(string? directory)
        {
            string? normalized = string.IsNullOrWhiteSpace(directory) ? null : Path.GetFullPath(directory.Trim());

            lock (INSTANCE.gate)
            {
                if (string.Equals(manualStoreDirectory, normalized, StringComparison.OrdinalIgnoreCase))
                    return;

                manualStoreDirectory = normalized;
                INSTANCE.reader?.Dispose();
                INSTANCE.reader = null;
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

            value = store;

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

        public IReadOnlyDictionary<string, BmsChartMetadata> ReadChartMetadata(IReadOnlyCollection<string> bundleIds)
        {
            var result = new Dictionary<string, BmsChartMetadata>(StringComparer.Ordinal);

            if (bundleIds.Count == 0)
                return result;

            if (!TryGetReader(out IBackbeatStoreReader? store, out _) || store == null)
                return result;

            if (store is BackbeatSqliteStoreReader sqlite)
            {
                try
                {
                    return sqlite.ReadChartMetadata(bundleIds);
                }
                catch (Exception ex)
                {
                    Logger.Log($"[Backbeat] Failed to read chart metadata: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                    return result;
                }
            }

            foreach (string bundleId in bundleIds)
            {
                try
                {
                    BackbeatBmsChart? chart = store.TryOpenChart(bundleId);

                    if (chart == null)
                        continue;

                    BmsChartMetadata? metadata = BmsChartMetadataParser.TryParse(chart.ChartData.Span, chart.AssetPaths);

                    if (metadata != null)
                        result[bundleId] = metadata;
                }
                catch
                {
                    // Skip unreadable charts; metadata is decoration only.
                }
            }

            return result;
        }
    }
}
