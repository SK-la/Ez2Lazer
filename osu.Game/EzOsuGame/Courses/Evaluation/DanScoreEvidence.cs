// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.Courses.Evaluation
{
    /// <summary>
    /// Single-track evaluation input combining real <see cref="ScoreInfo"/> identity/metrics
    /// with Course/Dan run evidence (track order, start/end health, frozen environment, and SQLite Dan association).
    /// </summary>
    public sealed class DanScoreEvidence
    {
        public Guid ScoreId { get; init; }

        public string ScoreHash { get; init; } = string.Empty;

        /// <summary>
        /// Indicates whether this score is linked as a Dan run track (via active Dan run context or SQLite <c>dan_run_tracks</c>),
        /// without requiring any Realm schema column on <see cref="ScoreInfo"/>.
        /// </summary>
        public bool IsDanMode { get; init; } = true;

        public int TrackOrder { get; init; }

        public string BeatmapMd5 { get; init; } = string.Empty;

        public string RulesetShortName { get; init; } = string.Empty;

        public double Accuracy { get; init; }

        public int MaxCombo { get; init; }

        public int MissCount { get; init; }

        public IReadOnlyDictionary<HitResult, int> JudgementCounts { get; init; } = new Dictionary<HitResult, int>();

        public IReadOnlyList<string> AppliedModAcronyms { get; init; } = Array.Empty<string>();

        public CourseEnvironmentSnapshot? FrozenEnvironment { get; init; }

        public double StartHealth { get; init; }

        public double EndHealth { get; init; }

        public bool Failed { get; init; }

        public static DanScoreEvidence FromScoreInfo(
            ScoreInfo score,
            int trackOrder,
            double startHealth,
            double endHealth,
            CourseEnvironmentSnapshot? frozenEnvironment,
            bool failed = false,
            bool isDanMode = true)
        {
            ArgumentNullException.ThrowIfNull(score);

            var stats = score.Statistics != null
                ? new Dictionary<HitResult, int>(score.Statistics)
                : new Dictionary<HitResult, int>();

            return new DanScoreEvidence
            {
                ScoreId = score.ID,
                ScoreHash = score.Hash ?? string.Empty,
                IsDanMode = isDanMode,
                TrackOrder = trackOrder,
                BeatmapMd5 = score.BeatmapInfo?.MD5Hash ?? string.Empty,
                RulesetShortName = score.Ruleset?.ShortName ?? string.Empty,
                Accuracy = score.Accuracy,
                MaxCombo = score.MaxCombo,
                MissCount = stats.GetValueOrDefault(HitResult.Miss),
                JudgementCounts = stats,
                AppliedModAcronyms = score.Mods?.Where(m => m != null).Select(m => m.Acronym).ToArray() ?? Array.Empty<string>(),
                FrozenEnvironment = frozenEnvironment,
                StartHealth = startHealth,
                EndHealth = endHealth,
                Failed = failed,
            };
        }
    }

    public sealed class DanTrackEvaluationResult
    {
        public int TrackOrder { get; init; }

        public CourseTrackEvaluationStatus Status { get; init; }

        public string Reason { get; init; } = string.Empty;

        public bool IsValidEvidence => Status != CourseTrackEvaluationStatus.Invalid;

        public bool Passed => Status == CourseTrackEvaluationStatus.Passed;
    }

    public sealed class DanRunEvaluationResult
    {
        public Guid RunId { get; init; }

        public Guid DefinitionId { get; init; }

        public CourseRunStatus EvaluatedStatus { get; init; }

        public bool Unlocked { get; init; }

        public string AchievedGrade { get; init; } = string.Empty;

        public int AchievedGradeRank { get; init; }

        public string AwardedBadgeId { get; init; } = string.Empty;

        public string AwardedBadgeDisplayName { get; init; } = string.Empty;

        public double OverallAccuracy { get; init; }

        public int TotalMissCount { get; init; }

        public double FinalHealth { get; init; }

        public IReadOnlyList<DanTrackEvaluationResult> TrackResults { get; init; } = Array.Empty<DanTrackEvaluationResult>();

        public IReadOnlyList<string> ConsistencyErrors { get; init; } = Array.Empty<string>();

        public IReadOnlyList<string> FailureReasons { get; init; } = Array.Empty<string>();
    }
}
