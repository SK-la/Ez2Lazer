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
    /// IIDX applies continuous 60 Hz reference windows, not frame-quantised input sampling.
    /// </summary>
    public readonly struct BmsJudgeWindows
    {
        private static readonly int[,] lr2_windows =
        {
            { 0, 8000, 15000, 18000, 21000 },
            { 0, 24000, 30000, 40000, 60000 },
            { 0, 40000, 60000, 100000, 120000 },
        };

        public BmsJudgeStyle Style { get; }
        public double Perfect { get; }
        public double Great { get; }
        public double Good { get; }
        public double Bad { get; }
        public double SearchEarly { get; }
        public double MissLate { get; }

        private readonly double thresholdShift;

        private BmsJudgeWindows(BmsJudgeStyle style, double perfect, double great, double good, double bad,
                                double searchEarly, double missLate, double thresholdShift)
        {
            Style = style;
            Perfect = perfect;
            Great = great;
            Good = good;
            Bad = bad;
            SearchEarly = searchEarly;
            MissLate = missLate;
            this.thresholdShift = thresholdShift;
        }

        public static int ResolveLr2Rank(int rank) => rank switch
        {
            0 => 25,
            1 => 50,
            3 => 100,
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

            int extraFrames = inputType switch
            {
                IidxInputType.Key => 0,
                IidxInputType.SinglePlayScratch => 2,
                IidxInputType.DoublePlayScratch => 4,
                _ => throw new ArgumentOutOfRangeException(nameof(inputType)),
            };

            return new BmsJudgeWindows(BmsJudgeStyle.Iidx,
                1000.0 / 60, (2 + extraFrames) * 1000.0 / 60,
                (7 + extraFrames) * 1000.0 / 60, (15 + extraFrames) * 1000.0 / 60,
                350, 250, 0.25);
        }

        /// <summary>
        /// Applies mania's speed / difficulty window multiplier once, including the IIDX
        /// threshold shift and search bounds. The original value remains unchanged.
        /// </summary>
        public BmsJudgeWindows WithMultiplier(double multiplier)
        {
            if (!double.IsFinite(multiplier) || multiplier <= 0)
                throw new ArgumentOutOfRangeException(nameof(multiplier));

            return new BmsJudgeWindows(Style, Perfect * multiplier, Great * multiplier,
                Good * multiplier, Bad * multiplier, SearchEarly * multiplier,
                MissLate * multiplier, thresholdShift * multiplier);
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

            // The three good release grades coincide, so their first reachable grade is PG.
            if (isInside(offset, Good)) return BmsJudge.Perfect;
            if (isInside(offset, Bad)) return BmsJudge.Bad;

            return Style == BmsJudgeStyle.Iidx && offset > Bad + thresholdShift ? BmsJudge.KPoor : BmsJudge.Poor;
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
