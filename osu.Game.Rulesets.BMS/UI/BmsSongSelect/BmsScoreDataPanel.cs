// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Graphics;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Graphics.Sprites;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// #417 step 1: the bottom-left "SCORE DATA" panel of the dedicated BMS song select.
    /// Shows the DJ LEVEL, EX SCORE, MISS COUNT, EX SCORE rate, PLAYS and the DJ LEVEL scale for the selected chart.
    /// Fields the local data does not record are hidden rather than filled with placeholder values.
    /// </summary>
    internal partial class BmsScoreDataPanel : CompositeDrawable
    {
        private static readonly Colour4 panel_colour = new Colour4(0.035f, 0.065f, 0.075f, 0.94f);
        private static readonly Colour4 accent_colour = new Colour4(0.86f, 0.93f, 0.32f, 1);
        private static readonly Colour4 score_colour = new Colour4(0.98f, 0.86f, 0.36f, 1);
        private static readonly Colour4 muted_colour = new Colour4(0.61f, 0.68f, 0.68f, 1);
        private static readonly Colour4 scale_colour = new Colour4(0.16f, 0.30f, 0.36f, 1);
        private static readonly Colour4 scale_reached_colour = new Colour4(0.30f, 0.55f, 0.62f, 1);
        private static readonly Colour4 scale_current_colour = new Colour4(0.86f, 0.93f, 0.32f, 1);

        private readonly Container levelBadge;
        private readonly OsuSpriteText levelText;
        private readonly OsuSpriteText scoreLabel;
        private readonly OsuSpriteText scoreValue;
        private readonly OsuSpriteText maxScoreValue;
        private readonly FillFlowContainer missFlow;
        private readonly OsuSpriteText missValue;
        private readonly OsuSpriteText rateValue;
        private readonly FillFlowContainer playsFlow;
        private readonly OsuSpriteText playsValue;
        private readonly OsuSpriteText statusText;
        private readonly Box[] scaleBackgrounds = new Box[BmsScoreRankExtensions.SCALE.Length];
        private readonly OsuSpriteText[] scaleLabels = new OsuSpriteText[BmsScoreRankExtensions.SCALE.Length];

        public BmsScoreDataPanel()
        {
            var scaleCells = new Drawable[BmsScoreRankExtensions.SCALE.Length];

            for (int i = 0; i < scaleCells.Length; i++)
            {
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
                            Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                            Colour = Colour4.White.Opacity(0.85f),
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
                    Colour = panel_colour,
                },
                new Box
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 2,
                    Colour = accent_colour,
                },
                new OsuSpriteText
                {
                    Position = new Vector2(12, 7),
                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                    Colour = accent_colour,
                    Text = "SCORE DATA",
                },
                levelBadge = new Container
                {
                    Position = new Vector2(12, 26),
                    Size = new Vector2(52, 44),
                    Masking = true,
                    CornerRadius = 4,
                    BorderThickness = 2,
                    BorderColour = score_colour,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Colour4(0.02f, 0.03f, 0.04f, 1),
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Position = new Vector2(0, 2),
                            Font = OsuFont.GetFont(size: 7, weight: FontWeight.Bold),
                            Colour = muted_colour,
                            Text = "DJ LEVEL",
                        },
                        levelText = new OsuSpriteText
                        {
                            Anchor = Anchor.BottomCentre,
                            Origin = Anchor.BottomCentre,
                            Position = new Vector2(0, -1),
                            Font = OsuFont.GetFont(size: 24, weight: FontWeight.Bold),
                            Colour = score_colour,
                        },
                    },
                },
                scoreLabel = new OsuSpriteText
                {
                    Position = new Vector2(78, 38),
                    Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                    Colour = Colour4.White.Opacity(0.85f),
                    Text = "SCORE",
                },
                scoreValue = new OsuSpriteText
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Position = new Vector2(-12, 28),
                    Font = OsuFont.GetFont(size: 28, weight: FontWeight.Bold),
                    Colour = score_colour,
                },
                maxScoreValue = new OsuSpriteText
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Position = new Vector2(-70, 40),
                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                    Colour = muted_colour,
                },
                missFlow = labelledValue(new Vector2(12, 76), "MISS COUNT", out missValue),
                rateValue = new OsuSpriteText
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(20, 76),
                    Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                    Colour = Colour4.White,
                },
                playsFlow = labelledValue(Vector2.Zero, "PLAYS", out playsValue),
                statusText = new OsuSpriteText
                {
                    Position = new Vector2(12, 44),
                    Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                    Colour = muted_colour,
                },
                new GridContainer
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    RelativeSizeAxes = Axes.X,
                    Height = 20,
                    Padding = new MarginPadding { Horizontal = 10, Bottom = 0 },
                    Margin = new MarginPadding { Bottom = 6 },
                    ColumnDimensions = createScaleColumns(),
                    Content = new[] { scaleCells },
                },
            };

            playsFlow.Anchor = Anchor.TopRight;
            playsFlow.Origin = Anchor.TopRight;
            playsFlow.Position = new Vector2(-12, 76);

            ShowNoChart();
        }

        private static Dimension[] createScaleColumns()
        {
            var columns = new Dimension[BmsScoreRankExtensions.SCALE.Length];

            for (int i = 0; i < columns.Length; i++)
                columns[i] = new Dimension(GridSizeMode.Distributed);

            return columns;
        }

        private static FillFlowContainer labelledValue(Vector2 position, string label, out OsuSpriteText value)
        {
            return new FillFlowContainer
            {
                Position = position,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(8, 0),
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                        Colour = muted_colour,
                        Text = label,
                    },
                    value = new OsuSpriteText
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                        Colour = Colour4.White,
                    },
                },
            };
        }

        /// <summary>No chart is selected (folder, table or empty list).</summary>
        public void ShowNoChart() => showStatus("SELECT A CHART");

        /// <summary>A chart is selected but the local stores have no play of it.</summary>
        public void ShowNoRecord() => showStatus("NO RECORD");

        private void showStatus(string text)
        {
            setDataVisible(false);
            statusText.Text = text;
            statusText.Alpha = 1;
            updateScale(null);
        }

        public void SetSummary(BmsScoreDataSummary summary)
        {
            if (!summary.HasRecord)
            {
                ShowNoRecord();
                return;
            }

            statusText.Alpha = 0;
            setDataVisible(true);

            levelBadge.Alpha = summary.DjLevel == null ? 0 : 1;
            levelText.Text = summary.DjLevel?.GetDisplayName() ?? string.Empty;

            scoreLabel.Alpha = scoreValue.Alpha = summary.ExScore == null ? 0 : 1;
            scoreValue.Text = summary.ExScore?.ToString() ?? string.Empty;
            maxScoreValue.Alpha = summary.MaxExScore == null ? 0 : 1;
            maxScoreValue.Text = summary.MaxExScore == null ? string.Empty : $"/ {summary.MaxExScore}";

            missFlow.Alpha = summary.MissCount == null ? 0 : 1;
            missValue.Text = summary.MissCount?.ToString() ?? string.Empty;

            rateValue.Alpha = summary.ExRate == null ? 0 : 1;
            rateValue.Text = summary.ExRate == null ? string.Empty : summary.ExRate.Value.ToString("P2");

            playsFlow.Alpha = summary.PlayCount == null ? 0 : 1;
            playsValue.Text = summary.PlayCount?.ToString() ?? string.Empty;

            updateScale(summary.DjLevel);
        }

        private void setDataVisible(bool visible)
        {
            float alpha = visible ? 1 : 0;
            levelBadge.Alpha = alpha;
            scoreLabel.Alpha = alpha;
            scoreValue.Alpha = alpha;
            maxScoreValue.Alpha = alpha;
            missFlow.Alpha = alpha;
            rateValue.Alpha = alpha;
            playsFlow.Alpha = alpha;
        }

        private void updateScale(BmsScoreRank? currentLevel)
        {
            int current = currentLevel == null ? -1 : (int)currentLevel.Value;

            for (int i = 0; i < scaleBackgrounds.Length; i++)
            {
                if (i == current)
                {
                    scaleBackgrounds[i].Colour = scale_current_colour;
                    scaleLabels[i].Colour = Colour4.Black;
                }
                else
                {
                    scaleBackgrounds[i].Colour = current >= 0 && i < current ? scale_reached_colour : scale_colour;
                    scaleLabels[i].Colour = Colour4.White.Opacity(current >= 0 && i < current ? 0.95f : 0.7f);
                }
            }
        }
    }
}
