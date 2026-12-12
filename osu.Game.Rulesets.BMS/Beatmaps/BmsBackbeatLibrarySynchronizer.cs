// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Models;
using osu.Game.Rulesets.BMS.Audio;
using Realms;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Projects installed Backbeat BMS bundles into Ez2Lazer's Realm library as external sets.
    /// Only lightweight metadata and a synthetic chart file reference are written; chart and asset
    /// bytes stay in Backbeat and are served by <see cref="BackbeatExternalResourceSource"/>.
    /// </summary>
    public static class BmsBackbeatLibrarySynchronizer
    {
        private const int batch_size = 200;

        /// <summary>
        /// Tag marking that <see cref="BeatmapInfo.Difficulty"/> was projected from the chart's BMS mode.
        /// Bump when the counting rules change so every row is rescanned once.
        /// </summary>
        private const string key_count_marker = "kcv2";

        private static readonly SemaphoreSlim sync_gate = new SemaphoreSlim(1, 1);
        private static bool autoSyncAttempted;

        public static async Task<BackbeatSyncResult> SynchronizeAsync(
            Storage storage,
            RealmAccess realm,
            RulesetInfo bmsRulesetInfo,
            IBackbeatContentSource source,
            bool force,
            CancellationToken cancellationToken,
            Action<double>? reportProgress = null)
        {
            if (!force && autoSyncAttempted)
                return BackbeatSyncResult.None;

            autoSyncAttempted = true;

            await sync_gate.WaitAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                return await Task.Run(() => synchronizeCore(storage, realm, bmsRulesetInfo, source, cancellationToken, reportProgress), cancellationToken)
                                 .ConfigureAwait(false);
            }
            finally
            {
                sync_gate.Release();
            }
        }

        public static async Task RemoveAllAsync(Storage storage, RealmAccess realm, CancellationToken cancellationToken = default)
        {
            await sync_gate.WaitAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                await Task.Run(() => removeAllCore(storage, realm), cancellationToken).ConfigureAwait(false);
                autoSyncAttempted = false;
            }
            finally
            {
                sync_gate.Release();
            }
        }

        private static BackbeatSyncResult synchronizeCore(
            Storage storage,
            RealmAccess realm,
            RulesetInfo bmsRulesetInfo,
            IBackbeatContentSource source,
            CancellationToken cancellationToken,
            Action<double>? reportProgress)
        {
            IReadOnlyList<BackbeatBundleEntry> bundles = source.EnumerateBmsBundles();
            var desired = new Dictionary<string, BackbeatBundleEntry>(StringComparer.Ordinal);

            foreach (BackbeatBundleEntry bundle in bundles)
            {
                if (!string.IsNullOrWhiteSpace(bundle.BundleId))
                    desired[bundle.BundleId] = bundle;
            }

            var realmFileStore = new RealmFileStore(realm, storage);
            int total = desired.Count;
            int keyCountFailures = 0;

            for (int start = 0; start < total; start += batch_size)
            {
                cancellationToken.ThrowIfCancellationRequested();

                List<BackbeatBundleEntry> batch = desired.Values.Skip(start).Take(batch_size).ToList();

                // Rows already projected by this version skip the chart scan entirely, so a library
                // whose metadata was repaired once does not reopen ~20k bundles on every launch.
                HashSet<string> alreadyCounted = findBundlesWithKeyCountMarker(realm, batch);

                // Chart bytes are read outside the Realm transaction: opening 200 bundles inside a write
                // would hold the transaction open across native I/O for no benefit.
                Dictionary<string, int> keyCounts = resolveKeyCounts(source, batch, alreadyCounted, cancellationToken, out int failures);
                keyCountFailures += failures;

                realm.Write(r =>
                {
                    RulesetInfo? managedRuleset = r.All<RulesetInfo>().FirstOrDefault(info => info.ShortName == bmsRulesetInfo.ShortName);

                    if (managedRuleset == null)
                        throw new InvalidOperationException("BMS ruleset is not available in realm.");

                    foreach (BackbeatBundleEntry bundle in batch)
                    {
                        int? keyCount = keyCounts.TryGetValue(bundle.BundleId, out int countedKeyCount) ? countedKeyCount : null;
                        upsertBundle(storage, realmFileStore, r, managedRuleset, bundle, keyCount);
                    }
                });

                reportProgress?.Invoke(total == 0 ? 1 : Math.Min(1, (double)(start + batch.Count) / total));
            }

            if (keyCountFailures > 0)
            {
                Logger.Log($"[BMS] Backbeat sync could not read chart key counts for {keyCountFailures} bundle(s); their existing values were kept.",
                    LoggingTarget.Runtime, LogLevel.Debug);
            }

            int removed = realm.Write(r => removeStaleSets(r, desired));
            reportProgress?.Invoke(1);

            return new BackbeatSyncResult(desired.Count, removed);
        }

        private static void removeAllCore(Storage storage, RealmAccess realm)
        {
            realm.Write(r =>
            {
                var toRemove = r.All<BeatmapSetInfo>()
                                .ToArray()
                                .Where(set => BackbeatVirtualLibrary.TryGetBundleId(set, out _))
                                .ToArray();

                foreach (BeatmapSetInfo set in toRemove)
                    removeSet(r, set);
            });
        }

        private static HashSet<string> findBundlesWithKeyCountMarker(RealmAccess realm, IReadOnlyList<BackbeatBundleEntry> batch)
        {
            return realm.Run(r =>
            {
                var result = new HashSet<string>(StringComparer.Ordinal);

                foreach (BackbeatBundleEntry bundle in batch)
                {
                    BeatmapSetInfo? set = r.Find<BeatmapSetInfo>(BackbeatVirtualLibrary.CreateSetId(bundle.BundleId));
                    BeatmapInfo? beatmap = set?.Beatmaps.FirstOrDefault(b => b.ID == BackbeatVirtualLibrary.CreateBeatmapId(bundle.BundleId));

                    if (beatmap?.Metadata.Tags?.Contains(key_count_marker, StringComparison.Ordinal) == true)
                        result.Add(bundle.BundleId);
                }

                return result;
            });
        }

        private static Dictionary<string, int> resolveKeyCounts(
            IBackbeatContentSource source,
            IReadOnlyList<BackbeatBundleEntry> batch,
            IReadOnlyCollection<string> alreadyCounted,
            CancellationToken cancellationToken,
            out int failures)
        {
            var result = new Dictionary<string, int>(batch.Count, StringComparer.Ordinal);
            failures = 0;

            foreach (BackbeatBundleEntry bundle in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (string.IsNullOrWhiteSpace(bundle.BundleId) || alreadyCounted.Contains(bundle.BundleId))
                    continue;

                try
                {
                    BackbeatBmsChart? chart = source.TryOpenChart(bundle.BundleId);

                    if (chart == null)
                    {
                        failures++;
                        continue;
                    }

                    result[bundle.BundleId] = BmsChartKeyCounter.CountLanes(chart.ChartData.Span, bundle.Extension);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    // A single unreadable bundle must not abort the whole library projection; the
                    // existing CircleSize is left untouched for it.
                    failures++;
                }
            }

            return result;
        }

        private static void upsertBundle(
            Storage storage,
            RealmFileStore realmFileStore,
            Realm realm,
            RulesetInfo managedRuleset,
            BackbeatBundleEntry bundle,
            int? keyCount)
        {
            string root = BackbeatVirtualLibrary.GetContentRoot(storage, bundle.BundleId);
            string chartFilename = BackbeatVirtualLibrary.GetChartFilename(bundle.BundleId, bundle.Extension);
            string syntheticHash = BmsPathKeys.ComputeRealmFileHash(Path.Combine(root, chartFilename));

            Guid setId = BackbeatVirtualLibrary.CreateSetId(bundle.BundleId);
            Guid beatmapId = BackbeatVirtualLibrary.CreateBeatmapId(bundle.BundleId);

            BeatmapSetInfo? set = realm.Find<BeatmapSetInfo>(setId);

            if (set == null)
            {
                set = new BeatmapSetInfo
                {
                    ID = setId,
                    DateAdded = DateTimeOffset.UtcNow,
                };
                realm.Add(set, update: true);
            }

            set.OnlineID = -1;
            set.DeletePending = false;
            set.Protected = false;
            set.Hash = BackbeatVirtualLibrary.CreateSetHash(storage, bundle.BundleId);
            set.ExternalContentRoot = root;
            set.HostingKind = BeatmapSetHostingKind.External;
            set.Status = BeatmapOnlineStatus.LocallyModified;

            RealmFile file = realmFileStore.RegisterExternalHash(syntheticHash, realm);
            RealmNamedFileUsage? usage = set.Files.FirstOrDefault(f => string.Equals(f.Filename, chartFilename, StringComparison.OrdinalIgnoreCase));

            if (usage == null)
                set.Files.Add(new RealmNamedFileUsage(file, chartFilename));
            else if (!string.Equals(usage.File.Hash, syntheticHash, StringComparison.Ordinal))
                usage.File = file;

            BeatmapInfo? beatmap = set.Beatmaps.FirstOrDefault(b => b.ID == beatmapId);
            bool isNewBeatmap = beatmap == null;

            if (beatmap == null)
            {
                beatmap = new BeatmapInfo(managedRuleset, new BeatmapDifficulty(), new BeatmapMetadata())
                {
                    ID = beatmapId,
                    BeatmapSet = set,
                };
                set.Beatmaps.Add(beatmap);
            }

            beatmap.Ruleset = managedRuleset;
            beatmap.BeatmapSet = set;
            beatmap.Hash = syntheticHash;
            beatmap.MD5Hash = string.Empty;
            beatmap.OnlineID = -1;
            beatmap.Status = BeatmapOnlineStatus.LocallyModified;
            beatmap.DifficultyName = string.IsNullOrWhiteSpace(bundle.Extension) ? "Backbeat" : bundle.Extension.ToUpperInvariant();

            // Key count drives the song-select variant label (e.g. [16K]) and the BMS ruleset KC
            // attribute. A chart that could not be read keeps its previous value and its tags, so the
            // next sync retries it; rows already projected by this version are left untouched.
            if (keyCount.HasValue)
            {
                beatmap.Difficulty.CircleSize = keyCount.Value;
                beatmap.Metadata.Tags = $"backbeat key{keyCount.Value} {key_count_marker}";
            }
            else if (isNewBeatmap)
            {
                beatmap.Difficulty.CircleSize = BmsChartKeyCounter.FALLBACK_KEY_COUNT;
                beatmap.Metadata.Tags = "backbeat";
            }

            beatmap.BPM = 0;
            beatmap.Length = 0;
            beatmap.TotalObjectCount = -1;
            beatmap.EndTimeObjectCount = -1;

            string title = string.IsNullOrWhiteSpace(bundle.Description)
                ? Path.GetFileNameWithoutExtension(chartFilename)
                : bundle.Description;

            beatmap.Metadata.Title = title;
            beatmap.Metadata.TitleUnicode = title;
            beatmap.Metadata.Artist = "Backbeat";
            beatmap.Metadata.ArtistUnicode = "Backbeat";
            beatmap.Metadata.Source = "Backbeat";
            beatmap.Metadata.AudioFile = string.Empty;
            beatmap.Metadata.BackgroundFile = string.Empty;
            beatmap.Metadata.PreviewTime = -1;
        }

        private static int removeStaleSets(Realm realm, IReadOnlyDictionary<string, BackbeatBundleEntry> desired)
        {
            var toRemove = realm.All<BeatmapSetInfo>()
                                .ToArray()
                                .Where(set => BackbeatVirtualLibrary.TryGetBundleId(set, out string bundleId) && !desired.ContainsKey(bundleId))
                                .ToArray();

            foreach (BeatmapSetInfo set in toRemove)
                removeSet(realm, set);

            return toRemove.Length;
        }

        private static void removeSet(Realm realm, BeatmapSetInfo set)
        {
            foreach (BeatmapInfo beatmap in set.Beatmaps.ToList())
            {
                realm.Remove(beatmap.Metadata);
                realm.Remove(beatmap);
            }

            realm.Remove(set);
        }
    }

    public readonly record struct BackbeatSyncResult(int Total, int Removed)
    {
        public static BackbeatSyncResult None => new BackbeatSyncResult(0, 0);

        public bool Changed => Total > 0 || Removed > 0;
    }
}
