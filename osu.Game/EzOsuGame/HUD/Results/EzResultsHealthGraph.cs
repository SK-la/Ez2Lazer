// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Utils;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osuTK;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Health curve for the current Ez V2 results score.
    /// </summary>
    public partial class EzResultsHealthGraph : EzResultsAnalysisComponent
    {
        public EzResultsHealthGraph()
        {
            Width = 420;
            Height = 200;
            Masking = true;
        }

        protected override bool RequiresPlayableBeatmap => false;

        protected override bool CanLoadFromScore(ScoreInfo scoreInfo)
            => scoreInfo.HitEvents.Count > 0 || scoreInfo.HealthGraph.Count > 0;

        protected override void ApplySnapshot(EzResultsScoreSnapshot snapshot, int generation)
        {
            if (!IsCurrentLoad(generation))
                return;

            var series = snapshot.HealthGraph.Count > 0 ? snapshot.HealthGraph : EzResultsHealthSeries.Simulate(snapshot.HitEvents);
            var cleaned = HealthCurve.Sanitise(series);

            if (cleaned.Count == 0)
            {
                ShowDataUnavailable();
                return;
            }

            ReplaceContent(new HealthCurve(cleaned)
            {
                RelativeSizeAxes = Axes.Both,
            });
        }

        protected override void ShowPreviewFallback()
        {
            ReplaceContent(new HealthCurve(HealthCurve.Sanitise(EzResultsHealthSeries.CreatePreview()))
            {
                RelativeSizeAxes = Axes.Both,
            });
        }

        internal partial class HealthCurve : CompositeDrawable
        {
            private readonly IReadOnlyList<HealthValue> series;
            private readonly List<Vector2> vertices = [];
            private SmoothPath path = null!;
            private Container graphContainer = null!;
            private Vector2 lastAppliedSize;

            public HealthCurve(IReadOnlyList<HealthValue> series)
            {
                this.series = series;
            }

            public static IReadOnlyList<HealthValue> Sanitise(IReadOnlyList<HealthValue> source)
            {
                if (source.Count == 0)
                    return Array.Empty<HealthValue>();

                var cleaned = new List<HealthValue>(source.Count);

                foreach (var point in source)
                {
                    if (!double.IsFinite(point.Time) || !double.IsFinite(point.Health))
                        continue;

                    cleaned.Add(new HealthValue(point.Time, Math.Clamp(point.Health, 0, 1)));
                }

                return cleaned;
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                RelativeSizeAxes = Axes.Both;
                Masking = true;

                InternalChild = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 5,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Colour4.Black,
                            Alpha = 0.6f,
                        },
                        new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Padding = new MarginPadding(10),
                            Child = new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Vertical = 5 },
                                Children = new Drawable[]
                                {
                                    graphContainer = new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Padding = new MarginPadding { Left = 40 },
                                    },
                                    new OsuSpriteText
                                    {
                                        Text = 1.ToLocalisableString(@"P0"),
                                        Colour = colours.Yellow,
                                        Origin = Anchor.TopLeft,
                                        RelativePositionAxes = Axes.Both,
                                    },
                                    new OsuSpriteText
                                    {
                                        Text = 0.5.ToLocalisableString(@"P0"),
                                        Colour = Interpolation.ValueAt(0.5, colours.Yellow, colours.Red, 0, 1),
                                        Origin = Anchor.CentreLeft,
                                        RelativePositionAxes = Axes.Both,
                                        Y = 0.5f,
                                    },
                                    new OsuSpriteText
                                    {
                                        Text = 0.ToLocalisableString(@"P0"),
                                        Colour = colours.Red,
                                        Origin = Anchor.BottomLeft,
                                        RelativePositionAxes = Axes.Both,
                                        Y = 1,
                                    },
                                },
                            },
                        },
                    },
                };

                for (int i = 0; i <= 4; ++i)
                {
                    graphContainer.Add(new Circle
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = i % 2 == 0 ? 2 : 1.5f,
                        Alpha = i % 2 == 0 ? 0.5f : 0.25f,
                        Colour = Interpolation.ValueAt((float)i / 4, colours.Yellow, colours.Red, 0, 1),
                        RelativePositionAxes = Axes.Y,
                        Y = (float)i / 4,
                    });
                }

                if (series.Count == 0)
                    return;

                double minTime = series.Min(v => v.Time);
                double maxTime = series.Max(v => v.Time);
                double timeRange = Math.Max(maxTime - minTime, 1);
                double minHealth = series.Min(v => v.Health);
                double maxHealth = series.Max(v => v.Health);

                Colour4 minHealthColour = Interpolation.ValueAt(minHealth, colours.Red, colours.Yellow, 0, 1);
                Colour4 maxHealthColour = Interpolation.ValueAt(maxHealth, colours.Red, colours.Yellow, 0, 1);

                graphContainer.Add(path = new SmoothPath
                {
                    Colour = ColourInfo.GradientVertical(maxHealthColour, minHealthColour),
                    PathRadius = 1.5f,
                });

                foreach (var point in series)
                {
                    float x = (float)((point.Time - minTime) / timeRange);
                    vertices.Add(new Vector2(x, 1 - (float)point.Health));
                }
            }

            protected override void Update()
            {
                base.Update();

                if (path == null)
                    return;

                Vector2 size = graphContainer.ChildSize;

                if (size.X <= 0 || size.Y <= 0 || size == lastAppliedSize)
                    return;

                path.ClearVertices();

                foreach (var vertex in vertices)
                    path.AddVertex(vertex * size);

                Vector2 origin = path.PositionInBoundingBox(new Vector2());

                if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y))
                    return;

                path.OriginPosition = origin;
                lastAppliedSize = size;
            }
        }
    }
}
