// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;

namespace osu.Game.Rulesets.Scoring
{
    /// <summary>
    /// A rank grade and the minimum accuracy required to receive it.
    /// </summary>
    public sealed class ScoreRankGrade
    {
        /// <summary>
        /// The stable label used for the grade and its resource directory.
        /// </summary>
        public string Key { get; }

        /// <summary>
        /// The minimum accuracy required to receive this grade.
        /// </summary>
        public double MinimumAccuracy { get; }

        /// <summary>
        /// Creates a rank grade.
        /// </summary>
        /// <param name="key">A safe single-segment grade label.</param>
        /// <param name="minimumAccuracy">The inclusive accuracy threshold between 0 and 1.</param>
        public ScoreRankGrade(string key, double minimumAccuracy)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Any(c => !char.IsLetterOrDigit(c) && c is not '_' and not '-'))
                throw new ArgumentException("A rank grade key must be a single safe path segment.", nameof(key));

            if (!double.IsFinite(minimumAccuracy) || minimumAccuracy < 0 || minimumAccuracy > 1)
                throw new ArgumentOutOfRangeException(nameof(minimumAccuracy));

            Key = key;
            MinimumAccuracy = minimumAccuracy;
        }
    }

    /// <summary>
    /// An ordered set of rank grades. Grades must be listed from highest to lowest.
    /// </summary>
    public sealed class ScoreRankScheme
    {
        /// <summary>
        /// The grades in descending threshold order.
        /// </summary>
        public IReadOnlyList<ScoreRankGrade> Grades { get; }

        /// <summary>
        /// Creates a rank scheme from highest to lowest grade.
        /// </summary>
        /// <param name="grades">The grades and their inclusive accuracy thresholds.</param>
        public ScoreRankScheme(IEnumerable<ScoreRankGrade> grades)
        {
            ScoreRankGrade[] materialised = (grades ?? throw new ArgumentNullException(nameof(grades))).ToArray();

            if (materialised.Length == 0)
                throw new ArgumentException("A rank scheme must contain at least one grade.", nameof(grades));

            for (int i = 1; i < materialised.Length; i++)
            {
                if (materialised[i - 1].MinimumAccuracy <= materialised[i].MinimumAccuracy)
                    throw new ArgumentException("Rank grade minimum accuracies must be strictly descending.", nameof(grades));
            }

            if (materialised.Select(grade => grade.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != materialised.Length)
                throw new ArgumentException("Rank grade keys must be unique.", nameof(grades));

            Grades = Array.AsReadOnly(materialised);
        }

        /// <summary>
        /// Finds the grade awarded at the supplied accuracy.
        /// </summary>
        /// <param name="accuracy">The score accuracy from 0 to 1.</param>
        /// <returns>The index of the matching grade, or the final grade when no threshold is met.</returns>
        public int IndexForAccuracy(double accuracy)
        {
            if (!double.IsFinite(accuracy))
                return Grades.Count - 1;

            for (int i = 0; i < Grades.Count; i++)
            {
                if (accuracy >= Grades[i].MinimumAccuracy)
                    return i;
            }

            return Grades.Count - 1;
        }
    }
}
