// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Models;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Scoring;
using Realms;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Projects each Backbeat bundle into one standalone <see cref="BeatmapInfo"/>.
    /// Backbeat remains the authoritative, read-only source for chart and asset bytes.
    /// </summary>
    public static class BmsBackbeatLibrarySynchronizer
    {
        private const int batch_size = 200;
        private const string key_count_marker = "kcv2";
        private const string score_hash_marker = BackbeatVirtualLibrary.SCORE_HASH_TAG_MARKER;
        private static readonly SemaphoreSlim sync_gate = new SemaphoreSlim(1, 1);
        private static readonly object sync_state_lock = new object();
        private static Task<BackbeatSyncResult>? sync_task;
        private static bool sync_task_is_force;
        private static bool autoSyncCompleted;

        public static Task<BackbeatSyncResult> SynchronizeAsync(Storage storage, RealmAccess realm, RulesetInfo bmsRulesetInfo,
                                                               IBackbeatContentSource source, bool force, CancellationToken cancellationToken, Action<double>? reportProgress = null)
            => force
                ? synchronizeForcedAsync(realm, bmsRulesetInfo, source, cancellationToken, reportProgress)
                : synchronizeAutomaticallyAsync(realm, bmsRulesetInfo, source, cancellationToken, reportProgress);

        private static async Task<BackbeatSyncResult> synchronizeAutomaticallyAsync(RealmAccess realm, RulesetInfo bmsRulesetInfo,
                                                                                     IBackbeatContentSource source, CancellationToken cancellationToken,
                                                                                     Action<double>? reportProgress)
        {
            while (true)
            {
                Task<BackbeatSyncResult> task;
                bool joinedForce;

                lock (sync_state_lock)
                {
                    if (!autoSyncCompleted && sync_task is { IsCompleted: false })
                    {
                        task = sync_task;
                        joinedForce = sync_task_is_force;
                    }
                    else if (autoSyncCompleted && (sync_task == null || sync_task.IsCompleted))
                    {
                        return BackbeatSyncResult.None;
                    }
                    else
                    {
                        task = startSynchronize(realm, bmsRulesetInfo, source, force: false, cancellationToken, reportProgress);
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

        private static async Task<BackbeatSyncResult> synchronizeForcedAsync(RealmAccess realm, RulesetInfo bmsRulesetInfo,
                                                                               IBackbeatContentSource source, CancellationToken cancellationToken,
                                                                               Action<double>? reportProgress)
        {
            while (true)
            {
                Task<BackbeatSyncResult>? inFlight;

                lock (sync_state_lock)
                    inFlight = sync_task is { IsCompleted: false } ? sync_task : null;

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
                    if (sync_task is { IsCompleted: false })
                        continue;

                    task = startSynchronize(realm, bmsRulesetInfo, source, force: true, cancellationToken, reportProgress);
                }

                return await task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        private static Task<BackbeatSyncResult> startSynchronize(RealmAccess realm, RulesetInfo bmsRulesetInfo,
                                                                  IBackbeatContentSource source, bool force, CancellationToken cancellationToken,
                                                                  Action<double>? reportProgress)
        {
            sync_task_is_force = force;
            sync_task = runSynchronizeAsync(realm, bmsRulesetInfo, source, cancellationToken, reportProgress);
            return sync_task;
        }


        private static async Task<BackbeatSyncResult> runSynchronizeAsync(RealmAccess realm, RulesetInfo bmsRulesetInfo,
                                                                            IBackbeatContentSource source, CancellationToken cancellationToken,
                                                                            Action<double>? reportProgress)
        {
            try
            {
                await sync_gate.WaitAsync(cancellationToken).ConfigureAwait(false);

                try
                {
                    BackbeatSyncResult result = await Task.Run(() => synchronizeCore(realm, bmsRulesetInfo, source, cancellationToken, reportProgress), cancellationToken).ConfigureAwait(false);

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
                    if (sync_task?.IsCompleted == true)
                        sync_task = null;
                }
            }
        }

        public static async Task RemoveAllAsync(Storage storage, RealmAccess realm, CancellationToken cancellationToken = default)
        {
            await sync_gate.WaitAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                await Task.Run(() => realm.Write(removeAll), cancellationToken).ConfigureAwait(false);

                lock (sync_state_lock)
                {
                    autoSyncCompleted = false;
                    sync_task = null;
                }
            }
            finally
            {
                sync_gate.Release();
            }
        }

        private static BackbeatSyncResult synchronizeCore(RealmAccess realm, RulesetInfo bmsRulesetInfo, IBackbeatContentSource source,
                                                          CancellationToken cancellationToken, Action<double>? reportProgress)
        {
            IReadOnlyList<BackbeatBundleEntry> bundles = source.EnumerateBmsBundles();
            var desired = bundles.Where(b => !string.IsNullOrWhiteSpace(b.BundleId))
                                 .GroupBy(b => b.BundleId, StringComparer.Ordinal)
                                 .ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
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

            for (int start = 0; start < total; start += batch_size)
            {
                cancellationToken.ThrowIfCancellationRequested();
                List<BackbeatBundleEntry> batch = desired.Values.Skip(start).Take(batch_size).ToList();
                HashSet<string> alreadyCounted = findBundlesWithKeyCountMarker(realm, batch);
                Dictionary<string, BmsContentHashes> projectedHashes = findProjectedScoreHashes(realm, batch);
                Dictionary<string, BundleProjection> projections = resolveBundleProjections(source, batch, alreadyCounted, projectedHashes, cancellationToken, out int batchFailures);
                failures += batchFailures;

                realm.Write(r =>
                {
                    RulesetInfo? managedRuleset = r.All<RulesetInfo>().FirstOrDefault(info => info.ShortName == bmsRulesetInfo.ShortName);
                    if (managedRuleset == null)
                        throw new InvalidOperationException("BMS ruleset is not available in realm.");

                    foreach (BackbeatBundleEntry bundle in batch)
                    {
                        BundleProjection projection = projections[bundle.BundleId];
                        upsertBundle(r, managedRuleset, bundle, projection);
                    }
                });
                reportProgress?.Invoke(total == 0 ? 1 : Math.Min(1, (double)(start + batch.Count) / total));
            }

            if (failures > 0)
                Logger.Log($"[BMS] Backbeat sync could not read chart key counts for {failures} bundle(s); existing values were kept.", LoggingTarget.Runtime, LogLevel.Debug);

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

        private static Dictionary<string, BmsContentHashes> findProjectedScoreHashes(RealmAccess realm, IReadOnlyList<BackbeatBundleEntry> bundles)
            => realm.Run(r => bundles
                              .Select(bundle => (bundle.BundleId, Beatmap: r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(bundle.BundleId))))
                              .Where(entry => entry.Beatmap?.Metadata.Tags?.Contains(score_hash_marker, StringComparison.Ordinal) == true
                                              && BmsContentHash.LooksLikeSha256(entry.Beatmap.Hash))
                              .ToDictionary(entry => entry.BundleId,
                                  entry => new BmsContentHashes(entry.Beatmap!.MD5Hash, entry.Beatmap.Hash), StringComparer.Ordinal));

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
                    bool keyCountWasCounted = beatmap.Metadata.Tags?.Contains(key_count_marker, StringComparison.Ordinal) == true;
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
                                             .Filter($"Ruleset.ShortName == $0 AND BeatmapHash == $1", rulesetShortName, hash))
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

        private static HashSet<string> findBundlesWithKeyCountMarker(RealmAccess realm, IReadOnlyList<BackbeatBundleEntry> batch)
            => realm.Run(r => batch
                              .Where(b => hasKeyCountMarker(r.Find<BeatmapInfo>(BackbeatVirtualLibrary.CreateBeatmapId(b.BundleId))))
                              .Select(b => b.BundleId)
                              .ToHashSet(StringComparer.Ordinal));

        private static bool hasKeyCountMarker(BeatmapInfo? beatmap)
            => beatmap?.Metadata.Tags?.Contains(key_count_marker, StringComparison.Ordinal) == true;

        private static Dictionary<string, BundleProjection> resolveBundleProjections(IBackbeatContentSource source, IReadOnlyList<BackbeatBundleEntry> batch,
                                                                                     IReadOnlyCollection<string> alreadyCounted, IReadOnlyDictionary<string, BmsContentHashes> projectedHashes,
                                                                                     CancellationToken cancellationToken, out int failures)
        {
            var result = new Dictionary<string, BundleProjection>(StringComparer.Ordinal);
            failures = 0;

            foreach (BackbeatBundleEntry bundle in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool keyCountWasCounted = alreadyCounted.Contains(bundle.BundleId);
                bool hasProjectedHashes = projectedHashes.TryGetValue(bundle.BundleId, out BmsContentHashes projected);
                bool hasProjectedSha256 = hasProjectedHashes && BmsContentHash.LooksLikeSha256(projected.Sha256);
                bool hasProjectedMd5 = hasProjectedHashes && BmsContentHash.LooksLikeMd5(projected.Md5);
                int? keyCount = null;
                string? scoreHash = hasProjectedSha256 ? projected.Sha256 : null;
                string? md5Hash = hasProjectedMd5 ? projected.Md5 : null;

                if (keyCountWasCounted && hasProjectedSha256 && hasProjectedMd5)
                {
                    result[bundle.BundleId] = new BundleProjection(scoreHash, md5Hash, null, true);
                    continue;
                }

                try
                {
                    BackbeatBmsChart? chart = source.TryOpenChart(bundle.BundleId);

                    if (chart == null)
                    {
                        failures++;
                        result[bundle.BundleId] = new BundleProjection(scoreHash, md5Hash, keyCount, hasProjectedSha256);
                        continue;
                    }

                    if (!keyCountWasCounted)
                        keyCount = BmsChartKeyCounter.CountLanes(chart.ChartData.Span, bundle.Extension);

                    if (!chart.ChartData.IsEmpty && (!hasProjectedSha256 || !hasProjectedMd5))
                    {
                        BmsContentHashes actualHashes = BmsContentHash.ComputeBytes(chart.ChartData.Span);
                        scoreHash ??= actualHashes.Sha256;
                        md5Hash ??= actualHashes.Md5;
                    }

                    result[bundle.BundleId] = new BundleProjection(scoreHash, md5Hash, keyCount, BmsContentHash.LooksLikeSha256(scoreHash));
                }
                catch (OperationCanceledException) { throw; }
                catch
                {
                    failures++;
                    result[bundle.BundleId] = new BundleProjection(scoreHash, md5Hash, keyCount, hasProjectedSha256);
                }
            }

            return result;
        }

        private readonly record struct BundleProjection(string? ScoreHash, string? Md5Hash, int? KeyCount, bool HasContentHash);

        private static void upsertBundle(Realm realm, RulesetInfo ruleset, BackbeatBundleEntry bundle, BundleProjection projection)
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
            bool scoreHashWasProjected = beatmap.Metadata.Tags?.Contains(score_hash_marker, StringComparison.Ordinal) == true;

            beatmap.Ruleset = ruleset;
            beatmap.BeatmapSet = null;

            if (isNew || previousHash != scoreHash || !scoreHashWasProjected)
            {
                if (scoreHashWasProjected)
                    rekeyScores(realm, beatmap, scoreHash);
                else
                    rekeyScores(realm, beatmap, scoreHash, bundle.BundleId);
            }

            if (projection.Md5Hash != null || isNew)
                beatmap.MD5Hash = projection.Md5Hash ?? string.Empty;

            beatmap.OnlineID = -1;
            beatmap.Status = BeatmapOnlineStatus.LocallyModified;
            beatmap.DifficultyName = string.IsNullOrWhiteSpace(bundle.Extension) ? "Backbeat" : bundle.Extension.ToUpperInvariant();

            if (projection.KeyCount.HasValue)
                beatmap.Difficulty.CircleSize = projection.KeyCount.Value;
            else if (isNew)
                beatmap.Difficulty.CircleSize = BmsChartKeyCounter.FALLBACK_KEY_COUNT;

            var markers = new List<string>();
            if (projection.KeyCount.HasValue || keyCountWasCounted)
                markers.Add(key_count_marker);
            if (projection.HasContentHash)
                markers.Add(score_hash_marker);
            beatmap.Metadata.Tags = BackbeatVirtualLibrary.CreateTag(bundle.BundleId, (int)beatmap.Difficulty.CircleSize,
                markers.Count == 0 ? null : string.Join(" ", markers));

            beatmap.BPM = 0;
            beatmap.Length = 0;
            beatmap.TotalObjectCount = -1;
            beatmap.EndTimeObjectCount = -1;
            string title = string.IsNullOrWhiteSpace(bundle.Description) ? bundle.BundleId : bundle.Description;
            beatmap.Metadata.Title = title;
            beatmap.Metadata.TitleUnicode = title;
            beatmap.Metadata.Artist = "Backbeat";
            beatmap.Metadata.ArtistUnicode = "Backbeat";
            beatmap.Metadata.Source = "Backbeat";
            beatmap.Metadata.AudioFile = string.Empty;
            beatmap.Metadata.BackgroundFile = string.Empty;
            beatmap.Metadata.PreviewTime = -1;
        }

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
