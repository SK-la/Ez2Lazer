// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Scoring;
using osu.Game.Screens.RankingV2;

namespace osu.Game.EzOsuGame.Screens.Ranking
{
    public static class EzResultsScreenFactory
    {
        public static SoloResultsScreenV2 Create(IScoreInfo score, bool useUpstreamResultsV2, bool canRetry = false, bool allowWatchingReplay = true, bool isLocalPlay = false)
        {
            if (useUpstreamResultsV2)
            {
                return new SoloResultsScreenV2(score)
                {
                    CanRetry = canRetry,
                    AllowWatchingReplay = allowWatchingReplay,
                    IsLocalPlay = isLocalPlay,
                };
            }

            return new EzSoloResultsScreenV2(score)
            {
                CanRetry = canRetry,
                AllowWatchingReplay = allowWatchingReplay,
                IsLocalPlay = isLocalPlay,
            };
        }
    }
}
