// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using JetBrains.Annotations;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.SSR.SR4Pattern;

namespace osu.Game.EzOsuGame.Skills.SSR
{
    /// <summary>
    /// The two coefficients the rating reads, taken from the user's Ez analysis settings.
    /// </summary>
    /// <remarks>
    /// A plain struct so one pass reads the settings once and every stage uses the same pair. Resolving them per
    /// stage would let a settings edit that lands mid-pass change the halves of one rating.
    /// </remarks>
    public readonly record struct EzSSRTuning(double RescaleThreshold, double LnMultiplier)
    {
        /// <summary>Values used when the config store is unavailable (unit tests, early startup).</summary>
        public static readonly EzSSRTuning FALLBACK = new EzSSRTuning(8.0, 5.5);
    }

    /// <summary>
    /// Sunny star rating. The numeric pass is <c>Ez2LazerSkillAnalyzer</c>; this type keeps the host's tuning,
    /// key-count gate, and the six component stars the chart skill rows store.
    /// </summary>
    public class EzSSREngine
    {
        /// <summary>
        /// Revision stamped on the SSR rows.
        /// </summary>
        /// <remarks>
        /// The number lives here because this is the algorithm. A caller that reported a different number would be a
        /// wiring bug, not a second revision.
        /// </remarks>
        public const int VERSION = 20261205;

        /// <summary>
        /// Star rating above which the high-end rescale applies, from <c>Ez2Setting.SsrRescaleThreshold</c>.
        /// </summary>
        /// <remarks>
        /// A setting rather than a mod. Changing it is a deliberate, permanent revision of the user's algorithm: it
        /// never bumps a stored-data version, and it only affects ratings produced from then on.
        /// </remarks>
        public static double RescaleHighThreshold => Tuning.RescaleThreshold;

        /// <summary>
        /// Long-note integral multiplier, from <c>Ez2Setting.SsrLnMultiplier</c>. Same permanence rules as
        /// <see cref="RescaleHighThreshold"/>.
        /// </summary>
        public static double LnIntegralMultiplier => Tuning.LnMultiplier;

        /// <summary>The current coefficients, read once per pass.</summary>
        public static EzSSRTuning Tuning
        {
            get
            {
                try
                {
                    Ez2ConfigManager config = GlobalConfigStore.EzConfig;
                    double threshold = config.Get<double>(Ez2Setting.SsrRescaleThreshold);
                    double ln = config.Get<double>(Ez2Setting.SsrLnMultiplier);

                    // Guard the stored file: a zero or non-finite value would make every rating degenerate.
                    if (!double.IsFinite(threshold) || threshold <= 0)
                        threshold = EzSSRTuning.FALLBACK.RescaleThreshold;
                    if (!double.IsFinite(ln) || ln <= 0)
                        ln = EzSSRTuning.FALLBACK.LnMultiplier;

                    return new EzSSRTuning(threshold, ln);
                }
                catch
                {
                    return EzSSRTuning.FALLBACK;
                }
            }
        }

        /// <summary>
        /// Whether this engine rates a chart with <paramref name="keyCount"/> columns.
        /// </summary>
        public static bool IsPatternSupported(int keyCount)
            => keyCount >= 1 && keyCount <= CrossMatrixProvider.MAX_SUPPORTED_KEY_COUNT && CrossMatrixProvider.GetMatrix(keyCount) != null;

        /// <summary>
        /// Computes the star rating for the supplied chart synchronously.
        /// </summary>
        [UsedImplicitly]
        public static double CalculateSRWithTime(EzManiaChartInput chart, int keyCount, double overallDifficulty, out Dictionary<string, long>? times)
        {
            var stopwatch = Stopwatch.StartNew();
            double sr = CalculateSR(chart, keyCount, overallDifficulty, 1);
            stopwatch.Stop();
            times = new Dictionary<string, long> { ["Total"] = stopwatch.ElapsedMilliseconds };
            return sr;
        }

        [UsedImplicitly]
        public static double CalculateSR(EzManiaChartInput chart, int keyCount, double overallDifficulty)
            => CalculateSR(chart, keyCount, overallDifficulty, 1);

        /// <summary>
        /// Computes the star rating with clock rate adjustment (for rate-changing mods like DT/HT).
        /// </summary>
        public static double CalculateSR(EzManiaChartInput chart, int keyCount, double overallDifficulty, double clockRate)
            => rate(chart, keyCount, overallDifficulty, clockRate).StarRating;

        /// <summary>
        /// Computes the star rating for the supplied chart asynchronously.
        /// </summary>
        [UsedImplicitly]
        public Task<(double sr, Dictionary<string, long> times)> CalculateSRAsync(EzManiaChartInput chart, int keyCount, double overallDifficulty)
        {
            var stopwatch = Stopwatch.StartNew();
            double sr = CalculateSR(chart, keyCount, overallDifficulty, 1);
            stopwatch.Stop();
            return Task.FromResult((sr, new Dictionary<string, long> { ["Total"] = stopwatch.ElapsedMilliseconds }));
        }

        public static double SunnySRCalculateCore(EzManiaChartInput chart, int keyCount, double overallDifficulty, double clockRate = 1.0)
            => CalculateSR(chart, keyCount, overallDifficulty, clockRate);

        internal static EzManiaSR4PatternSnapshot CalculateSR4PatternSnapshot(EzManiaChartInput chart, int keyCount, double overallDifficulty, double clockRate = 1.0)
            => snapshot(keyCount, rate(chart, keyCount, overallDifficulty, clockRate));

        /// <summary>
        /// Total star rating, Sunny PP, and the SR4 breakdown from one native chart-system pack.
        /// </summary>
        internal static (double Sr, EzManiaSR4PatternSnapshot PatternSnapshot, double? Pp) CalculateSRWithPatternSnapshot(EzManiaChartInput chart, int keyCount,
                                                                                                                double overallDifficulty, double clockRate = 1.0)
        {
            EzNativeSkillAnalysis.SrBreakdown rated = rate(chart, keyCount, overallDifficulty, clockRate);
            return (rated.StarRating, snapshot(keyCount, rated), rated.PerformancePoints);
        }

        private static EzNativeSkillAnalysis.SrBreakdown rate(EzManiaChartInput chart, int keyCount, double overallDifficulty, double clockRate)
            => EzNativeSkillAnalysis.SunnySr(chart, keyCount, overallDifficulty, clockRate, Tuning);

        private static EzManiaSR4PatternSnapshot snapshot(int keyCount, EzNativeSkillAnalysis.SrBreakdown rated)
            => new EzManiaSR4PatternSnapshot(
                keyCount,
                Array.Empty<double>(),
                Array.Empty<double>(),
                Array.Empty<double>(),
                Array.Empty<double>(),
                Array.Empty<double>(),
                Array.Empty<double>(),
                Array.Empty<double>(),
                Array.Empty<double>(),
                Array.Empty<double>(),
                rated.Bracket,
                rated.Jack,
                rated.Burst,
                rated.LongNoteUsage,
                rated.LongNoteRelease,
                rated.Anchor);
    }
}
