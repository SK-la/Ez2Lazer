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
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osuTK;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Health and accuracy curves for the current Ez V2 results score.
    /// </summary>
    public partial class EzResultsHealthGraph : EzResultsGraphComponent
    {
        internal const string EMPTY_HINT = HealthCurve.HINT_TEXT;

        internal IReadOnlyList<HealthValue> DisplayedSeries { get; private set; } = Array.Empty<HealthValue>();

        internal IReadOnlyList<AccuracyValue> DisplayedAccuracySeries { get; private set; } = Array.Empty<AccuracyValue>();

        [SettingSource("Show Health")]
        public BindableBool ShowHealth { get; } = new BindableBool(true);

        [SettingSource("Show Accuracy")]
        public BindableBool ShowAccuracy { get; } = new BindableBool(false);

        [Resolved(CanBeNull = true)]
        private Ez2ConfigManager? ezConfig { get; set; }

        private EzResultsScoreSnapshot? appliedSnapshot;
        private IBindable<double>? offsetPreview;
        private int appliedGeneration;

        public EzResultsHealthGraph()
        {
            ShowHealth.BindValueChanged(_ => refreshVisibleCurves());
            ShowAccuracy.BindValueChanged(_ => refreshVisibleCurves());
        }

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

        private void refreshVisibleCurves()
        {
            if (appliedSnapshot != null && IsCurrentLoad(appliedGeneration))
            {
                showSnapshotOrPreview();
                return;
            }

            if (IsLayoutEditorPreview)
                ShowPreviewFallback();
        }

        private void showSnapshotOrPreview()
        {
            if (appliedSnapshot == null)
                return;

            var snapshot = appliedSnapshot;
            double liveOffset = offsetPreview?.Value ?? snapshot.OffsetPlus;
            double delta = snapshot.FromEnvironmentAnalysis ? liveOffset - snapshot.OffsetPlus : 0;

            IReadOnlyList<HitEvent> hitEvents = snapshot.HitEvents;
            IReadOnlyList<HealthValue> series;

            if (delta != 0 && snapshot.HitEvents.Count > 0)
            {
                hitEvents = CreateOffsetPreviewEvents(snapshot.HitEvents, delta);
                series = previewHealth(snapshot, hitEvents);
            }
            else if (snapshot.IsHypothetical)
                series = snapshot.HealthGraph;
            else
                series = storedHealthSeries(snapshot);

            var cleanedHealth = HealthCurve.Sanitise(series);
            var cleanedAccuracy = EzResultsAccuracySeries.Sanitise(
                EzResultsAccuracySeries.Compute(hitEvents, snapshot.Score, snapshot.JudgeMode));

            DisplayedSeries = cleanedHealth;
            DisplayedAccuracySeries = cleanedAccuracy;
            showCurvesOrHint(cleanedHealth, cleanedAccuracy);
        }

        /// <summary>
        /// Health curve for a stored (non-hypothetical) score, in the same time order v1 draws it.
        /// </summary>
        /// <remarks>
        /// The health graph recorded during gameplay follows judgement application order. Mania passive misses are
        /// applied after later notes were already judged, but carry the missed note's own earlier time, so plotting the
        /// recorded points in stored order makes the line jump backwards. v1 instead recomputes health from the hit
        /// events ordered by object time, which is what this does whenever hit events are available.
        /// </remarks>
        private static IReadOnlyList<HealthValue> storedHealthSeries(EzResultsScoreSnapshot snapshot)
        {
            if (snapshot.HitEvents.Count > 0)
            {
                if (snapshot.PlayableBeatmap != null)
                {
                    return EzResultsHealthSimulator.Simulate(
                        snapshot.Score,
                        snapshot.PlayableBeatmap,
                        snapshot.HitEvents,
                        snapshot.HealthMode ?? storedHealthMode(snapshot.Score));
                }

                return EzResultsHealthSeries.Simulate(snapshot.HitEvents);
            }

            // Only a recorded graph is available; keep its values but never connect them backwards in time.
            return snapshot.HealthGraph.OrderBy(v => v.Time).ToList();
        }

        private static EzEnumHealthMode storedHealthMode(ScoreInfo score)
            => score.Ruleset.OnlineID == 3 && Enum.IsDefined((EzEnumHealthMode)score.HealthMode)
                ? (EzEnumHealthMode)score.HealthMode
                : EzEnumHealthMode.Lazer;

        private static IReadOnlyList<HealthValue> previewHealth(EzResultsScoreSnapshot snapshot, IReadOnlyList<HitEvent> previewEvents)
        {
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
            var health = ShowHealth.Value ? HealthCurve.Sanitise(EzResultsHealthSeries.CreatePreview()) : Array.Empty<HealthValue>();
            var accuracy = ShowAccuracy.Value ? EzResultsAccuracySeries.Sanitise(EzResultsAccuracySeries.CreatePreview()) : Array.Empty<AccuracyValue>();
            DisplayedSeries = health;
            DisplayedAccuracySeries = accuracy;
            showCurvesOrHint(health, accuracy);
        }

        protected override void ShowDataUnavailable()
        {
            if (!ShowHealth.Value && !ShowAccuracy.Value)
            {
                DisplayedSeries = Array.Empty<HealthValue>();
                DisplayedAccuracySeries = Array.Empty<AccuracyValue>();
                showHint();
                return;
            }

            base.ShowDataUnavailable();
        }

        private void showCurvesOrHint(IReadOnlyList<HealthValue> health, IReadOnlyList<AccuracyValue> accuracy)
        {
            if (!ShowHealth.Value && !ShowAccuracy.Value)
            {
                showHint();
                return;
            }

            bool drawHealth = ShowHealth.Value && health.Count > 0;
            bool drawAccuracy = ShowAccuracy.Value && accuracy.Count > 0;

            if (!drawHealth && !drawAccuracy)
            {
                if (IsLayoutEditorPreview)
                {
                    ShowPreviewFallback();
                    return;
                }

                ShowDataUnavailable();
                return;
            }

            ReplaceContent(new HealthCurve(health, accuracy, drawHealth, drawAccuracy)
            {
                RelativeSizeAxes = Axes.Both,
            });
        }

        private void showHint()
        {
            ReplaceContent(new HealthCurve(Array.Empty<HealthValue>(), Array.Empty<AccuracyValue>(), false, false)
            {
                RelativeSizeAxes = Axes.Both,
            });
        }

        internal partial class HealthCurve : CompositeDrawable
        {
            public const string HINT_TEXT = "Enable Health or Accuracy";
            public const string HEALTH_PATH_NAME = "Health";
            public const string ACCURACY_PATH_NAME = "Accuracy";

            private readonly IReadOnlyList<HealthValue> series;
            private readonly IReadOnlyList<AccuracyValue> accuracySeries;
            private readonly bool showHealth;
            private readonly bool showAccuracy;
            private readonly List<Vector2> vertices = [];
            private readonly List<Vector2> accuracyVertices = [];
            private SmoothPath? path;
            private SmoothPath? accuracyPath;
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
                : this(series, Array.Empty<AccuracyValue>(), true, false)
            {
            }

            public HealthCurve(IReadOnlyList<HealthValue> series, IReadOnlyList<AccuracyValue> accuracySeries, bool showHealth, bool showAccuracy)
            {
                this.series = series;
                this.accuracySeries = accuracySeries;
                this.showHealth = showHealth;
                this.showAccuracy = showAccuracy;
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

                if (!showHealth && !showAccuracy)
                {
                    graphContainer.Add(new OsuSpriteText
                    {
                        Text = HINT_TEXT,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Font = OsuFont.Style.Caption1,
                    });
                    return;
                }

                addLegend(colours);

                bool hasHealth = showHealth && series.Count > 0;
                bool hasAccuracy = showAccuracy && accuracySeries.Count > 0;

                if (!hasHealth && !hasAccuracy)
                    return;

                double minTime = double.PositiveInfinity;
                double maxTime = double.NegativeInfinity;

                if (hasHealth)
                {
                    minTime = Math.Min(minTime, series.Min(v => v.Time));
                    maxTime = Math.Max(maxTime, series.Max(v => v.Time));
                }

                if (hasAccuracy)
                {
                    minTime = Math.Min(minTime, accuracySeries.Min(v => v.Time));
                    maxTime = Math.Max(maxTime, accuracySeries.Max(v => v.Time));
                }

                double timeRange = Math.Max(maxTime - minTime, 1);

                if (hasHealth)
                {
                    double minHealth = series.Min(v => v.Health);
                    double maxHealth = series.Max(v => v.Health);

                    Colour4 minHealthColour = Interpolation.ValueAt(minHealth, colours.Red, colours.Yellow, 0, 1);
                    Colour4 maxHealthColour = Interpolation.ValueAt(maxHealth, colours.Red, colours.Yellow, 0, 1);

                    graphContainer.Add(path = new SmoothPath
                    {
                        Name = HEALTH_PATH_NAME,
                        Colour = ColourInfo.GradientVertical(maxHealthColour, minHealthColour),
                        PathRadius = 1.5f,
                    });

                    foreach (var point in series)
                    {
                        float x = (float)((point.Time - minTime) / timeRange);
                        vertices.Add(new Vector2(x, 1 - (float)point.Health));
                    }
                }

                if (hasAccuracy)
                {
                    graphContainer.Add(accuracyPath = new SmoothPath
                    {
                        Name = ACCURACY_PATH_NAME,
                        Colour = colours.Cyan,
                        PathRadius = 1.75f,
                    });

                    foreach (var point in accuracySeries)
                    {
                        float x = (float)((point.Time - minTime) / timeRange);
                        accuracyVertices.Add(new Vector2(x, 1 - (float)point.Accuracy));
                    }
                }
            }

            private void addLegend(OsuColour colours)
            {
                var legend = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(8, 0),
                    Margin = new MarginPadding { Right = 2, Top = 1 },
                };

                if (showHealth)
                    legend.Add(createLegendItem("Health", colours.Yellow));

                if (showAccuracy)
                    legend.Add(createLegendItem("Accuracy", colours.Cyan));

                graphContainer.Add(legend);
            }

            private static Drawable createLegendItem(string label, Colour4 colour)
            {
                return new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(4, 0),
                    Children = new Drawable[]
                    {
                        new Circle
                        {
                            Size = new Vector2(7),
                            Colour = colour,
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                        },
                        new OsuSpriteText
                        {
                            Text = label,
                            Font = OsuFont.Style.Caption2,
                            Colour = colour,
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                        },
                    },
                };
            }

            protected override void Update()
            {
                base.Update();

                Vector2 size = graphContainer.ChildSize;

                if (size.X <= 0 || size.Y <= 0 || size == lastAppliedSize)
                    return;

                bool healthApplied = applyPath(path, vertices, size);
                bool accuracyApplied = applyPath(accuracyPath, accuracyVertices, size);

                if (healthApplied && accuracyApplied)
                    lastAppliedSize = size;
            }

            private static bool applyPath(SmoothPath? target, List<Vector2> points, Vector2 size)
            {
                if (target == null)
                    return true;

                target.ClearVertices();

                foreach (var vertex in points)
                    target.AddVertex(vertex * size);

                Vector2 origin = target.PositionInBoundingBox(new Vector2());

                if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y))
                    return false;

                target.OriginPosition = origin;
                return true;
            }
        }
    }
}
