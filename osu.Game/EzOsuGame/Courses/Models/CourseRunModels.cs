// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;

namespace osu.Game.EzOsuGame.Courses.Models
{
    /// <summary>
    /// Per-track relationship and evaluation evidence for one Course/Dan run.
    /// Links to a real score solely via <see cref="ScoreId"/> and <see cref="ScoreHash"/> in SQLite,
    /// without duplicating full score data or modifying Realm schema.
    /// </summary>
    public sealed class CourseRunTrackRecord
    {
        public Guid RunId { get; init; }

        public int TrackOrder { get; init; }

        public string BeatmapMd5 { get; init; } = string.Empty;

        public Guid? BeatmapId { get; init; }

        public string RulesetShortName { get; init; } = string.Empty;

        public Guid? ScoreId { get; init; }

        public string ScoreHash { get; init; } = string.Empty;

        public double StartHealth { get; init; }

        public double EndHealth { get; init; }

        public CourseTrackEvaluationStatus Status { get; init; } = CourseTrackEvaluationStatus.Pending;

        public double? Accuracy { get; init; }

        public int? MaxCombo { get; init; }

        public string EnvironmentJson { get; init; } = string.Empty;

        public string EvidenceJson { get; init; } = string.Empty;

        public string InvalidReason { get; init; } = string.Empty;
    }

    /// <summary>
    /// Persistent record of a single Course or Dan run in <c>ez-local-profile.sqlite</c>.
    /// </summary>
    public sealed class CourseRunRecord
    {
        public Guid RunId { get; init; }

        public Guid DefinitionId { get; init; }

        public string DefinitionContentVersion { get; init; } = string.Empty;

        public int RuleVersion { get; init; } = 1;

        public CourseRunStatus Status { get; init; } = CourseRunStatus.InProgress;

        public long StartedAtMs { get; init; }

        public long? CompletedAtMs { get; init; }

        public int CurrentTrackIndex { get; init; }

        public double InitialHealth { get; init; } = 1.0;

        public double FinalHealth { get; init; }

        public double? OverallAccuracy { get; init; }

        public string AchievedGrade { get; init; } = string.Empty;

        public string EnvironmentJson { get; init; } = string.Empty;

        public string InvalidReason { get; init; } = string.Empty;

        /// <summary>
        /// Local persistence consistency key computed over header and ordered track records.
        /// Not a server-side anti-cheat proof.
        /// </summary>
        public string RelationFingerprint { get; init; } = string.Empty;

        public IReadOnlyList<CourseRunTrackRecord> Tracks { get; init; } = Array.Empty<CourseRunTrackRecord>();
    }

    /// <summary>
    /// Pure-SQLite association lookup result showing how a <c>ScoreInfo.ID</c> participates in a Course/Dan run.
    /// </summary>
    public sealed class CourseScoreAssociation
    {
        public Guid ScoreId { get; init; }

        public string ScoreHash { get; init; } = string.Empty;

        public Guid RunId { get; init; }

        public Guid DefinitionId { get; init; }

        public CourseDefinitionKind? DefinitionKind { get; init; }

        public string DefinitionName { get; init; } = string.Empty;

        public bool DefinitionDeleted { get; init; }

        public int TrackOrder { get; init; }

        public CourseRunStatus RunStatus { get; init; }

        public CourseTrackEvaluationStatus TrackStatus { get; init; }

        public long StartedAtMs { get; init; }

        public long? CompletedAtMs { get; init; }

        public bool IsOutdatedVersion { get; init; }
    }

    /// <summary>
    /// External score identity returned by a caller-supplied resolver (e.g. Realm lookup)
    /// when reconciling stored SQLite track links against live scores.
    /// </summary>
    public sealed class CourseScoreLookupResult
    {
        public Guid ScoreId { get; init; }

        public string ScoreHash { get; init; } = string.Empty;

        public string BeatmapMd5 { get; init; } = string.Empty;

        public bool BeatmapExists { get; init; } = true;
    }

    public sealed class CourseTrackScoreVerification
    {
        public int TrackOrder { get; init; }

        public Guid? ScoreId { get; init; }

        public bool ScoreExists { get; init; }

        public bool BeatmapExists { get; init; }

        public bool HashMatches { get; init; }

        public bool BeatmapMatches { get; init; }

        public bool IsVerified => ScoreId.HasValue && ScoreExists && HashMatches && BeatmapMatches;
    }

    public sealed class CourseRunScoreVerification
    {
        public Guid RunId { get; init; }

        public bool RunExists { get; init; }

        public bool FingerprintValid { get; init; }

        public IReadOnlyList<CourseTrackScoreVerification> Tracks { get; init; } = Array.Empty<CourseTrackScoreVerification>();

        public bool AllLinkedTracksVerified { get; init; }
    }

    /// <summary>
    /// Per-player unlock and highest-grade state for a Dan definition.
    /// </summary>
    public sealed class PlayerDanProgressRecord
    {
        public string PlayerKey { get; init; } = string.Empty;

        public Guid DefinitionId { get; init; }

        public int RuleVersion { get; init; } = 1;

        public bool Unlocked { get; init; }

        public string HighestGrade { get; init; } = string.Empty;

        public int HighestGradeRank { get; init; }

        public Guid? BestRunId { get; init; }

        public long? UnlockedAtMs { get; init; }

        public long UpdatedAtMs { get; init; }

        public string BadgeId { get; init; } = string.Empty;
    }

    /// <summary>
    /// Dan badge mapping and display state for a player.
    /// </summary>
    public sealed class DanBadgeRecord
    {
        public string BadgeId { get; init; } = string.Empty;

        public string PlayerKey { get; init; } = string.Empty;

        public Guid DefinitionId { get; init; }

        public string Grade { get; init; } = string.Empty;

        public string DisplayName { get; init; } = string.Empty;

        public DanBadgeDisplayState DisplayState { get; init; } = DanBadgeDisplayState.Locked;

        public Guid? AwardedRunId { get; init; }

        public long? AwardedAtMs { get; init; }

        public long UpdatedAtMs { get; init; }

        public string MetadataJson { get; init; } = string.Empty;
    }
}
