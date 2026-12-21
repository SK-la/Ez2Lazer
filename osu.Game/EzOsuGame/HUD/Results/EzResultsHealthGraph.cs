// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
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
    public partial class EzResultsHealthGraph : EzResultsGraphComponent
    {
        internal IReadOnlyList<HealthValue> DisplayedSeries { get; private set; } = Array.Empty<HealthValue>();

        [Resolved(CanBeNull = true)]
        private Ez2ConfigManager? ezConfig { get; set; }

        private EzResultsScoreSnapshot? appliedSnapshot;
        private IBindable<double>? offsetPreview;
        private int appliedGeneration;

        protected override bool RequiresPlayableBeatmap => false;

        protected override bool CanLoadFromScore(ScoreInfo scoreInfo)
            => scoreInfo.HitEvents.Count > 0 || scoreInfo.HealthGraph.Count > 0;

        protected override void LoadComplete()
        {
            base.LoadComplete();
            bindOffsetPreview();
        }

        protected override void ApplySnapshot(EzResultsScoreSnapshot snapshot, int generation)
        {
            if (!IsCurrentLoad(generation))
                return;

            appliedSnapshot = snapshot;
            appliedGeneration = generation;
            bindOffsetPreview();

            if (offsetPreview == null)
                showSnapshotOrPreview();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
                unbindOffsetPreview();

            base.Dispose(isDisposing);
        }

        internal static IReadOnlyList<HitEvent> CreateOffsetPreviewEvents(IReadOnlyList<HitEvent> hitEvents, double delta)
        {
            if (delta == 0)
                return hitEvents;

            return hitEvents.Select(e =>
            {
                double shifted = e.TimeOffset + delta;
                return new HitEvent(shifted, e.GameplayRate, rejudge(e, shifted), e.HitObject, e.LastHitObject, e.Position);
            }).ToList();
        }

        private void bindOffsetPreview()
        {
            unbindOffsetPreview();

            if (ezConfig == null || appliedSnapshot is not { FromEnvironmentAnalysis: true })
                return;

            var setting = appliedSnapshot.Score.Ruleset.OnlineID == 3 ? Ez2Setting.OffsetPlusMania : Ez2Setting.OffsetPlusNonMania;
            offsetPreview = ezConfig.GetBindable<double>(setting).GetBoundCopy();
            offsetPreview.BindValueChanged(_ =>
            {
                if (appliedSnapshot == null || !IsCurrentLoad(appliedGeneration))
                    return;

                showSnapshotOrPreview();
            });

            showSnapshotOrPreview();
        }

        private void unbindOffsetPreview()
        {
            offsetPreview?.UnbindAll();
            offsetPreview = null;
        }

        private void showSnapshotOrPreview()
        {
            if (appliedSnapshot == null)
                return;

            var snapshot = appliedSnapshot;
            double liveOffset = offsetPreview?.Value ?? snapshot.OffsetPlus;
            double delta = snapshot.FromEnvironmentAnalysis ? liveOffset - snapshot.OffsetPlus : 0;

            IReadOnlyList<HealthValue> series;

            if (delta != 0 && snapshot.HitEvents.Count > 0)
                series = previewHealth(snapshot, delta);
            else if (snapshot.IsHypothetical)
                series = snapshot.HealthGraph;
            else
                series = snapshot.HealthGraph.Count > 0 ? snapshot.HealthGraph : EzResultsHealthSeries.Simulate(snapshot.HitEvents);

            var cleaned = HealthCurve.Sanitise(series);

            if (cleaned.Count == 0)
            {
                DisplayedSeries = Array.Empty<HealthValue>();
                ShowDataUnavailable();
                return;
            }

            DisplayedSeries = cleaned;
            ReplaceContent(new HealthCurve(cleaned)
            {
                RelativeSizeAxes = Axes.Both,
            });
        }

        private static IReadOnlyList<HealthValue> previewHealth(EzResultsScoreSnapshot snapshot, double delta)
        {
            var previewEvents = CreateOffsetPreviewEvents(snapshot.HitEvents, delta);

            if (snapshot.PlayableBeatmap != null)
            {
                return EzResultsHealthSimulator.Simulate(
                    snapshot.Score,
                    snapshot.PlayableBeatmap,
                    previewEvents,
                    snapshot.HealthMode ?? EzEnumHealthMode.Lazer);
            }

            return EzResultsHealthSeries.Simulate(previewEvents);
        }

        private static HitResult rejudge(HitEvent hitEvent, double shiftedOffset)
        {
            HitWindows? windows = hitEvent.HitObject.HitWindows;

            if (windows == null || windows == HitWindows.Empty)
                return hitEvent.Result;

            var result = windows.ResultFor(shiftedOffset);
            return result == HitResult.None ? HitResult.Miss : result;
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

            internal RectangleF PlotScreenRect
            {
                get
                {
                    if (graphContainer == null)
                        return default;

                    Vector2 topLeft = graphContainer.ToScreenSpace(new Vector2(graphContainer.Padding.Left, graphContainer.Padding.Top));
                    Vector2 bottomRight = graphContainer.ToScreenSpace(graphContainer.DrawSize - new Vector2(graphContainer.Padding.Right, graphContainer.Padding.Bottom));
                    return new RectangleF(topLeft.X, topLeft.Y, bottomRight.X - topLeft.X, bottomRight.Y - topLeft.Y);
                }
            }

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
                    Padding = new MarginPadding(EzResultsGraphPanel.PLOT_PADDING),
                    Child = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Vertical = EzResultsGraphPanel.PLOT_VERTICAL_PADDING },
                        Children = new Drawable[]
                        {
                            graphContainer = new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Left = EzResultsGraphPanel.LABEL_GUTTER },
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
