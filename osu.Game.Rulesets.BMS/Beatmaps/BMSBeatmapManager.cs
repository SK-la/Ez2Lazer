// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Threading.Channels;
using osu.Framework.Bindables;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Objects.Types;
using FileInfo = System.IO.FileInfo;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public enum BmsRealmSyncChangeKind
    {
        Upsert,
        Delete,
    }

    public readonly record struct BmsRealmSyncChange(
        long Revision,
        Guid BeatmapId,
        Guid SetId,
        string ChartPath,
        BmsRealmSyncChangeKind Kind);

    public readonly record struct BmsRealmSyncChart(BMSChartCache Chart, BmsChartIdentity Identity);

    public sealed record BmsRealmSyncSet(Guid SetId, BMSSongCache Song, IReadOnlyList<BmsRealmSyncChart> Charts);

    /// <summary>
    ///     Manages BMS library scanning, SQLite indexing, and loading.
    /// </summary>
    public class BMSBeatmapManager
    {
        private static readonly Lock shared_manager_lock = new Lock();
        private static BMSBeatmapManager? sharedManager;
        private static string? sharedStorageDirectory;

        public Bindable<string> RootPath { get; } = new Bindable<string>(string.Empty);

        public IReadOnlyList<string> RootPaths => rootPaths;

        public BindableDouble ScanProgress { get; } = new BindableDouble();

        public Bindable<string> StatusMessage { get; } = new Bindable<string>(string.Empty);

        public BindableBool IsScanning { get; } = new BindableBool();

        public long LastScanRevision { get; private set; }

        public long LastSynchronizedScanRevision { get; private set; }

        public int LastSynchronizedRealmFileMappingVersion { get; private set; }

        /// <summary>
        /// Tracks whether Realm still needs a catalog pass. Revision equality alone is insufficient
        /// (both zero on a fresh index) and would skip the first sync, leaving the carousel on stale IDs.
        /// </summary>
        private bool realmSyncRequired;

        public bool NeedsRealmSynchronization => realmSyncRequired
                                                 || PendingRealmSyncSetCount > 0
                                                 || LastSynchronizedRealmFileMappingVersion != BmsRealmSyncConstants.FILE_MAPPING_SCHEMA_VERSION
                                                 || !indexRepository.RealmChartBackgroundReady;

        public bool HasIndexedCharts => ChartCount > 0;

        public int ChartCount => indexRepository.ChartCount;

        public int SongCount => indexRepository.SongCount;

        private readonly BmsLibraryIndexRepository indexRepository;
        private readonly List<string> rootPaths = new List<string>();

        private CancellationTokenSource? scanCts;

        public static BMSBeatmapManager GetShared(Storage storage)
        {
            string directory = BmsStoragePaths.EnsureInitialized(storage);

            lock (shared_manager_lock)
            {
                if (sharedManager == null || !string.Equals(sharedStorageDirectory, directory, StringComparison.Ordinal))
                {
                    sharedManager = new BMSBeatmapManager(directory);
                    sharedManager.LoadCache();
                    sharedStorageDirectory = directory;
                }

                return sharedManager;
            }
        }

        public BMSBeatmapManager(string storageDirectory)
        {
            Directory.CreateDirectory(storageDirectory);
            indexRepository = new BmsLibraryIndexRepository(Path.Combine(storageDirectory, BmsStoragePaths.INDEX_DATABASE_FILE));
        }

        public void LoadCache()
        {
            try
            {
                LastScanRevision = indexRepository.ScanRevision;
                LastSynchronizedRealmFileMappingVersion = indexRepository.RealmFileMappingVersion;
                SetRootPaths(indexRepository.GetRootPaths());
                StatusMessage.Value = BmsStrings.Scan_LoadedFromIndex(SongCount, ChartCount);
                realmSyncRequired = PendingRealmSyncSetCount > 0;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BMS] Failed to load library index");
            }
        }

        public IReadOnlyList<string> GetIndexedRootPaths() => indexRepository.GetRootPaths();

        public void SetRootPaths(IEnumerable<string> paths)
        {
            rootPaths.Clear();
            rootPaths.AddRange(normaliseRootPaths(paths));
            RootPath.Value = rootPaths.FirstOrDefault() ?? string.Empty;
        }

        public void MarkRealmSynchronized()
        {
            LastSynchronizedScanRevision = LastScanRevision;
            LastSynchronizedRealmFileMappingVersion = BmsRealmSyncConstants.FILE_MAPPING_SCHEMA_VERSION;
            indexRepository.WriteRealmFileMappingVersion(BmsRealmSyncConstants.FILE_MAPPING_SCHEMA_VERSION);
            indexRepository.WriteRealmChartBackgroundReady();
            realmSyncRequired = false;
        }

        public void RequireRealmSynchronization() => realmSyncRequired = true;

        public long RealmSyncCursor => indexRepository.SyncCursor;

        public int PendingRealmSyncSetCount => indexRepository.PendingSyncSetCount;

        public void PrepareRealmSynchronization()
        {
            if (LastSynchronizedRealmFileMappingVersion != BmsRealmSyncConstants.FILE_MAPPING_SCHEMA_VERSION
                || !indexRepository.RealmChartBackgroundReady)
                indexRepository.EnqueueAllChartsForSync();
        }

        public IReadOnlyList<BmsRealmSyncChange> GetPendingRealmSyncChanges(int maxSetCount)
        {
            return indexRepository.GetPendingSyncChangesForSets(maxSetCount)
                                  .Select(change => new BmsRealmSyncChange(
                                      change.Revision,
                                      change.BeatmapId,
                                      change.SetId,
                                      change.ChartPath,
                                      (BmsRealmSyncChangeKind)change.Kind))
                                  .ToList();
        }

        public bool TryGetRealmSyncSet(Guid setId, out BmsRealmSyncSet set)
        {
            IReadOnlyList<BmsLibraryIndexRepository.IndexedChart> indexedCharts = indexRepository.GetChartsBySetId(setId);

            if (indexedCharts.Count == 0)
            {
                set = null!;
                return false;
            }

            string folderPath = indexedCharts[0].Chart.FolderPath;

            if (!indexRepository.TryGetSong(folderPath, out BMSSongCache song))
            {
                BMSChartCache firstChart = indexedCharts[0].Chart;
                song = new BMSSongCache
                {
                    FolderPath = folderPath,
                    Title = firstChart.Title,
                    Artist = firstChart.Artist,
                    Genre = firstChart.Genre,
                    LastModified = firstChart.LastModified,
                };
            }

            set = new BmsRealmSyncSet(
                setId,
                song,
                indexedCharts.Select(indexed => new BmsRealmSyncChart(indexed.Chart, indexed.Identity)).ToList());
            return true;
        }

        public void AcknowledgeRealmSyncChanges(IReadOnlyCollection<long> revisions)
        {
            indexRepository.AcknowledgeSyncChanges(revisions);
        }

        public long FilterSyncCursor => indexRepository.FilterCursor;

        public int PendingFilterSyncChangeCount => indexRepository.PendingFilterChangeCount;

        public IReadOnlyList<BmsRealmSyncChange> GetPendingFilterSyncChanges(int limit)
        {
            return indexRepository.GetPendingFilterSyncChanges(limit)
                                  .Select(change => new BmsRealmSyncChange(
                                      change.Revision,
                                      change.BeatmapId,
                                      change.SetId,
                                      change.ChartPath,
                                      (BmsRealmSyncChangeKind)change.Kind))
                                  .ToList();
        }

        public void AcknowledgeFilterSyncChanges(IReadOnlyCollection<long> revisions)
            => indexRepository.AcknowledgeFilterSyncChanges(revisions);

        public void MarkFilterSynchronizedToCurrent()
            => indexRepository.MarkFilterSynchronizedToCurrent();

        public BeatmapSetInfo BuildRealmSyncTarget(BmsRealmSyncSet syncSet, RulesetInfo bmsRulesetInfo)
        {
            BMSSongCache song = syncSet.Song;
            var beatmapSet = new BeatmapSetInfo
            {
                ID = syncSet.SetId,
                DateAdded = song.LastModified,
                Hash = song.FolderPath,
            };

            foreach (BmsRealmSyncChart indexed in syncSet.Charts)
            {
                BMSChartCache chart = indexed.Chart;
                var metadata = new BeatmapMetadata
                {
                    Title = string.IsNullOrWhiteSpace(chart.Title) ? song.Title : chart.Title,
                    TitleUnicode = string.IsNullOrWhiteSpace(chart.Title) ? song.Title : chart.Title,
                    Artist = string.IsNullOrWhiteSpace(chart.Artist) ? song.Artist : chart.Artist,
                    ArtistUnicode = string.IsNullOrWhiteSpace(chart.Artist) ? song.Artist : chart.Artist,
                    Source = "BMS",
                    Tags = buildTags(chart),
                    AudioFile = string.Empty,
                    BackgroundFile = BMSWorkingBeatmap.ResolveChartBackgroundFile(chart.FullPath) ?? string.Empty,
                    PreviewTime = chart.PreviewTime,
                };

                var beatmapInfo = new BeatmapInfo(bmsRulesetInfo, new BeatmapDifficulty(), metadata)
                {
                    ID = indexed.Identity.BeatmapId,
                    DifficultyName = formatDifficultyName(chart),
                    BPM = chart.Bpm,
                    Length = chart.Duration,
                    Hash = BmsContentHash.ComputeFile(chart.FullPath).PreferredScoreHash,
                    MD5Hash = indexed.Identity.PathKey,
                    TotalObjectCount = chart.TotalNotes,
                    EndTimeObjectCount = chart.EndTimeObjectCount,
                    BeatmapSet = beatmapSet,
                    Difficulty =
                    {
                        CircleSize = chart.KeyCount,
                        OverallDifficulty = mapRankToOD(chart.Rank),
                        DrainRate = 7
                    }
                };

                beatmapSet.Beatmaps.Add(beatmapInfo);
            }

            return beatmapSet;
        }

        public void CancelScan()
        {
            lock (this)
            {
                scanCts?.Cancel();
            }
        }

        public Task ScanLibraryAsync(string rootPath, CancellationToken cancellationToken = default) => ScanLibraryAsync(new[] { rootPath }, cancellationToken);

        public async Task ScanLibraryAsync(IEnumerable<string> scanPaths, CancellationToken cancellationToken = default)
        {
            CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            CancellationTokenSource? previous;

            lock (this)
            {
                previous = scanCts;
                scanCts = linked;
            }

            if (previous != null)
            {
                await previous.CancelAsync().ConfigureAwait(false);

                try
                {
                    // Allow the previous scan pipeline to unwind before replacing shared progress state.
                    await Task.Delay(50, CancellationToken.None).ConfigureAwait(false);
                }
                catch
                {
                    // ignored
                }

                previous.Dispose();
            }

            var token = linked.Token;

            IsScanning.Value = true;
            ScanProgress.Value = 0;
            StatusMessage.Value = BmsStrings.SCAN_SCANNING_FOLDERS.ToString();

            try
            {
                List<string> configuredPaths = normaliseRootPaths(scanPaths);

                if (configuredPaths.Count == 0)
                {
                    // Empty path list is an explicit clear: drop the SQLite index and queue Realm deletes.
                    StatusMessage.Value = BmsStrings.SCAN_CLEARING_LIBRARY.ToString();
                    ScanProgress.Value = 0.25;

                    long clearGeneration = indexRepository.BeginScanGeneration();
                    LastScanRevision = indexRepository.CompleteScanGeneration(clearGeneration, configuredPaths);
                    SetRootPaths(configuredPaths);
                    realmSyncRequired = true;

                    StatusMessage.Value = BmsStrings.Scan_Complete(SongCount, ChartCount);
                    return;
                }

                if (configuredPaths.Any(path => !Directory.Exists(path)))
                {
                    StatusMessage.Value = BmsStrings.SCAN_NO_VALID_PATHS.ToString();
                    return;
                }

                long generation = indexRepository.BeginScanGeneration();
                var pipelineCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                CancellationToken pipelineToken = pipelineCts.Token;
                var files = Channel.CreateBounded<string>(new BoundedChannelOptions(512)
                {
                    FullMode = BoundedChannelFullMode.Wait,
                    SingleReader = false,
                    SingleWriter = true,
                });
                var writes = Channel.CreateBounded<BmsLibraryIndexRepository.ScanWriteItem>(new BoundedChannelOptions(256)
                {
                    FullMode = BoundedChannelFullMode.Wait,
                    SingleReader = true,
                    SingleWriter = false,
                });
                int discoveredFiles = 0;
                int processedFiles = 0;
                object progressLock = new object();

                Task producer = Task.Run(async () =>
                {
                    try
                    {
                        foreach (string rootPath in configuredPaths)
                        {
                            pipelineToken.ThrowIfCancellationRequested();

                            try
                            {
                                foreach (string file in Directory.EnumerateFiles(rootPath, "*.*", SearchOption.AllDirectories))
                                {
                                    pipelineToken.ThrowIfCancellationRequested();

                                    if (!BmsFileExtensions.IsChartPath(file))
                                        continue;

                                    int found = Interlocked.Increment(ref discoveredFiles);

                                    // Discovery can run for a long time before the first write batch;
                                    // surface a count so notifications are not stuck on a spinner with no text change.
                                    if (found == 1 || found % 256 == 0)
                                    {
                                        lock (progressLock)
                                        {
                                            if (Volatile.Read(ref processedFiles) == 0)
                                                StatusMessage.Value = BmsStrings.Scan_FoundFiles(found);
                                        }
                                    }

                                    await files.Writer.WriteAsync(file, pipelineToken).ConfigureAwait(false);
                                }
                            }
                            catch (OperationCanceledException)
                            {
                                throw;
                            }
                            catch (Exception ex)
                            {
                                Logger.Log($"[BMS] Failed to enumerate '{rootPath}': {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                                throw;
                            }
                        }

                        files.Writer.TryComplete();
                    }
                    catch (Exception ex)
                    {
                        files.Writer.TryComplete(ex);
                        throw;
                    }
                }, pipelineToken);

                int workerCount = Math.Clamp(Environment.ProcessorCount, 2, 8);
                Task[] parsers = Enumerable.Range(0, workerCount).Select(_ => Task.Run(async () =>
                {
                    await foreach (string filePath in files.Reader.ReadAllAsync(pipelineToken).ConfigureAwait(false))
                    {
                        BmsLibraryIndexRepository.ScanWriteItem? item = createScanWriteItem(filePath, pipelineToken);

                        if (item != null)
                            await writes.Writer.WriteAsync(item, pipelineToken).ConfigureAwait(false);
                    }
                }, pipelineToken)).ToArray();

                Task completeWrites = Task.Run(async () =>
                {
                    try
                    {
                        await Task.WhenAll(parsers).ConfigureAwait(false);
                        writes.Writer.TryComplete();
                    }
                    catch (Exception ex)
                    {
                        writes.Writer.TryComplete(ex);
                        throw;
                    }
                }, pipelineToken);

                Task writer = Task.Run(async () =>
                {
                    using BmsLibraryIndexRepository.ScanWriter scanWriter = indexRepository.OpenScanWriter(generation);
                    var batch = new List<BmsLibraryIndexRepository.ScanWriteItem>(128);

                    await foreach (BmsLibraryIndexRepository.ScanWriteItem item in writes.Reader.ReadAllAsync(pipelineToken).ConfigureAwait(false))
                    {
                        batch.Add(item);

                        if (batch.Count < 128)
                            continue;

                        scanWriter.WriteBatch(batch);
                        batch.Clear();

                        int done = Interlocked.Add(ref processedFiles, 128);

                        lock (progressLock)
                        {
                            int total = Math.Max(done, Volatile.Read(ref discoveredFiles));
                            ScanProgress.Value = total == 0 ? 0 : (double)done / total;
                            StatusMessage.Value = BmsStrings.Scan_ParsingFolders(done, total);
                        }
                    }

                    if (batch.Count > 0)
                    {
                        int count = batch.Count;
                        scanWriter.WriteBatch(batch);
                        int done = Interlocked.Add(ref processedFiles, count);

                        lock (progressLock)
                        {
                            int total = Math.Max(done, Volatile.Read(ref discoveredFiles));
                            ScanProgress.Value = total == 0 ? 0 : (double)done / total;
                            StatusMessage.Value = BmsStrings.Scan_ParsingFolders(done, total);
                        }
                    }
                }, pipelineToken);

                try
                {
                    await Task.WhenAll(producer, completeWrites, writer).ConfigureAwait(false);
                    pipelineToken.ThrowIfCancellationRequested();

                    LastScanRevision = indexRepository.CompleteScanGeneration(generation, configuredPaths);
                    SetRootPaths(configuredPaths);
                    realmSyncRequired = true;

                    StatusMessage.Value = BmsStrings.Scan_Complete(SongCount, ChartCount);
                }
                catch
                {
                    await pipelineCts.CancelAsync().ConfigureAwait(false);
                    throw;
                }
                finally
                {
                    pipelineCts.Dispose();
                }
            }
            catch (OperationCanceledException)
            {
                StatusMessage.Value = BmsStrings.SCAN_CANCELLED.ToString();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "BMS library scan failed");
                StatusMessage.Value = BmsStrings.Scan_Error(ex.Message);
            }
            finally
            {
                IsScanning.Value = false;
                ScanProgress.Value = 1;

                lock (this)
                {
                    if (ReferenceEquals(scanCts, linked))
                        scanCts = null;
                }

                linked.Dispose();
            }
        }

        public BMSChartCache? GetChartByHash(string pathKey)
        {
            return TryGetChartByPathKey(pathKey, out BMSChartCache chart) ? chart : null;
        }

        public bool TryGetChart(Guid beatmapId, out BMSChartCache chart)
        {
            if (indexRepository.TryGetChart(beatmapId, out BmsLibraryIndexRepository.IndexedChart indexed))
            {
                chart = indexed.Chart;
                return true;
            }

            chart = null!;
            return false;
        }

        public bool TryGetChartByPathKey(string pathKey, out BMSChartCache chart)
        {
            if (indexRepository.TryGetChartByPathKey(pathKey, out BmsLibraryIndexRepository.IndexedChart indexed))
            {
                chart = indexed.Chart;
                return true;
            }

            chart = null!;
            return false;
        }

        public IReadOnlyList<BMSChartCache> GetChartPage(int offset, int limit)
        {
            return indexRepository.GetCharts(offset, limit).Select(indexed => indexed.Chart).ToList();
        }

        public BmsChartSummaryPage GetChartSummaryPage(BmsChartQuery query, BmsChartPageCursor? after, int limit)
            => indexRepository.GetChartSummaries(query, after, limit);

        public BmsChartSummary? GetRandomChartSummary(BmsChartQuery query)
            => indexRepository.GetRandomChartSummary(query);

        public bool TryGetChartSummaryByPathKey(string pathKey, out BmsChartSummary summary)
            => indexRepository.TryGetChartSummaryByPathKey(pathKey, out summary);

        public bool TryGetChartSummaryByContentHash(string hash, out BmsChartSummary summary)
            => indexRepository.TryGetChartSummaryByContentHash(hash, out summary);

        public bool TryLookupChartByContentHash(string hash, out BMSChartCache chart)
            => indexRepository.TryGetChartByContentHash(hash, out chart);

        public IReadOnlyList<BmsFolderSummary> GetChildFolderPage(string parentPath, string? afterFolderPath, int limit)
            => indexRepository.GetChildFolders(parentPath, afterFolderPath, limit);

        /// <summary>
        /// Loads the folders and charts below <paramref name="parentPath"/> in a constant number of queries.
        /// </summary>
        public BmsFolderSubtreeSnapshot GetFolderSubtree(string parentPath, IReadOnlyCollection<int>? keyCounts)
            => indexRepository.GetFolderSubtree(parentPath, keyCounts);

        public bool TryGetSourceReference(Guid beatmapId, out BMSSourceReference sourceReference)
            => indexRepository.TryGetSourceReference(beatmapId, out sourceReference);

        public bool TryGetSourceReferenceByHash(string pathKey, out BMSSourceReference sourceReference)
            => indexRepository.TryGetSourceReferenceByPathKey(pathKey, out sourceReference);

        private BmsLibraryIndexRepository.ScanWriteItem? createScanWriteItem(string filePath, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();

            var fileInfo = new FileInfo(filePath);

            if (!fileInfo.Exists)
                return null;

            long fileSize = fileInfo.Length;
            long modifiedTicks = fileInfo.LastWriteTimeUtc.Ticks;

            bool hadSnapshot = indexRepository.TryGetChartSnapshot(filePath, out BmsLibraryIndexRepository.ChartFileSnapshot snapshot);

            // A snapshot recorded by older parsing logic is stale even when the file itself is untouched: metadata
            // already written for it (titles, artists, keySound filenames) has to be rewritten, and re-parsing is
            // the only way to correct it.
            if (hadSnapshot
                && snapshot.FileSize == fileSize
                && snapshot.LastModifiedTicks == modifiedTicks
                && snapshot.HasContentHash
                && snapshot.ParseVersion == BmsLibraryIndexRepository.CHART_PARSE_VERSION)
            {
                return new BmsLibraryIndexRepository.ScanWriteItem(filePath, fileSize, modifiedTicks, null, null);
            }

            try
            {
                BMSChartCache? chart = parseBmsFileForCache(filePath, token);

                if (chart == null)
                    return hadSnapshot ? new BmsLibraryIndexRepository.ScanWriteItem(filePath, fileSize, modifiedTicks, null, null) : null;

                var song = new BMSSongCache
                {
                    FolderPath = chart.FolderPath,
                    Title = chart.Title,
                    Artist = chart.Artist,
                    Genre = chart.Genre,
                    BannerPath = findImageFile(chart.FolderPath, "banner", "bn"),
                    StageFilePath = findImageFile(chart.FolderPath, "stagefile", "stage", "bg"),
                    LastModified = Directory.GetLastWriteTime(chart.FolderPath),
                };

                return new BmsLibraryIndexRepository.ScanWriteItem(filePath, fileSize, modifiedTicks, chart, song);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to parse BMS file: {filePath} - {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                return hadSnapshot ? new BmsLibraryIndexRepository.ScanWriteItem(filePath, fileSize, modifiedTicks, null, null) : null;
            }
        }

        private static string formatDifficultyName(BMSChartCache chart)
        {
            string label = !string.IsNullOrWhiteSpace(chart.SubTitle)
                ? chart.SubTitle.Trim()
                : Path.GetFileNameWithoutExtension(chart.FileName);

            return chart.PlayLevel > 0
                ? $"★{chart.PlayLevel} {label}".TrimEnd()
                : label;
        }

        private static float mapRankToOD(int bmsRank) => bmsRank switch
        {
            0 => 9f,
            1 => 8f,
            2 => 7f,
            3 => 5f,
            _ => 7f
        };

        private static string? sanitiseAudioReference(string? raw, string? baseFolder)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            string trimmed = raw.Trim();
            trimmed = trimmed.Replace('\\', '/');

            if (!Path.IsPathRooted(trimmed))
                return trimmed;

            if (!string.IsNullOrWhiteSpace(baseFolder))
            {
                try
                {
                    string fullBase = Path.GetFullPath(baseFolder);
                    string fullPath = Path.GetFullPath(trimmed);
                    string relative = Path.GetRelativePath(fullBase, fullPath);

                    if (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative))
                        return relative.Replace('\\', '/');
                }
                catch
                {
                    // Fall back to file name below.
                }
            }

            return Path.GetFileName(trimmed);
        }

        private static string buildTags(BMSChartCache chart)
        {
            List<string> tags = new List<string> { "bms", $"key{Math.Max(1, chart.KeyCount)}" };

            if (chart.HasScratch) tags.Add("scratch");
            if (chart.HasLongNotes) tags.Add("ln");
            if (chart.HasStopSequence) tags.Add("stop");
            if (chart.HasScrollChanges) tags.Add("scroll");
            if (chart.HasBgaLayer) tags.Add("bga");

            return string.Join(' ', tags);
        }

        private static List<string> normaliseRootPaths(IEnumerable<string> paths)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> result = new List<string>();

            foreach (string path in paths)
            {
                string trimmed = path.Trim();

                if (string.IsNullOrEmpty(trimmed) || !seen.Add(trimmed))
                    continue;

                result.Add(trimmed);
            }

            return result;
        }

        private static string? findImageFile(string folderPath, params string[] patterns)
        {
            foreach (string pattern in patterns)
            {
                foreach (string ext in BmsFileExtensions.IMAGE_EXTENSIONS)
                {
                    string[] files = Directory.GetFiles(folderPath, $"*{pattern}*{ext}", SearchOption.TopDirectoryOnly);
                    if (files.Length > 0)
                        return Path.GetFileName(files[0]);
                }
            }

            return null;
        }

        private BMSChartCache? parseBmsFileForCache(string filePath, CancellationToken token)
        {
            var fileInfo = new FileInfo(filePath);

            if (!fileInfo.Exists)
                return null;

            var cache = new BMSChartCache
            {
                FileName = fileInfo.Name,
                FolderPath = fileInfo.DirectoryName ?? string.Empty,
                FileSize = fileInfo.Length,
                LastModified = fileInfo.LastWriteTime,
                Md5Hash = BmsPathKeys.ComputeChartPathKey(filePath),
            };

            try
            {
                BmsContentHashes hashes = BmsContentHash.ComputeFile(filePath);
                cache.ContentMd5 = hashes.Md5;
                cache.ContentSha256 = hashes.Sha256;
            }
            catch
            {
                // Content hash is required for difficulty tables; leave empty and continue metadata parse.
            }

            token.ThrowIfCancellationRequested();
            BMSBeatmap? decodedChart = BmsChartFileParser.TryParse(filePath, token);

            if (decodedChart == null)
                return null;

            cache.Title = decodedChart.BeatmapInfo.Metadata.Title;
            cache.SubTitle = decodedChart.Subtitle;
            cache.Artist = decodedChart.BeatmapInfo.Metadata.Artist;
            cache.SubArtist = decodedChart.SubArtist;
            cache.Genre = decodedChart.Genre;
            cache.PlayLevel = decodedChart.PlayLevel;
            cache.Rank = decodedChart.Rank;
            cache.Total = decodedChart.Total;
            cache.Bpm = decodedChart.BeatmapInfo.BPM;
            cache.MinBpm = decodedChart.MinBpm;
            cache.MaxBpm = decodedChart.MaxBpm;
            cache.KeyCount = decodedChart.TotalColumns;
            cache.HasScratch = decodedChart.HasScratch;
            cache.HasLongNotes = decodedChart.HitObjects.OfType<BMSHoldNote>().Any();
            cache.HasStopSequence = decodedChart.StopEvents.Count > 0;
            cache.HasScrollChanges = decodedChart.ScrollEvents.Count > 0;
            cache.HasBgaLayer = decodedChart.BgaEvents.Count > 0;
            cache.TotalNotes = decodedChart.HitObjects.OfType<BMSHitObject>().Count();
            cache.LongNoteCount = decodedChart.HitObjects.OfType<BMSHoldNote>().Count();
            cache.EndTimeObjectCount = cache.LongNoteCount;
            cache.LnType = decodedChart.LnType;
            cache.KeySoundFiles = decodedChart.KeySoundFiles.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            cache.PreviewFile = sanitiseAudioReference(decodedChart.PreviewFile, cache.FolderPath);
            cache.AudioFile = sanitiseAudioReference(decodedChart.BeatmapInfo.Metadata.AudioFile, cache.FolderPath);
            cache.PreviewTime = decodedChart.BeatmapInfo.Metadata.PreviewTime;

            double lastObjectTime = decodedChart.HitObjects.Select(hitObject => hitObject is IHasDuration timedObject ? timedObject.EndTime : hitObject.StartTime).DefaultIfEmpty(0).Max();
            double lastBackgroundTime = decodedChart.BackgroundSoundEvents.Select(evt => evt.Time).DefaultIfEmpty(0).Max();
            cache.Duration = Math.Max(lastObjectTime, lastBackgroundTime);
            return cache;
        }
    }

    public struct BMSSourceReference
    {
        public Guid BeatmapId { get; set; }
        public string FolderPath { get; set; }
        public string ChartPath { get; set; }

        /// <summary>Path-derived key (legacy name).</summary>
        public string Md5Hash { get; set; }

        public string ContentMd5 { get; set; }
        public string ContentSha256 { get; set; }
    }
}
