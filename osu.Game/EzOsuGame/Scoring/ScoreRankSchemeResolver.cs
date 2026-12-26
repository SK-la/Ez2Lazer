// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using osu.Game.EzOsuGame.Configuration;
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
