// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Concurrent;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;

namespace osu.Game.Rulesets.BMS.Scoring.Lamp
{
    /// <summary>
    /// Process-wide lookup of best lamp, best EX score, and minimum BP (MINBP) per BMS beatmap.
    /// Indexed by both <see cref="BeatmapInfo.ID"/> and stable content hash (<see cref="BeatmapInfo.Hash"/>).
    /// </summary>
    public class BmsLampStore
    {
        private readonly ConcurrentDictionary<Guid, BmsLampRecord> bestByBeatmap = new ConcurrentDictionary<Guid, BmsLampRecord>();
        private readonly ConcurrentDictionary<string, BmsLampRecord> bestByContentHash = new ConcurrentDictionary<string, BmsLampRecord>(StringComparer.OrdinalIgnoreCase);

        private IBmsLampRepository? repository;

        public BmsLampStore(IBmsLampScheme scheme)
        {
            Scheme = scheme;
        }

        public IBmsLampScheme Scheme { get; }

        public void AttachRepository(IBmsLampRepository repo)
        {
            repository = repo ?? throw new ArgumentNullException(nameof(repo));

            try
            {
                var rows = repo.LoadAll();

                foreach (var row in rows)
                {
                    bestByBeatmap.AddOrUpdate(
                        row.BeatmapId,
                        row,
                        (_, existing) => mergeRecords(existing, row));

                    indexByContentHash(bestByBeatmap[row.BeatmapId]);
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

            if (bestByBeatmap.TryGetValue(beatmap.ID, out var byId))
                return byId.Lamp;

            if (!string.IsNullOrEmpty(beatmap.Hash) && bestByContentHash.TryGetValue(beatmap.Hash, out var byHash))
                return byHash.Lamp;

            return BmsClearLamp.NoPlay;
        }

        public BmsClearLamp GetLamp(Guid beatmapId)
            => bestByBeatmap.TryGetValue(beatmapId, out var record) ? record.Lamp : BmsClearLamp.NoPlay;

        public BmsClearLamp GetLampByContentHash(string? contentHash)
            => !string.IsNullOrEmpty(contentHash) && bestByContentHash.TryGetValue(contentHash, out var record)
                ? record.Lamp
                : BmsClearLamp.NoPlay;

        public bool TryGetRecord(Guid beatmapId, out BmsLampRecord record)
            => bestByBeatmap.TryGetValue(beatmapId, out record!);

        public bool TryGetRecord(BeatmapInfo? beatmap, out BmsLampRecord record)
        {
            record = default;

            if (beatmap == null)
                return false;

            if (bestByBeatmap.TryGetValue(beatmap.ID, out record))
                return true;

            if (!string.IsNullOrEmpty(beatmap.Hash) && bestByContentHash.TryGetValue(beatmap.Hash, out record))
                return true;

            return false;
        }

        public bool TryGetRecordByContentHash(string? contentHash, out BmsLampRecord record)
        {
            record = default;
            return !string.IsNullOrEmpty(contentHash) && bestByContentHash.TryGetValue(contentHash, out record);
        }

        public BmsClearLamp ReportPlay(BeatmapInfo? beatmap, BmsLampContext context)
        {
            var lamp = Scheme.ResolveLamp(context);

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
                ContentHash: contentHash);

            bool changed = false;

            BmsLampRecord stored = bestByBeatmap.AddOrUpdate(
                beatmap.ID,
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
                ContentHash: beatmap.Hash);

            bestByBeatmap[beatmap.ID] = record;
            indexByContentHash(record);
            persist(record);
        }

        public void Clear(bool alsoPersistent = false)
        {
            if (alsoPersistent && repository != null)
            {
                foreach (var id in bestByBeatmap.Keys)
                {
                    try
                    {
                        repository.Delete(id);
                    }
                    catch (Exception ex)
                    {
                        Logger.Log($"[BMS] Lamp store delete failed for {id}: {ex.Message}", LoggingTarget.Database, LogLevel.Important);
                    }
                }
            }

            bestByBeatmap.Clear();
            bestByContentHash.Clear();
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
                record.ContentHash,
                record,
                (_, existing) => mergeRecords(existing, record));
        }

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
                        BmsLampRecord latest = bestByBeatmap.GetValueOrDefault(id, record);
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
