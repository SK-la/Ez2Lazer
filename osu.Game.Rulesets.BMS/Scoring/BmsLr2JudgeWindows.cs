// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// LR2 judgement windows in milliseconds, ported from lr2oraja-endlessdream
    /// <c>JudgeProperty.LR2</c> and <c>JudgeWindowRule.createLR2</c> / <c>lr2JudgeScaling</c>.
    /// </summary>
    /// <remarks>
    /// Base windows (judge percentage 100 = EASY), microseconds in the reference:
    /// note PG/GR/GD/BD = 21000/60000/120000/200000, MS = {0, 1000000};
    /// long note end PG/GR/GD/BD = 120000/120000/120000/200000.
    /// PG, GR and GD follow the LR2 scaling curve; BD and MS are fixed.
    /// </remarks>
    public readonly struct BmsLr2JudgeWindows
    {
        /// <summary>PGREAT window (symmetric).</summary>
        public double Perfect { get; init; }

        /// <summary>GREAT window (symmetric).</summary>
        public double Great { get; init; }

        /// <summary>GOOD window (symmetric).</summary>
        public double Good { get; init; }

        /// <summary>BAD window (symmetric). Fixed at 200 ms in LR2.</summary>
        public double Bad { get; init; }

        /// <summary>Late POOR (missed note) boundary. In LR2 a note is missed once it passes the late BAD window.</summary>
        public double PoorLate { get; init; }

        /// <summary>Early empty POOR (KPOOR) recognition window. LR2 MS early side is 1000 ms.</summary>
        public double EmptyPoorEarly { get; init; }

        /// <summary>Late empty POOR window. LR2 MS late side is 0.</summary>
        public double EmptyPoorLate { get; init; }

        private static readonly long[][] lr2_scaling =
        {
            new long[] { 0, 0, 0, 0, 0 },
            new long[] { 0, 8000, 15000, 18000, 21000 }, // PGREAT
            new long[] { 0, 24000, 30000, 40000, 60000 }, // GREAT
            new long[] { 0, 40000, 60000, 100000, 120000 }, // GOOD
        };

        private const long note_pg = 21000;
        private const long note_gr = 60000;
        private const long note_gd = 120000;
        private const long ln_end_pg = 120000;
        private const long ln_end_gr = 120000;
        private const long ln_end_gd = 120000;
        private const long bad = 200000;
        private const long empty_poor_early = 1000000;

        public static BmsLr2JudgeWindows ForNote(int judgePercent) => create(note_pg, note_gr, note_gd, judgePercent);

        public static BmsLr2JudgeWindows ForLongNoteEnd(int judgePercent) => create(ln_end_pg, ln_end_gr, ln_end_gd, judgePercent);

        private static BmsLr2JudgeWindows create(long pg, long gr, long gd, int judgePercent)
        {
            long sPg = lr2JudgeScaling(pg, judgePercent);
            long sGr = lr2JudgeScaling(gr, judgePercent);
            long sGd = lr2JudgeScaling(gd, judgePercent);

            // correction if we exceed the bad windows (reference walks back from GOOD)
            if (Math.Abs(sGd) > bad) sGd = bad;
            if (Math.Abs(sGr) > Math.Abs(sGd)) sGr = sGd;
            if (Math.Abs(sPg) > Math.Abs(sGr)) sPg = sGr;

            return new BmsLr2JudgeWindows
            {
                Perfect = sPg / 1000.0,
                Great = sGr / 1000.0,
                Good = sGd / 1000.0,
                Bad = bad / 1000.0,
                PoorLate = bad / 1000.0,
                EmptyPoorEarly = empty_poor_early / 1000.0,
                EmptyPoorLate = 0,
            };
        }

        private static long lr2JudgeScaling(long baseValue, int judgerank)
        {
            long sign = 1;

            if (baseValue < 0)
            {
                baseValue = -baseValue;
                sign = -1;
            }

            if (judgerank >= 100)
                return sign * baseValue * judgerank / 100;

            if (judgerank < 0)
                judgerank = 0;

            const int last = 4;
            int judgeindex = judgerank / 25;
            int s = 0;

            while (s < lr2_scaling.Length && baseValue >= lr2_scaling[s][last])
                ++s;

            long n, d, x1, x2;

            if (s < lr2_scaling.Length)
            {
                n = baseValue - lr2_scaling[s - 1][last];
                d = lr2_scaling[s][last] - lr2_scaling[s - 1][last];
                x1 = d * lr2_scaling[s - 1][judgeindex] + n * (lr2_scaling[s][judgeindex] - lr2_scaling[s - 1][judgeindex]);
                x2 = d * lr2_scaling[s - 1][judgeindex + 1] + n * (lr2_scaling[s][judgeindex + 1] - lr2_scaling[s - 1][judgeindex + 1]);
            }
            else
            {
                n = baseValue;
                d = lr2_scaling[s - 1][last];
                x1 = n * lr2_scaling[s - 1][judgeindex];
                x2 = n * lr2_scaling[s - 1][judgeindex + 1];
            }

            return sign * (x1 + (judgerank - judgeindex * 25) * (x2 - x1) / 25) / d;
        }
    }
}
