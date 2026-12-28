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
        bool Cleared,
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
        private static readonly ConcurrentDictionary<string, BmsPlayOutcome> by_key = new ConcurrentDictionary<string, BmsPlayOutcome>(StringComparer.Ordinal);

        public static void Record(ScoreInfo score, BmsPlayOutcome outcome)
        {
            string key = buildKey(score);
            if (!string.IsNullOrEmpty(key))
                by_key[key] = outcome;
        }

        public static bool TryGet(ScoreInfo score, out BmsPlayOutcome outcome)
        {
            string key = buildKey(score);
            if (!string.IsNullOrEmpty(key) && by_key.TryGetValue(key, out outcome))
                return true;

            outcome = default;
            return false;
        }

        public static void Clear() => by_key.Clear();

        private static string buildKey(ScoreInfo score)
        {
            string hash = score.BeatmapHash ?? score.BeatmapInfo?.Hash ?? string.Empty;
            if (string.IsNullOrEmpty(hash))
                return string.Empty;

            return $"{hash}|{score.TotalScore}|{score.MaxCombo}|{score.Date.ToUnixTimeSeconds()}";
        }
    }
}
