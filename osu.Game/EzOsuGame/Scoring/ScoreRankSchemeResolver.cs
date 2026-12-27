// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.Scoring
{
    internal static class ScoreRankSchemeResolver
    {
        private static readonly ScoreRank[] display_ranks = { ScoreRank.S, ScoreRank.A, ScoreRank.B, ScoreRank.C, ScoreRank.D, ScoreRank.F };

        public static bool TryResolve(IScoreInfo score, out ScoreRankScheme scheme)
        {
            int judgeMode = GetJudgeMode(score);

            try
            {
                ScoreRankScheme? rulesetScheme = score.Ruleset.CreateInstance().CreateScoreRankScheme(judgeMode);

                if (rulesetScheme != null)
                {
                    scheme = rulesetScheme;
                    return true;
                }
            }
            catch
            {
                // A ruleset-specific display scheme must not make the results screen unavailable.
            }

            scheme = null!;
            return false;
        }

        /// <summary>
        /// The rank text and colour rank that song select should show for <paramref name="score"/>.
        /// Rulesets with a custom <see cref="ScoreRankScheme"/> (for example BMS, whose grades include AA and AAA)
        /// are graded from the score accuracy with that scheme, the same way the results screen does, and the
        /// returned text is the custom grade key. Other rulesets keep their stored <see cref="IScoreInfo.Rank"/>.
        /// </summary>
        public static (string Text, ScoreRank ColourRank) GetSongSelectRank(IScoreInfo score)
        {
            if (TryResolve(score, out ScoreRankScheme scheme))
            {
                int gradeIndex = scheme.IndexForAccuracy(score.Accuracy);
                string key = scheme.Grades[gradeIndex].Key;

                ScoreRank colourRank = Enum.TryParse(key, ignoreCase: true, out ScoreRank parsed) && Enum.IsDefined(parsed)
                    ? parsed
                    : GetDisplayRank(gradeIndex, scheme.Grades.Count);

                return (key, colourRank);
            }

            return (DrawableRank.GetRankLetter(score.Rank), score.Rank);
        }

        public static int GetJudgeMode(IScoreInfo score)
            => score is ScoreInfo scoreInfo && scoreInfo.JudgeMode >= 0
                ? scoreInfo.JudgeMode
                : (int)EzEnumJudgeMode.Lazer;

        public static string ResourceDirectory(int judgeMode, string gradeKey)
        {
            string judgeModeName = Enum.GetName((EzEnumJudgeMode)judgeMode) ?? judgeMode.ToString(CultureInfo.InvariantCulture);

            return $"Modify/ranking/{judgeModeName}/{gradeKey}";
        }

        public static string DefaultResourceDirectory(string rankKey)
            => $"Modify/ranking/Default/{rankKey}";

        public static ScoreRank GetDisplayRank(int gradeIndex, int gradeCount, bool perfect = false)
        {
            if (perfect)
                return ScoreRank.X;

            int count = Math.Max(1, gradeCount);
            int index = Math.Clamp(gradeIndex, 0, count - 1);
            int rankIndex = (int)Math.Round(index * (display_ranks.Length - 1d) / Math.Max(1, count - 1), MidpointRounding.AwayFromZero);

            return display_ranks[rankIndex];
        }

        public static int[] GetReachedGradeIndices(ScoreRankScheme scheme, double accuracy)
        {
            int achievedGradeIndex = scheme.IndexForAccuracy(accuracy);
            var reachedGradeIndices = new List<int>(scheme.Grades.Count - achievedGradeIndex);

            for (int gradeIndex = scheme.Grades.Count - 1; gradeIndex >= achievedGradeIndex; gradeIndex--)
            {
                if (scheme.Grades[gradeIndex].MinimumAccuracy > 0)
                    reachedGradeIndices.Add(gradeIndex);
            }

            return reachedGradeIndices.ToArray();
        }
    }
}
