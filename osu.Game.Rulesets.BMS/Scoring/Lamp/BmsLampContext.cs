// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Scoring.Lamp
{
    /// <summary>
    /// All inputs a <see cref="IBmsLampScheme"/> needs to decide which lamp a play
    /// earned, plus auxiliary LR2 play metrics (EX score, BP, final gauge).
    /// </summary>
    public readonly record struct BmsLampContext(
        bool HasPlayed,
        bool Cleared,
        BmsGaugeType Gauge,
        int MissCount,
        int GreatCount,
        int GoodCount,
        int BadCount,
        int PerfectGreatCount,
        int TotalNotes,
        bool UsedHighestJudgementWindow,
        int EmptyPoorCount = 0,
        double FinalGauge = 0)
    {
        /// <summary>Helper: chart had no input recorded (NoPlay).</summary>
        public static BmsLampContext NoPlay() => new BmsLampContext(
            HasPlayed: false,
            Cleared: false,
            Gauge: BmsGaugeType.Normal,
            MissCount: 0,
            GreatCount: 0,
            GoodCount: 0,
            BadCount: 0,
            PerfectGreatCount: 0,
            TotalNotes: 0,
            UsedHighestJudgementWindow: false);

        /// <summary>True if there were zero misses (beatoraja FC candidate).</summary>
        public bool IsFullCombo => MissCount == 0 && TotalNotes > 0;

        /// <summary>True if there were zero misses and zero BADs (LR2 Full Combo: BAD breaks combo).</summary>
        public bool IsLr2FullCombo => MissCount == 0 && BadCount == 0 && TotalNotes > 0;

        /// <summary>True if every judged note was the top tier (Perfect candidate).</summary>
        public bool IsAllPerfect => TotalNotes > 0 && PerfectGreatCount == TotalNotes;

        /// <summary>LR2 EX Score: PGREAT * 2 + GREAT.</summary>
        public int ExScore => PerfectGreatCount * 2 + GreatCount;

        /// <summary>LR2 BP (Bad + Poor): BAD + missed POOR + empty POOR.</summary>
        public int Bp => BadCount + MissCount + EmptyPoorCount;
    }
}
