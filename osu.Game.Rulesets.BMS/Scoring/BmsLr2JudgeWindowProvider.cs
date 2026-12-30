// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Configuration;

namespace osu.Game.Rulesets.BMS.Scoring
{
    internal static class BmsLr2JudgeWindowProvider
    {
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

        public static BmsJudgeWindows ForNote(int judgePercent)
            => ForNote(judgePercent, BmsJudgeWindowRates.DEFAULT);

        public static BmsJudgeWindows ForNote(int judgePercent, BmsJudgeWindowRates windowRates)
            => create(note_pg, note_gr, note_gd, judgePercent, windowRates);

        public static BmsJudgeWindows ForLongNoteEnd(int judgePercent)
            => ForLongNoteEnd(judgePercent, BmsJudgeWindowRates.DEFAULT);

        public static BmsJudgeWindows ForLongNoteEnd(int judgePercent, BmsJudgeWindowRates windowRates)
            => create(ln_end_pg, ln_end_gr, ln_end_gd, judgePercent, windowRates);

        public static bool IsRepeatedNoteEmptyPoor(double timeOffset, double earlyWindow)
            => timeOffset <= 0 && timeOffset > -earlyWindow;

        private static BmsJudgeWindows create(long pg, long gr, long gd, int judgePercent, BmsJudgeWindowRates windowRates)
        {
            long sPg = lr2JudgeScaling(pg, judgePercent);
            long sGr = lr2JudgeScaling(gr, judgePercent);
            long sGd = lr2JudgeScaling(gd, judgePercent);

            if (Math.Abs(sGd) > bad) sGd = bad;
            if (Math.Abs(sGr) > Math.Abs(sGd)) sGr = sGd;
            if (Math.Abs(sPg) > Math.Abs(sGr)) sPg = sGr;

            int pgRate = Math.Max(0, windowRates.PGreat);
            int grRate = Math.Max(0, windowRates.Great);
            int gdRate = Math.Max(0, windowRates.Good);

            // Follows lr2oraja JudgeProperty.JudgeWindowRule.createLR2 judgeWindowRate adjustment.
            sPg = sPg * pgRate / 100;
            if (Math.Abs(sPg) > bad) sPg = bad;

            sGr = sGr * grRate / 100;
            if (Math.Abs(sGr) > bad) sGr = bad;
            if (Math.Abs(sGr) < Math.Abs(sPg)) sGr = sPg;

            sGd = sGd * gdRate / 100;
            if (Math.Abs(sGd) > bad) sGd = bad;
            if (Math.Abs(sGd) < Math.Abs(sGr)) sGd = sGr;

            return new BmsJudgeWindows(
                BmsJudgeWindow.Symmetric(sPg / 1000.0),
                BmsJudgeWindow.Symmetric(sGr / 1000.0),
                BmsJudgeWindow.Symmetric(sGd / 1000.0),
                BmsJudgeWindow.Symmetric(bad / 1000.0),
                BmsJudgeWindow.Symmetric(bad / 1000.0),
                new BmsJudgeWindow(empty_poor_early / 1000.0, 0));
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
