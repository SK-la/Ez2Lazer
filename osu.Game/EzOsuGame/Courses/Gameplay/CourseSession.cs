// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using osu.Game.EzOsuGame.Courses.Models;

namespace osu.Game.EzOsuGame.Courses.Gameplay
{
    /// <summary>
    /// Immutable launch parameters passed into a single track of a Course/Dan run.
    /// </summary>
    public sealed class CourseTrackLaunchContext
    {
        public Guid RunId { get; init; }

        public Guid DefinitionId { get; init; }

        public int TrackOrder { get; init; }

        public CourseTrackEntry Track { get; init; } = new CourseTrackEntry();

        public double StartHealth { get; init; } = 1.0;

        public CourseEnvironmentSnapshot FrozenEnvironment { get; init; } = new CourseEnvironmentSnapshot();

        /// <summary>Retry is unconditionally disabled during Course/Dan runs.</summary>
        public bool AllowRestart => false;
    }

    /// <summary>
    /// Single-track gameplay outcome reported back to <see cref="CourseSession"/> when a track finishes or fails.
    /// </summary>
    public sealed class CourseTrackCompletionInput
    {
        public Guid? ScoreId { get; init; }

        public string ScoreHash { get; init; } = string.Empty;

        public double EndHealth { get; init; }

        public bool Failed { get; init; }

        public double? Accuracy { get; init; }

        public int? MaxCombo { get; init; }

        public string EvidenceJson { get; init; } = string.Empty;
    }

    /// <summary>
    /// Pure gameplay state machine for a single sequential Course or Dan run.
    /// Manages ordered multi-track progression (with no track-count cap), cross-track health carryover,
    /// frozen environment snapshots, intermission gating, and terminal health-carryover reset.
    /// </summary>
    public sealed class CourseSession
    {
        private static readonly JsonSerializerOptions json_options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };

        private readonly List<CourseRunTrackRecord> completedTracks = new List<CourseRunTrackRecord>();
        private double? activeTrackStartHealth;

        public Guid RunId { get; }

        public CourseDefinition Definition { get; }

        public CourseEnvironmentSnapshot FrozenEnvironment { get; }

        public string FrozenEnvironmentJson { get; }

        public CourseRunStatus Status { get; private set; } = CourseRunStatus.InProgress;

        public int CurrentTrackIndex { get; private set; }

        public double InitialHealth { get; }

        public double CurrentHealth { get; private set; }

        /// <summary>
        /// Active carryover health while the run is <see cref="CourseRunStatus.InProgress"/>;
        /// always <see langword="null"/> once the run is Cleared, Failed, Aborted, or Invalid so normal play never inherits residual health.
        /// </summary>
        public double? ActiveCarryoverHealth => Status == CourseRunStatus.InProgress ? CurrentHealth : null;

        public long StartedAtMs { get; }

        public long? CompletedAtMs { get; private set; }

        public double? OverallAccuracy { get; private set; }

        public string AchievedGrade { get; private set; } = string.Empty;

        public string InvalidReason { get; private set; } = string.Empty;

        public CourseIntermissionController? ActiveIntermission { get; private set; }

        public bool IsWaitingForIntermission => ActiveIntermission != null && !ActiveIntermission.HasResolved;

        public IReadOnlyList<CourseRunTrackRecord> CompletedTracks => completedTracks;

        public CourseSession(CourseDefinition definition, long? startedAtMs = null, Guid? runId = null)
        {
            ArgumentNullException.ThrowIfNull(definition);

            if (definition.Id == Guid.Empty)
                throw new ArgumentException("CourseDefinition.Id must be non-empty.", nameof(definition));

            if (definition.Tracks == null || definition.Tracks.Count == 0)
                throw new ArgumentException("CourseDefinition must contain at least one track.", nameof(definition));

            RunId = runId.HasValue && runId.Value != Guid.Empty ? runId.Value : Guid.NewGuid();
            Definition = definition;
            StartedAtMs = startedAtMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            FrozenEnvironment = cloneEnvironment(definition.Environment, definition.RuleVersion);
            FrozenEnvironmentJson = JsonSerializer.Serialize(FrozenEnvironment, json_options);

            if (double.IsNaN(FrozenEnvironment.InitialHealth) || double.IsInfinity(FrozenEnvironment.InitialHealth) || FrozenEnvironment.InitialHealth <= 0)
                throw new ArgumentOutOfRangeException(nameof(definition), FrozenEnvironment.InitialHealth, "InitialHealth must be a finite positive value.");

            InitialHealth = Math.Clamp(FrozenEnvironment.InitialHealth, 0.0, 1.0);
            CurrentHealth = InitialHealth;
            CurrentTrackIndex = 0;
        }

        /// <summary>
        /// Begins the current track, capturing its <see cref="CourseTrackLaunchContext.StartHealth"/>
        /// and returning the frozen launch parameters.
        /// </summary>
        public CourseTrackLaunchContext BeginCurrentTrack()
        {
            if (Status != CourseRunStatus.InProgress)
                throw new InvalidOperationException($"Cannot begin a track when session status is {Status}.");

            if (IsWaitingForIntermission)
                throw new InvalidOperationException("Cannot begin the next track while intermission has not yet advanced.");

            if (CurrentTrackIndex < 0 || CurrentTrackIndex >= Definition.Tracks.Count)
                throw new InvalidOperationException($"Track index {CurrentTrackIndex} is out of range.");

            var track = Definition.Tracks[CurrentTrackIndex];
            activeTrackStartHealth = CurrentHealth;

            return new CourseTrackLaunchContext
            {
                RunId = RunId,
                DefinitionId = Definition.Id,
                TrackOrder = CurrentTrackIndex,
                Track = track,
                StartHealth = activeTrackStartHealth.Value,
                FrozenEnvironment = FrozenEnvironment,
            };
        }

        /// <summary>
        /// Records completion of the current track, capturing exact StartHealth and EndHealth evidence,
        /// updating carryover health, and transitioning to intermission or a terminal state.
        /// </summary>
        public CourseRunTrackRecord CompleteCurrentTrack(CourseTrackCompletionInput input, long? nowMs = null)
        {
            ArgumentNullException.ThrowIfNull(input);

            if (Status != CourseRunStatus.InProgress)
                throw new InvalidOperationException($"Cannot complete a track when session status is {Status}.");

            if (IsWaitingForIntermission)
                throw new InvalidOperationException("Cannot complete a track while waiting for intermission to advance.");

            if (double.IsNaN(input.EndHealth) || double.IsInfinity(input.EndHealth))
                throw new ArgumentOutOfRangeException(nameof(input), input.EndHealth, "EndHealth must be a finite value.");

            var trackEntry = Definition.Tracks[CurrentTrackIndex];
            double startHealth = activeTrackStartHealth ?? CurrentHealth;
            double endHealth = Math.Clamp(input.EndHealth, 0.0, 1.0);
            activeTrackStartHealth = null;

            bool failed = input.Failed || endHealth <= 0;

            var record = new CourseRunTrackRecord
            {
                RunId = RunId,
                TrackOrder = CurrentTrackIndex,
                BeatmapMd5 = trackEntry.BeatmapMd5,
                BeatmapId = trackEntry.BeatmapId,
                RulesetShortName = trackEntry.RulesetShortName,
                ScoreId = input.ScoreId,
                ScoreHash = input.ScoreHash ?? string.Empty,
                StartHealth = startHealth,
                EndHealth = endHealth,
                Status = failed ? CourseTrackEvaluationStatus.Failed : CourseTrackEvaluationStatus.Passed,
                Accuracy = input.Accuracy,
                MaxCombo = input.MaxCombo,
                EnvironmentJson = FrozenEnvironmentJson,
                EvidenceJson = input.EvidenceJson ?? string.Empty,
            };

            completedTracks.Add(record);
            CurrentHealth = endHealth;
            OverallAccuracy = computeOverallAccuracy();

            long timestamp = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            if (failed)
            {
                Status = CourseRunStatus.Failed;
                CompletedAtMs = timestamp;
                ActiveIntermission = null;
                return record;
            }

            if (CurrentTrackIndex >= Definition.Tracks.Count - 1)
            {
                Status = CourseRunStatus.Cleared;
                CompletedAtMs = timestamp;
                ActiveIntermission = null;
                return record;
            }

            // Prepare intermission with single-advance lock before moving to the next track.
            var controller = new CourseIntermissionController(
                Definition.IntermissionPolicy,
                Definition.IntermissionCountdownSeconds);

            controller.Advanced += () =>
            {
                if (Status == CourseRunStatus.InProgress)
                    CurrentTrackIndex++;
            };
            controller.Aborted += () => Abort(nowMs);

            ActiveIntermission = controller;
            return record;
        }

        /// <summary>
        /// Aborts an in-progress run, preserving all already-completed single-track records
        /// and clearing active carryover health.
        /// </summary>
        public bool Abort(long? nowMs = null)
        {
            if (Status != CourseRunStatus.InProgress)
                return false;

            activeTrackStartHealth = null;
            Status = CourseRunStatus.Aborted;
            CompletedAtMs = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            OverallAccuracy = computeOverallAccuracy();

            var intermission = ActiveIntermission;
            ActiveIntermission = null;
            intermission?.TryAbort();
            return true;
        }

        /// <summary>
        /// Applies external Dan evaluation outcomes (track evaluation statuses, final run status, grade, invalid reason)
        /// back onto the session before persistence.
        /// </summary>
        internal void ApplyEvaluationOutcome(
            CourseRunStatus evaluatedStatus,
            string achievedGrade,
            string invalidReason,
            IReadOnlyList<CourseRunTrackRecord>? updatedTracks = null)
        {
            if (updatedTracks != null && updatedTracks.Count == completedTracks.Count)
            {
                completedTracks.Clear();
                completedTracks.AddRange(updatedTracks);
            }

            Status = evaluatedStatus;
            AchievedGrade = achievedGrade ?? string.Empty;
            InvalidReason = invalidReason ?? string.Empty;
        }

        public CourseRunRecord ToRunRecord() => new CourseRunRecord
        {
            RunId = RunId,
            DefinitionId = Definition.Id,
            DefinitionContentVersion = Definition.ContentVersion,
            RuleVersion = Definition.RuleVersion,
            Status = Status,
            StartedAtMs = StartedAtMs,
            CompletedAtMs = CompletedAtMs,
            CurrentTrackIndex = CurrentTrackIndex,
            InitialHealth = InitialHealth,
            FinalHealth = CurrentHealth,
            OverallAccuracy = OverallAccuracy,
            AchievedGrade = AchievedGrade,
            EnvironmentJson = FrozenEnvironmentJson,
            InvalidReason = InvalidReason,
            Tracks = completedTracks.ToArray(),
        };

        private double? computeOverallAccuracy()
        {
            var accuracies = completedTracks
                .Where(t => t.Accuracy.HasValue)
                .Select(t => t.Accuracy!.Value)
                .ToList();

            return accuracies.Count == 0 ? null : accuracies.Average();
        }

        private static CourseEnvironmentSnapshot cloneEnvironment(CourseEnvironmentSnapshot? source, int fallbackRuleVersion)
        {
            if (source == null)
            {
                return new CourseEnvironmentSnapshot
                {
                    InitialHealth = 1.0,
                    Rate = 1.0,
                    RuleVersion = Math.Max(1, fallbackRuleVersion),
                };
            }

            return new CourseEnvironmentSnapshot
            {
                HitMode = source.HitMode ?? string.Empty,
                HealthMode = source.HealthMode ?? string.Empty,
                InitialHealth = source.InitialHealth,
                TimingOffsetMs = source.TimingOffsetMs,
                Rate = source.Rate,
                AllowedModAcronyms = source.AllowedModAcronyms?.ToArray() ?? Array.Empty<string>(),
                RuleVersion = Math.Max(1, source.RuleVersion),
                ExtraJson = source.ExtraJson ?? string.Empty,
            };
        }
    }
}
