// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.EzOsuGame.Statistics;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    public partial class EzResultsV2OffsetGraph : EzResultsV2AnalysisComponent
    {
        protected override bool RequiresPlayableBeatmap => true;

        protected override void ApplySnapshot(EzResultsV2ScoreSnapshot snapshot, int generation)
        {
            if (snapshot.HitEvents.Count == 0 || snapshot.PlayableBeatmap == null)
            {
                ClearInternal(true);
                ShowUnavailable();
                return;
            }

            var graphItem = snapshot.Statistics.FirstOrDefault(item => item.Name.ToString() == "Space Graph");
            var graph = graphItem?.CreateContent() as EzScoreGraphBase;

            if (graph == null)
            {
                ClearInternal(true);
                ShowUnavailable();
                return;
            }

            graph.RelativeSizeAxes = Axes.Both;
            LoadComponentAsync(graph, loaded =>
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
    }
}
