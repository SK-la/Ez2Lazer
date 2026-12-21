// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Screens.RankingV2.Legacy;
using osu.Game.Skinning;

namespace osu.Game.Tests.Visual.Edit
{
    public partial class TestSceneEzSkinEditorResultsComponents : OsuTestScene
    {
        [Test]
        public void TestComponentsAreResultsOnly()
        {
            Type[] components =
            [
                typeof(EzResultsScorePanelList),
                typeof(ArgonScorePanelList),
                typeof(ArgonBeatmapInfoPanel),
                typeof(ArgonPlayerInfoPanel),
                typeof(ArgonResultsFooter),
                typeof(ArgonScoreRankDisplay),
                typeof(EzResultsRankHud),
                typeof(ArgonScoreStatisticsGrid),
                typeof(ArgonTotalScorePanel),
                typeof(EzResultsV2MoreStatisticsView),
                typeof(EzResultsOffsetGraph),
                typeof(EzResultsScoreComparison),
                typeof(EzResultsJudgementDistribution),
                typeof(EzResultsTimingDistribution),
                typeof(EzResultsTimingStatistics),
                typeof(EzResultsHitResultCount),
                typeof(EzResultsColumnTimingGraphs),
                typeof(EzResultsAccuracyHeatmap),
                typeof(EzResultsPerformanceBreakdown),
                typeof(EzResultsHealthGraph),
                typeof(EzResultsSimpleStatistics),
                typeof(LegacyRankingBackgroundOverlay),
                typeof(LegacyRankingRetryButton),
                typeof(LegacyRankingWatchReplayButton),
                typeof(LegacyRankingGrade),
                typeof(LegacyRankingHealthGraph),
                typeof(LegacyRankingPanel),
                typeof(LegacyRankingPerfectIndicator),
                typeof(LegacyOnlineRankingButton),
            ];

            AddAssert("components are serialisable results HUD items", () => components.All(type =>
                typeof(ISerialisableDrawable).IsAssignableFrom(type)
                && EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.ResultsHud, type)
                && !EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.GameplayHud, type)
                && !EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.SongSelectHud, type)
                && !EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.MusicPlayerHud, type)));
        }
    }
}
