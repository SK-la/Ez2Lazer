// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// Lane category selecting which nine-threshold timing table applies to a BMS note.
    /// </summary>
    public enum BmsJudgeLaneKind
    {
        /// <summary>Standard key lane.</summary>
        Key = 0,

        /// <summary>Single-play scratch lane.</summary>
        SinglePlayScratch = 1,

        /// <summary>Double-play scratch lane.</summary>
        DoublePlayScratch = 2,
    }

    /// <summary>
    /// Result of evaluating a timing offset against a nine-threshold table.
    /// </summary>
    public enum BmsThresholdOutcome
    {
        /// <summary>Early press outside the BAD window that does not consume the note.</summary>
        EarlyEmptyPoor = 0,

        /// <summary>BAD judgement.</summary>
        Bad = 1,

        /// <summary>GOOD judgement.</summary>
        Good = 2,

        /// <summary>GREAT judgement.</summary>
        Great = 3,

        /// <summary>PGREAT judgement.</summary>
        Perfect = 4,

        /// <summary>Late press past the outer BAD boundary.</summary>
        Outside = 5,
    }

    /// <summary>
    /// Nine-threshold timing tables and asymmetric <c>+0.25 ms</c> boundary evaluator for fixed arcade BMS judgement.
    /// </summary>
    public static class BmsArcadeJudgeWindowProvider
    {
        public const float NOMINAL_FRAME_DIVISOR = 60f;
        public const float BOUNDARY_OFFSET_MS = 0.25f;

        /// <summary>Exclusive lower bound of the arcade candidate window in milliseconds (<c>-350 &lt; offset &lt;= 250</c>).</summary>
        public const double CANDIDATE_EARLY_BOUND_MS = -350.0;

        /// <summary>Inclusive upper bound of the arcade candidate window in milliseconds (<c>-350 &lt; offset &lt;= 250</c>).</summary>
        public const double CANDIDATE_LATE_BOUND_MS = 250.0;

        private static readonly int[] key_frame_thresholds = { -15, -7, -2, -1, 0, 1, 2, 7, 15 };
        private static readonly int[] sp_scratch_frame_thresholds = { -17, -9, -4, -1, 0, 1, 4, 9, 17 };
        private static readonly int[] dp_scratch_frame_thresholds = { -19, -11, -6, -1, 0, 1, 6, 11, 19 };

        private static readonly float[] key_thresholds_ms = buildThresholdsMs(key_frame_thresholds, NOMINAL_FRAME_DIVISOR);
        private static readonly float[] sp_scratch_thresholds_ms = buildThresholdsMs(sp_scratch_frame_thresholds, NOMINAL_FRAME_DIVISOR);
        private static readonly float[] dp_scratch_thresholds_ms = buildThresholdsMs(dp_scratch_frame_thresholds, NOMINAL_FRAME_DIVISOR);

        /// <summary>
        /// Resolves the lane timing table category from scratch and double-play flags.
        /// </summary>
        public static BmsJudgeLaneKind ResolveLaneKind(bool isScratch, bool isDoublePlay)
        {
            if (!isScratch)
                return BmsJudgeLaneKind.Key;

            return isDoublePlay ? BmsJudgeLaneKind.DoublePlayScratch : BmsJudgeLaneKind.SinglePlayScratch;
        }

        /// <summary>
        /// Converts a frame-unit boundary into milliseconds using the asymmetric <c>+0.25 ms</c> rule.
        /// </summary>
        public static float FrameToThresholdMs(int frame, float divisor = NOMINAL_FRAME_DIVISOR)
            => frame * 1000 / divisor + BOUNDARY_OFFSET_MS;

        /// <summary>
        /// Returns the 9 precomputed threshold boundaries (in milliseconds) for the given lane kind.
        /// </summary>
        public static ReadOnlySpan<float> GetThresholdsMs(BmsJudgeLaneKind laneKind) => laneKind switch
        {
            BmsJudgeLaneKind.SinglePlayScratch => sp_scratch_thresholds_ms,
            BmsJudgeLaneKind.DoublePlayScratch => dp_scratch_thresholds_ms,
            _ => key_thresholds_ms,
        };

        /// <summary>
        /// Returns the 9 frame-unit boundaries (at nominal 60 fps) for the given lane kind.
        /// </summary>
        public static ReadOnlySpan<int> GetFrameThresholds(BmsJudgeLaneKind laneKind) => laneKind switch
        {
            BmsJudgeLaneKind.SinglePlayScratch => sp_scratch_frame_thresholds,
            BmsJudgeLaneKind.DoublePlayScratch => dp_scratch_frame_thresholds,
            _ => key_frame_thresholds,
        };

        /// <summary>
        /// Builds <see cref="BmsJudgeWindows"/> for the given lane kind and timing profile.
        /// </summary>
        public static BmsJudgeWindows ForLane(BmsJudgeLaneKind laneKind, BmsTimingProfile profile = BmsTimingProfile.Arcade60Hz)
        {
            ReadOnlySpan<float> t = GetThresholdsMs(laneKind);
            double missTimeoutMs = profile.GetMissTimeoutMs();
            double lateMissMs = Math.Max(missTimeoutMs, t[8]);

            return new BmsJudgeWindows(
                perfect: new BmsJudgeWindow(-t[3], t[5]),
                great: new BmsJudgeWindow(-t[2], t[6]),
                good: new BmsJudgeWindow(-t[1], t[7]),
                bad: new BmsJudgeWindow(-t[0], t[8]),
                miss: new BmsJudgeWindow(-t[0], lateMissMs),
                emptyPoor: new BmsJudgeWindow(-CANDIDATE_EARLY_BOUND_MS, CANDIDATE_LATE_BOUND_MS));
        }

        /// <summary>
        /// Counts how many of the 9 threshold boundaries are strictly less than <paramref name="inputOffsetMs"/>.
        /// </summary>
        public static int CountPassedThresholds(BmsJudgeLaneKind laneKind, double inputOffsetMs, double rateCompensation = 1.0)
        {
            double scaledOffset = scaleOffset(inputOffsetMs, rateCompensation);
            ReadOnlySpan<float> thresholds = GetThresholdsMs(laneKind);
            int passed = 0;

            for (int i = 0; i < thresholds.Length; i++)
            {
                if (thresholds[i] < scaledOffset)
                    passed++;
            }

            return passed;
        }

        /// <summary>
        /// Evaluates a timing offset against the 9-threshold table for <paramref name="laneKind"/>.
        /// </summary>
        public static BmsThresholdOutcome EvaluateThresholdOutcome(BmsJudgeLaneKind laneKind, double inputOffsetMs, double rateCompensation = 1.0)
            => CountPassedThresholds(laneKind, inputOffsetMs, rateCompensation) switch
            {
                0 => BmsThresholdOutcome.EarlyEmptyPoor,
                1 or 8 => BmsThresholdOutcome.Bad,
                2 or 7 => BmsThresholdOutcome.Good,
                3 or 6 => BmsThresholdOutcome.Great,
                4 or 5 => BmsThresholdOutcome.Perfect,
                _ => BmsThresholdOutcome.Outside,
            };

        /// <summary>
        /// Maps the 9-threshold evaluation to an osu! <see cref="HitResult"/> (returning <see cref="HitResult.None"/> outside BAD).
        /// </summary>
        public static HitResult EvaluateHitResult(BmsJudgeLaneKind laneKind, double inputOffsetMs, double rateCompensation = 1.0)
            => EvaluateThresholdOutcome(laneKind, inputOffsetMs, rateCompensation) switch
            {
                BmsThresholdOutcome.Perfect => HitResult.Perfect,
                BmsThresholdOutcome.Great => HitResult.Great,
                BmsThresholdOutcome.Good => HitResult.Good,
                BmsThresholdOutcome.Bad => HitResult.Meh,
                _ => HitResult.None,
            };

        /// <summary>
        /// Returns whether <paramref name="inputOffsetMs"/> falls within the arcade candidate window
        /// (<c>-350 &lt; offset &lt;= 250 ms</c>, scaled by <paramref name="rateCompensation"/>).
        /// </summary>
        public static bool IsInCandidateWindow(double inputOffsetMs, double rateCompensation = 1.0)
        {
            double scaledOffset = scaleOffset(inputOffsetMs, rateCompensation);
            return scaledOffset > CANDIDATE_EARLY_BOUND_MS && scaledOffset <= CANDIDATE_LATE_BOUND_MS;
        }

        /// <summary>
        /// Returns whether <paramref name="inputOffsetMs"/> falls within the candidate window for a specific lane
        /// (preserving the scratch outer late BAD boundary when wider than 250 ms).
        /// </summary>
        public static bool IsInLaneCandidateWindow(BmsJudgeLaneKind laneKind, double inputOffsetMs, double rateCompensation = 1.0)
        {
            double scaledOffset = scaleOffset(inputOffsetMs, rateCompensation);
            double lateBound = Math.Max(CANDIDATE_LATE_BOUND_MS, GetThresholdsMs(laneKind)[8]);
            return scaledOffset > CANDIDATE_EARLY_BOUND_MS && scaledOffset <= lateBound;
        }

        /// <summary>
        /// Returns whether <paramref name="inputOffsetMs"/> triggers an early empty POOR on an unjudged note
        /// (inside the candidate window and strictly before/on the early BAD boundary).
        /// </summary>
        public static bool IsEarlyEmptyPoor(BmsJudgeLaneKind laneKind, double inputOffsetMs, double rateCompensation = 1.0)
        {
            double scaledOffset = scaleOffset(inputOffsetMs, rateCompensation);
            return scaledOffset > CANDIDATE_EARLY_BOUND_MS
                   && EvaluateThresholdOutcome(laneKind, scaledOffset) == BmsThresholdOutcome.EarlyEmptyPoor;
        }

        /// <summary>
        /// Returns whether an arcade-mode empty POOR may be emitted on an unconsumed press.
        /// Requires an active lane candidate; no-candidate fallback empty POOR is disabled.
        /// </summary>
        public static bool CanEmitEmptyPoor(bool emptyPoorEnabled, bool hasCandidate)
            => emptyPoorEnabled && hasCandidate;

        /// <summary>
        /// Returns whether a same-lane press should be suppressed by the profile's rapid-input guard.
        /// </summary>
        public static bool ShouldSuppressRapidInput(double currentTimeMs, double lastInputTimeMs, BmsTimingProfile profile)
        {
            if (!profile.HasRapidInputFilter() || double.IsNaN(lastInputTimeMs))
                return false;

            double elapsed = currentTimeMs - lastInputTimeMs;
            return elapsed >= 0 && elapsed <= profile.GetRapidInputGuardMs();
        }

        private static double scaleOffset(double inputOffsetMs, double rateCompensation)
            => rateCompensation > 0 ? inputOffsetMs / rateCompensation : inputOffsetMs;

        private static float[] buildThresholdsMs(int[] frameThresholds, float divisor)
        {
            var result = new float[frameThresholds.Length];

            for (int i = 0; i < frameThresholds.Length; i++)
                result[i] = FrameToThresholdMs(frameThresholds[i], divisor);

            return result;
        }
    }
}
