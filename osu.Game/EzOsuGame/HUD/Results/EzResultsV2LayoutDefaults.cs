// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Screens.RankingV2.Argon;
using osuTK;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Ez V2 结算界面的内置默认布局，参考用户配置的结算界面，按尺寸、对齐和排版整理。
    /// 仅在 <c>Results.json</c> 没有保存 EzV2 布局时使用。
    /// </summary>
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
                        Children = new Drawable[]
                        {
                            new EzResultsRankHud
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Position = new Vector2(0, 0),
                                Scale = new Vector2(2.25f),
                                Size = new Vector2(780),
                                UsesFixedAnchor = true,
                            },
                            new ArgonScoreStatisticsGrid
                            {
                                Anchor = Anchor.BottomRight,
                                Origin = Anchor.BottomRight,
                                Position = new Vector2(0, -86f),
                                Scale = new Vector2(0.765f),
                                Width = 600,
                            },
                            new ArgonTotalScorePanel
                            {
                                Anchor = Anchor.BottomRight,
                                Origin = Anchor.BottomRight,
                                Position = new Vector2(26, 0),
                                Scale = new Vector2(0.765f),
                                Size = new Vector2(728, 115),
                            },
                            new ArgonPlayerInfoPanel
                            {
                                Anchor = Anchor.BottomLeft,
                                Origin = Anchor.BottomLeft,
                                Position = new Vector2(0, 0),
                                Size = new Vector2(560, 60),
                            },
                            new ArgonBeatmapInfoPanel
                            {
                                Anchor = Anchor.TopLeft,
                                Origin = Anchor.TopLeft,
                                Position = Vector2.Zero,
                                Size = new Vector2(560, 150),
                            },
                            new EzResultsScoreComparison
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.TopLeft,
                                Position = new Vector2(10, -200),
                                Scale = new Vector2(1.3f),
                                Size = new Vector2(175f, 195f),
                                UsesFixedAnchor = true,
                            },
                            new EzResultsColumnTimingGraphs
                            {
                                Anchor = Anchor.BottomLeft,
                                Origin = Anchor.BottomLeft,
                                Position = new Vector2(0, -60f),
                                Size = new Vector2(560f, 257f),
                                ShowBackground = { Value = false },
                            },
                            new EzResultsHealthGraph
                            {
                                Anchor = Anchor.TopRight,
                                Origin = Anchor.TopRight,
                                Position = new Vector2(-10, 8),
                                Size = new Vector2(500f, 138f),
                                ShowAccuracy = { Value = true },
                                ShowBackground = { Value = false },
                            },
                            new EzResultsOffsetGraph
                            {
                                Anchor = Anchor.TopRight,
                                Origin = Anchor.TopRight,
                                Position = new Vector2(-10, 152),
                                Size = new Vector2(500, 220),
                                ShowBackground = { Value = false },
                            },
                        }
                    },
                    new EzResultsV2Page
                    {
                        Children = new Drawable[]
                        {
                            // 顶边锚点与顶边原点，位置从页顶量起，顶边固定，内容向下增减。
                            new EzResultsNextStatisticsView
                            {
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                Position = Vector2.Zero,
                                Scale = new Vector2(0.765f),
                                Width = 1,
                            },
                        }
                    },
                },
            };
        }
    }
}
