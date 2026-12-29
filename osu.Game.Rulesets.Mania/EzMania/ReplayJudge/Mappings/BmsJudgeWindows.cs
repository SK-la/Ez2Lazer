// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings
{
    public enum BmsJudgeStyle
    {
        Lr2,
        Iidx,
    }

    public enum IidxInputType
    {
        Key,
        SinglePlayScratch,
        DoublePlayScratch,
    }

    /// <summary>
    /// LR2 / IIDX windows shared by mania and BMS. All times use milliseconds.
    /// IIDX values come from the original 60 Hz frame thresholds converted by t = F * 1000 / 60 + 0.25 ms,
    /// rounded to 0.001 ms, and compared continuously rather than frame-quantised.
    /// </summary>
    public readonly struct BmsJudgeWindows
    {
        private static readonly int[,] lr2_windows =
        {
            { 0, 8000, 15000, 18000, 21000 },
            { 0, 24000, 30000, 40000, 60000 },
            { 0, 40000, 60000, 100000, 120000 },
        };

        // The new implementation keeps the old frame-derived result boundaries as millisecond values:
        // t = frame * 1000 / 60 + 0.25 ms, rounded to 0.001 ms.
        // Key frames [-15,-7,-2,-1,0,1,2,7,15] become the first row below;
        // SP/DP scratch use [-17,-9,-4,-1,0,1,4,9,17] and [-19,-11,-6,-1,0,1,6,11,19].
        // Gameplay compares the signed millisecond offset directly; it intentionally does not
        // recreate the original game's frame counter or input sampling loop.
        private const double iidxSearchEarlyMs = 350.000;
        private const double iidxSearchLateMs = 250.000;

        private static readonly double[][] iidx_thresholds_ms =
        {
            new[] { -249.750, -116.417, -33.083, -16.417, 0.250, 16.917, 33.583, 116.917, 250.250 },
            new[] { -283.083, -149.750, -66.417, -16.417, 0.250, 16.917, 66.917, 150.250, 283.583 },
            new[] { -316.417, -183.083, -99.750, -16.417, 0.250, 16.917, 100.250, 183.583, 316.917 },
        };

        public BmsJudgeStyle Style { get; }
        public double Perfect { get; }
        public double Great { get; }
        public double Good { get; }
        public double Bad { get; }
        public double SearchEarly { get; }
        public double MissLate { get; }

        private readonly double thresholdShift;
        private readonly double[]? iidxThresholds;
        private readonly double iidxThresholdMultiplier;

        private BmsJudgeWindows(BmsJudgeStyle style, double perfect, double great, double good, double bad,
                                double searchEarly, double missLate, double thresholdShift, double[]? iidxThresholds = null,
                                double iidxThresholdMultiplier = 1)
        {
            Style = style;
            Perfect = perfect;
            Great = great;
            Good = good;
            Bad = bad;
            SearchEarly = searchEarly;
            MissLate = missLate;
            this.thresholdShift = thresholdShift;
            this.iidxThresholds = iidxThresholds;
            this.iidxThresholdMultiplier = iidxThresholdMultiplier;
        }

        public static int ResolveLr2Rank(int rank) => rank switch
        {
            0 => 25,
            1 => 50,
            2 => 75,
            3 => 100,
            4 => 75,
            _ => 75,
        };

        public static BmsJudgeWindows ForLr2Rank(int rank)
            => ForLr2Percentage(ResolveLr2Rank(rank));

        /// <summary>
        /// Creates unscaled LR2 windows from an already-resolved percentage. Standard BMS
        /// ranks use <see cref="ForLr2Rank"/>; rank 4 deliberately maps to Normal (75%).
        /// </summary>
        public static BmsJudgeWindows ForLr2Percentage(int percentage)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(percentage);
            return new BmsJudgeWindows(BmsJudgeStyle.Lr2,
                scaleLr2(0, percentage), scaleLr2(1, percentage), scaleLr2(2, percentage),
                200, 1000, 200, 0);
        }

        public static BmsJudgeWindows ForIidx(IidxInputType inputType = IidxInputType.Key)
        {
            if (!Enum.IsDefined(inputType))
                throw new ArgumentOutOfRangeException(nameof(inputType));

            int profileIndex = (int)inputType;
            double[] thresholds = iidx_thresholds_ms[profileIndex];

            return new BmsJudgeWindows(BmsJudgeStyle.Iidx,
                thresholds[5], thresholds[6], thresholds[7], thresholds[8],
                iidxSearchEarlyMs, iidxSearchLateMs, 0.25, thresholds);
        }

        /// <summary>
        /// Applies mania's speed / difficulty window multiplier once, including the IIDX
        /// threshold shift and search bounds. The original value remains unchanged; threshold arrays
        /// are shared and the multiplier is stored as a scalar to avoid per-object array allocations.
        /// </summary>
        public BmsJudgeWindows WithMultiplier(double multiplier)
        {
            if (!double.IsFinite(multiplier) || multiplier <= 0)
                throw new ArgumentOutOfRangeException(nameof(multiplier));

            return new BmsJudgeWindows(Style, Perfect * multiplier, Great * multiplier,
                Good * multiplier, Bad * multiplier, SearchEarly * multiplier,
                MissLate * multiplier, thresholdShift * multiplier, iidxThresholds, iidxThresholdMultiplier * multiplier);
        }

        /// <summary>Whether this profile belongs to the selected shared JM preset.</summary>
        public bool IsForJudgeMode(EzEnumJudgeMode mode)
            => (mode == EzEnumJudgeMode.LR2_HD && Style == BmsJudgeStyle.Lr2)
               || (mode == EzEnumJudgeMode.IIDX_HD && Style == BmsJudgeStyle.Iidx);

        public bool IsWithinSearchWindow(double offset) => offset > -SearchEarly && offset <= MissLate;

        public bool IsPastMissWindow(double offset) => offset > MissLate;

        public bool CanBeginHold(double offset)
        {
            BmsJudge judge = JudgePress(offset);
            return judge is BmsJudge.Perfect or BmsJudge.Great or BmsJudge.Good
                   || (Style == BmsJudgeStyle.Lr2 && judge == BmsJudge.Bad && offset < 0);
        }

        public BmsJudge JudgePress(double offset)
        {
            if (!IsWithinSearchWindow(offset))
                return BmsJudge.None;

            if (Style == BmsJudgeStyle.Iidx && iidxThresholds is { } thresholds)
            {
                int count = countIidxThresholds(thresholds, offset, iidxThresholdMultiplier);
                return count switch
                {
                    0 or 9 => BmsJudge.KPoor,
                    1 or 8 => BmsJudge.Bad,
                    2 or 7 => BmsJudge.Good,
                    3 or 6 => BmsJudge.Great,
                    4 or 5 => BmsJudge.Perfect,
                    _ => BmsJudge.None,
                };
            }

            if (isInside(offset, Perfect)) return BmsJudge.Perfect;
            if (isInside(offset, Great)) return BmsJudge.Great;
            if (isInside(offset, Good)) return BmsJudge.Good;
            if (isInside(offset, Bad)) return BmsJudge.Bad;

            return BmsJudge.KPoor;
        }

        /// <summary>
        /// A consumed candidate can only produce an extra POOR, never another note result.
        /// LR2 recognises repeats up to the note time; IIDX retains its bounded fallback.
        /// </summary>
        public BmsJudge JudgeRepeat(double offset)
            => IsWithinSearchWindow(offset) && (Style == BmsJudgeStyle.Iidx || offset <= 0) ? BmsJudge.KPoor : BmsJudge.None;

        public BmsJudge JudgeRelease(double offset)
        {
            if (!double.IsFinite(offset))
                return BmsJudge.None;

            if (Style == BmsJudgeStyle.Iidx && iidxThresholds is { } thresholds)
            {
                // Release uses the same simple millisecond profile, but its late bound is
                // the last release threshold (250.250 ms for keys; wider for scratch), not
                // the new-note candidate bound. This prevents arbitrary distant releases.
                if (offset <= -SearchEarly || offset > thresholds[8] * iidxThresholdMultiplier)
                    return BmsJudge.None;

                return judgeIidxRelease(thresholds, offset, iidxThresholdMultiplier);
            }

            // Non-IIDX release windows use the same bounded millisecond search as the press path.
            if (!IsWithinSearchWindow(offset))
                return BmsJudge.None;

            // The three good release grades coincide, so their first reachable grade is PG.
            if (isInside(offset, Good)) return BmsJudge.Perfect;
            if (isInside(offset, Bad)) return BmsJudge.Bad;

            return BmsJudge.Poor;
        }

        /// <summary>
        /// Positive early/late lengths for JM consumers. IIDX's early grade boundary is
        /// exclusive: use <see cref="JudgePress"/> for judging. Miss describes search / timeout
        /// bounds, not a successful input grade; release windows are not capped by the search.
        /// </summary>
        public double WindowFor(HitResult result, bool early)
        {
            if (result == HitResult.Poor)
                return early ? SearchEarly : Style == BmsJudgeStyle.Lr2 ? 0 : MissLate;

            if (result == HitResult.Miss)
                return early ? SearchEarly : MissLate;

            if (Style == BmsJudgeStyle.Iidx && iidxThresholds is { } thresholds)
            {
                int negativeIndex = result switch
                {
                    HitResult.Perfect => 3,
                    HitResult.Great => 2,
                    HitResult.Good or HitResult.Ok => 1,
                    HitResult.Meh => 0,
                    _ => throw new ArgumentOutOfRangeException(nameof(result)),
                };

                int positiveIndex = thresholds.Length - negativeIndex - 1;
                double threshold = thresholds[early ? negativeIndex : positiveIndex] * iidxThresholdMultiplier;
                return early ? -threshold : Math.Min(threshold, MissLate);
            }

            if (result == HitResult.Miss)
                return early ? SearchEarly : MissLate;

            double width = result switch
            {
                HitResult.Perfect => Perfect,
                HitResult.Great => Great,
                HitResult.Good or HitResult.Ok => Good,
                HitResult.Meh => Bad,
                _ => throw new ArgumentOutOfRangeException(nameof(result)),
            };

            return early ? width - thresholdShift : Math.Min(width + thresholdShift, MissLate);
        }

        private bool isInside(double offset, double width)
            => Style == BmsJudgeStyle.Iidx
                ? offset > -width + thresholdShift && offset <= width + thresholdShift
                : Math.Abs(offset) <= width;

        private static BmsJudge judgeIidxRelease(double[] thresholds, double offset, double multiplier)
        {
            int count = countIidxThresholds(thresholds, offset, multiplier);

            return count switch
            {
                0 => BmsJudge.Poor,
                1 or 8 => BmsJudge.Bad,
                2 or 7 or 3 or 6 or 4 or 5 => BmsJudge.Perfect,
                9 => BmsJudge.KPoor,
                _ => BmsJudge.Poor,
            };
        }

        private static int countIidxThresholds(double[] thresholds, double offset, double multiplier)
        {
            int count = 0;

            for (int i = 0; i < thresholds.Length; i++)
            {
                if (thresholds[i] * multiplier < offset)
                    count++;
            }

            return count;
        }

        private static double scaleLr2(int row, int percentage)
        {
            long microseconds;

            if (percentage >= 100)
                microseconds = (long)lr2_windows[row, 4] * percentage / 100;
            else
            {
                int column = percentage / 25;
                microseconds = lr2_windows[row, column]
                               + (long)(percentage % 25) * (lr2_windows[row, column + 1] - lr2_windows[row, column]) / 25;
            }

            return Math.Min(microseconds, 200000) / 1000.0;
        }
    }
}
