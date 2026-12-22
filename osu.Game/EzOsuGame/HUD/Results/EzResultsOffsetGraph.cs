// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Judgement-offset scatter for Ez results HUD layouts, including window lines, labels and points.
    /// </summary>
    public partial class EzResultsOffsetGraph : EzResultsGraphComponent
    {
        public EzResultsOffsetGraph()
        {
            Masking = true;
        }

        internal IReadOnlyList<HitEvent> DisplayedHitEvents { get; private set; } = Array.Empty<HitEvent>();

        internal IReadOnlyList<double> DisplayedPreviewOffsets
            => this.ChildrenOfType<EzScoreGraphBase>().FirstOrDefault()?.DisplayedEventsForTesting.Select(e => e.TimeOffset).ToArray()
               ?? Array.Empty<double>();

        protected override bool RequiresPlayableBeatmap => true;

        protected override void ApplySnapshot(EzResultsScoreSnapshot snapshot, int generation)
        {
            if (snapshot.HitEvents.Count == 0)
            {
                ShowDataUnavailable();
                return;
            }

            var graphItem = snapshot.Statistics.FirstOrDefault(item => item.Name.ToString() == "Space Graph");
            var graph = graphItem?.CreateContent() as EzScoreGraphBase
                        ?? new EzResultsHitEventOffsetGraph(scoreForGraph(snapshot), beatmapForGraph(snapshot), hitWindowsForGraph(snapshot));

            fillHost(graph);
            graph.ShowText = false;
            graph.ShowHealthGraph = false;
            graph.ShowBoundaryLabels = true;
            graph.AllowStoredHitEventsFallback = true;
            graph.UseProvidedHitEventsOnly = snapshot.FromEnvironmentAnalysis;
            graph.SnapshotOffset = snapshot.FromEnvironmentAnalysis ? snapshot.OffsetPlus : 0;
            graph.UseHudPlotMargins();
            DisplayedHitEvents = snapshot.HitEvents;
            LoadComponentAsync(graph, loaded =>
            {
                if (IsDisposed || !IsCurrentLoad(generation))
                {
                    loaded.Dispose();
                    return;
                }

                ReplaceContent(WrapPlot(loaded));
            });
        }

        protected override void ShowPreviewFallback()
        {
            ReplaceContent(WrapPlot(createLayoutPreview()));
        }

        private static void fillHost(Drawable graph)
        {
            graph.RelativeSizeAxes = Axes.Both;
            graph.Width = 1;
            graph.Height = 1;
        }

        private static ScoreInfo scoreForGraph(EzResultsScoreSnapshot snapshot)
        {
            if (snapshot.Score.HitEvents.Count > 0
                && (!snapshot.FromEnvironmentAnalysis || snapshot.Score.HitEvents.Count == snapshot.HitEvents.Count))
                return snapshot.Score;

            var clone = snapshot.Score.DeepClone();
            clone.HitEvents = snapshot.HitEvents.ToList();
            return clone;
        }

        private static IBeatmap beatmapForGraph(EzResultsScoreSnapshot snapshot)
        {
            if (snapshot.PlayableBeatmap != null)
                return snapshot.PlayableBeatmap;

            return new Beatmap
            {
                BeatmapInfo =
                {
                    Difficulty = snapshot.Score.BeatmapInfo?.Difficulty?.Clone() ?? new BeatmapDifficulty(),
                    Ruleset = snapshot.Score.Ruleset,
                },
            };
        }

        private static HitWindows hitWindowsForGraph(EzResultsScoreSnapshot snapshot)
        {
            var windows = snapshot.HitEvents.Select(hitEvent => hitEvent.HitObject.HitWindows)
                                  .FirstOrDefault(candidate => candidate != null && candidate != HitWindows.Empty && candidate.WindowFor(HitResult.Miss) > 0);

            if (windows != null)
                return windows;

            var fallback = new DefaultHitWindows();
            fallback.SetDifficulty(snapshot.PlayableBeatmap?.Difficulty.OverallDifficulty
                                   ?? snapshot.Score.BeatmapInfo?.Difficulty?.OverallDifficulty
                                   ?? 5);
            return fallback;
        }

        private static LayoutPreviewPlot createLayoutPreview()
        {
            Color4[] timingColours = { Color4.LightGreen, Color4.Cyan, Color4.LightGreen, Color4.Cyan, Color4.LightGreen };
            float[] timingOffsets = { 0.38f, 0.58f, 0.44f, 0.62f, 0.48f };

            return new LayoutPreviewPlot
            {
                Children =
                [
                    new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        RelativePositionAxes = Axes.Y,
                        Height = 1,
                        Y = 0.5f,
                        Alpha = 0.25f,
                        Colour = Color4.White,
                    },
                    new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        RelativePositionAxes = Axes.Y,
                        Height = 1,
                        Y = 0.25f,
                        Alpha = 0.12f,
                        Colour = Color4.White,
                    },
                    new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        RelativePositionAxes = Axes.Y,
                        Height = 1,
                        Y = 0.75f,
                        Alpha = 0.12f,
                        Colour = Color4.White,
                    },
                    .. timingOffsets.Select((y, index) => new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        RelativePositionAxes = Axes.Both,
                        Width = 0.025f,
                        Height = 5,
                        Position = new Vector2(0.08f + index * 0.14f, y),
                        Colour = timingColours[index],
                    }),
                ],
            };
        }

        internal partial class LayoutPreviewPlot : Container
        {
            public LayoutPreviewPlot()
            {
                RelativeSizeAxes = Axes.Both;
                Padding = new MarginPadding { Left = EzResultsGraphPanel.LABEL_GUTTER };
            }

            internal RectangleF PlotScreenRect
            {
                get
                {
                    Vector2 topLeft = ToScreenSpace(new Vector2(Padding.Left, Padding.Top));
                    Vector2 bottomRight = ToScreenSpace(DrawSize - new Vector2(Padding.Right, Padding.Bottom));
                    return new RectangleF(topLeft.X, topLeft.Y, bottomRight.X - topLeft.X, bottomRight.Y - topLeft.Y);
                }
            }
        }

        private partial class EzResultsHitEventOffsetGraph : EzScoreGraphBase
        {
            [Resolved(CanBeNull = true)]
            private Ez2ConfigManager? ezConfig { get; set; }

            private IBindable<double>? offsetBindable;
            private double previewDelta;

            public EzResultsHitEventOffsetGraph(ScoreInfo score, IBeatmap beatmap, HitWindows hitWindows)
                : base(score, beatmap, hitWindows)
            {
                ShowText = false;
                ShowHealthGraph = false;
                ShowBoundaryLabels = true;
                UseHudPlotMargins();
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (!UseProvidedHitEventsOnly || ezConfig == null)
                    return;

                var setting = Score.Ruleset.OnlineID == 3 ? Ez2Setting.OffsetPlusMania : Ez2Setting.OffsetPlusNonMania;
                offsetBindable = ezConfig.GetBindable<double>(setting).GetBoundCopy();
                offsetBindable.BindValueChanged(change =>
                {
                    if (IsDisposed)
                        return;

                    previewDelta = change.NewValue - SnapshotOffset;
                    RefreshDisplayOnly(change.NewValue);
                }, true);
            }

            protected override void Dispose(bool isDisposing)
            {
                if (isDisposing)
                {
                    offsetBindable?.UnbindAll();
                    offsetBindable = null;
                }

                base.Dispose(isDisposing);
            }

            protected override IReadOnlyList<HitEvent> FilterHitEvents()
            {
                var events = base.FilterHitEvents();

                if (previewDelta == 0)
                    return events;

                return events.Select(e => new HitEvent(
                    e.TimeOffset + previewDelta,
                    e.GameplayRate,
                    rejudge(e, e.TimeOffset + previewDelta),
                    e.HitObject,
                    e.LastHitObject,
                    e.Position)).ToList();
            }

            private static HitResult rejudge(HitEvent hitEvent, double shiftedOffset)
            {
                var windows = hitEvent.HitObject.HitWindows;

                if (windows == null || windows == HitWindows.Empty)
                    return hitEvent.Result;

                var result = windows.ResultFor(shiftedOffset);
                return result == HitResult.None ? HitResult.Miss : result;
            }
        }
    }
}
