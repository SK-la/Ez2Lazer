// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Models;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Scoring;
using Realms;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Synchronises read-only Backbeat bundles into the derived <c>EzBMS/index-Backbeat.sqlite</c> index
    /// and maintains standalone Realm <see cref="BeatmapInfo"/> projections so existing Backbeat scores
    /// and replays remain anchored.
    /// </summary>
    public static class BmsBackbeatLibrarySynchronizer
    {
        private const int batch_size = 200;
        private const int sync_algorithm_version = 2;
        private const string key_count_marker = "kcv2";
        private const string score_hash_marker = BackbeatVirtualLibrary.SCORE_HASH_TAG_MARKER;
        private static readonly SemaphoreSlim sync_gate = new SemaphoreSlim(1, 1);
        private static readonly Lock sync_state_lock = new Lock();
        private static Task<BackbeatSyncResult>? syncTask;
        private static bool syncTaskIsForce;
        private static bool autoSyncCompleted;

        public static Task<BackbeatSyncResult> SynchronizeAsync(Storage storage,
                                                                RealmAccess realm,
                                                                RulesetInfo bmsRulesetInfo,
                                                                IBackbeatContentSource source,
                                                                bool force,
                                                                CancellationToken cancellationToken,
                                                                Action<double>? reportProgress = null)
            => SynchronizeAsync(storage, realm, bmsRulesetInfo, source, resolveStoreIdentity(source), force, cancellationToken, reportProgress);

        internal static Task<BackbeatSyncResult> SynchronizeAsync(Storage storage,
                                                                  RealmAccess realm,
                                                                  RulesetInfo bmsRulesetInfo,
                                                                  IBackbeatContentSource source,
                                                                  string storeIdentity,
                                                                  bool force,
                                                                  CancellationToken cancellationToken,
                                                                  Action<double>? reportProgress = null)
        {
            string indexPath = BmsStoragePaths.GetBackbeatIndexDatabasePath(storage);
            return force
                ? synchronizeForcedAsync(indexPath, realm, bmsRulesetInfo, source, storeIdentity, cancellationToken, reportProgress)
                : synchronizeAutomaticallyAsync(indexPath, realm, bmsRulesetInfo, source, storeIdentity, cancellationToken, reportProgress);
        }

        private static string resolveStoreIdentity(IBackbeatContentSource source)
            => source is BackbeatContentService ? BackbeatContentService.GetCurrentStoreIdentity() : "default";

        private static async Task<BackbeatSyncResult> synchronizeAutomaticallyAsync(string indexPath,
                                                                                    RealmAccess realm,
                                                                                    RulesetInfo bmsRulesetInfo,
                                                                                    IBackbeatContentSource source,
                                                                                    string storeIdentity,
                                                                                    CancellationToken cancellationToken,
                                                                                    Action<double>? reportProgress)
        {
            while (true)
            {
                Task<BackbeatSyncResult> task;
                bool joinedForce;

                lock (sync_state_lock)
                {
                    if (!autoSyncCompleted && syncTask is { IsCompleted: false })
                    {
                        task = syncTask;
                        joinedForce = syncTaskIsForce;
                    }
                    else if (autoSyncCompleted && (syncTask == null || syncTask.IsCompleted))
                    {
                        return BackbeatSyncResult.None;
                    }
                    else
                    {
                        task = startSynchronize(indexPath, realm, bmsRulesetInfo, source, storeIdentity, force: false, cancellationToken, reportProgress);
                        joinedForce = false;
                    }
                }

                try
                {
                    BackbeatSyncResult result = await task.WaitAsync(cancellationToken).ConfigureAwait(false);

                    if (joinedForce && !result.Succeeded)
                        continue;

                    return result;
                }
                catch when (joinedForce && !cancellationToken.IsCancellationRequested)
                {
                    // A forced refresh has its own cancellation token. If it fails or is cancelled,
                    // automatic callers retain their own retry path instead of inheriting that failure.
                }
            }
        }

        private static async Task<BackbeatSyncResult> synchronizeForcedAsync(string indexPath,
                                                                             RealmAccess realm,
                                                                             RulesetInfo bmsRulesetInfo,
                                                                             IBackbeatContentSource source,
                                                                             string storeIdentity,
                                                                             CancellationToken cancellationToken,
                                                                             Action<double>? reportProgress)
        {
            while (true)
            {
                Task<BackbeatSyncResult>? inFlight;

                lock (sync_state_lock)
                    inFlight = syncTask is { IsCompleted: false } ? syncTask : null;

                if (inFlight != null)
                {
                    try
                    {
                        await inFlight.WaitAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch
                    {
                        // A manual force refresh is an explicit retry, so a failed automatic pass does not block it.
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    continue;
                }

                Task<BackbeatSyncResult> task;

                lock (sync_state_lock)
                {
                    if (syncTask is { IsCompleted: false })
                        continue;

                    task = startSynchronize(indexPath, realm, bmsRulesetInfo, source, storeIdentity, force: true, cancellationToken, reportProgress);
                }

                return await task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        private static Task<BackbeatSyncResult> startSynchronize(string indexPath,
                                                                 RealmAccess realm,
                                                                 RulesetInfo bmsRulesetInfo,
                                                                 IBackbeatContentSource source,
                                                                 string storeIdentity,
                                                                 bool force,
                                                                 CancellationToken cancellationToken,
                                                                 Action<double>? reportProgress)
        {
            syncTaskIsForce = force;
            syncTask = runSynchronizeAsync(indexPath, realm, bmsRulesetInfo, source, storeIdentity, cancellationToken, reportProgress);
            return syncTask;
        }

        private static async Task<BackbeatSyncResult> runSynchronizeAsync(string indexPath,
                                                                          RealmAccess realm,
                                                                          RulesetInfo bmsRulesetInfo,
                                                                          IBackbeatContentSource source,
                                                                          string storeIdentity,
                                                                          CancellationToken cancellationToken,
                                                                          Action<double>? reportProgress)
        {
            try
            {
                await sync_gate.WaitAsync(cancellationToken).ConfigureAwait(false);

                try
                {
                    BackbeatSyncResult result =
                        await Task.Run(() => synchronizeCore(indexPath, realm, bmsRulesetInfo, source, storeIdentity, cancellationToken, reportProgress), cancellationToken).ConfigureAwait(false);

                    lock (sync_state_lock)
                        autoSyncCompleted = result.Succeeded;

                    return result;
                }
                finally
                {
                    sync_gate.Release();
                }
            }
            catch
            {
                lock (sync_state_lock)
                    autoSyncCompleted = false;

                throw;
            }
            finally
            {
                lock (sync_state_lock)
                {
                    if (syncTask?.IsCompleted == true)
                        syncTask = null;
                }
            }
        }

        public static async Task RemoveAllAsync(Storage storage, RealmAccess realm, CancellationToken cancellationToken = default)
        {
            string indexPath = BmsStoragePaths.GetBackbeatIndexDatabasePath(storage);

            await sync_gate.WaitAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                await Task.Run(() =>
                {
                    realm.Write(removeAll);

                    if (File.Exists(indexPath))
                        new BmsBackbeatIndexRepository(indexPath).Clear();
                }, cancellationToken).ConfigureAwait(false);

                lock (sync_state_lock)
                {
                    autoSyncCompleted = false;
                    syncTask = null;
                }
            }
            finally
            {
                sync_gate.Release();
            }
        }

        private static BackbeatSyncResult synchronizeCore(string indexPath,
                                                          RealmAccess realm,
                                                          RulesetInfo bmsRulesetInfo,
                                                          IBackbeatContentSource source,
                                                          string storeIdentity,
                                                          CancellationToken cancellationToken,
                                                          Action<double>? reportProgress)
        {
            // Enumerate before mutating either index-Backbeat.sqlite or Realm so transient enumeration failures
            // retain all previously indexed rows intact.
            IReadOnlyList<BackbeatBundleEntry> bundles = source.EnumerateBmsBundles();

            int malformedCount = 0;
            int duplicateCount = 0;
            var desired = new Dictionary<string, BackbeatBundleEntry>(StringComparer.Ordinal);

            foreach (BackbeatBundleEntry entry in bundles)
            {
                if (string.IsNullOrWhiteSpace(entry.BundleId))
                {
                    malformedCount++;
                    continue;
                }

                if (desired.ContainsKey(entry.BundleId))
                    duplicateCount++;

                desired[entry.BundleId] = entry;
            }

            if (malformedCount > 0 || duplicateCount > 0)
                Logger.Log($"[BMS] Backbeat enumeration skipped {malformedCount} malformed entry(s) and deduplicated {duplicateCount} duplicate bundle id(s).", LoggingTarget.Runtime, LogLevel.Debug);

            var indexRepository = new BmsBackbeatIndexRepository(indexPath);
            string normalizedStoreIdentity = string.IsNullOrWhiteSpace(storeIdentity) ? "default" : storeIdentity.Trim();
            string previousStoreIdentity = indexRepository.GetStoreIdentity();
            bool storeChanged = !string.IsNullOrEmpty(previousStoreIdentity)
                                && !string.Equals(previousStoreIdentity, normalizedStoreIdentity, StringComparison.OrdinalIgnoreCase);

            IReadOnlyDictionary<string, BmsBackbeatIndexedBundle> cachedByBundleId = storeChanged
                ? new Dictionary<string, BmsBackbeatIndexedBundle>(StringComparer.Ordinal)
                : indexRepository.GetAll().ToDictionary(b => b.BundleId, StringComparer.Ordinal);

            // Steady-state fast path: when the store still points at the same location, the stored snapshot was
            // produced by this sync algorithm and every bundle still has the same description/extension/content
            // hash, there is nothing to project or repair. This mirrors LR2oraja's incremental catalog check
            // (0 rows returned => nothing to do) instead of rewriting the whole library on every launch.
            if (!storeChanged
                && !string.IsNullOrEmpty(previousStoreIdentity)
                && string.Equals(previousStoreIdentity, normalizedStoreIdentity, StringComparison.OrdinalIgnoreCase)
                && indexRepository.SyncAlgorithmVersion >= sync_algorithm_version
                && isIndexSnapshotCurrent(desired, cachedByBundleId))
            {
                reportProgress?.Invoke(1);
                return BackbeatSyncResult.None;
            }

            realm.Write(r =>
            {
                foreach (BeatmapSetInfo set in getLegacyBackbeatSets(r))
                {
                    if (!BackbeatVirtualLibrary.TryGetBundleId(set, out string bundleId))
                    {
                        removeLegacySet(r, set);
                        continue;
                    }

                    if (desired.ContainsKey(bundleId))
                        migrateLegacySet(r, set, bundleId);
                    else
                        removeLegacySet(r, set, bundleId);
                }
            });

            int total = desired.Count;
            int failures = 0;
            var indexedBundles = new List<BmsBackbeatIndexedBundle>(total);
            long syncTicks = DateTime.UtcNow.Ticks;

            for (int start = 0; start < total; start += batch_size)
            {
                cancellationToken.ThrowIfCancellationRequested();
                List<BackbeatBundleEntry> batch = desired.Values.Skip(start).Take(batch_size).ToList();
                findBatchRealmState(realm, batch, storeChanged, out HashSet<string> alreadyCounted, out Dictionary<string, BmsContentHashes> projectedHashes);
                Dictionary<string, BundleProjection> projections = resolveBundleProjections(
                    source,
                    batch,
                    cachedByBundleId,
                    alreadyCounted,
                    projectedHashes,
                    cancellationToken,
                    out int batchFailures);
                failures += batchFailures;

                realm.Write(r =>
                {
                    RulesetInfo? managedRuleset = r.All<RulesetInfo>().FirstOrDefault(info => info.ShortName == bmsRulesetInfo.ShortName);
                    if (managedRuleset == null)
                        throw new InvalidOperationException("BMS ruleset is not available in realm.");

                    foreach (BackbeatBundleEntry bundle in batch)
                    {
                        BundleProjection projection = projections[bundle.BundleId];
                        int effectiveKeyCount = upsertBundle(r, managedRuleset, bundle, projection);
                        indexedBundles.Add(createIndexedBundle(bundle, normalizedStoreIdentity, projection, effectiveKeyCount, cachedByBundleId, syncTicks));
                    }
                });

                reportProgress?.Invoke(total == 0 ? 1 : Math.Min(1, (double)(start + batch.Count) / total));
            }

            indexRepository.ReplaceStoreSnapshot(normalizedStoreIdentity, indexedBundles, failures == 0 ? sync_algorithm_version : null);

            if (failures > 0)
                Logger.Log($"[BMS] Backbeat sync could not read chart data for {failures} bundle(s); existing cached values were kept.", LoggingTarget.Runtime, LogLevel.Debug);

            int removed = realm.Write(r =>
            {
                int removedBeatmaps = removeStaleBeatmaps(r, desired);

                foreach (BeatmapSetInfo set in getLegacyBackbeatSets(r))
                {
                    BackbeatVirtualLibrary.TryGetBundleId(set, out string bundleId);
                    removeLegacySet(r, set, bundleId);
                }

                return removedBeatmaps;
            });

            reportProgress?.Invoke(1);
            return new BackbeatSyncResult(total, removed, failures);
        }

        private static BmsBackbeatIndexedBundle createIndexedBundle(
            BackbeatBundleEntry bundle,
            string storeIdentity,
            BundleProjection projection,
            int effectiveKeyCount,
            IReadOnlyDictionary<string, BmsBackbeatIndexedBundle> cachedByBundleId,
            long syncTicks)
        {
            cachedByBundleId.TryGetValue(bundle.BundleId, out BmsBackbeatIndexedBundle? existing);
            BmsChartMetadata? metadata = projection.Metadata;
            string fallbackTitle = string.IsNullOrWhiteSpace(bundle.Description) ? bundle.BundleId : bundle.Description;
            string? metadataTitle = metadata?.Title;
            string title = string.IsNullOrWhiteSpace(metadataTitle) ? fallbackTitle : metadataTitle;
            string sha256 = projection.ScoreHash ?? existing?.Sha256 ?? string.Empty;
            string md5 = projection.Md5Hash ?? existing?.Md5 ?? string.Empty;

            return new BmsBackbeatIndexedBundle(
                BundleId: bundle.BundleId,
                StoreIdentity: storeIdentity,
                Title: title,
                Artist: metadata?.Artist ?? string.Empty,
                Description: bundle.Description,
                Extension: bundle.Extension,
                KeyCount: effectiveKeyCount,
                PlayLevel: metadata?.PlayLevel ?? parseLevel(fallbackTitle),
                Sha256: BmsContentHash.LooksLikeSha256(sha256) ? sha256.ToLowerInvariant() : string.Empty,
                Md5: BmsContentHash.LooksLikeMd5(md5) ? md5.ToLowerInvariant() : string.Empty,
                Revision: BmsBackbeatIndexedBundle.ComputeRevision(bundle),
                UpdatedUtcTicks: syncTicks,
                SubTitle: metadata?.SubTitle ?? string.Empty,
                Genre: metadata?.Genre ?? string.Empty,
                Rank: metadata?.Rank ?? 2,
                Bpm: metadata?.Bpm ?? 0,
                Duration: metadata?.Duration ?? 0,
                TotalNotes: metadata?.TotalNotes ?? 0,
                EndTimeObjectCount: metadata?.EndTimeObjectCount ?? 0,
                BackgroundFile: metadata?.BackgroundFile ?? string.Empty,
                FeatureTags: metadata?.BuildFeatureTags() ?? string.Empty,
                PreviewTime: metadata?.PreviewTime ?? -1);
        }

        private static int parseLevel(string title)
        {
            const string lv_marker = "Lv.";
            const string level_marker = "level ";

            int marker = title.LastIndexOf(lv_marker, StringComparison.OrdinalIgnoreCase);
            int markerLength = lv_marker.Length;

            if (marker < 0)
            {
                marker = title.LastIndexOf(level_marker, StringComparison.OrdinalIgnoreCase);
                markerLength = level_marker.Length;
            }

            if (marker < 0)
                return 0;

            int start = marker + markerLength;
            int length = 0;

            while (start + length < title.Length && char.IsAsciiDigit(title[start + length]))
                length++;

            return length > 0 && int.TryParse(title.AsSpan(start, length), out int level) ? level : 0;
        }

        private static void removeAll(Realm realm)
        {
            foreach (BeatmapInfo beatmap in realm.All<BeatmapInfo>().ToArray().Where(BackbeatVirtualLibrary.IsBackbeatBeatmap).ToArray())
            {
                realm.Remove(beatmap.Metadata);
                realm.Remove(beatmap);
            }

            foreach (BeatmapSetInfo set in getLegacyBackbeatSets(realm))
            {
                BackbeatVirtualLibrary.TryGetBundleId(set, out string bundleId);
                removeLegacySet(realm, set, bundleId);
            }
        }

        private static bool isIndexSnapshotCurrent(IReadOnlyDictionary<string, BackbeatBundleEntry> desired,
                                                   IReadOnlyDictionary<string, BmsBackbeatIndexedBundle> cached)
        {
            if (desired.Count != cached.Count)
                return false;

            foreach (KeyValuePair<string, BackbeatBundleEntry> pair in desired)
            {
                BackbeatBundleEntry entry = pair.Value;

                if (!BmsContentHash.LooksLikeSha256(entry.ChartSha256))
                    return false;

                if (!cached.TryGetValue(pair.Key, out BmsBackbeatIndexedBundle? existing))
                    return false;

                if (!string.Equals(existing.Sha256, entry.ChartSha256, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(existing.Revision, BmsBackbeatIndexedBundle.ComputeRevision(entry), StringComparison.Ordinal))
                    return false;
            }

            return true;
        }

        private static void findBatchRealmState(RealmAccess realm, IReadOnlyList<BackbeatBundleEntry> batch, bool storeChanged,
                                                out HashSet<string> alreadyCounted, out Dictionary<string, BmsContentHashes> projectedHashes)
        {
            var counted = new HashSet<string>(StringComparer.Ordinal);
            var hashes = new Dictionary<string, BmsContentHashes>(StringComparer.Ordinal);

            if (!storeChanged)
            {
                realm.Run(r =>
                {
                    foreach (BackbeatBundleEntry bundle in batch)
                    {
                        BeatmapInfo? beatmap = r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle.BundleId));

                        if (beatmap == null)
                            continue;

                        if (hasKeyCountMarker(beatmap))
                            counted.Add(bundle.BundleId);

                        if (beatmap.Metadata.Tags.Contains(score_hash_marker, StringComparison.Ordinal)
                            && BmsContentHash.LooksLikeSha256(beatmap.Hash))
                            hashes[bundle.BundleId] = new BmsContentHashes(beatmap.MD5Hash, beatmap.Hash);
                    }
                });
            }

            alreadyCounted = counted;
            projectedHashes = hashes;
        }

        private static BeatmapSetInfo[] getLegacyBackbeatSets(Realm realm)
            => realm.All<BeatmapSetInfo>().ToArray()
                    .Where(set => BackbeatVirtualLibrary.TryGetBundleId(set, out string bundleId)
                                  && set.ID == BackbeatVirtualLibrary.CreateSetId(bundleId))
                    .ToArray();

        private static void migrateLegacySet(Realm realm, BeatmapSetInfo set, string bundleId)
        {
            RealmFile[] files = set.Files.Select(usage => usage.File).ToArray();
            Guid expectedBeatmapId = BackbeatVirtualLibrary.CreateBeatmapId(bundleId);

            foreach (BeatmapInfo beatmap in set.Beatmaps.ToArray())
            {
                if (beatmap.ID == expectedBeatmapId)
                {
                    bool keyCountWasCounted = beatmap.Metadata.Tags.Contains(key_count_marker, StringComparison.Ordinal);
                    beatmap.Metadata.Tags = BackbeatVirtualLibrary.CreateTag(bundleId, (int)beatmap.Difficulty.CircleSize,
                        keyCountWasCounted ? key_count_marker : null);
                    beatmap.BeatmapSet = null;
                }
                else
                {
                    realm.Remove(beatmap.Metadata);
                    realm.Remove(beatmap);
                }
            }

            realm.Remove(set);
            removeOrphanedFiles(realm, files);
        }

        private static void rekeyScores(Realm realm, BeatmapInfo beatmap, string newHash, params string[] previousHashes)
        {
            if (string.IsNullOrEmpty(newHash))
                return;

            string rulesetShortName = beatmap.Ruleset.ShortName;
            string previousHash = beatmap.Hash;
            var candidates = new Dictionary<Guid, ScoreInfo>();
            addScoreCandidates(realm, candidates, rulesetShortName, newHash);

            string[] oldHashes = previousHashes.Append(previousHash)
                                               .Where(hash => !string.IsNullOrEmpty(hash) && hash != newHash)
                                               .Distinct(StringComparer.Ordinal)
                                               .ToArray();

            foreach (string hash in oldHashes)
                addScoreCandidates(realm, candidates, rulesetShortName, hash);

            var oldHashStillUsed = new Dictionary<string, bool>(StringComparer.Ordinal);
            var scoresToRelink = new List<ScoreInfo>();

            foreach (ScoreInfo score in candidates.Values)
            {
                if (score.BeatmapHash == newHash)
                    continue;

                if (score.BeatmapInfo != null)
                {
                    if (score.BeatmapInfo.ID != beatmap.ID)
                        continue;

                    scoresToRelink.Add(score);
                }
                else
                {
                    if (!oldHashStillUsed.TryGetValue(score.BeatmapHash, out bool isUsed))
                    {
                        isUsed = hasOtherBeatmapWithHash(realm, rulesetShortName, score.BeatmapHash, beatmap.ID);
                        oldHashStillUsed[score.BeatmapHash] = isUsed;
                    }

                    if (isUsed)
                        continue;

                    scoresToRelink.Add(score);
                }

                score.BeatmapHash = newHash;
            }

            beatmap.Hash = newHash;

            foreach (ScoreInfo score in scoresToRelink)
                score.BeatmapInfo = beatmap;

            if (!hasOtherBeatmapWithHash(realm, rulesetShortName, newHash, beatmap.ID))
            {
                foreach (ScoreInfo score in candidates.Values.Where(s => s.BeatmapHash == newHash && s.BeatmapInfo == null))
                    score.BeatmapInfo = beatmap;
            }
        }

        private static void addScoreCandidates(Realm realm, IDictionary<Guid, ScoreInfo> candidates, string rulesetShortName, string hash)
        {
            foreach (ScoreInfo score in realm.All<ScoreInfo>()
                                             .Filter("Ruleset.ShortName == $0 AND BeatmapHash == $1", rulesetShortName, hash))
                candidates.TryAdd(score.ID, score);
        }

        private static bool hasOtherBeatmapWithHash(Realm realm, string rulesetShortName, string hash, Guid excludedBeatmapId)
            => realm.All<BeatmapInfo>()
                    .Filter("Ruleset.ShortName == $0 AND Hash == $1 AND ID != $2", rulesetShortName, hash, excludedBeatmapId)
                    .Any();

        private static void rekeyLegacyScoresBeforeRemoving(Realm realm, BeatmapInfo beatmap, string bundleId)
        {
            string previousHash = beatmap.Hash;
            var candidates = new Dictionary<Guid, ScoreInfo>();
            addScoreCandidates(realm, candidates, beatmap.Ruleset.ShortName, previousHash);
            bool oldHashStillUsed = false;
            bool oldHashChecked = false;

            foreach (ScoreInfo score in candidates.Values)
            {
                if (score.BeatmapInfo != null)
                {
                    if (score.BeatmapInfo.ID != beatmap.ID)
                        continue;

                    score.BeatmapInfo = null;
                }
                else if (!oldHashChecked)
                {
                    oldHashStillUsed = hasOtherBeatmapWithHash(realm, beatmap.Ruleset.ShortName, previousHash, beatmap.ID);
                    oldHashChecked = true;
                }

                if (score.BeatmapInfo == null && oldHashStillUsed)
                    continue;

                score.BeatmapHash = bundleId;
            }
        }

        private static void removeLegacySet(Realm realm, BeatmapSetInfo set, string? bundleId = null)
        {
            RealmFile[] files = set.Files.Select(usage => usage.File).ToArray();

            foreach (BeatmapInfo beatmap in set.Beatmaps.ToArray())
            {
                if (bundleId != null && beatmap.ID == BackbeatVirtualLibrary.CreateBeatmapId(bundleId))
                    rekeyLegacyScoresBeforeRemoving(realm, beatmap, bundleId);

                realm.Remove(beatmap.Metadata);
                realm.Remove(beatmap);
            }

            realm.Remove(set);
            removeOrphanedFiles(realm, files);
        }

        private static void removeOrphanedFiles(Realm realm, IEnumerable<RealmFile> files)
        {
            foreach (RealmFile file in files)
            {
                if (file.IsValid && !file.Usages.Any())
                    realm.Remove(file);
            }
        }

        private static bool hasKeyCountMarker(BeatmapInfo? beatmap)
            => beatmap?.Metadata.Tags.Contains(key_count_marker, StringComparison.Ordinal) == true;

        private static Dictionary<string, BundleProjection> resolveBundleProjections(
            IBackbeatContentSource source,
            IReadOnlyList<BackbeatBundleEntry> batch,
            IReadOnlyDictionary<string, BmsBackbeatIndexedBundle> cachedByBundleId,
            IReadOnlyCollection<string> alreadyCounted,
            IReadOnlyDictionary<string, BmsContentHashes> projectedHashes,
            CancellationToken cancellationToken,
            out int failures)
        {
            var result = new Dictionary<string, BundleProjection>(StringComparer.Ordinal);
            failures = 0;

            foreach (BackbeatBundleEntry bundle in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string currentRevision = BmsBackbeatIndexedBundle.ComputeRevision(bundle);
                bool hasCacheEntry = cachedByBundleId.TryGetValue(bundle.BundleId, out BmsBackbeatIndexedBundle? cached);
                bool hasProjectedHashes = projectedHashes.TryGetValue(bundle.BundleId, out BmsContentHashes projected);
                bool storeShaKnown = BmsContentHash.LooksLikeSha256(bundle.ChartSha256);

                // A cached or projected hash that disagrees with the store's current content hash belongs to an
                // older revision of the same bundle id. Neither the cached hashes nor the "key count counted"
                // marker describe the current content, so the chart must be opened and counted again.
                bool contentReplaced = storeShaKnown
                                       && (hasCacheEntry && BmsContentHash.LooksLikeSha256(cached!.Sha256)
                                           && !string.Equals(cached.Sha256, bundle.ChartSha256, StringComparison.OrdinalIgnoreCase)
                                           || hasProjectedHashes && BmsContentHash.LooksLikeSha256(projected.Sha256)
                                           && !string.Equals(projected.Sha256, bundle.ChartSha256, StringComparison.OrdinalIgnoreCase));

                if (contentReplaced)
                    hasProjectedHashes = false;

                bool hasMatchingCache = hasCacheEntry && !contentReplaced
                                        && string.Equals(cached!.Revision, currentRevision, StringComparison.Ordinal);
                bool keyCountWasCounted = !contentReplaced
                                          && (alreadyCounted.Contains(bundle.BundleId)
                                              || (hasMatchingCache && cached!.KeyCount > 0 && BmsContentHash.LooksLikeSha256(cached.Sha256)));
                string? cachedSha256 = hasMatchingCache && BmsContentHash.LooksLikeSha256(cached!.Sha256) ? cached.Sha256 : null;
                string? cachedMd5 = hasMatchingCache && BmsContentHash.LooksLikeMd5(cached!.Md5) ? cached.Md5 : null;
                BmsChartMetadata? cachedMetadata = hasMatchingCache && cached!.FeatureTags.Contains("bms", StringComparison.Ordinal)
                    ? cached.ToChartMetadata()
                    : null;

                string? scoreHash = hasProjectedHashes && BmsContentHash.LooksLikeSha256(projected.Sha256)
                    ? projected.Sha256
                    : cachedSha256;
                string? md5Hash = hasProjectedHashes && BmsContentHash.LooksLikeMd5(projected.Md5)
                    ? projected.Md5
                    : cachedMd5;

                bool hasSha256 = BmsContentHash.LooksLikeSha256(scoreHash);
                bool hasMd5 = BmsContentHash.LooksLikeMd5(md5Hash);
                int? keyCount = cached != null && cached.KeyCount > 0 && !alreadyCounted.Contains(bundle.BundleId) && hasSha256
                    ? cached.KeyCount
                    : null;

                if (keyCountWasCounted && hasSha256 && hasMd5)
                {
                    result[bundle.BundleId] = new BundleProjection(scoreHash, md5Hash, keyCount, true, cachedMetadata);
                    continue;
                }

                try
                {
                    BackbeatBmsChart? chart = source.TryOpenChart(bundle.BundleId);

                    if (chart == null)
                    {
                        failures++;
                        Logger.Log($"[BMS] Backbeat bundle '{bundle.BundleId}' could not be opened during sync.", LoggingTarget.Runtime, LogLevel.Debug);
                        result[bundle.BundleId] = new BundleProjection(scoreHash, md5Hash, keyCount, hasSha256, cachedMetadata);
                        continue;
                    }

                    BmsChartMetadata? metadata = cachedMetadata;

                    if (metadata == null && !chart.ChartData.IsEmpty)
                    {
                        BMSBeatmap? decoded = BmsChartFileParser.TryParseBytes(
                            chart.ChartData.ToArray(),
                            BackbeatVirtualLibrary.GetVirtualChartPath(bundle.BundleId, bundle.Extension),
                            cancellationToken);

                        if (decoded != null)
                        {
                            metadata = BmsChartMetadata.FromDecoded(decoded);
                            keyCount = metadata.KeyCount;
                        }
                    }

                    if (!keyCountWasCounted)
                        keyCount ??= BmsChartKeyCounter.CountLanes(chart.ChartData.Span, bundle.Extension);

                    if (!chart.ChartData.IsEmpty && (!hasSha256 || !hasMd5))
                    {
                        // Real store charts carry verified content hashes; only sources without them (test fakes)
                        // need the bytes hashed again.
                        if (BmsContentHash.LooksLikeSha256(chart.Sha256) && BmsContentHash.LooksLikeMd5(chart.Md5))
                        {
                            scoreHash ??= chart.Sha256.ToLowerInvariant();
                            md5Hash ??= chart.Md5.ToLowerInvariant();
                        }
                        else
                        {
                            BmsContentHashes actualHashes = BmsContentHash.ComputeBytes(chart.ChartData.Span);
                            scoreHash ??= actualHashes.Sha256;
                            md5Hash ??= actualHashes.Md5;
                        }
                    }

                    result[bundle.BundleId] = new BundleProjection(scoreHash, md5Hash, keyCount, BmsContentHash.LooksLikeSha256(scoreHash), metadata);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failures++;
                    Logger.Log($"[BMS] Backbeat bundle '{bundle.BundleId}' failed to parse during sync: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                    result[bundle.BundleId] = new BundleProjection(scoreHash, md5Hash, keyCount, hasSha256, cachedMetadata);
                }
            }

            return result;
        }

        private readonly record struct BundleProjection(string? ScoreHash, string? Md5Hash, int? KeyCount, bool HasContentHash, BmsChartMetadata? Metadata = null);

        private static int upsertBundle(Realm realm, RulesetInfo ruleset, BackbeatBundleEntry bundle, BundleProjection projection)
        {
            Guid beatmapId = BackbeatVirtualLibrary.CreateBeatmapId(bundle.BundleId);
            BeatmapInfo? beatmap = realm.Find<BeatmapInfo>(beatmapId);
            bool isNew = beatmap == null;

            if (beatmap == null)
            {
                beatmap = new BeatmapInfo(ruleset, new BeatmapDifficulty(), new BeatmapMetadata()) { ID = beatmapId };
                realm.Add(beatmap, update: true);
            }

            string previousHash = beatmap.Hash;
            string scoreHash = projection.ScoreHash ?? (isNew ? bundle.BundleId : previousHash);
            bool keyCountWasCounted = hasKeyCountMarker(beatmap);
            bool scoreHashWasProjected = beatmap.Metadata.Tags.Contains(score_hash_marker, StringComparison.Ordinal);
            bool scoreHashChanged = isNew || previousHash != scoreHash || !scoreHashWasProjected;
            int keyCount = projection.KeyCount ?? (isNew ? BmsChartKeyCounter.FALLBACK_KEY_COUNT : (int)beatmap.Difficulty.CircleSize);
            BmsChartMetadata? chartMetadata = projection.Metadata;
            string fallbackTitle = string.IsNullOrWhiteSpace(bundle.Description) ? bundle.BundleId : bundle.Description;

            if (scoreHashChanged)
            {
                if (scoreHashWasProjected)
                    rekeyScores(realm, beatmap, scoreHash);
                else
                    rekeyScores(realm, beatmap, scoreHash, bundle.BundleId);
            }

            // Only mutate properties whose value actually differs. During a full pass over a large library most
            // rows are already correct; leaving them untouched keeps Realm from marking every row as modified when
            // a single bundle changed.
            if (!ReferenceEquals(beatmap.Ruleset, ruleset))
                beatmap.Ruleset = ruleset;

            if (beatmap.BeatmapSet != null)
                beatmap.BeatmapSet = null;

            if (projection.Md5Hash != null || isNew)
            {
                string targetMd5 = projection.Md5Hash ?? string.Empty;

                if (beatmap.MD5Hash != targetMd5)
                    beatmap.MD5Hash = targetMd5;
            }

            if (beatmap.OnlineID != -1)
                beatmap.OnlineID = -1;

            if (beatmap.Status != BeatmapOnlineStatus.LocallyModified)
                beatmap.Status = BeatmapOnlineStatus.LocallyModified;

            string extensionLabel = string.IsNullOrWhiteSpace(bundle.Extension) ? string.Empty : bundle.Extension.ToUpperInvariant();
            string difficultyName = chartMetadata != null ? chartMetadata.FormatDifficultyName(extensionLabel) : (string.IsNullOrEmpty(extensionLabel) ? "Backbeat" : extensionLabel);

            if (beatmap.DifficultyName != difficultyName)
                beatmap.DifficultyName = difficultyName;

            if ((int)beatmap.Difficulty.CircleSize != keyCount)
                beatmap.Difficulty.CircleSize = keyCount;

            float targetOd = mapRankToOD(chartMetadata?.Rank ?? 2);
            if (!beatmap.Difficulty.OverallDifficulty.Equals(targetOd))
                beatmap.Difficulty.OverallDifficulty = targetOd;

            var markers = new List<string>(2);
            if (projection.KeyCount.HasValue || keyCountWasCounted)
                markers.Add(key_count_marker);

            if (projection.HasContentHash)
                markers.Add(score_hash_marker);

            string tags = BackbeatVirtualLibrary.CreateTag(bundle.BundleId, keyCount,
                markers.Count == 0 ? null : string.Join(" ", markers), chartMetadata?.BuildFeatureTags());

            BeatmapMetadata metadata = beatmap.Metadata;
            if (metadata.Tags != tags)
                metadata.Tags = tags;

            double targetBpm = chartMetadata?.Bpm ?? 0;
            if (!beatmap.BPM.Equals(targetBpm))
                beatmap.BPM = targetBpm;

            double targetLength = chartMetadata?.Duration ?? 0;
            if (!beatmap.Length.Equals(targetLength))
                beatmap.Length = targetLength;

            if (chartMetadata != null)
            {
                if ((isNew || scoreHashChanged || beatmap.TotalObjectCount < 0) && beatmap.TotalObjectCount != chartMetadata.TotalNotes)
                    beatmap.TotalObjectCount = chartMetadata.TotalNotes;

                if ((isNew || scoreHashChanged || beatmap.EndTimeObjectCount < 0) && beatmap.EndTimeObjectCount != chartMetadata.EndTimeObjectCount)
                    beatmap.EndTimeObjectCount = chartMetadata.EndTimeObjectCount;
            }
            else if (scoreHashChanged)
            {
                // Statistics are only invalidated when the projected content identity changed. Resetting them on
                // every pass made the background processor recompute the whole library after each launch.
                if (beatmap.TotalObjectCount != -1)
                    beatmap.TotalObjectCount = -1;
                if (beatmap.EndTimeObjectCount != -1)
                    beatmap.EndTimeObjectCount = -1;
            }

            string? metadataTitle = chartMetadata?.Title;
            string title = string.IsNullOrWhiteSpace(metadataTitle) ? fallbackTitle : metadataTitle;
            string artist = chartMetadata?.Artist ?? string.Empty;
            string source = "BMS";
            string backgroundFile = chartMetadata?.BackgroundFile ?? string.Empty;
            int previewTime = chartMetadata?.PreviewTime ?? -1;

            if (metadata.Title != title) metadata.Title = title;
            if (metadata.TitleUnicode != title) metadata.TitleUnicode = title;
            if (metadata.Artist != artist) metadata.Artist = artist;
            if (metadata.ArtistUnicode != artist) metadata.ArtistUnicode = artist;
            if (metadata.Source != source) metadata.Source = source;
            if (metadata.AudioFile != string.Empty) metadata.AudioFile = string.Empty;
            if (metadata.BackgroundFile != backgroundFile) metadata.BackgroundFile = backgroundFile;
            if (metadata.PreviewTime != previewTime) metadata.PreviewTime = previewTime;

            return keyCount;
        }

        private static float mapRankToOD(int bmsRank) => bmsRank switch
        {
            0 => 9f,
            1 => 8f,
            2 => 7f,
            3 => 5f,
            _ => 7f,
        };

        private static int removeStaleBeatmaps(Realm realm, IReadOnlyDictionary<string, BackbeatBundleEntry> desired)
        {
            BeatmapInfo[] stale = realm.All<BeatmapInfo>().ToArray()
                                       .Where(BackbeatVirtualLibrary.IsBackbeatBeatmap)
                                       .Where(b => !BackbeatVirtualLibrary.TryGetBundleId(b, out string id) || !desired.ContainsKey(id))
                                       .ToArray();

            foreach (BeatmapInfo beatmap in stale)
            {
                realm.Remove(beatmap.Metadata);
                realm.Remove(beatmap);
            }

            return stale.Length;
        }
    }

    public readonly record struct BackbeatSyncResult(int Total, int Removed, int Failures)
    {
        public static BackbeatSyncResult None => new BackbeatSyncResult(0, 0, 0);
        public bool Succeeded => Failures == 0;
        public bool Changed => Total > 0 || Removed > 0;
    }
}
