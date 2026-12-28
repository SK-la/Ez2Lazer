// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// #417 step 1: the bottom-left "SCORE DATA" song-select HUD component.
    /// Replicates the reference panel structure: top SCORE DATA header with icons on the right,
    /// data rows for SCORE, MISS COUNT, rate and PLAYS, and the bottom F..AAA grade scale with
    /// a marker above the current grade. DJ LEVEL belongs to <see cref="BmsGradeLampPanel"/>.
    /// </summary>
    public partial class BmsScoreDataPanel : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        private static readonly Colour4 panel_top_colour = new Colour4(0.06f, 0.11f, 0.14f, 0.94f);
        private static readonly Colour4 panel_bottom_colour = new Colour4(0.03f, 0.055f, 0.075f, 0.96f);
        private static readonly Colour4 header_left_colour = new Colour4(0.14f, 0.34f, 0.42f, 0.96f);
        private static readonly Colour4 header_right_colour = new Colour4(0.07f, 0.16f, 0.22f, 0.96f);
        private static readonly Colour4 border_colour = new Colour4(0.32f, 0.62f, 0.72f, 0.85f);
        private static readonly Colour4 divider_colour = new Colour4(0.45f, 0.70f, 0.78f, 0.25f);
        private static readonly Colour4 score_colour = new Colour4(0.98f, 0.86f, 0.36f, 1);
        private static readonly Colour4 value_colour = new Colour4(0.95f, 0.92f, 0.62f, 1);
        private static readonly Colour4 label_colour = new Colour4(0.76f, 0.84f, 0.86f, 1);
        private static readonly Colour4 muted_colour = new Colour4(0.55f, 0.66f, 0.68f, 1);
        private static readonly Colour4 scale_colour = new Colour4(0.11f, 0.20f, 0.26f, 0.95f);
        private static readonly Colour4 scale_reached_colour = new Colour4(0.24f, 0.54f, 0.66f, 0.98f);
        private static readonly Colour4 scale_current_colour = new Colour4(0.34f, 0.74f, 0.86f, 1f);
        private static readonly Colour4 marker_colour = new Colour4(0.98f, 0.88f, 0.34f, 1f);

        private readonly OsuSpriteText scoreValue;
        private readonly OsuSpriteText maxScoreValue;
        private readonly OsuSpriteText missValue;
        private readonly OsuSpriteText rateValue;
        private readonly OsuSpriteText playsValue;
        private readonly Box[] scaleBackgrounds = new Box[BmsScoreRankExtensions.SCALE.Length];
        private readonly OsuSpriteText[] scaleLabels = new OsuSpriteText[BmsScoreRankExtensions.SCALE.Length];
        private readonly Drawable[] scaleMarkers = new Drawable[BmsScoreRankExtensions.SCALE.Length];

        public BmsScoreDataPanel()
        {
            Size = new Vector2(540, 148);
            Masking = true;
            CornerRadius = 3;
            BorderThickness = 1.5f;
            BorderColour = border_colour;

            var markerCells = new Drawable[BmsScoreRankExtensions.SCALE.Length];
            var scaleCells = new Drawable[BmsScoreRankExtensions.SCALE.Length];

            for (int i = 0; i < scaleCells.Length; i++)
            {
                markerCells[i] = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = scaleMarkers[i] = new Triangle
                    {
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        Size = new Vector2(10, 6),
                        Scale = new Vector2(1, -1),
                        Colour = marker_colour,
                        Alpha = 0,
                    },
                };

                scaleCells[i] = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 1 },
                    Masking = true,
                    Children = new Drawable[]
                    {
                        scaleBackgrounds[i] = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = scale_colour,
                        },
                        scaleLabels[i] = new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                            Colour = Colour4.White.Opacity(0.88f),
                            Text = BmsScoreRankExtensions.SCALE[i].GetDisplayName(),
                        },
                    },
                };
            }

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = ColourInfo.GradientVertical(panel_top_colour, panel_bottom_colour),
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    RowDimensions = new[]
                    {
                        new Dimension(GridSizeMode.Absolute, 22),
                        new Dimension(),
                        new Dimension(GridSizeMode.Absolute, 8),
                        new Dimension(GridSizeMode.Absolute, 22),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Children = new Drawable[]
                                {
                                    new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Colour = ColourInfo.GradientHorizontal(header_left_colour, header_right_colour),
                                    },
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Margin = new MarginPadding { Left = 10 },
                                        Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                                        Colour = Colour4.White,
                                        Text = "SCORE DATA",
                                    },
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(8, 0),
                                        Margin = new MarginPadding { Right = 10 },
                                        Children = new Drawable[]
                                        {
                                            createHeaderIcon(FontAwesome.Solid.Trophy),
                                            createHeaderIcon(FontAwesome.Solid.ChartBar),
                                            createHeaderIcon(FontAwesome.Solid.PlayCircle),
                                        },
                                    },
                                },
                            },
                        },
                        new Drawable[]
                        {
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Horizontal = 12, Vertical = 4 },
                                RowDimensions = new[]
                                {
                                    new Dimension(GridSizeMode.Relative, 0.56f),
                                    new Dimension(GridSizeMode.Absolute, 1),
                                    new Dimension(),
                                },
                                Content = new[]
                                {
                                    new Drawable[]
                                    {
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Children = new Drawable[]
                                            {
                                                new OsuSpriteText
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                                                    Colour = label_colour,
                                                    Text = "SCORE",
                                                },
                                                new FillFlowContainer
                                                {
                                                    Anchor = Anchor.CentreRight,
                                                    Origin = Anchor.CentreRight,
                                                    AutoSizeAxes = Axes.Both,
                                                    Direction = FillDirection.Horizontal,
                                                    Spacing = new Vector2(8, 0),
                                                    Children = new Drawable[]
                                                    {
                                                        scoreValue = new OsuSpriteText
                                                        {
                                                            Anchor = Anchor.BottomLeft,
                                                            Origin = Anchor.BottomLeft,
                                                            Font = OsuFont.GetFont(size: 28, weight: FontWeight.Bold),
                                                            Colour = score_colour,
                                                            Text = "----",
                                                        },
                                                        maxScoreValue = new OsuSpriteText
                                                        {
                                                            Anchor = Anchor.BottomLeft,
                                                            Origin = Anchor.BottomLeft,
                                                            Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                                                            Colour = muted_colour,
                                                            Margin = new MarginPadding { Bottom = 4 },
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                    },
                                    new Drawable[]
                                    {
                                        new Box
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Colour = divider_colour,
                                        },
                                    },
                                    new Drawable[]
                                    {
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Children = new Drawable[]
                                            {
                                                new FillFlowContainer
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    AutoSizeAxes = Axes.Both,
                                                    Direction = FillDirection.Horizontal,
                                                    Spacing = new Vector2(8, 0),
                                                    Children = new Drawable[]
                                                    {
                                                        new OsuSpriteText
                                                        {
                                                            Anchor = Anchor.CentreLeft,
                                                            Origin = Anchor.CentreLeft,
                                                            Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                                                            Colour = label_colour,
                                                            Text = "MISS COUNT",
                                                        },
                                                        missValue = new OsuSpriteText
                                                        {
                                                            Anchor = Anchor.CentreLeft,
                                                            Origin = Anchor.CentreLeft,
                                                            Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                                                            Colour = value_colour,
                                                            Text = "-",
                                                        },
                                                    },
                                                },
                                                new FillFlowContainer
                                                {
                                                    Anchor = Anchor.CentreRight,
                                                    Origin = Anchor.CentreRight,
                                                    AutoSizeAxes = Axes.Both,
                                                    Direction = FillDirection.Horizontal,
                                                    Spacing = new Vector2(12, 0),
                                                    Children = new Drawable[]
                                                    {
                                                        rateValue = new OsuSpriteText
                                                        {
                                                            Anchor = Anchor.CentreLeft,
                                                            Origin = Anchor.CentreLeft,
                                                            Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                                            Colour = Colour4.White.Opacity(0.92f),
                                                            Text = "--.--%",
                                                        },
                                                        new FillFlowContainer
                                                        {
                                                            Anchor = Anchor.CentreLeft,
                                                            Origin = Anchor.CentreLeft,
                                                            AutoSizeAxes = Axes.Both,
                                                            Direction = FillDirection.Horizontal,
                                                            Spacing = new Vector2(5, 0),
                                                            Children = new Drawable[]
                                                            {
                                                                new OsuSpriteText
                                                                {
                                                                    Anchor = Anchor.CentreLeft,
                                                                    Origin = Anchor.CentreLeft,
                                                                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                                                                    Colour = label_colour,
                                                                    Text = "PLAYS",
                                                                },
                                                                playsValue = new OsuSpriteText
                                                                {
                                                                    Anchor = Anchor.CentreLeft,
                                                                    Origin = Anchor.CentreLeft,
                                                                    Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                                                    Colour = Colour4.White.Opacity(0.92f),
                                                                    Text = "0",
                                                                },
                                                            },
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                        new Drawable[]
                        {
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Horizontal = 6 },
                                Content = new[] { markerCells },
                            },
                        },
                        new Drawable[]
                        {
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Horizontal = 6, Bottom = 4 },
                                Content = new[] { scaleCells },
                            },
                        },
                    },
                },
            };

            ShowNoChart();
        }

        private static SpriteIcon createHeaderIcon(IconUsage icon) => new SpriteIcon
        {
            Size = new Vector2(11),
            Icon = icon,
            Colour = Colour4.White.Opacity(0.80f),
        };

        public void ShowNoChart() => showEmptyState();

        public void ShowNoRecord() => showEmptyState();

        internal void SetSummary(BmsScoreDataSummary summary)
        {
            if (!summary.HasRecord)
            {
                ShowNoRecord();
                return;
            }

            scoreValue.Text = summary.ExScore.HasValue ? summary.ExScore.Value.ToString(CultureInfo.InvariantCulture) : "----";
            maxScoreValue.Text = summary.MaxExScore is > 0 ? $"/ {summary.MaxExScore.Value.ToString(CultureInfo.InvariantCulture)}" : string.Empty;
            missValue.Text = summary.MissCount.HasValue ? summary.MissCount.Value.ToString(CultureInfo.InvariantCulture) : "-";
            rateValue.Text = summary.ExRate.HasValue ? $"{summary.ExRate.Value * 100:0.00}%" : "--.--%";
            playsValue.Text = summary.PlayCount.HasValue ? summary.PlayCount.Value.ToString(CultureInfo.InvariantCulture) : "0";

            updateScale(summary.DjLevel);
        }

        private void showEmptyState()
        {
            scoreValue.Text = "----";
            maxScoreValue.Text = string.Empty;
            missValue.Text = "-";
            rateValue.Text = "--.--%";
            playsValue.Text = "0";
            updateScale(null);
        }

        private void updateScale(BmsScoreRank? rank)
        {
            int activeIndex = rank.HasValue ? Array.IndexOf(BmsScoreRankExtensions.SCALE, rank.Value) : -1;

            for (int i = 0; i < scaleBackgrounds.Length; i++)
            {
                bool current = i == activeIndex;
                bool reached = activeIndex >= 0 && i <= activeIndex;

                scaleBackgrounds[i].Colour = current
                    ? scale_current_colour
                    : reached
                        ? scale_reached_colour
                        : scale_colour;

                scaleLabels[i].Colour = current ? Colour4.Black : Colour4.White.Opacity(reached ? 0.96f : 0.78f);
                scaleMarkers[i].Alpha = current ? 1 : 0;
            }
        }
    }
}
