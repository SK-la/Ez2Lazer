// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osuTK;
using osuTK.Graphics;
using Triangle = osu.Framework.Graphics.Primitives.Triangle;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// #417 step 6: center notes radar of the dedicated BMS song select.
    /// Draws a six-axis hexagon grid where the outer hexagon is 100.00 and values above 100 extend past it, capped at 200.00.
    /// The reference character under the radar is not drawn: the repository has no character image for this screen.
    /// </summary>
    internal partial class BmsNotesRadarPanel : CompositeDrawable
    {
        private const float panel_height = 136;
        private const float outer_grid_radius = 21;
        private const float graph_box_size = outer_grid_radius * 4 + 8;

        private static readonly Colour4 label_colour = new Colour4(0.36f, 0.80f, 0.92f, 1);

        // Clockwise from the top, matching BmsNotesRadarSummary.AxisLabels.
        private static readonly Vector2[] label_offsets =
        {
            new Vector2(0, -54),
            new Vector2(74, -26),
            new Vector2(74, 26),
            new Vector2(0, 54),
            new Vector2(-74, 26),
            new Vector2(-74, -26),
        };

        private readonly BmsNotesRadarGraph graph;
        private readonly OsuSpriteText[] valueTexts = new OsuSpriteText[BmsNotesRadarSummary.AxisLabels.Count];

        public BmsNotesRadarPanel()
        {
            RelativeSizeAxes = Axes.X;
            Height = panel_height;

            graph = new BmsNotesRadarGraph(outer_grid_radius)
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Size = new Vector2(graph_box_size),
            };

            var children = new List<Drawable>
            {
                graph,
            };

            for (int i = 0; i < BmsNotesRadarSummary.AxisLabels.Count; i++)
            {
                children.Add(new FillFlowContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Position = label_offsets[i],
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Font = OsuFont.GetFont(size: 9, weight: FontWeight.Bold),
                            Colour = label_colour,
                            Text = BmsNotesRadarSummary.AxisLabels[i],
                        },
                        valueTexts[i] = new OsuSpriteText
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                            Colour = Colour4.White,
                            Text = BmsNotesRadarSummary.DASH,
                        },
                    },
                });
            }

            InternalChildren = children.ToArray();
            graph.SetData(null);
        }

        public void SetSummary(BmsNotesRadarSummary summary)
        {
            for (int i = 0; i < valueTexts.Length; i++)
                valueTexts[i].Text = i < summary.AxisValues.Count ? summary.AxisValues[i] : BmsNotesRadarSummary.DASH;

            graph.SetData(summary.HasRadarData ? summary.VisualRatios : null);
        }

        private partial class BmsNotesRadarGraph : Drawable
        {
            private const int axis_count = 6;
            private const int grid_levels = 3;

            private static readonly Color4 base_fill_colour = new Color4(255, 255, 200, 26);
            private static readonly Color4 grid_colour = new Color4(170, 220, 235, 95);
            private static readonly Color4 outer_ring_colour = new Color4(210, 245, 255, 165);
            private static readonly Color4 axis_colour = new Color4(170, 220, 235, 85);
            private static readonly Color4 data_fill_colour = new Color4(72, 205, 235, 105);
            private static readonly Color4 data_stroke_colour = new Color4(120, 235, 255, 235);

            private readonly float outerRadius;
            private readonly float[] ratios = new float[axis_count];
            private bool hasPolygon;

            public BmsNotesRadarGraph(float outerRadius)
            {
                this.outerRadius = outerRadius;
            }

            public void SetData(IReadOnlyList<float>? visualRatios)
            {
                hasPolygon = false;

                for (int i = 0; i < axis_count; i++)
                {
                    float clamped = visualRatios != null && i < visualRatios.Count
                        ? Math.Clamp(visualRatios[i], 0f, (float)BmsNotesRadarSummary.MAX_VISUAL_RATIO)
                        : 0f;

                    ratios[i] = clamped;

                    if (clamped > 0f)
                        hasPolygon = true;
                }

                Invalidate(Invalidation.DrawNode);
            }

            protected override DrawNode CreateDrawNode() => new GraphDrawNode(this);

            private sealed class GraphDrawNode : DrawNode
            {
                private readonly BmsNotesRadarGraph source;
                private readonly float[] ratios = new float[axis_count];
                private readonly Vector2[] gridVertices = new Vector2[axis_count];
                private readonly Vector2[] dataVertices = new Vector2[axis_count];

                private Vector2 drawSize;
                private float outerRadius;
                private bool hasPolygon;

                public GraphDrawNode(BmsNotesRadarGraph source)
                    : base(source)
                {
                    this.source = source;
                }

                public override void ApplyState()
                {
                    base.ApplyState();

                    drawSize = source.DrawSize;
                    outerRadius = source.outerRadius;
                    hasPolygon = source.hasPolygon;

                    for (int i = 0; i < axis_count; i++)
                        ratios[i] = source.ratios[i];
                }

                protected override void Draw(IRenderer renderer)
                {
                    base.Draw(renderer);

                    if (DrawColourInfo.Colour.MaxAlpha < 0.001f || outerRadius <= 0)
                        return;

                    Vector2 center = drawSize * 0.5f;
                    Texture whitePixel = renderer.WhitePixel;

                    renderer.PushLocalMatrix(DrawInfo.Matrix);

                    fillUniformVertices(gridVertices, center, outerRadius);
                    drawPolygonFill(renderer, whitePixel, gridVertices, tint(base_fill_colour));

                    for (int level = 1; level < grid_levels; level++)
                    {
                        fillUniformVertices(gridVertices, center, outerRadius * (level / (float)grid_levels));
                        drawClosedPolyline(renderer, whitePixel, gridVertices, 1.0f, tint(grid_colour));
                    }

                    fillUniformVertices(gridVertices, center, outerRadius);
                    drawClosedPolyline(renderer, whitePixel, gridVertices, 1.5f, tint(outer_ring_colour));

                    ColourInfo axisTint = tint(axis_colour);

                    for (int i = 0; i < axis_count; i++)
                        drawSegment(renderer, whitePixel, center, gridVertices[i], 1.0f, axisTint);

                    if (hasPolygon)
                    {
                        for (int i = 0; i < axis_count; i++)
                        {
                            float angle = MathHelper.DegreesToRadians(360f / axis_count * i - 90f);
                            float dist = outerRadius * ratios[i];
                            dataVertices[i] = new Vector2(
                                center.X + dist * MathF.Cos(angle),
                                center.Y + dist * MathF.Sin(angle));
                        }

                        drawFanFill(renderer, whitePixel, center, dataVertices, tint(data_fill_colour));
                        drawClosedPolyline(renderer, whitePixel, dataVertices, 2.0f, tint(data_stroke_colour));
                    }

                    renderer.PopLocalMatrix();
                }

                private ColourInfo tint(Color4 colour)
                {
                    var result = DrawColourInfo.Colour;
                    result.ApplyChild(colour);
                    return result;
                }

                private static void fillUniformVertices(Vector2[] vertices, Vector2 center, float radius)
                {
                    for (int i = 0; i < axis_count; i++)
                    {
                        float angle = MathHelper.DegreesToRadians(360f / axis_count * i - 90f);
                        vertices[i] = new Vector2(
                            center.X + radius * MathF.Cos(angle),
                            center.Y + radius * MathF.Sin(angle));
                    }
                }

                private static void drawPolygonFill(IRenderer renderer, Texture texture, Vector2[] vertices, ColourInfo colour)
                {
                    for (int i = 1; i < vertices.Length - 1; i++)
                        renderer.DrawTriangle(texture, new Triangle(vertices[0], vertices[i], vertices[i + 1]), colour);
                }

                private static void drawFanFill(IRenderer renderer, Texture texture, Vector2 center, Vector2[] vertices, ColourInfo colour)
                {
                    for (int i = 0; i < vertices.Length; i++)
                        renderer.DrawTriangle(texture, new Triangle(center, vertices[i], vertices[(i + 1) % vertices.Length]), colour);
                }

                private static void drawClosedPolyline(IRenderer renderer, Texture texture, Vector2[] vertices, float thickness, ColourInfo colour)
                {
                    for (int i = 0; i < vertices.Length; i++)
                        drawSegment(renderer, texture, vertices[i], vertices[(i + 1) % vertices.Length], thickness, colour);
                }

                private static void drawSegment(IRenderer renderer, Texture texture, Vector2 a, Vector2 b, float thickness, ColourInfo colour)
                {
                    Vector2 diff = b - a;
                    float length = diff.Length;

                    if (length <= 0.001f)
                        return;

                    Vector2 perp = new Vector2(-diff.Y, diff.X) / length * (thickness * 0.5f);
                    renderer.DrawQuad(texture, new Quad(a + perp, b + perp, a - perp, b - perp), colour);
                }
            }
        }
    }
}
