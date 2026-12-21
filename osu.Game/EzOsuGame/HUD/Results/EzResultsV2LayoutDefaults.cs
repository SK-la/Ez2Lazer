// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Screens.RankingV2.Argon;
using osuTK;

namespace osu.Game.EzOsuGame.HUD.Results
{
    public static class EzResultsV2LayoutDefaults
    {
        public const float HOME_MARGIN = 32f;
        public const float RANK_HUD_SIZE = 440f;
        public const float STATISTICS_GRID_SCALE = 0.60f;
        public const float JUDGEMENT_WIDTH = 360f;
        public const float JUDGEMENT_HEIGHT = 200f;
        public const float TOTAL_SCORE_SCALE = 0.50f;

        public static Container CreateComponentsContainer()
        {
            return new Container
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Children = new Drawable[]
                {
                    new EzResultsV2Page
                    {
                        Position = new Vector2(0, 0),
                        Children = new Drawable[]
                        {
                            new EzResultsRankHud
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Size = new Vector2(RANK_HUD_SIZE),
                            },
                            new ArgonScoreStatisticsGrid
                            {
                                Anchor = Anchor.TopLeft,
                                Origin = Anchor.TopLeft,
                                Position = new Vector2(HOME_MARGIN, 28),
                                Scale = new Vector2(STATISTICS_GRID_SCALE),
                            },
                            new EzResultsJudgementDistribution
                            {
                                Anchor = Anchor.TopRight,
                                Origin = Anchor.TopRight,
                                Position = new Vector2(-HOME_MARGIN, 28),
                                Width = JUDGEMENT_WIDTH,
                                Height = JUDGEMENT_HEIGHT,
                            },
                            new ArgonScorePanelList
                            {
                                Anchor = Anchor.BottomLeft,
                                Origin = Anchor.BottomLeft,
                                Position = new Vector2(HOME_MARGIN, -28),
                            },
                            new ArgonTotalScorePanel
                            {
                                Anchor = Anchor.BottomRight,
                                Origin = Anchor.BottomRight,
                                Position = new Vector2(-HOME_MARGIN, -28),
                                Scale = new Vector2(TOTAL_SCORE_SCALE),
                            },
                        }
                    },
                    new EzResultsV2Page
                    {
                        Position = Vector2.Zero,
                        Children = new Drawable[]
                        {
                            new EzResultsV2MoreStatisticsView
                            {
                                Anchor = Anchor.TopLeft,
                                Origin = Anchor.TopLeft,
                                Position = new Vector2(40, 30),
                            },
                        }
                    },
                },
            };
        }
    }
}
