// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    public partial class EzResultsV2OffsetGraph : CompositeDrawable, ISerialisableDrawable
    {
        [Resolved]
        private IBindable<IScoreInfo> score { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [Resolved]
        private EzResultsV2PreviewState previewState { get; set; } = null!;

        private CancellationTokenSource? loadCancellation;

        public bool UsesFixedAnchor { get; set; }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            score.BindValueChanged(onScoreChanged, true);
        }

        private void onScoreChanged(ValueChangedEvent<IScoreInfo> _) => loadGraph();

        private void loadGraph()
        {
            loadCancellation?.Cancel();
            loadCancellation?.Dispose();
            loadCancellation = null;

            if (score.Value is not ScoreInfo scoreInfo || scoreInfo.HitEvents.Count == 0)
            {
                ClearInternal(true);

                if (previewState.IsLayoutEditorPreview && score.Value.Ruleset.ShortName == "mania")
                    AddInternal(createLayoutPreview());

                return;
            }

            var cancellation = loadCancellation = new CancellationTokenSource();
            CancellationToken cancellationToken = cancellation.Token;
            var workingBeatmap = beatmapManager.GetWorkingBeatmap(scoreInfo.BeatmapInfo);

            Task.Run(() => workingBeatmap.GetPlayableBeatmap(scoreInfo.Ruleset, scoreInfo.Mods), cancellationToken)
                .ContinueWith(task => Schedule(() =>
                {
                    if (cancellationToken.IsCancellationRequested || !task.IsCompletedSuccessfully)
                        return;

                    try
                    {
                        var graphItem = scoreInfo.Ruleset.CreateInstance()
                                                 .CreateStatisticsForScore(scoreInfo, task.GetResultSafely())
                                                 .FirstOrDefault(item => item.Name.ToString() == "Space Graph");

                        var graph = graphItem?.CreateContent() as EzScoreGraphBase;

                        if (cancellationToken.IsCancellationRequested)
                            return;

                        if (graph == null)
                        {
                            if (previewState.IsLayoutEditorPreview && scoreInfo.Ruleset.ShortName == "mania")
                            {
                                ClearInternal(true);
                                AddInternal(createLayoutPreview());
                            }

                            return;
                        }

                        ClearInternal(true);
                        graph.RelativeSizeAxes = Axes.Both;
                        LoadComponentAsync(graph, loaded =>
                        {
                            if (!cancellationToken.IsCancellationRequested)
                                AddInternal(loaded);
                        }, cancellationToken);
                    }
                    catch
                    {
                        ClearInternal(true);
                    }
                }), TaskContinuationOptions.OnlyOnRanToCompletion);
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
                    new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        RelativePositionAxes = Axes.Both,
                        Width = 0.8f,
                        Height = 2,
                        Position = new Vector2(0.08f, 0.8f),
                        Colour = Color4.Red,
                        Alpha = 0.45f,
                    },
                ],
            };
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                loadCancellation?.Cancel();
                loadCancellation?.Dispose();
                score.ValueChanged -= onScoreChanged;
            }

            base.Dispose(isDisposing);
        }
    }
}
