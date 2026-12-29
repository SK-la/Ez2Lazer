// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// Outcome of evaluating a key press against an LR2 long note head.
    /// </summary>
    public readonly record struct BmsLr2LongNoteHeadOutcome(bool StartsHold, HitResult HeadResult, bool IsEmptyPoor);

    /// <summary>
    /// LR2 classic long-note (<c>LNTYPE_LONGNOTE</c>) judgement and scoring semantics,
    /// ported from lr2oraja-endlessdream <c>JudgeManager.java</c>.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><description>Each LN counts as 1 judged note (not 2).</description></item>
    /// <item><description>Head press within PGREAT/GREAT/GOOD or early BAD starts the hold without emitting a score judgement yet; late BAD on LN head is not accepted.</description></item>
    /// <item><description>Early release before the GOOD end window settles as BAD (<see cref="HitResult.Meh"/>), breaking combo and adding 1 to BP.</description></item>
    /// <item><description>Release within the end window settles as the worse of head and release judgements.</description></item>
    /// <item><description>Holding past <c>EndTime</c> is not penalised: it settles with the head judgement.</description></item>
    /// <item><description>Missing the head emits a single <see cref="HitResult.Miss"/> (missed POOR), breaking combo and adding 1 to BP.</description></item>
    /// </list>
    /// </remarks>
    public static class BmsLr2LongNoteRules
    {
        public static bool CanEmitEmptyPoor(bool emptyPoorEnabled, bool hasUnjudgedNoteInEarlyWindow)
            => emptyPoorEnabled && hasUnjudgedNoteInEarlyWindow;

        public static BmsLr2LongNoteHeadOutcome EvaluateHeadPress(BmsLr2HitWindows headWindows, double headTimeOffset)
        {
            HitResult result = headWindows.ResultFor(headTimeOffset);

            if (result is HitResult.Perfect or HitResult.Great or HitResult.Good)
                return new BmsLr2LongNoteHeadOutcome(StartsHold: true, HeadResult: result, IsEmptyPoor: false);

            // LR2oraja removes late BAD for LN head press (dmtime < mjudge[2][0] -> ignore).
            // Early BAD (headTimeOffset <= 0) still starts the hold with BAD as headResult.
            if (result == HitResult.Meh && headTimeOffset <= 0)
                return new BmsLr2LongNoteHeadOutcome(StartsHold: true, HeadResult: HitResult.Meh, IsEmptyPoor: false);

            // Early press outside BAD but inside empty-POOR recognition window emits KPOOR without consuming the LN.
            if (headTimeOffset < 0)
            {
                double emptyPoorEarly = headWindows.WindowFor(HitResult.Poor, isEarly: true);
                if (Math.Abs(headTimeOffset) <= emptyPoorEarly)
                    return new BmsLr2LongNoteHeadOutcome(StartsHold: false, HeadResult: HitResult.Poor, IsEmptyPoor: true);
            }

            return new BmsLr2LongNoteHeadOutcome(StartsHold: false, HeadResult: HitResult.None, IsEmptyPoor: false);
        }

        /// <summary>
        /// Evaluates the final single judgement for an active LR2 LN when released or held past <c>EndTime</c>.
        /// </summary>
        /// <param name="tailWindows">LR2 long-note-end hit windows.</param>
        /// <param name="headResult">Judgement captured when the head was pressed.</param>
        /// <param name="releaseTimeOffset"><c>currentTime - EndTime</c> (negative = early release, non-negative = held to/past end).</param>
        public static HitResult EvaluateRelease(BmsLr2HitWindows tailWindows, HitResult headResult, double releaseTimeOffset)
        {
            // Holding to or past EndTime is never penalised in LR2 LNTYPE_LONGNOTE.
            if (releaseTimeOffset >= 0)
                return normaliseHeadResult(headResult);

            HitResult releaseResult = tailWindows.ResultFor(releaseTimeOffset);

            // Early release outside GOOD (i.e. BAD or earlier) settles as BAD.
            if (releaseResult is HitResult.None or HitResult.Meh or HitResult.Miss or HitResult.Poor)
                return HitResult.Meh;

            return WorseOf(normaliseHeadResult(headResult), releaseResult);
        }

        public static HitResult EvaluateHeadMiss() => HitResult.Miss;

        public static HitResult WorseOf(HitResult a, HitResult b) => severity(a) >= severity(b) ? a : b;

        public static bool BreaksCombo(HitResult result) => result is HitResult.Meh or HitResult.Miss;

        public static bool CountsAsBp(HitResult result) => result is HitResult.Meh or HitResult.Miss or HitResult.Poor;

        private static HitResult normaliseHeadResult(HitResult headResult)
            => headResult is HitResult.Perfect or HitResult.Great or HitResult.Good or HitResult.Meh
                ? headResult
                : HitResult.Miss;

        private static int severity(HitResult result) => result switch
        {
            HitResult.Perfect => 0,
            HitResult.Great => 1,
            HitResult.Good or HitResult.Ok => 2,
            HitResult.Meh => 3,
            HitResult.Miss => 4,
            _ => 4,
        };
    }

    /// <summary>
    /// Canonical LR2 score statistics computed from <see cref="HitResult"/> counts.
    /// </summary>
    public static class BmsLr2ScoreMetrics
    {
        public static int GetCount(IReadOnlyDictionary<HitResult, int> stats, HitResult result)
            => stats.GetValueOrDefault(result, 0);

        public static int ComputeExScore(IReadOnlyDictionary<HitResult, int> stats)
            => GetCount(stats, HitResult.Perfect) * 2 + GetCount(stats, HitResult.Great);

        /// <summary>
        /// LR2 BP (Bad + Poor): BAD (<see cref="HitResult.Meh"/>) + missed POOR (<see cref="HitResult.Miss"/>) + empty POOR (<see cref="HitResult.Poor"/>).
        /// </summary>
        public static int ComputeBp(IReadOnlyDictionary<HitResult, int> stats)
            => GetCount(stats, HitResult.Meh) + GetCount(stats, HitResult.Miss) + GetCount(stats, HitResult.Poor);

        /// <summary>
        /// Total judged chart notes (excludes empty POOR <see cref="HitResult.Poor"/> which is an extra penalty, not a chart note).
        /// </summary>
        public static int ComputeJudgedNotes(IReadOnlyDictionary<HitResult, int> stats)
            => GetCount(stats, HitResult.Perfect)
               + GetCount(stats, HitResult.Great)
               + GetCount(stats, HitResult.Good)
               + GetCount(stats, HitResult.Ok)
               + GetCount(stats, HitResult.Meh)
               + GetCount(stats, HitResult.Miss);

        public static int ComputeMaxExScore(int chartNoteCount, IReadOnlyDictionary<HitResult, int> stats)
            => Math.Max(Math.Max(0, chartNoteCount), ComputeJudgedNotes(stats)) * 2;

        public static double ComputeExScoreRate(IReadOnlyDictionary<HitResult, int> stats)
        {
            int maxEx = ComputeMaxExScore(0, stats);
            return maxEx > 0 ? (double)ComputeExScore(stats) / maxEx : 0;
        }
    }
}
