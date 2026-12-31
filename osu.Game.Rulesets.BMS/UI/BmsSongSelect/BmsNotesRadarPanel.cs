// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Six-axis song-select radar HUD for dedicated BMS song select.
    /// Prefers the unified Sunny skill axes when analysis is available; otherwise falls back to
    /// notes-density axes from <see cref="BmsNotesRadarSummary"/>.
    /// </summary>
    public partial class BmsNotesRadarPanel : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        private const float chart_size = 148f;

        private static readonly Colour4 panel_colour = new Colour4(0.03f, 0.055f, 0.07f, 0.78f);
        private static readonly Colour4 title_colour = new Colour4(0.50f, 0.88f, 0.96f, 1f);

        private static readonly Colour4[] axis_colours =
        {
            new Colour4(0.95f, 0.42f, 0.72f, 1f),
            new Colour4(0.98f, 0.66f, 0.28f, 1f),
            new Colour4(0.96f, 0.36f, 0.36f, 1f),
            new Colour4(0.32f, 0.86f, 0.92f, 1f),
            new Colour4(0.58f, 0.56f, 0.98f, 1f),
            new Colour4(0.54f, 0.92f, 0.42f, 1f),
        };

        private static readonly Vector2[] label_offsets =
        {
            new Vector2(0, -86),
            new Vector2(96, -42),
            new Vector2(96, 42),
            new Vector2(0, 86),
            new Vector2(-96, 42),
            new Vector2(-96, -42),
        };

        private readonly EzRadarChart chart;
        private readonly OsuSpriteText titleText;
        private readonly OsuSpriteText[] labelTexts = new OsuSpriteText[BmsNotesRadarSummary.AXIS_LABELS.Count];
        private readonly OsuSpriteText[] valueTexts = new OsuSpriteText[BmsNotesRadarSummary.AXIS_LABELS.Count];

        public BmsNotesRadarPanel()
        {
            Size = new Vector2(260, 240);
            Masking = true;
            CornerRadius = 6;

            chart = new EzRadarChart
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Y = 8,
                Size = new Vector2(chart_size),
                AxisCount = BmsNotesRadarSummary.AXIS_LABELS.Count,
                GridLevels = 4,
                GridColour = new Color4(120, 220, 235, 90),
                AxisColour = new Color4(120, 220, 235, 110),
                BaseFillColour = new Color4(12, 22, 28, 210),
                DataFillColour = new Color4(240, 82, 168, 128),
                DataStrokeColour = new Color4(255, 140, 210, 240),
                DataPointColour = new Color4(255, 220, 120, 255),
            };

            titleText = new OsuSpriteText
            {
                Anchor = Anchor.TopCentre,
                Origin = Anchor.TopCentre,
                Y = 4,
                Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                Colour = title_colour,
                Text = "NOTES RADAR",
            };

            var children = new List<Drawable>
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = panel_colour,
                },
                titleText,
                chart,
            };

            for (int i = 0; i < BmsNotesRadarSummary.AXIS_LABELS.Count; i++)
            {
                children.Add(new FillFlowContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Position = label_offsets[i] + new Vector2(0, 8),
                    Children = new Drawable[]
                    {
                        labelTexts[i] = new OsuSpriteText
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Font = OsuFont.GetFont(size: 9, weight: FontWeight.Bold),
                            Colour = axis_colours[i % axis_colours.Length],
                            Text = BmsNotesRadarSummary.AXIS_LABELS[i],
                        },
                        valueTexts[i] = new OsuSpriteText
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                            Colour = Colour4.White.Opacity(0.92f),
                            Text = BmsNotesRadarSummary.DASH,
                        },
                    },
                });
            }

            InternalChildren = children;
            SetSummary(BmsNotesRadarSummary.NoChart());
        }

        public void SetSummary(BmsNotesRadarSummary summary)
        {
            titleText.Text = "NOTES RADAR";

            for (int i = 0; i < labelTexts.Length; i++)
            {
                labelTexts[i].Text = BmsNotesRadarSummary.AXIS_LABELS[i];
                valueTexts[i].Text = summary.AxisValues[i];
            }

            float[] normalized = new float[BmsNotesRadarSummary.AXIS_LABELS.Count];

            if (summary.HasRadarData)
            {
                for (int i = 0; i < normalized.Length; i++)
                    normalized[i] = Math.Clamp(summary.VisualRatios[i] / (float)BmsNotesRadarSummary.MAX_VISUAL_RATIO, 0f, 1f);
            }

            chart.SetData(normalized);
        }

        /// <summary>
        /// Shows the unified Sunny skill radar. Falls back to a cleared notes radar when data is incomplete.
        /// </summary>
        public void SetSkillRadar(EzRadarChartData<string>? radarData, double? sunnySR = null)
        {
            if (radarData is not { Count: > 0 } data || data.Count != labelTexts.Length)
            {
                SetSummary(BmsNotesRadarSummary.Unavailable());
                return;
            }

            titleText.Text = "SKILL RADAR";

            double max = sunnySR is double sr && double.IsFinite(sr) && sr > 0 ? sr : 0;

            for (int i = 0; i < data.Count; i++)
            {
                if (double.IsFinite(data[i].Value) && data[i].Value > max)
                    max = data[i].Value;
            }

            if (max <= 0)
                max = 1;

            float[] normalized = new float[labelTexts.Length];

            for (int i = 0; i < labelTexts.Length; i++)
            {
                var axis = data[i];
                labelTexts[i].Text = axis.Axis;
                valueTexts[i].Text = double.IsFinite(axis.Value)
                    ? axis.Value.ToString(axis.Format, System.Globalization.CultureInfo.InvariantCulture)
                    : BmsNotesRadarSummary.DASH;
                normalized[i] = NormalizeAxisValue(axis.Value, max);
            }

            chart.SetData(normalized);
        }

        internal static float NormalizeAxisValue(double value, double max)
            => double.IsFinite(value) && double.IsFinite(max) && max > 0
                ? Math.Clamp((float)(value / max), 0f, 1f)
                : 0f;
    }
}
