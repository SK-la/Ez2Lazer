// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Screens.Ranking.Statistics;
using osuTK;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Average hit error and unstable rate for the current Ez V2 results score.
    /// </summary>
    public partial class EzResultsV2TimingStatistics : EzResultsV2AnalysisComponent
    {
        public EzResultsV2TimingStatistics()
        {
            Width = 280;
            Height = 90;
        }

        protected override bool RequiresPlayableBeatmap => false;

        protected override void ApplySnapshot(EzResultsV2ScoreSnapshot snapshot, int generation)
        {
            if (!IsCurrentLoad(generation))
                return;

            if (snapshot.HitEvents.Count == 0)
            {
                ClearInternal(true);
                ShowUnavailable();
                return;
            }

            ReplaceContent(new FillFlowContainer
            {
                RelativeSizeAxes = Axes.Both,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(6),
                Children =
                [
                    new AverageHitError(snapshot.HitEvents),
                    new UnstableRate(snapshot.HitEvents),
                ],
            });
        }
    }
}
