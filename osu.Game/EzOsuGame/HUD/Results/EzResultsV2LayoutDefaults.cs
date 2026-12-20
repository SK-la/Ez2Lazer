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
                            new ArgonScoreStatisticsGrid
                            {
                                Anchor = Anchor.TopLeft,
                                Origin = Anchor.TopLeft,
                                Position = new Vector2(40, 40),
                            },
                            new EzResultsScoreComparison
                            {
                                Anchor = Anchor.BottomLeft,
                                Origin = Anchor.BottomLeft,
                                Position = new Vector2(40, -390),
                            },
                            new EzResultsOffsetGraph
                            {
                                RelativeSizeAxes = Axes.X,
                                Width = 0.35f,
                                Height = 220,
                                Anchor = Anchor.BottomLeft,
                                Origin = Anchor.BottomLeft,
                                Position = new Vector2(40, -150),
                            },
                            new EzResultsHealthGraph
                            {
                                Anchor = Anchor.BottomLeft,
                                Origin = Anchor.BottomLeft,
                                Position = new Vector2(330, -150),
                                Width = 280,
                                Height = 100,
                            },
                            new ArgonTotalScorePanel
                            {
                                Anchor = Anchor.BottomRight,
                                Origin = Anchor.BottomRight,
                                Position = new Vector2(-40, -30),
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
