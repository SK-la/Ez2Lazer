// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Beatmaps;

namespace osu.Game.EzOsuGame.Analysis
{
    /// <summary>
    /// The one write path for the star rating and pp each analysis system gives a chart.
    /// </summary>
    /// <remarks>
    /// Callers must pass an object attached to an open write transaction: a rating written onto a detached
    /// <see cref="BeatmapInfo"/> is lost, because the embedded data was cloned with the beatmap.
    /// The official pair is mirrored onto <see cref="BeatmapInfo.StarRating"/> / <see cref="BeatmapInfo.PerformancePoints"/>
    /// so upstream code keeps reading the fields it has always read.
    /// </remarks>
    public static class EzRatingWriter
    {
        /// <summary>Writes a system's star rating. A non-finite value is ignored.</summary>
        public static void WriteSR(BeatmapInfo beatmap, EzAnalysisSystem system, double sr)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            if (!double.IsFinite(sr))
                return;

            beatmap.EzRatingData.SetStar(system, sr);

            if (system == EzAnalysisSystem.Official)
                beatmap.StarRating = sr;
        }

        /// <summary>Writes a system's perfect-play pp. A non-finite value is ignored.</summary>
        public static void WritePP(BeatmapInfo beatmap, EzAnalysisSystem system, double pp)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            if (!double.IsFinite(pp))
                return;

            beatmap.EzRatingData.SetPerformance(system, pp);

            if (system == EzAnalysisSystem.Official)
                beatmap.PerformancePoints = pp;
        }

        /// <summary>
        /// Writes a computed star/PP pair. Usable values replace columns; settle flags choose whether an unusable half
        /// becomes the <c>0</c> failure stamp or leaves a missing <c>-1</c>.
        /// </summary>
        public static void WriteComputedPair(BeatmapInfo beatmap, EzAnalysisSystem system, double computedStar, double computedPp,
                                             bool settleUnusableStar = true, bool settleUnusablePp = true)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            double? star = double.IsFinite(computedStar) && computedStar >= 0 ? computedStar : null;
            double? pp = double.IsFinite(computedPp) && computedPp >= 0 ? computedPp : null;

            double storedStar = StoredStar(beatmap, system);
            double storedPp = StoredPp(beatmap, system);

            if (star == null && settleUnusableStar && storedStar < 0)
                star = 0;

            if (pp == null && settleUnusablePp && storedPp < 0)
                pp = 0;

            Write(beatmap, system, star, pp);
        }

        private static double StoredStar(BeatmapInfo beatmap, EzAnalysisSystem system)
            => system == EzAnalysisSystem.Official ? beatmap.StarRating : beatmap.EzRatingData.GetStar(system);

        private static double StoredPp(BeatmapInfo beatmap, EzAnalysisSystem system)
            => system == EzAnalysisSystem.Official ? beatmap.PerformancePoints : beatmap.EzRatingData.GetPerformance(system);

        /// <summary>Writes whichever halves are supplied. Null leaves the other half untouched.</summary>
        public static void Write(BeatmapInfo beatmap, EzAnalysisSystem system, double? sr = null, double? pp = null)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            if (sr is double star)
                WriteSR(beatmap, system, star);

            if (pp is double points)
                WritePP(beatmap, system, points);
        }

        /// <summary>
        /// Retires both halves of one system's rating.
        /// </summary>
        /// <remarks>
        /// One writer so the halves cannot expire apart: a stale star with a fresh pp (or the reverse) is what a
        /// reader cannot tell from a valid pair, and the official pair is derived from one calculation, so it is only
        /// ever both or neither.
        /// </remarks>
        public static void Clear(BeatmapInfo beatmap, EzAnalysisSystem system)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            WriteSR(beatmap, system, -1);
            WritePP(beatmap, system, -1);
        }

        /// <summary>
        /// Whether automatic official backfill still owes this chart a difficulty calculation.
        /// </summary>
        /// <remarks>
        /// <c>-1</c> is missing; <c>0</c> is settled failure (same role as
        /// <c>ScoreInfo.BackgroundReprocessingFailed</c>). Official star and PP are one calculation: either half
        /// still at <c>-1</c> owes the pair.
        /// </remarks>
        public static bool NeedsOfficialBackfill(BeatmapInfo beatmap)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            return beatmap.BeatmapSet != null
                   && beatmap.Ruleset.Available
                   && (beatmap.StarRating < 0 || beatmap.PerformancePoints < 0);
        }

        /// <summary>
        /// Marks a chart as tried-and-failed so automatic backfill skips it until a manual rebuild clears the stamp.
        /// </summary>
        /// <remarks>
        /// Stamps only columns still at <c>-1</c> to <c>0</c>. Stored halves stay; the pass selects on <c>&lt; 0</c>.
        /// </remarks>
        public static void MarkProcessingFailed(BeatmapInfo beatmap, EzAnalysisSystem system)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            switch (system)
            {
                case EzAnalysisSystem.Official:
                    if (beatmap.StarRating < 0)
                        WriteSR(beatmap, system, 0);

                    if (beatmap.PerformancePoints < 0)
                        WritePP(beatmap, system, 0);

                    break;

                case EzAnalysisSystem.SSR:
                    if (beatmap.EzRatingData.SunnySR < 0)
                        WriteSR(beatmap, system, 0);

                    if (beatmap.EzRatingData.SunnyPP < 0)
                        WritePP(beatmap, system, 0);

                    break;
            }
        }

        /// <summary>
        /// Which multi-system baseline columns are still owed, given the stored values and an optional Mina overall axis.
        /// </summary>
        /// <remarks>
        /// Sunny pp is only owed when a Sunny star is stored; Mina star and pp need a stored overall axis.
        /// A chart with neither source is not owed - that is what stops the pass from scanning the whole library every
        /// launch for columns it can never fill.
        /// </remarks>
        public static (bool NeedSunnyPp, bool NeedMinaSr, bool NeedMinaPp) MultiSystemBaselineDebt(
            double sunnySr,
            double sunnyPp,
            double minaSr,
            double minaPp,
            double? minaOverall)
        {
            bool needSunnyPp = sunnyPp < 0 && sunnySr > 0;
            bool needMinaSr = minaSr < 0 && minaOverall is double overall && overall > 0;
            bool needMinaPp = minaPp < 0 && minaOverall is double ppOverall && ppOverall > 0;
            return (needSunnyPp, needMinaSr, needMinaPp);
        }
    }
}
