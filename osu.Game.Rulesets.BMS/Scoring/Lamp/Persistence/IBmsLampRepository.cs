// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence
{
    /// <summary>
    /// Storage adapter contract for the BMS lamp record set. Exists so the in-memory
    /// <see cref="BmsLampStore"/> stays oblivious to whether records live in SQLite, JSON,
    /// a remote service, or only in-process tests. All methods are expected to be safe to
    /// call from the gameplay/UI threads — implementations push slow I/O to a worker as needed.
    /// </summary>
    public interface IBmsLampRepository : IDisposable
    {
        /// <summary>
        /// Eagerly load every persisted record. Called once at attach time; the result is
        /// folded into the in-memory dictionary and never re-queried during normal operation.
        /// </summary>
        /// <remarks>
        /// Failures must not throw — implementations should log + return an empty collection
        /// so a corrupted store never blocks song-select from opening.
        /// </remarks>
        IReadOnlyCollection<BmsLampRecord> LoadAll();

        /// <summary>
        /// Persist a play record, merging it with any existing row for the same beatmap and play mode.
        /// </summary>
        /// <remarks>
        /// Repositories use the same merge rules as <see cref="BmsLampRecord.Merge"/> so separate stores
        /// cannot overwrite a better lamp, EX score, or minimum BP with an older result.
        /// </remarks>
        void Upsert(BmsLampRecord record);

        /// <summary>
        /// Optional delete; used by the future "clear lamp history" admin action. Implementations
        /// that don't support it can no-op.
        /// </summary>
        void Delete(Guid beatmapId);
    }
}
