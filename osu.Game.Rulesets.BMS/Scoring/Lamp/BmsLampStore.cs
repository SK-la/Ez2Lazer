// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence;

namespace osu.Game.Rulesets.BMS.Scoring.Lamp
{
    /// <summary>
    /// In-memory lookup of best lamp, EX score, and minimum BP per beatmap and play mode.
    /// Records can also be found by stable content hash after a chart is reimported.
    /// </summary>
    public class BmsLampStore
    {
        private static readonly BmsPlayMode[] play_modes = Enum.GetValues<BmsPlayMode>();

        private readonly Lock storeLock = new Lock();

        private Dictionary<(BmsPlayMode Mode, Guid BeatmapId), BmsLampRecord> bestByBeatmap = new Dictionary<(BmsPlayMode, Guid), BmsLampRecord>();
        private Dictionary<string, BmsLampRecord> bestByContentHash = new Dictionary<string, BmsLampRecord>(StringComparer.OrdinalIgnoreCase);

        private IBmsLampRepository? repository;

        /// <summary>
        /// Incremented whenever the in-memory records change, so derived projections can skip rebuilding.
        /// </summary>
        public int Version { get; private set; }

        /// <summary>
        /// Wire up a persistence backend. Loads every persisted record into memory synchronously.
        /// </summary>
        /// <remarks>
        /// The repository is authoritative. Rebinding drops records loaded from the previous repository.
        /// </remarks>
        public void AttachRepository(IBmsLampRepository repo)
        {
            ArgumentNullException.ThrowIfNull(repo);

            try
            {
                lock (storeLock)
                {
                    var recordsByBeatmap = new Dictionary<(BmsPlayMode, Guid), BmsLampRecord>();

                    foreach (var row in repo.LoadAll())
                    {
                        var key = (row.PlayMode, row.BeatmapId);

                        if (recordsByBeatmap.TryGetValue(key, out var existing))
                            recordsByBeatmap[key] = existing.Merge(row);
                        else
                            recordsByBeatmap.Add(key, row);
                    }

                    var recordsByContentHash = new Dictionary<string, BmsLampRecord>(StringComparer.OrdinalIgnoreCase);

                    foreach (var record in recordsByBeatmap.Values)
                        mergeByContentHash(recordsByContentHash, record);

                    repository = repo;
                    bestByBeatmap = recordsByBeatmap;
                    bestByContentHash = recordsByContentHash;
                    Version++;

                    Logger.Log($"[BMS] Lamp store attached: loaded {recordsByBeatmap.Count} record(s).", LoggingTarget.Database, LogLevel.Debug);
                }
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Lamp store attach failed: {ex.Message}", LoggingTarget.Database, LogLevel.Important);
            }
        }

        public BmsClearLamp GetLamp(BeatmapInfo? beatmap)
            => TryGetRecord(beatmap, out var record) ? record.Lamp : BmsClearLamp.NoPlay;

        public BmsClearLamp GetLamp(Guid beatmapId)
            => TryGetRecord(beatmapId, out var record) ? record.Lamp : BmsClearLamp.NoPlay;

        public BmsClearLamp GetLamp(Guid beatmapId, BmsPlayMode mode)
        {
            lock (storeLock)
                return bestByBeatmap.TryGetValue((mode, beatmapId), out var record) ? record.Lamp : BmsClearLamp.NoPlay;
        }

        public BmsClearLamp GetLampByContentHash(string? contentHash)
            => TryGetRecordByContentHash(contentHash, out var record) ? record.Lamp : BmsClearLamp.NoPlay;

        public BmsClearLamp GetLampByContentHash(string? contentHash, BmsPlayMode mode)
            => TryGetRecordByContentHash(contentHash, mode, out var record) ? record.Lamp : BmsClearLamp.NoPlay;

        public bool TryGetRecord(Guid beatmapId, out BmsLampRecord record)
        {
            lock (storeLock)
                return tryGetBestRecord(beatmapId, out record);
        }

        public bool TryGetRecord(Guid beatmapId, BmsPlayMode mode, out BmsLampRecord record)
        {
            lock (storeLock)
                return bestByBeatmap.TryGetValue((mode, beatmapId), out record);
        }

        public bool TryGetRecord(BeatmapInfo? beatmap, out BmsLampRecord record)
        {
            lock (storeLock)
            {
                record = default;

                if (beatmap == null)
                    return false;

                return tryGetBestRecord(beatmap.ID, out record) || tryGetBestRecordByContentHash(beatmap.Hash, out record);
            }
        }

        public bool TryGetRecordByContentHash(string? contentHash, out BmsLampRecord record)
        {
            lock (storeLock)
                return tryGetBestRecordByContentHash(contentHash, out record);
        }

        public bool TryGetRecordByContentHash(string? contentHash, BmsPlayMode mode, out BmsLampRecord record)
        {
            lock (storeLock)
            {
                record = default;
                return !string.IsNullOrEmpty(contentHash) && bestByContentHash.TryGetValue(contentHashKey(contentHash, mode), out record);
            }
        }

        public BmsClearLamp ReportPlay(BeatmapInfo? beatmap, BmsLampContext context, BmsPlayMode playMode = BmsPlayMode.LR2)
        {
            var lamp = BmsLampRules.ResolveLamp(context, playMode);

            if (beatmap == null)
                return lamp;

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
                BestExScore: context.ExScore,
                MinBp: context.Bp,
                FinalGauge: context.FinalGauge,
                ContentHash: beatmap.Hash,
                PlayMode: playMode);

            BmsLampRecord stored;
            IBmsLampRepository? repo;

            lock (storeLock)
            {
                var key = (playMode, beatmap.ID);
                bool changed;
                string? previousHash = null;

                if (bestByBeatmap.TryGetValue(key, out var existing))
                {
                    previousHash = existing.ContentHash;
                    stored = existing.Merge(candidate);
                    changed = stored != existing;
                }
                else
                {
                    stored = candidate;
                    changed = true;
                }

                if (!changed)
                    return lamp;

                bestByBeatmap[key] = stored;
                updateContentHashIndex(playMode, previousHash, stored.ContentHash);
                repo = repository;
                Version++;
            }

            if (repo != null)
                persist(stored, repo);

            return lamp;
        }

        public void Clear(bool alsoPersistent = false)
        {
            lock (storeLock)
            {
                if (alsoPersistent && repository != null)
                {
                    var deletedBeatmapIds = new HashSet<Guid>();

                    foreach (var key in bestByBeatmap.Keys)
                    {
                        if (!deletedBeatmapIds.Add(key.BeatmapId))
                            continue;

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
                Version++;
            }
        }

        private bool tryGetBestRecord(Guid beatmapId, out BmsLampRecord record)
        {
            record = default;
            bool found = false;

            foreach (BmsPlayMode mode in play_modes)
            {
                if (!bestByBeatmap.TryGetValue((mode, beatmapId), out var candidate))
                    continue;

                if (!found || isBetter(candidate, record))
                {
                    record = candidate;
                    found = true;
                }
            }

            return found;
        }

        private bool tryGetBestRecordByContentHash(string? contentHash, out BmsLampRecord record)
        {
            record = default;

            if (string.IsNullOrEmpty(contentHash))
                return false;

            bool found = false;

            foreach (BmsPlayMode mode in play_modes)
            {
                if (!bestByContentHash.TryGetValue(contentHashKey(contentHash, mode), out var candidate))
                    continue;

                if (!found || isBetter(candidate, record))
                {
                    record = candidate;
                    found = true;
                }
            }

            return found;
        }

        private void updateContentHashIndex(BmsPlayMode mode, string? previousHash, string? currentHash)
        {
            if (!string.Equals(previousHash, currentHash, StringComparison.OrdinalIgnoreCase))
                rebuildContentHashIndex(mode, previousHash);

            rebuildContentHashIndex(mode, currentHash);
        }

        private void rebuildContentHashIndex(BmsPlayMode mode, string? contentHash)
        {
            if (string.IsNullOrEmpty(contentHash))
                return;

            BmsLampRecord? merged = null;

            foreach (var record in bestByBeatmap.Values)
            {
                if (record.PlayMode != mode || !string.Equals(record.ContentHash, contentHash, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (merged.HasValue)
                    merged = merged.Value.Merge(record);
                else
                    merged = record;
            }

            string key = contentHashKey(contentHash, mode);

            if (merged == null)
                bestByContentHash.Remove(key);
            else
                bestByContentHash[key] = merged.Value;
        }

        private static void mergeByContentHash(Dictionary<string, BmsLampRecord> records, BmsLampRecord record)
        {
            if (string.IsNullOrEmpty(record.ContentHash))
                return;

            string key = contentHashKey(record.ContentHash, record.PlayMode);

            if (records.TryGetValue(key, out var existing))
                records[key] = existing.Merge(record);
            else
                records.Add(key, record);
        }

        private static string contentHashKey(string contentHash, BmsPlayMode mode) => $"{(int)mode}:{contentHash}";

        private static bool isBetter(BmsLampRecord candidate, BmsLampRecord current)
            => candidate.Lamp > current.Lamp || candidate.Lamp == current.Lamp && candidate.BestExScore > current.BestExScore;

        private void persist(BmsLampRecord record, IBmsLampRepository repo)
        {
            var key = (record.PlayMode, record.BeatmapId);

            Task.Run(() =>
            {
                try
                {
                    lock (storeLock)
                    {
                        if (!ReferenceEquals(repository, repo) || !bestByBeatmap.TryGetValue(key, out var latest))
                            return;

                        repo.Upsert(latest);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Log($"[BMS] Lamp store persist failed for {record.BeatmapId}: {ex.Message}", LoggingTarget.Database, LogLevel.Important);
                }
            });
        }
    }
}
