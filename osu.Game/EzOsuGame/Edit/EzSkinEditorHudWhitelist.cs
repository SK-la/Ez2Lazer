// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.EzOsuGame.HUD.MusicPlayer;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Screens.Menu;
using osu.Game.EzOsuGame.Screens.Visualizer;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Screens.RankingV2.Legacy;

namespace osu.Game.EzOsuGame.Edit
{
    /// <summary>
    /// Per-scene HUD library allow-list. Scene-specific types stay out of gameplay / song-select / skin HUD.
    /// </summary>
    public static class EzSkinEditorHudWhitelist
    {
        private static readonly HashSet<Type> results = new HashSet<Type>
        {
            typeof(EzResultsScorePanelList),
            typeof(ArgonScorePanelList),
            typeof(ArgonBeatmapInfoPanel),
            typeof(ArgonPlayerInfoPanel),
            typeof(ArgonResultsFooter),
            typeof(ArgonScoreRankDisplay),
            typeof(EzResultsV2MoreStatisticsView),
            typeof(EzResultsOffsetGraph),
            typeof(EzResultsScoreComparison),
            typeof(EzResultsRankHud),
            typeof(EzResultsJudgementDistribution),
            typeof(EzResultsTimingDistribution),
            typeof(EzResultsTimingStatistics),
            typeof(EzResultsHitResultCount),
            typeof(EzResultsColumnTimingGraphs),
            typeof(EzResultsAccuracyHeatmap),
            typeof(EzResultsPerformanceBreakdown),
            typeof(EzResultsHealthGraph),
            typeof(EzResultsSimpleStatistics),
            typeof(ArgonScoreStatisticsGrid),
            typeof(ArgonTotalScorePanel),
            typeof(LegacyRankingBackgroundOverlay),
            typeof(LegacyRankingGrade),
            typeof(LegacyRankingHealthGraph),
            typeof(LegacyRankingPanel),
            typeof(LegacyRankingPerfectIndicator),
            typeof(LegacyOnlineRankingButton),
            typeof(LegacyRankingRetryButton),
            typeof(LegacyRankingWatchReplayButton),
        };

        private static readonly HashSet<Type> music_player = new HashSet<Type>
        {
            typeof(EzVisualizerBeatmapLogo),
            typeof(EzVisualizerPlaybackBar),
            typeof(EzMenuLogoVisualisation),
            typeof(EzVisualizerPlaylist),
        };

        private static readonly HashSet<Type> scene_specific = union(results, music_player);

        public static bool IsAllowed(EzEditorSceneType scene, Type type) => scene switch
        {
            EzEditorSceneType.ResultsHud => results.Contains(type),
            EzEditorSceneType.MusicPlayerHud => music_player.Contains(type),
            _ => !scene_specific.Contains(type),
        };

        private static HashSet<Type> union(HashSet<Type> first, HashSet<Type> second)
        {
            var combined = new HashSet<Type>(first);
            combined.UnionWith(second);
            return combined;
        }
    }
}
