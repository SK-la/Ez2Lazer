// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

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

        public EzResultsSimpleStatistics()
        {
            Height = 120;
        }
    }
}
