// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Immutable results payload for one stored score under the current live environment.
    /// Hypothetical values live on <see cref="DisplayScore"/>; <see cref="StoredScore"/> is never mutated.
    /// </summary>
    public sealed class EzResultsEnvironmentSnapshot
    {
        public ScoreInfo StoredScore { get; }

        public ScoreInfo DisplayScore { get; }

        public bool IsHypothetical { get; }

        public GameplayEnvironment Environment { get; }

        public IBeatmap? PlayableBeatmap { get; }

        public IReadOnlyList<HitEvent> HitEvents { get; }

        public IReadOnlyList<HealthValue> HealthGraph { get; }

        public StatisticItem[] Statistics { get; }

        public IReadOnlyDictionary<HitResult, int> HitStatistics { get; }

        public double Accuracy { get; }

        public long TotalScore { get; }

        public int MaxCombo { get; }

        public ScoreRank Rank { get; }

        public bool Passed { get; }

        public EzEnumJudgeMode JudgeMode => Environment.JudgeMode;

        public EzEnumHealthMode HealthMode => Environment.HealthMode;

        public double OffsetPlus => StoredScore.Ruleset.OnlineID == 3
            ? Environment.OffsetPlusMania
            : Environment.OffsetPlusNonMania;

        public EzResultsEnvironmentSnapshot(
            ScoreInfo storedScore,
            ScoreInfo displayScore,
            bool isHypothetical,
            GameplayEnvironment environment,
            IBeatmap? playableBeatmap,
            IReadOnlyList<HitEvent> hitEvents,
            IReadOnlyList<HealthValue> healthGraph,
            StatisticItem[] statistics)
        {
            StoredScore = storedScore;
            DisplayScore = displayScore;
            IsHypothetical = isHypothetical;
            Environment = environment;
            PlayableBeatmap = playableBeatmap;
            HitEvents = hitEvents;
            HealthGraph = healthGraph;
            Statistics = statistics;
            HitStatistics = displayScore.Statistics;
            Accuracy = displayScore.Accuracy;
            TotalScore = displayScore.TotalScore;
            MaxCombo = displayScore.MaxCombo;
            Rank = displayScore.Rank;
            Passed = displayScore.Passed;
        }
    }
}
