// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Concurrent;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    public readonly record struct BmsPlayOutcome(
        BmsPlayMode Mode,
        BmsGaugeType GaugeType,
        double FinalGauge,
        BmsClearLamp Lamp,
        int ExScore,
        int MaxExScore,
        int Bp);

    /// <summary>
    /// Lightweight process-local cache linking a just-finished BMS <see cref="ScoreInfo"/> to its
    /// gauge state and clear/fail outcome so the shared Results screen can render LR2 gauge &amp; clear status
    /// without modifying <c>osu.Game</c>.
    /// </summary>
    public static class BmsPlayOutcomeCache
    {
        /// <summary>
        /// Upper bound on retained plays. Results only needs the plays that just finished, so the
        /// oldest entries are dropped once the cache is full instead of growing for the whole session.
        /// </summary>
        private const int max_entries = 64;

        private static readonly ConcurrentDictionary<Guid, BmsPlayOutcome> by_score_id = new ConcurrentDictionary<Guid, BmsPlayOutcome>();
        private static readonly ConcurrentQueue<Guid> insertion_order = new ConcurrentQueue<Guid>();

        /// <summary>
        /// Keyed by <see cref="ScoreInfo.ID"/>, which is assigned when the score is created and preserved by
        /// <see cref="ScoreInfo.DeepClone"/>, so the clone passed to results resolves to the recorded play.
        /// </summary>
        public static void Record(ScoreInfo score, BmsPlayOutcome outcome)
        {
            Guid id = score.ID;

            if (by_score_id.TryAdd(id, outcome))
                insertion_order.Enqueue(id);
            else
                by_score_id[id] = outcome;

            while (by_score_id.Count > max_entries && insertion_order.TryDequeue(out Guid oldest))
                by_score_id.TryRemove(oldest, out _);
        }

        public static bool TryGet(ScoreInfo score, out BmsPlayOutcome outcome)
            => by_score_id.TryGetValue(score.ID, out outcome);

        public static void Clear()
        {
            by_score_id.Clear();
            insertion_order.Clear();
        }
    }
}
