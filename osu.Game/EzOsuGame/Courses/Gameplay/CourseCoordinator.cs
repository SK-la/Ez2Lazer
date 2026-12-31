// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.EzOsuGame.Courses.Evaluation;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;

namespace osu.Game.EzOsuGame.Courses.Gameplay
{
    public sealed class CourseStartResult
    {
        public bool Started => Session != null && ModValidation.IsValid;

        public CourseSession? Session { get; init; }

        public CourseModValidationResult ModValidation { get; init; } = CourseModValidationResult.Valid();
    }

    /// <summary>
    /// High-level coordinator orchestrating <see cref="CourseSession"/>, <see cref="CourseModValidator"/>,
    /// <see cref="DanEvaluationService"/>, and <see cref="EzCourseDanStore"/> persistence.
    /// Guarantees health-carryover reset at all terminal boundaries and isolates persistence failures
    /// so storage errors on course clear never crash the active stage.
    /// </summary>
    public sealed class CourseCoordinator : IDisposable
    {
        private readonly EzCourseDanStore? store;
        private readonly DanEvaluationService evaluationService;
        private readonly List<DanScoreEvidence> activeDanEvidences = new List<DanScoreEvidence>();
        private DanRuleDefinition? activeDanRule;
        private string activePlayerKey = "local";

        public CourseSession? ActiveSession { get; private set; }

        public DanRunEvaluationResult? LastEvaluationResult { get; private set; }

        public Exception? LastPersistenceException { get; private set; }

        /// <summary>
        /// Active cross-track carryover health while a run is <see cref="CourseRunStatus.InProgress"/>;
        /// returns <see langword="null"/> outside an active run (after Cleared, Failed, Aborted, or Dispose).
        /// </summary>
        public double? ActiveCarryoverHealth => ActiveSession?.ActiveCarryoverHealth;

        public event Action<Exception>? PersistenceFailed;

        public CourseCoordinator(EzCourseDanStore? store = null, DanEvaluationService? evaluationService = null)
        {
            this.store = store;
            this.evaluationService = evaluationService ?? new DanEvaluationService();
        }

        public CourseStartResult StartRun(
            CourseDefinition definition,
            IEnumerable<string> activeModAcronyms,
            string playerKey = "local",
            DanRuleDefinition? danRuleOverride = null,
            long? nowMs = null,
            Guid? runId = null)
        {
            ArgumentNullException.ThrowIfNull(definition);
            ArgumentNullException.ThrowIfNull(activeModAcronyms);

            // Reset any prior leftover session before starting a fresh run.
            if (ActiveSession?.Status == CourseRunStatus.InProgress)
                AbortRun(nowMs);

            var danRule = definition.Kind == CourseDefinitionKind.Dan
                ? (danRuleOverride ?? DanRuleDefinition.TryFromJson(definition.RequirementsJson))
                : null;

            if (definition.Kind == CourseDefinitionKind.Dan && danRule == null)
                throw new InvalidOperationException("Dan definition requires a valid DanRuleDefinition in RequirementsJson.");

            var allowedMods = danRule != null && danRule.AllowedModAcronyms.Count > 0
                ? danRule.AllowedModAcronyms
                : definition.Environment?.AllowedModAcronyms;
            bool restrictToAllowed = danRule?.RestrictToAllowedMods ?? false;

            var modValidation = CourseModValidator.ValidateAcronyms(
                activeModAcronyms,
                definition.Environment,
                allowedMods,
                restrictToAllowed);

            if (!modValidation.IsValid)
            {
                return new CourseStartResult
                {
                    ModValidation = modValidation,
                };
            }

            var session = new CourseSession(definition, nowMs, runId);
            ActiveSession = session;
            activeDanRule = danRule;
            activeDanEvidences.Clear();
            activePlayerKey = string.IsNullOrWhiteSpace(playerKey) ? "local" : playerKey.Trim();
            LastEvaluationResult = null;
            LastPersistenceException = null;

            tryPersistRun(session);

            return new CourseStartResult
            {
                Session = session,
                ModValidation = modValidation,
            };
        }

        public CourseTrackLaunchContext BeginCurrentTrack()
        {
            if (ActiveSession == null)
                throw new InvalidOperationException("No active Course session.");

            return ActiveSession.BeginCurrentTrack();
        }

        public CourseRunTrackRecord RecordTrackCompleted(
            CourseTrackCompletionInput input,
            DanScoreEvidence? danEvidence = null,
            Func<Guid, CourseScoreLookupResult?>? scoreResolver = null,
            long? nowMs = null)
        {
            if (ActiveSession == null)
                throw new InvalidOperationException("No active Course session.");

            var session = ActiveSession;
            var trackRecord = session.CompleteCurrentTrack(input, nowMs);

            if (session.Definition.Kind == CourseDefinitionKind.Dan && danEvidence != null)
                activeDanEvidences.Add(danEvidence);

            if (session.Status != CourseRunStatus.InProgress)
            {
                finalizeTerminalRun(session, scoreResolver, nowMs);
            }
            else
            {
                tryPersistRun(session);
            }

            return trackRecord;
        }

        public bool AbortRun(long? nowMs = null)
        {
            if (ActiveSession == null || ActiveSession.Status != CourseRunStatus.InProgress)
                return false;

            var session = ActiveSession;
            bool aborted = session.Abort(nowMs);
            if (!aborted)
                return false;

            tryPersistRun(session);
            return true;
        }

        /// <summary>
        /// Explicitly clears any active run reference and carryover health (e.g. when returning to normal song select).
        /// </summary>
        public void Reset()
        {
            if (ActiveSession?.Status == CourseRunStatus.InProgress)
                AbortRun();

            ActiveSession = null;
            activeDanRule = null;
            activeDanEvidences.Clear();
        }

        public void Dispose()
        {
            Reset();
        }

        private void finalizeTerminalRun(
            CourseSession session,
            Func<Guid, CourseScoreLookupResult?>? scoreResolver,
            long? nowMs)
        {
            if (session.Definition.Kind == CourseDefinitionKind.Dan && activeDanRule == null)
            {
                session.ApplyEvaluationOutcome(CourseRunStatus.Invalid, string.Empty, "Dan rule definition is missing or invalid.");
                tryPersistRun(session);
                return;
            }

            if (session.Definition.Kind == CourseDefinitionKind.Dan && activeDanRule != null)
            {
                var evalResult = evaluationService.EvaluateRun(
                    session.Definition,
                    activeDanRule,
                    session.ToRunRecord(),
                    activeDanEvidences,
                    scoreResolver);

                LastEvaluationResult = evalResult;

                // Update per-track evaluation statuses on the session before persisting.
                var statusByOrder = evalResult.TrackResults.ToDictionary(r => r.TrackOrder);
                var updatedTracks = session.CompletedTracks.Select(t =>
                {
                    if (!statusByOrder.TryGetValue(t.TrackOrder, out var tr))
                        return t;

                    return new CourseRunTrackRecord
                    {
                        RunId = t.RunId,
                        TrackOrder = t.TrackOrder,
                        BeatmapMd5 = t.BeatmapMd5,
                        BeatmapId = t.BeatmapId,
                        RulesetShortName = t.RulesetShortName,
                        ScoreId = t.ScoreId,
                        ScoreHash = t.ScoreHash,
                        StartHealth = t.StartHealth,
                        EndHealth = t.EndHealth,
                        Status = tr.Status,
                        Accuracy = t.Accuracy,
                        MaxCombo = t.MaxCombo,
                        EnvironmentJson = t.EnvironmentJson,
                        EvidenceJson = t.EvidenceJson,
                        InvalidReason = tr.Status == CourseTrackEvaluationStatus.Invalid ? tr.Reason : string.Empty,
                    };
                }).ToArray();

                string invalidReason = evalResult.ConsistencyErrors.Count > 0
                    ? string.Join("; ", evalResult.ConsistencyErrors)
                    : string.Empty;

                session.ApplyEvaluationOutcome(evalResult.EvaluatedStatus, evalResult.AchievedGrade, invalidReason, updatedTracks);

                tryPersistRun(session);

                if (store != null && evalResult.Unlocked)
                {
                    try
                    {
                        evaluationService.ApplyEvaluationToProgress(store, activePlayerKey, session.Definition, evalResult, nowMs);
                    }
                    catch (Exception ex)
                    {
                        LastPersistenceException = ex;
                        PersistenceFailed?.Invoke(ex);
                    }
                }
            }
            else
            {
                tryPersistRun(session);
            }
        }

        private void tryPersistRun(CourseSession session)
        {
            if (store == null)
                return;

            try
            {
                store.SaveRun(session.ToRunRecord());
            }
            catch (Exception ex)
            {
                // Persistence errors must never crash an active Course/Dan stage; single-track scores remain intact.
                LastPersistenceException = ex;
                PersistenceFailed?.Invoke(ex);
            }
        }
    }
}
