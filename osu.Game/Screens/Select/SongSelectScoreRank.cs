// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// Rank text shown for a score on the song select leaderboard and panel rank badge.
    /// </summary>
    public static class SongSelectScoreRank
    {
        /// <summary>
        /// Returns the rank text and the rank used for its colours.
        /// Rulesets with a custom rank scheme (for example BMS, whose grades include AA and AAA) are graded from
        /// the score accuracy with that scheme, as on the results screen. Other rulesets keep their stored rank.
        /// </summary>
        public static (string Text, ScoreRank ColourRank) ForScore(IScoreInfo score) => ScoreRankSchemeResolver.GetSongSelectRank(score);
    }
}
