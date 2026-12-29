// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Concurrent;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;

namespace osu.Game.Rulesets.BMS.Scoring.Lamp
{
    /// <summary>
    /// Process-wide lookup of best lamp, best EX score, and minimum BP (MINBP) per BMS beatmap and play mode.
    /// Indexed by both <see cref="BeatmapInfo.ID"/> and stable content hash (<see cref="BeatmapInfo.Hash"/>).
    /// </summary>
    public class BmsLampStore
    {
        private static readonly BmsPlayMode[] play_modes = Enum.GetValues<BmsPlayMode>();

        private readonly ConcurrentDictionary<(BmsPlayMode Mode, Guid BeatmapId), BmsLampRecord> bestByBeatmap = new ConcurrentDictionary<(BmsPlayMode, Guid), BmsLampRecord>();
        private readonly ConcurrentDictionary<string, BmsLampRecord> bestByContentHash = new ConcurrentDictionary<string, BmsLampRecord>(StringComparer.OrdinalIgnoreCase);

        private IBmsLampRepository? repository;

        public BmsLampStore(IBmsLampScheme scheme)
        {
            Scheme = scheme;
        }

        public IBmsLampScheme Scheme { get; }

        /// <summary>
        /// Wire up a persistence backend. Loads every persisted record into memory synchronously.
        /// </summary>
        /// <remarks>
        /// The repository is authoritative: rebinding (for example when the storage is switched) drops
        /// records loaded from the previous repository instead of merging them into the new one.
        /// </remarks>
        public void AttachRepository(IBmsLampRepository repo)
        {
            ArgumentNullException.ThrowIfNull(repo);

            try
            {
                var rows = repo.LoadAll();

                lock (persistLock)
                {
                    repository = repo;
                    bestByBeatmap.Clear();
                    bestByContentHash.Clear();

                    foreach (var row in rows)
                    {
                        bestByBeatmap.AddOrUpdate(
                            (row.PlayMode, row.BeatmapId),
                            row,
                            (_, existing) => mergeRecords(existing, row));

                        indexByContentHash(bestByBeatmap[(row.PlayMode, row.BeatmapId)]);
                    }
                }

                Logger.Log($"[BMS] Lamp store attached: loaded {rows.Count} record(s).", LoggingTarget.Database, LogLevel.Debug);
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Lamp store attach failed: {ex.Message}", LoggingTarget.Database, LogLevel.Important);
            }
        }

        public BmsClearLamp GetLamp(BeatmapInfo? beatmap)
        {
            if (beatmap == null)
                return BmsClearLamp.NoPlay;

            if (TryGetRecord(beatmap.ID, out BmsLampRecord byId))
                return byId.Lamp;

            if (TryGetRecordByContentHash(beatmap.Hash, out BmsLampRecord byHash))
                return byHash.Lamp;

            return BmsClearLamp.NoPlay;
        }

        public BmsClearLamp GetLamp(Guid beatmapId)
            => TryGetRecord(beatmapId, out BmsLampRecord record) ? record.Lamp : BmsClearLamp.NoPlay;

        public BmsClearLamp GetLamp(Guid beatmapId, BmsPlayMode mode)
            => bestByBeatmap.TryGetValue((mode, beatmapId), out var record) ? record.Lamp : BmsClearLamp.NoPlay;

        public BmsClearLamp GetLampByContentHash(string? contentHash)
            => TryGetRecordByContentHash(contentHash, out BmsLampRecord record) ? record.Lamp : BmsClearLamp.NoPlay;

        public BmsClearLamp GetLampByContentHash(string? contentHash, BmsPlayMode mode)
            => !string.IsNullOrEmpty(contentHash) && bestByContentHash.TryGetValue(contentHashKey(contentHash, mode), out var record)
                ? record.Lamp
                : BmsClearLamp.NoPlay;

        public bool TryGetRecord(Guid beatmapId, out BmsLampRecord record)
        {
            record = default;
            bool found = false;

            foreach (BmsPlayMode mode in play_modes)
            {
                if (!bestByBeatmap.TryGetValue((mode, beatmapId), out BmsLampRecord candidate))
                    continue;

                if (!found || isBetter(candidate, record))
                {
                    record = candidate;
                    found = true;
                }
            }

            return found;
        }

        public bool TryGetRecord(Guid beatmapId, BmsPlayMode mode, out BmsLampRecord record)
            => bestByBeatmap.TryGetValue((mode, beatmapId), out record!);

        public bool TryGetRecord(BeatmapInfo? beatmap, out BmsLampRecord record)
        {
            record = default;

            if (beatmap == null)
                return false;

            if (TryGetRecord(beatmap.ID, out record))
                return true;

            return TryGetRecordByContentHash(beatmap.Hash, out record);
        }

        public bool TryGetRecordByContentHash(string? contentHash, out BmsLampRecord record)
        {
            record = default;

            if (string.IsNullOrEmpty(contentHash))
                return false;

            bool found = false;

            foreach (BmsPlayMode mode in play_modes)
            {
                if (!bestByContentHash.TryGetValue(contentHashKey(contentHash, mode), out BmsLampRecord candidate))
                    continue;

                if (!found || isBetter(candidate, record))
                {
                    record = candidate;
                    found = true;
                }
            }

            return found;
        }

        public bool TryGetRecordByContentHash(string? contentHash, BmsPlayMode mode, out BmsLampRecord record)
        {
            record = default;
            return !string.IsNullOrEmpty(contentHash) && bestByContentHash.TryGetValue(contentHashKey(contentHash, mode), out record);
        }

        public BmsClearLamp ReportPlay(BeatmapInfo? beatmap, BmsLampContext context, BmsPlayMode? playMode = null)
        {
            BmsPlayMode mode = playMode ?? BmsPlayMode.LR2;
            var lamp = Scheme.ResolveLamp(context, mode);

            if (beatmap == null)
                return lamp;

            string contentHash = beatmap.Hash;
            int exScore = context.ExScore;
            int bp = context.Bp;

            var candidate = new BmsLampRecord(
                BeatmapId: beatmap.ID,
                Lamp: lamp,
                MissCount: context.MissCount,
                GreatCount: context.GreatCount,
                GoodCount: context.GoodCount,
                BadCount: context.BadCount,
                PerfectGreatCount: context.PerfectGreatCount,
                TotalNotes: context.TotalNotes,
                UpdatedAtUnixMs: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                GaugeType: context.Gauge,
                BestExScore: exScore,
                MinBp: bp,
                FinalGauge: context.FinalGauge,
                ContentHash: contentHash,
                PlayMode: mode);

            bool changed = false;

            BmsLampRecord stored = bestByBeatmap.AddOrUpdate(
                (mode, beatmap.ID),
                _ =>
                {
                    changed = true;
                    return candidate;
                },
                (_, existing) =>
                {
                    BmsLampRecord merged = mergeRecords(existing, candidate);
                    if (merged != existing)
                        changed = true;
                    return merged;
                });

            indexByContentHash(stored);

            if (changed)
                persist(stored);

            return lamp;
        }

        public void SetLamp(BeatmapInfo? beatmap, BmsClearLamp lamp)
            => SetLamp(beatmap, lamp, BmsPlayMode.LR2);

        public void SetLamp(BeatmapInfo? beatmap, BmsClearLamp lamp, BmsPlayMode mode)
        {
            if (beatmap == null)
                return;

            var record = new BmsLampRecord(
                BeatmapId: beatmap.ID,
                Lamp: lamp,
                MissCount: 0,
                GreatCount: 0,
                GoodCount: 0,
                BadCount: 0,
                PerfectGreatCount: 0,
                TotalNotes: 0,
                UpdatedAtUnixMs: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                ContentHash: beatmap.Hash,
                PlayMode: mode);

            string? previousHash = bestByBeatmap.TryGetValue((mode, beatmap.ID), out var previous) ? previous.ContentHash : null;

            bestByBeatmap[(mode, beatmap.ID)] = record;

            // SetLamp pins the lamp, including a downgrade, so the content-hash index is rebuilt from the
            // ID entries instead of being merged (which would keep an older higher lamp).
            rebuildContentHashIndex(mode, previousHash);
            rebuildContentHashIndex(mode, record.ContentHash);
            persist(record);
        }

        public void Clear(bool alsoPersistent = false)
        {
            // Serialised with background persists so a queued upsert cannot run between the delete and the clear.
            lock (persistLock)
            {
                if (alsoPersistent && repository != null)
                {
                    foreach (var key in bestByBeatmap.Keys)
                    {
                        try
                        {
                            repository.Delete(key.BeatmapId);
                        }
                        catch (Exception ex)
                        {
                            Logger.Log($"[BMS] Lamp store delete failed for {key.BeatmapId}: {ex.Message}", LoggingTarget.Database, LogLevel.Important);
                        }
                    }
                }

                bestByBeatmap.Clear();
                bestByContentHash.Clear();
            }
        }

        private static BmsLampRecord mergeRecords(BmsLampRecord existing, BmsLampRecord incoming)
        {
            bool betterLamp = (int)incoming.Lamp > (int)existing.Lamp;
            int bestExScore = Math.Max(existing.BestExScore, incoming.BestExScore);
            int minBp = existing.MinBp < 0
                ? incoming.MinBp
                : incoming.MinBp < 0
                    ? existing.MinBp
                    : Math.Min(existing.MinBp, incoming.MinBp);
            string hash = !string.IsNullOrEmpty(incoming.ContentHash) ? incoming.ContentHash : existing.ContentHash;

            if (betterLamp)
            {
                return incoming with
                {
                    BestExScore = bestExScore,
                    MinBp = minBp,
                    ContentHash = hash,
                };
            }

            if (bestExScore != existing.BestExScore || minBp != existing.MinBp || !string.Equals(hash, existing.ContentHash, StringComparison.Ordinal))
            {
                return existing with
                {
                    BestExScore = bestExScore,
                    MinBp = minBp,
                    ContentHash = hash,
                    UpdatedAtUnixMs = Math.Max(existing.UpdatedAtUnixMs, incoming.UpdatedAtUnixMs),
                };
            }

            return existing;
        }

        private void indexByContentHash(BmsLampRecord record)
        {
            if (string.IsNullOrEmpty(record.ContentHash))
                return;

            bestByContentHash.AddOrUpdate(
                contentHashKey(record.ContentHash, record.PlayMode),
                record,
                (_, existing) => mergeRecords(existing, record));
        }

        /// <summary>
        /// Recomputes the content-hash entry for <paramref name="contentHash"/> from the current ID entries.
        /// </summary>
        private void rebuildContentHashIndex(BmsPlayMode mode, string? contentHash)
        {
            if (string.IsNullOrEmpty(contentHash))
                return;

            BmsLampRecord? merged = null;

            foreach (var record in bestByBeatmap.Values)
            {
                if (record.PlayMode == mode && string.Equals(record.ContentHash, contentHash, StringComparison.OrdinalIgnoreCase))
                    merged = merged == null ? record : mergeRecords(merged.Value, record);
            }

            string key = contentHashKey(contentHash, mode);

            if (merged == null)
                bestByContentHash.TryRemove(key, out _);
            else
                bestByContentHash[key] = merged.Value;
        }

        private static string contentHashKey(string contentHash, BmsPlayMode mode) => $"{(int)mode}:{contentHash}";

        private static bool isBetter(BmsLampRecord candidate, BmsLampRecord current)
            => candidate.Lamp > current.Lamp || candidate.Lamp == current.Lamp && candidate.BestExScore > current.BestExScore;

        private readonly Lock persistLock = new Lock();

        private void persist(BmsLampRecord record)
        {
            var repo = repository;
            if (repo == null)
                return;

            Guid id = record.BeatmapId;

            Task.Run(() =>
            {
                try
                {
                    lock (persistLock)
                    {
                        // Skip records removed by Clear, or queued before the store was rebound to another repository.
                        if (!ReferenceEquals(repository, repo))
                            return;

                        if (!bestByBeatmap.TryGetValue((record.PlayMode, id), out BmsLampRecord latest))
                            return;

                        repo.Upsert(latest);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Log($"[BMS] Lamp store persist failed for {id}: {ex.Message}", LoggingTarget.Database, LogLevel.Important);
                }
            });
        }
    }
}
