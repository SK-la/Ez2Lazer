// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Graphics;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    public partial class EzResultsPerformanceBreakdown : EzResultsNamedStatisticComponent
    {
        protected override string StatisticName => "Performance Breakdown";
    }

    public partial class EzResultsTimingDistribution : EzResultsNamedStatisticComponent
    {
        protected override string StatisticName => "Timing Distribution";
    }

    public partial class EzResultsAccuracyHeatmap : EzResultsNamedStatisticComponent
    {
        protected override string StatisticName => "Accuracy Heatmap";
    }

    public partial class EzResultsColumnTimingGraphs : EzResultsNamedStatisticComponent
    {
        protected override string StatisticName => "Every Column Timing Graphs";

        public EzResultsColumnTimingGraphs()
        {
            Height = 250;
        }
    }

    public partial class EzResultsSimpleStatistics : EzResultsNamedStatisticComponent
    {
        protected override string StatisticName => "Statistics";

        protected override bool RequiresPlayableBeatmap => false;

        public EzResultsSimpleStatistics()
        {
            Height = 120;
        }

        protected override void ApplySnapshot(EzResultsScoreSnapshot snapshot, int generation)
        {
            if (!IsCurrentLoad(generation))
                return;

            var item = snapshot.Statistics.FirstOrDefault(statistic => statistic.Name.ToString() == StatisticName);

            if (item != null && !(item.RequiresHitEvents && snapshot.HitEvents.Count == 0) && snapshot.PlayableBeatmap != null)
            {
                base.ApplySnapshot(snapshot, generation);
                return;
            }

            if (hasSummary(snapshot.Score))
            {
                ReplaceContent(createSummary(snapshot.Score));
                return;
            }

            ClearInternal(true);
            ShowUnavailable();
        }

        protected override void ShowPreviewFallback()
        {
            ReplaceContent(createSummary(CurrentScore.Value as ScoreInfo));
        }

        private static bool hasSummary(ScoreInfo score)
            => score.Accuracy > 0 || score.MaxCombo > 0 || score.TotalScore > 0 || score.Statistics.Count > 0;

        private static SimpleStatisticTable createSummary(ScoreInfo? score)
        {
            double accuracy = score?.Accuracy ?? 0.95;
            int combo = score?.MaxCombo ?? 100;
            long total = score?.TotalScore ?? 1_000_000;
            string rank = (score?.Rank ?? ScoreRank.S).ToString();

            if (score != null && !hasSummary(score))
            {
                accuracy = 0.95;
                combo = 100;
                total = 1_000_000;
                rank = ScoreRank.S.ToString();
            }

            return new SimpleStatisticTable(2, new SimpleStatisticItem[]
            {
                new SimpleStatisticItem<string>("Accuracy") { Value = accuracy.ToString("P2") },
                new SimpleStatisticItem<string>("Combo") { Value = combo.ToString() },
                new SimpleStatisticItem<string>("Score") { Value = total.ToString("N0") },
                new SimpleStatisticItem<string>("Rank") { Value = rank },
            })
            {
                RelativeSizeAxes = Axes.Both,
            };
        }
    }
}
