// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Screens;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.RankingV2;

namespace osu.Game.Tests
{
    /// <summary>
    /// Shared checks for V1 <see cref="ResultsScreen"/> and V2 <see cref="IResultsScreenV2"/> results screens.
    /// </summary>
    public static class ResultsScreenTestHelper
    {
        public static bool IsResultsScreen(IScreen? screen) =>
            screen is ResultsScreen or IResultsScreenV2;

        public static bool IsResultsScreenLoaded(IScreen? screen) =>
            screen is Drawable drawable && drawable.IsLoaded && IsResultsScreen(screen);

        public static ScoreInfo? GetScore(IScreen? screen) => screen switch
        {
            ResultsScreen results => results.Score,
            SoloResultsScreenV2 v2 => v2.Score,
            _ => null,
        };
    }
}
