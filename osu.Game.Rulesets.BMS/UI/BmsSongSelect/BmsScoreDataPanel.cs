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
    /// #417 step 1: the compact bottom-left "SCORE DATA" song-select HUD component.
    /// Replicates the reference panel structure: slim teal SCORE DATA header with icons on the right,
    /// compact data band with MISS COUNT, SCORE, BP, MINBP, and "{rate} PLAYS {count}" (with no RATE label),
    /// and the bottom F..AAA grade scale
    /// (from <see cref="BmsScoreRankExtensions.SCALE"/>, proportional 2:1:1:1:1:1:1:1 to BMS 1/9 thresholds)
    /// with metallic endcaps and a marker above the current grade. DJ LEVEL belongs to <see cref="BmsGradeLampPanel"/>.
    /// </summary>
    public partial class BmsScoreDataPanel : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        private static readonly Colour4 panel_top_colour = new Colour4(0.06f, 0.16f, 0.18f, 0.94f);
        private static readonly Colour4 panel_bottom_colour = new Colour4(0.03f, 0.06f, 0.08f, 0.96f);
        private static readonly Colour4 header_top_colour = new Colour4(0.18f, 0.46f, 0.54f, 0.92f);
        private static readonly Colour4 header_bottom_colour = new Colour4(0.07f, 0.20f, 0.26f, 0.88f);
        private static readonly Colour4 header_text_colour = new Colour4(0.76f, 0.96f, 1.00f, 1f);
        private static readonly Colour4 border_colour = new Colour4(0.54f, 0.84f, 0.90f, 0.92f);
        private static readonly Colour4 divider_colour = new Colour4(0.68f, 0.86f, 0.90f, 0.32f);
        private static readonly Colour4 endcap_top = new Colour4(0.94f, 0.96f, 0.98f, 1f);
        private static readonly Colour4 endcap_bottom = new Colour4(0.42f, 0.48f, 0.52f, 1f);
        private static readonly Colour4 score_colour = new Colour4(0.98f, 0.88f, 0.36f, 1f);
        private static readonly Colour4 value_colour = new Colour4(0.98f, 0.92f, 0.54f, 1f);
        private static readonly Colour4 label_colour = new Colour4(0.84f, 0.92f, 0.94f, 1f);
        private static readonly Colour4 muted_colour = new Colour4(0.55f, 0.66f, 0.68f, 1f);
        private static readonly Colour4 scale_frame_colour = new Colour4(0.03f, 0.06f, 0.09f, 0.98f);
        private static readonly Colour4 scale_colour = new Colour4(0.10f, 0.17f, 0.23f, 0.96f);
        private static readonly Colour4 scale_reached_colour = new Colour4(0.32f, 0.58f, 0.66f, 0.98f);
        private static readonly Colour4 scale_current_colour = new Colour4(0.44f, 0.80f, 0.90f, 1f);
        private static readonly Colour4 marker_colour = new Colour4(0.98f, 0.88f, 0.34f, 1f);

        private readonly OsuSpriteText scoreValue;
        private readonly OsuSpriteText maxScoreValue;
        private readonly OsuSpriteText missValue;
        private readonly OsuSpriteText bpValue;
        private readonly OsuSpriteText minBpValue;
        private readonly OsuSpriteText rateValue;
        private readonly OsuSpriteText playsValue;
        private readonly Box[] scaleBackgrounds = new Box[BmsScoreRankExtensions.SCALE.Length];
        private readonly OsuSpriteText[] scaleLabels = new OsuSpriteText[BmsScoreRankExtensions.SCALE.Length];
        private readonly Drawable[] scaleMarkers = new Drawable[BmsScoreRankExtensions.SCALE.Length];

        public BmsScoreDataPanel()
        {
            Size = new Vector2(540, 112);
            Masking = true;
            CornerRadius = 4;
            BorderThickness = 1.5f;
            BorderColour = border_colour;

            var scaleColumns = new Dimension[BmsScoreRankExtensions.SCALE.Length];
            var markerCells = new Drawable[BmsScoreRankExtensions.SCALE.Length];
            var scaleCells = new Drawable[BmsScoreRankExtensions.SCALE.Length];

            // Proportional to BMS 1/9 thresholds: F covers 2/9 (0..22.2%), E..AAA each cover 1/9.
            for (int i = 0; i < scaleCells.Length; i++)
            {
                scaleColumns[i] = new Dimension(GridSizeMode.Relative, i == 0 ? 2f / 9f : 1f / 9f);

                markerCells[i] = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = scaleMarkers[i] = new Triangle
                    {
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        Size = new Vector2(9, 5),
                        Scale = new Vector2(1, -1),
                        Colour = marker_colour,
                        Alpha = 0,
                    },
                };

                scaleCells[i] = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 0.75f },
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
                            Colour = Colour4.White.Opacity(0.92f),
                            Text = BmsScoreRankExtensions.SCALE[i].GetDisplayName(),
                        },
                    },
                };
            }

            var bandColumns = new[]
            {
                new Dimension(GridSizeMode.Absolute, 22),
                new Dimension(GridSizeMode.Relative, 0.25f),
                new Dimension(GridSizeMode.Relative, 0.34f),
                new Dimension(),
            };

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
                        new Dimension(GridSizeMode.Absolute, 19),
                        new Dimension(),
                        new Dimension(GridSizeMode.Absolute, 7),
                        new Dimension(GridSizeMode.Absolute, 23),
                    },
                    Content = new[]
                    {
                        // Slim teal header bar: SCORE DATA + small right icons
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
                                        Colour = ColourInfo.GradientVertical(header_top_colour, header_bottom_colour),
                                    },
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Margin = new MarginPadding { Left = 10 },
                                        Font = OsuFont.GetFont(size: 10.5f, weight: FontWeight.Bold),
                                        Colour = header_text_colour,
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
                        // Two-line data band: upper line (icon, MISS COUNT, SCORE), lower line (values + "{rate} PLAYS {count}")
                        new Drawable[]
                        {
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Horizontal = 10, Vertical = 3 },
                                RowDimensions = new[]
                                {
                                    new Dimension(GridSizeMode.Absolute, 18),
                                    new Dimension(GridSizeMode.Absolute, 1),
                                    new Dimension(),
                                },
                                Content = new[]
                                {
                                    new Drawable[]
                                    {
                                        new GridContainer
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            ColumnDimensions = bandColumns,
                                            Content = new[]
                                            {
                                                new[]
                                                {
                                                    new SpriteIcon
                                                    {
                                                        Anchor = Anchor.Centre,
                                                        Origin = Anchor.Centre,
                                                        Size = new Vector2(11),
                                                        Icon = FontAwesome.Solid.ClipboardList,
                                                        Colour = label_colour,
                                                    },
                                                    createBandLabel("MISS COUNT", Anchor.CentreLeft),
                                                    createBandLabel("SCORE", Anchor.Centre),
                                                    Empty(),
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
                                        new GridContainer
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            ColumnDimensions = bandColumns,
                                            Content = new[]
                                            {
                                                new[]
                                                {
                                                    Empty(),
                                                    new FillFlowContainer
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        AutoSizeAxes = Axes.Both,
                                                        Direction = FillDirection.Vertical,
                                                        Children = new Drawable[]
                                                        {
                                                            missValue = new OsuSpriteText
                                                            {
                                                                Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold),
                                                                Colour = value_colour,
                                                                Text = "-",
                                                            },
                                                            bpValue = new OsuSpriteText
                                                            {
                                                                Font = OsuFont.GetFont(size: 9, weight: FontWeight.Bold),
                                                                Colour = muted_colour,
                                                                Text = "BP -",
                                                            },
                                                        },
                                                    },
                                                    new FillFlowContainer
                                                    {
                                                        Anchor = Anchor.Centre,
                                                        Origin = Anchor.Centre,
                                                        AutoSizeAxes = Axes.Both,
                                                        Direction = FillDirection.Vertical,
                                                        Children = new Drawable[]
                                                        {
                                                            new FillFlowContainer
                                                            {
                                                                Anchor = Anchor.Centre,
                                                                Origin = Anchor.Centre,
                                                                AutoSizeAxes = Axes.Both,
                                                                Direction = FillDirection.Horizontal,
                                                                Spacing = new Vector2(5, 0),
                                                                Children = new Drawable[]
                                                                {
                                                                    scoreValue = new OsuSpriteText
                                                                    {
                                                                        Anchor = Anchor.BottomLeft,
                                                                        Origin = Anchor.BottomLeft,
                                                                        Font = OsuFont.GetFont(size: 22, weight: FontWeight.Bold),
                                                                        Colour = score_colour,
                                                                        Text = "----",
                                                                    },
                                                                    maxScoreValue = new OsuSpriteText
                                                                    {
                                                                        Anchor = Anchor.BottomLeft,
                                                                        Origin = Anchor.BottomLeft,
                                                                        Margin = new MarginPadding { Bottom = 3 },
                                                                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                                                                        Colour = muted_colour,
                                                                    },
                                                                },
                                                            },
                                                            minBpValue = new OsuSpriteText
                                                            {
                                                                Anchor = Anchor.Centre,
                                                                Origin = Anchor.Centre,
                                                                Font = OsuFont.GetFont(size: 9, weight: FontWeight.Bold),
                                                                Colour = muted_colour,
                                                                Text = "MINBP -",
                                                            },
                                                        },
                                                    },
                                                    // Percentage sits directly beside "PLAYS {count}" with no RATE label
                                                    new FillFlowContainer
                                                    {
                                                        Anchor = Anchor.CentreRight,
                                                        Origin = Anchor.CentreRight,
                                                        AutoSizeAxes = Axes.Both,
                                                        Direction = FillDirection.Horizontal,
                                                        Spacing = new Vector2(10, 0),
                                                        Children = new Drawable[]
                                                        {
                                                            rateValue = new OsuSpriteText
                                                            {
                                                                Anchor = Anchor.CentreLeft,
                                                                Origin = Anchor.CentreLeft,
                                                                Font = OsuFont.GetFont(size: 14, weight: FontWeight.Bold),
                                                                Colour = Colour4.White.Opacity(0.95f),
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
                                                                        Font = OsuFont.GetFont(size: 14, weight: FontWeight.Bold),
                                                                        Colour = Colour4.White.Opacity(0.95f),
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
                        },
                        // Marker row above current grade (aligned to exact 2:1:1:1:1:1:1:1 scale columns)
                        new Drawable[]
                        {
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Horizontal = 13 },
                                ColumnDimensions = scaleColumns,
                                Content = new[] { markerCells },
                            },
                        },
                        // Bottom F..AAA scale with metallic endcaps and dark frame
                        new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Horizontal = 4, Bottom = 3 },
                                Child = new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Masking = true,
                                    CornerRadius = 2,
                                    Children = new Drawable[]
                                    {
                                        new Box
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Colour = scale_frame_colour,
                                        },
                                        new GridContainer
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            ColumnDimensions = new[]
                                            {
                                                new Dimension(GridSizeMode.Absolute, 8),
                                                new Dimension(),
                                                new Dimension(GridSizeMode.Absolute, 8),
                                            },
                                            Content = new[]
                                            {
                                                new[]
                                                {
                                                    createEndcap(),
                                                    new GridContainer
                                                    {
                                                        RelativeSizeAxes = Axes.Both,
                                                        Padding = new MarginPadding { Horizontal = 1, Vertical = 1 },
                                                        ColumnDimensions = scaleColumns,
                                                        Content = new[] { scaleCells },
                                                    },
                                                    createEndcap(),
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            };

            ShowNoChart();
        }

        private static OsuSpriteText createBandLabel(string text, Anchor anchor) => new OsuSpriteText
        {
            Anchor = anchor,
            Origin = anchor,
            Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
            Colour = label_colour,
            Text = text,
        };

        private static Drawable createEndcap() => new Box
        {
            RelativeSizeAxes = Axes.Both,
            Colour = ColourInfo.GradientVertical(endcap_top, endcap_bottom),
        };

        private static SpriteIcon createHeaderIcon(IconUsage icon) => new SpriteIcon
        {
            Size = new Vector2(10),
            Icon = icon,
            Colour = header_text_colour.Opacity(0.85f),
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
            maxScoreValue.Text = summary.MaxExScore is > 0
                ? $"/ {summary.MaxExScore.Value.ToString(CultureInfo.InvariantCulture)} {summary.ScoreMode?.ToString() ?? string.Empty}"
                : summary.ScoreMode?.ToString() ?? string.Empty;
            missValue.Text = summary.MissCount.HasValue ? summary.MissCount.Value.ToString(CultureInfo.InvariantCulture) : "-";
            bpValue.Text = $"BP {summary.Bp?.ToString(CultureInfo.InvariantCulture) ?? "-"}";
            minBpValue.Text = $"MINBP {summary.MinBp?.ToString(CultureInfo.InvariantCulture) ?? "-"}";
            rateValue.Text = summary.ExRate.HasValue ? $"{summary.ExRate.Value * 100:0.00}%" : "--.--%";
            playsValue.Text = summary.PlayCount.HasValue ? summary.PlayCount.Value.ToString(CultureInfo.InvariantCulture) : "0";

            updateScale(summary.DjLevel);
        }

        private void showEmptyState()
        {
            scoreValue.Text = "----";
            maxScoreValue.Text = string.Empty;
            missValue.Text = "-";
            bpValue.Text = "BP -";
            minBpValue.Text = "MINBP -";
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
