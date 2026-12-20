// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Immutable payload produced by <see cref="EzResultsV2ScoreDataLoader"/> for Ez V2 results HUD components.
    /// </summary>
    public sealed class EzResultsV2ScoreSnapshot
    {
        public ScoreInfo Score { get; }

        public IBeatmap? PlayableBeatmap { get; }

        public IReadOnlyList<HitEvent> HitEvents { get; }

        public IReadOnlyList<HealthValue> HealthGraph { get; }

        public StatisticItem[] Statistics { get; }

        public EzResultsV2ScoreSnapshot(ScoreInfo score, IBeatmap? playableBeatmap, IReadOnlyList<HitEvent> hitEvents, IReadOnlyList<HealthValue> healthGraph, StatisticItem[] statistics)
        {
            Score = score;
            PlayableBeatmap = playableBeatmap;
            HitEvents = hitEvents;
            HealthGraph = healthGraph;
            Statistics = statistics;
        }
    }
}
