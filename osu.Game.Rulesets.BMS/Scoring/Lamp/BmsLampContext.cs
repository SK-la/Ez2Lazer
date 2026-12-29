// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring.Lamp
{
    /// <summary>
    /// Judgements and gauge state from one completed BMS play.
    /// </summary>
    public readonly record struct BmsLampContext(
        bool Cleared,
        BmsGaugeType Gauge,
        int MissCount,
        int GreatCount,
        int GoodCount,
        int BadCount,
        int PerfectGreatCount,
        int TotalNotes,
        int EmptyPoorCount = 0,
        double FinalGauge = 0)
    {
        /// <summary>True if every chart note kept combo. LR2 BAD and MISS break combo, while empty POOR does not.</summary>
        public bool IsLr2FullCombo => MissCount == 0 && BadCount == 0 && TotalNotes > 0;

        /// <summary>LR2 EX Score: PGREAT * 2 + GREAT.</summary>
        public int ExScore => PerfectGreatCount * 2 + GreatCount;

        /// <summary>LR2 BP (Bad + Poor): BAD + missed POOR + empty POOR.</summary>
        public int Bp => BadCount + MissCount + EmptyPoorCount;

        /// <summary>
        /// Creates the lamp context from the score statistics and gauge state collected by gameplay.
        /// </summary>
        public static BmsLampContext FromStatistics(IReadOnlyDictionary<HitResult, int> statistics, bool cleared, BmsGaugeType gauge, double finalGauge = 0)
        {
            return new BmsLampContext(
                Cleared: cleared,
                Gauge: gauge,
                MissCount: BmsLr2ScoreMetrics.GetCount(statistics, HitResult.Miss),
                GreatCount: BmsLr2ScoreMetrics.GetCount(statistics, HitResult.Great),
                GoodCount: BmsLr2ScoreMetrics.GetCount(statistics, HitResult.Good) + BmsLr2ScoreMetrics.GetCount(statistics, HitResult.Ok),
                BadCount: BmsLr2ScoreMetrics.GetCount(statistics, HitResult.Meh),
                PerfectGreatCount: BmsLr2ScoreMetrics.GetCount(statistics, HitResult.Perfect),
                TotalNotes: BmsLr2ScoreMetrics.ComputeJudgedNotes(statistics),
                EmptyPoorCount: BmsLr2ScoreMetrics.GetCount(statistics, HitResult.Poor),
                FinalGauge: finalGauge);
        }
    }
}
