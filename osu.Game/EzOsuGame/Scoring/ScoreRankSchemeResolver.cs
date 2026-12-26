// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.Scoring
{
    internal static class ScoreRankSchemeResolver
    {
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
    }
}
