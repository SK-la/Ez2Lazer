// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.EzOsuGame.HUD.Results
{
    public partial class EzResultsV2PerformanceBreakdown : EzResultsV2NamedStatisticComponent
    {
        protected override string StatisticName => "Performance Breakdown";
    }

    public partial class EzResultsV2TimingDistribution : EzResultsV2NamedStatisticComponent
    {
        protected override string StatisticName => "Timing Distribution";
    }

    public partial class EzResultsV2AccuracyHeatmap : EzResultsV2NamedStatisticComponent
    {
        protected override string StatisticName => "Accuracy Heatmap";
    }

    public partial class EzResultsV2HitResultCount : EzResultsV2NamedStatisticComponent
    {
        protected override string StatisticName => "HitResult Count";

        public EzResultsV2HitResultCount()
        {
            Height = 360;
        }
    }

    public partial class EzResultsV2ColumnTimingGraphs : EzResultsV2NamedStatisticComponent
    {
        protected override string StatisticName => "Every Column Timing Graphs";

        public EzResultsV2ColumnTimingGraphs()
        {
            Height = 250;
        }
    }

    public partial class EzResultsV2SimpleStatistics : EzResultsV2NamedStatisticComponent
    {
        protected override string StatisticName => "Statistics";

        public EzResultsV2SimpleStatistics()
        {
            Height = 120;
        }
    }
}
