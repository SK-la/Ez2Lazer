// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Pure judgement-offset scatter for Ez results HUD layouts.
    /// </summary>
    public partial class EzResultsOffsetGraph : EzResultsAnalysisComponent
    {
        public EzResultsOffsetGraph()
        {
            Masking = true;
        }

        protected override bool RequiresPlayableBeatmap => true;

        protected override void ApplySnapshot(EzResultsScoreSnapshot snapshot, int generation)
        {
            if (snapshot.HitEvents.Count == 0)
            {
                ClearInternal(true);
                ShowUnavailable();
                return;
            }

            var graphItem = snapshot.Statistics.FirstOrDefault(item => item.Name.ToString() == "Space Graph");
            var graph = graphItem?.CreateContent() as EzScoreGraphBase;

            if (graph != null)
            {
                fillHost(graph);
                graph.ShowText = false;
                graph.ShowHealthGraph = false;
                graph.ShowBoundaryLabels = false;
                LoadComponentAsync(graph, loaded =>
                {
                    if (IsDisposed || !IsCurrentLoad(generation))
                    {
                        loaded.Dispose();
                        return;
                    }

                    ReplaceContent(loaded);
                });
                return;
            }

            var fallback = new EzResultsHitEventOffsetGraph(scoreForGraph(snapshot), beatmapForGraph(snapshot), hitWindowsForGraph(snapshot));
            fillHost(fallback);
            LoadComponentAsync(fallback, loaded =>
            {
                if (IsDisposed || !IsCurrentLoad(generation))
                {
                    loaded.Dispose();
                    return;
                }

                ReplaceContent(loaded);
            });
        }

        protected override void ShowPreviewFallback()
        {
            if (CurrentScore.Value.Ruleset.ShortName != "mania")
                return;

            ReplaceContent(createLayoutPreview());
        }

        private static void fillHost(Drawable graph)
        {
            graph.RelativeSizeAxes = Axes.Both;
            graph.Width = 1;
            graph.Height = 1;
        }

        private static ScoreInfo scoreForGraph(EzResultsScoreSnapshot snapshot)
        {
            if (snapshot.Score.HitEvents.Count > 0)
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

        private static Container createLayoutPreview()
        {
            Color4[] timingColours = { Color4.LightGreen, Color4.Cyan, Color4.LightGreen, Color4.Cyan, Color4.LightGreen };
            float[] timingOffsets = { 0.38f, 0.58f, 0.44f, 0.62f, 0.48f };

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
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

        private partial class EzResultsHitEventOffsetGraph : EzScoreGraphBase
        {
            public EzResultsHitEventOffsetGraph(ScoreInfo score, IBeatmap beatmap, HitWindows hitWindows)
                : base(score, beatmap, hitWindows)
            {
                ShowText = false;
                ShowHealthGraph = false;
                ShowBoundaryLabels = false;
            }
        }
    }
}
