// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.Layout;
using osu.Game.Screens;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.RankingV2;

namespace osu.Game.EzOsuGame.Screens.Ranking
{
    public static class EzResultsScreenFactory
    {
        public static IOsuScreen Create(ScoreInfo score,
                                        bool useUpstreamResultsV2,
                                        EzResultsPageType pageType = EzResultsPageType.EzV2,
                                        bool canRetry = false,
                                        bool allowWatchingReplay = true,
                                        bool isLocalPlay = false,
                                        bool isLayoutEditorPreview = false)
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

            if (pageType == EzResultsPageType.EzV1)
            {
                return new SoloResultsScreen(score)
                {
                    AllowRetry = canRetry,
                    AllowWatchingReplay = allowWatchingReplay,
                    IsLocalPlay = isLocalPlay,
                };
            }

            return new EzSoloResultsScreenV2(score)
            {
                CanRetry = canRetry,
                AllowWatchingReplay = allowWatchingReplay,
                IsLocalPlay = isLocalPlay,
                IsLayoutEditorPreview = isLayoutEditorPreview,
            };
        }
    }
}
