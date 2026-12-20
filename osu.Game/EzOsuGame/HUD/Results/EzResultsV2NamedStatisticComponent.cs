// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Ez V2 HUD wrapper around one named <see cref="osu.Game.Screens.Ranking.Statistics.StatisticItem"/> from the current ruleset.
    /// </summary>
    public abstract partial class EzResultsV2NamedStatisticComponent : EzResultsV2AnalysisComponent
    {
        protected abstract string StatisticName { get; }

        protected EzResultsV2NamedStatisticComponent()
        {
            Width = 480;
            Height = 220;
        }

        protected override void ApplySnapshot(EzResultsV2ScoreSnapshot snapshot, int generation)
        {
            var item = snapshot.Statistics.FirstOrDefault(statistic => statistic.Name.ToString() == StatisticName);

            if (item == null || (item.RequiresHitEvents && snapshot.HitEvents.Count == 0) || snapshot.PlayableBeatmap == null)
            {
                ClearInternal(true);
                ShowUnavailable();
                return;
            }

            var content = item.CreateContent();

            if (content is CompositeDrawable composite)
            {
                if (!composite.AutoSizeAxes.HasFlag(Axes.X) && composite.Width == 0)
                    composite.RelativeSizeAxes |= Axes.X;

                if (!composite.AutoSizeAxes.HasFlag(Axes.Y) && composite.Height == 0)
                    composite.RelativeSizeAxes |= Axes.Y;
            }
            else
                content.RelativeSizeAxes = Axes.Both;

            LoadComponentAsync(content, loaded =>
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
            ReplaceContent(new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children =
                [
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.White,
                        Alpha = 0.08f,
                    },
                    new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 2,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Colour = Color4.White,
                        Alpha = 0.25f,
                    },
                ],
            });
        }
    }
}
