// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Immutable payload produced by <see cref="EzResultsScoreDataLoader"/> for Ez V2 results HUD components.
    /// Environment-driven snapshots keep <see cref="StoredScore"/> untouched and expose hypothetical values on <see cref="Score"/>.
    /// </summary>
    public sealed class EzResultsScoreSnapshot
    {
        public ScoreInfo Score { get; }

        public ScoreInfo StoredScore { get; }

        public IBeatmap? PlayableBeatmap { get; }

        public IReadOnlyList<HitEvent> HitEvents { get; }

        public IReadOnlyList<HealthValue> HealthGraph { get; }

        public StatisticItem[] Statistics { get; }

        public IReadOnlyDictionary<HitResult, int> HitStatistics { get; }

        public bool IsHypothetical { get; }

        public bool FromEnvironmentAnalysis { get; }

        public EzEnumJudgeMode? JudgeMode { get; }

        public EzEnumHealthMode? HealthMode { get; }

        public double OffsetPlus { get; }

        public double Accuracy { get; }

        public long TotalScore { get; }

        public EzResultsScoreSnapshot(ScoreInfo score, IBeatmap? playableBeatmap, IReadOnlyList<HitEvent> hitEvents, IReadOnlyList<HealthValue> healthGraph, StatisticItem[] statistics)
            : this(score, score, playableBeatmap, hitEvents, healthGraph, statistics, false, false, null, null, 0)
        {
        }

        private EzResultsScoreSnapshot(
            ScoreInfo score,
            ScoreInfo storedScore,
            IBeatmap? playableBeatmap,
            IReadOnlyList<HitEvent> hitEvents,
            IReadOnlyList<HealthValue> healthGraph,
            StatisticItem[] statistics,
            bool isHypothetical,
            bool fromEnvironmentAnalysis,
            EzEnumJudgeMode? judgeMode,
            EzEnumHealthMode? healthMode,
            double offsetPlus)
        {
            Score = score;
            StoredScore = storedScore;
            PlayableBeatmap = playableBeatmap;
            HitEvents = hitEvents;
            HealthGraph = healthGraph;
            Statistics = statistics;
            HitStatistics = score.Statistics;
            IsHypothetical = isHypothetical;
            FromEnvironmentAnalysis = fromEnvironmentAnalysis;
            JudgeMode = judgeMode;
            HealthMode = healthMode;
            OffsetPlus = offsetPlus;
            Accuracy = score.Accuracy;
            TotalScore = score.TotalScore;
        }

        public static EzResultsScoreSnapshot FromEnvironment(EzResultsEnvironmentSnapshot environment)
            => new EzResultsScoreSnapshot(
                environment.DisplayScore,
                environment.StoredScore,
                environment.PlayableBeatmap,
                environment.HitEvents,
                environment.HealthGraph,
                environment.Statistics,
                environment.IsHypothetical,
                true,
                environment.JudgeMode,
                environment.HealthMode,
                environment.OffsetPlus);
    }
}
