// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Configuration;

namespace osu.Game.Rulesets.BMS.Scoring.Lamp.Persistence
{
    /// <summary>
    /// Single row of the BMS lamp &amp; best-metrics persistence table.
    /// Carries the canonical best lamp, best EX score, minimum BP (MINBP), gauge type,
    /// final gauge, and stable content hash so chart records survive path moves and
    /// never mix across different difficulties of the same song, and remain separate by play mode.
    /// </summary>
    public readonly record struct BmsLampRecord(
        Guid BeatmapId,
        BmsClearLamp Lamp,
        int MissCount,
        int GreatCount,
        int GoodCount,
        int BadCount,
        int PerfectGreatCount,
        int TotalNotes,
        long UpdatedAtUnixMs,
        BmsGaugeType GaugeType = BmsGaugeType.Normal,
        int BestExScore = 0,
        int MinBp = -1,
        double FinalGauge = 0,
        string ContentHash = "",
        BmsPlayMode PlayMode = BmsPlayMode.LR2)
    {
        internal BmsLampRecord Merge(BmsLampRecord incoming)
        {
            bool betterLamp = incoming.Lamp > Lamp;
            int bestExScore = Math.Max(BestExScore, incoming.BestExScore);
            long updatedAt = Math.Max(UpdatedAtUnixMs, incoming.UpdatedAtUnixMs);
            int minBp = MinBp < 0
                ? incoming.MinBp
                : incoming.MinBp < 0
                    ? MinBp
                    : Math.Min(MinBp, incoming.MinBp);
            string hash = !string.IsNullOrEmpty(incoming.ContentHash) ? incoming.ContentHash : ContentHash;

            if (betterLamp)
            {
                return incoming with
                {
                    BestExScore = bestExScore,
                    MinBp = minBp,
                    ContentHash = hash,
                    UpdatedAtUnixMs = updatedAt,
                };
            }

            if (bestExScore != BestExScore || minBp != MinBp || !string.Equals(hash, ContentHash, StringComparison.Ordinal) || updatedAt != UpdatedAtUnixMs)
            {
                return this with
                {
                    BestExScore = bestExScore,
                    MinBp = minBp,
                    ContentHash = hash,
                    UpdatedAtUnixMs = updatedAt,
                };
            }

            return this;
        }
    }
}
