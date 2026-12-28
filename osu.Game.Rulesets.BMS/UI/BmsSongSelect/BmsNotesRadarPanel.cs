// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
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
    /// #417 step 6: six-axis BMS notes radar song-select HUD component.
    /// Reuses <see cref="EzRadarChart"/> from osu.Game instead of drawing a custom polygon graph,
    /// feeding the six IIDX-style axes (NOTES, PEAK, SCRATCH, SOFLAN, CHARGE, CHORD) from <see cref="BmsNotesRadarSummary"/>.
    /// Ratios are scaled onto [0, 1] by dividing VisualRatios [0, 2] by 2 so grid ring 2/4 represents 100.00 and the outer ring represents 200.00.
    /// </summary>
    public partial class BmsNotesRadarPanel : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        private const float chart_size = 148f;

        private static readonly Colour4 panel_colour = new Colour4(0.03f, 0.055f, 0.07f, 0.78f);
        private static readonly Colour4 title_colour = new Colour4(0.50f, 0.88f, 0.96f, 1f);

        // Distinct axis label colours clockwise from top: NOTES, PEAK, SCRATCH, SOFLAN, CHARGE, CHORD.
        private static readonly Colour4[] axis_colours =
        {
            new Colour4(0.95f, 0.42f, 0.72f, 1f), // NOTES
            new Colour4(0.98f, 0.66f, 0.28f, 1f), // PEAK
            new Colour4(0.96f, 0.36f, 0.36f, 1f), // SCRATCH
            new Colour4(0.32f, 0.86f, 0.92f, 1f), // SOFLAN
            new Colour4(0.58f, 0.56f, 0.98f, 1f), // CHARGE
            new Colour4(0.54f, 0.92f, 0.42f, 1f), // CHORD
        };

        // Clockwise from the top, matching BmsNotesRadarSummary.AXIS_LABELS.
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

            var children = new List<Drawable>
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = panel_colour,
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Y = 4,
                    Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                    Colour = title_colour,
                    Text = "NOTES RADAR",
                },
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
                        new OsuSpriteText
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
            for (int i = 0; i < valueTexts.Length; i++)
                valueTexts[i].Text = summary.AxisValues[i];

            float[] normalized = new float[BmsNotesRadarSummary.AXIS_LABELS.Count];

            if (summary.HasRadarData)
            {
                for (int i = 0; i < normalized.Length; i++)
                    normalized[i] = Math.Clamp(summary.VisualRatios[i] / (float)BmsNotesRadarSummary.MAX_VISUAL_RATIO, 0f, 1f);
            }

            chart.SetData(normalized);
        }
    }
}
