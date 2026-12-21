// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Ranking.Statistics;
using osuTK;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Average hit error and unstable rate for the current Ez V2 results score.
    /// </summary>
    public partial class EzResultsTimingStatistics : EzResultsAnalysisComponent
    {
        public EzResultsTimingStatistics()
        {
            Width = 280;
            Height = 120;
        }

        protected override bool RequiresPlayableBeatmap => false;

        protected override void ApplySnapshot(EzResultsScoreSnapshot snapshot, int generation)
        {
            if (!IsCurrentLoad(generation))
                return;

            if (snapshot.HitEvents.Count == 0)
            {
                ClearInternal(true);
                ShowUnavailable();
                return;
            }

            ReplaceContent(createStatistics(snapshot.HitEvents));
        }

        protected override void ShowPreviewFallback()
        {
            ReplaceContent(createStatistics(EzResultsEditorPreviewScore.CreateSampleHitEvents(null)));
        }

        private static FillFlowContainer createStatistics(IReadOnlyList<HitEvent> hitEvents) => new FillFlowContainer
        {
            RelativeSizeAxes = Axes.Both,
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(6),
            Children =
            [
                new AverageHitError(hitEvents),
                new UnstableRate(hitEvents),
                new SimpleStatisticItem<double>(@"Median") { Value = hitEvents.CalculateMedianHitError() ?? 0 },
            ],
        };
    }
}
