// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Framework.Layout;
using osu.Framework.Utils;
using osu.Game.Graphics;
using osu.Game.Rulesets.Scoring;
using osuTK;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Health curve for the current Ez V2 results score.
    /// </summary>
    public partial class EzResultsV2HealthGraph : EzResultsV2AnalysisComponent
    {
        public EzResultsV2HealthGraph()
        {
            Width = 420;
            Height = 120;
        }

        protected override bool RequiresPlayableBeatmap => false;

        protected override void ApplySnapshot(EzResultsV2ScoreSnapshot snapshot, int generation)
        {
            if (!IsCurrentLoad(generation))
                return;

            var series = snapshot.HealthGraph.Count > 0 ? snapshot.HealthGraph : EzResultsV2HealthSeries.Simulate(snapshot.HitEvents);

            if (series.Count == 0)
            {
                ClearInternal(true);
                ShowUnavailable();
                return;
            }

            ReplaceContent(new HealthCurve(series)
            {
                RelativeSizeAxes = Axes.Both,
            });
        }

        protected override void ShowPreviewFallback()
        {
            ReplaceContent(new HealthCurve(EzResultsV2HealthSeries.CreatePreview())
            {
                RelativeSizeAxes = Axes.Both,
            });
        }

        internal partial class HealthCurve : CompositeDrawable
        {
            private readonly IReadOnlyList<HealthValue> series;
            private readonly List<Vector2> vertices = [];
            private readonly LayoutValue pathCached = new LayoutValue(Invalidation.DrawSize);
            private SmoothPath path = null!;
            private Container graphContainer = null!;

            public HealthCurve(IReadOnlyList<HealthValue> series)
            {
                this.series = series;
                AddLayout(pathCached);
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                InternalChild = graphContainer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                };

                if (series.Count == 0)
                    return;

                double minTime = series.Min(v => v.Time);
                double maxTime = series.Max(v => v.Time);
                double timeRange = maxTime - minTime;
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
                    float x = timeRange > 0 ? (float)((point.Time - minTime) / timeRange) : 0;
                    vertices.Add(new Vector2(x, 1 - (float)point.Health));
                }
            }

            protected override void Update()
            {
                base.Update();

                if (path == null || pathCached.IsValid)
                    return;

                path.ClearVertices();

                foreach (var vertex in vertices)
                    path.AddVertex(vertex * graphContainer.ChildSize);

                path.OriginPosition = path.PositionInBoundingBox(new Vector2());
                pathCached.Validate();
            }
        }
    }
}
