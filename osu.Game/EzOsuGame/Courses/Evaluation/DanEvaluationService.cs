// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;

namespace osu.Game.EzOsuGame.Courses.Evaluation
{
    /// <summary>
    /// Evaluates individual Dan tracks and overall Dan runs, verifies cross-entity consistency,
    /// computes independent Dan grades and badge awards, and persists player Dan progress into <see cref="EzCourseDanStore"/>.
    /// Strictly isolated from analytical Dan systems (ChartDan / PlayerDan).
    /// </summary>
    public sealed class DanEvaluationService
    {
        private const double health_epsilon = 1e-6;
        private const double numeric_epsilon = 1e-6;

        public DanTrackEvaluationResult EvaluateTrack(
            CourseDefinition definition,
            DanRuleDefinition rule,
            int expectedTrackOrder,
            double expectedStartHealth,
            DanScoreEvidence? evidence,
            Func<Guid, CourseScoreLookupResult?>? scoreResolver = null)
        {
            ArgumentNullException.ThrowIfNull(definition);
            ArgumentNullException.ThrowIfNull(rule);

            if (expectedTrackOrder < 0 || expectedTrackOrder >= definition.Tracks.Count)
            {
                return new DanTrackEvaluationResult
                {
                    TrackOrder = expectedTrackOrder,
                    Status = CourseTrackEvaluationStatus.Invalid,
                    Reason = $"Track order {expectedTrackOrder} is outside definition track range.",
                };
            }

            if (evidence == null)
            {
                return new DanTrackEvaluationResult
                {
                    TrackOrder = expectedTrackOrder,
                    Status = CourseTrackEvaluationStatus.Pending,
                    Reason = "Track has not been completed yet.",
                };
            }

            var trackEntry = definition.Tracks[expectedTrackOrder];
            var trackReq = expectedTrackOrder < rule.TrackRequirements.Count
                ? rule.TrackRequirements[expectedTrackOrder]
                : null;

            // Consistency checks (Spec Sections 5 & 10)
            if (evidence.TrackOrder != expectedTrackOrder)
                return invalid(expectedTrackOrder, $"Track order mismatch: expected {expectedTrackOrder}, got {evidence.TrackOrder}.");

            if (evidence.ScoreId == Guid.Empty)
                return invalid(expectedTrackOrder, "Missing real ScoreInfo.ID.");

            if (string.IsNullOrWhiteSpace(evidence.ScoreHash))
                return invalid(expectedTrackOrder, "Missing ScoreInfo.Hash.");

            if (!evidence.IsDanMode)
                return invalid(expectedTrackOrder, "Score is not associated with a Dan run.");

            if (!string.Equals(normaliseMd5(evidence.BeatmapMd5), normaliseMd5(trackEntry.BeatmapMd5), StringComparison.Ordinal))
                return invalid(expectedTrackOrder, $"Beatmap identity mismatch at track {expectedTrackOrder}.");

            if (!string.IsNullOrWhiteSpace(trackEntry.RulesetShortName)
                && !string.Equals(evidence.RulesetShortName?.Trim(), trackEntry.RulesetShortName.Trim(), StringComparison.OrdinalIgnoreCase))
                return invalid(expectedTrackOrder, $"Ruleset mismatch at track {expectedTrackOrder}.");

            if (Math.Abs(evidence.StartHealth - expectedStartHealth) > health_epsilon)
                return invalid(expectedTrackOrder, $"StartHealth mismatch: expected {expectedStartHealth:F4}, got {evidence.StartHealth:F4}.");

            if (rule.RequireFrozenEnvironmentMatch && definition.Environment != null)
            {
                string? envError = checkEnvironmentMatch(definition.Environment, evidence.FrozenEnvironment);
                if (envError != null)
                    return invalid(expectedTrackOrder, envError);
            }

            // Mod validation
            var allowedMods = trackReq?.AllowedModAcronyms is { Count: > 0 }
                ? trackReq.AllowedModAcronyms
                : (rule.AllowedModAcronyms.Count > 0 ? rule.AllowedModAcronyms : definition.Environment?.AllowedModAcronyms);
            var modCheck = CourseModValidator.ValidateAcronyms(
                evidence.AppliedModAcronyms,
                definition.Environment,
                allowedMods,
                restrictToAllowedList: rule.RestrictToAllowedMods);

            if (!modCheck.IsValid)
                return invalid(expectedTrackOrder, $"Disallowed mods used: {string.Join(", ", modCheck.RejectedModAcronyms)}.");

            // External live score verification (e.g. score deleted or hash/beatmap tampered)
            if (scoreResolver != null)
            {
                var liveScore = scoreResolver(evidence.ScoreId);
                if (liveScore == null)
                    return invalid(expectedTrackOrder, "Referenced single-track score no longer exists.");

                if (!liveScore.BeatmapExists)
                    return invalid(expectedTrackOrder, "Referenced beatmap no longer exists.");

                if (!string.Equals(liveScore.ScoreHash, evidence.ScoreHash, StringComparison.OrdinalIgnoreCase))
                    return invalid(expectedTrackOrder, "ScoreHash does not match the persisted score.");

                if (!string.Equals(normaliseMd5(liveScore.BeatmapMd5), normaliseMd5(trackEntry.BeatmapMd5), StringComparison.Ordinal))
                    return invalid(expectedTrackOrder, "Persisted score beatmap does not match the Dan track.");
            }

            // Threshold checks (Passed vs Failed)
            if (evidence.Failed)
                return failed(expectedTrackOrder, "Track failed during gameplay.");

            if (rule.OverallRequirement.RequirePositiveHealthThroughout && evidence.EndHealth <= 0)
                return failed(expectedTrackOrder, "Track ended with zero health.");

            double? minAccuracy = trackReq?.MinAccuracy ?? trackEntry.MinAccuracy;
            if (minAccuracy.HasValue && evidence.Accuracy + numeric_epsilon < minAccuracy.Value)
                return failed(expectedTrackOrder, $"Accuracy {evidence.Accuracy:P2} below required {minAccuracy.Value:P2}.");

            if (trackReq?.MaxMissCount != null && evidence.MissCount > trackReq.MaxMissCount.Value)
                return failed(expectedTrackOrder, $"Miss count {evidence.MissCount} exceeded limit {trackReq.MaxMissCount.Value}.");

            if (trackReq?.MinEndHealth != null && evidence.EndHealth + health_epsilon < trackReq.MinEndHealth.Value)
                return failed(expectedTrackOrder, $"End health {evidence.EndHealth:P1} below required {trackReq.MinEndHealth.Value:P1}.");

            if (trackReq?.MinCombo != null && evidence.MaxCombo < trackReq.MinCombo.Value)
                return failed(expectedTrackOrder, $"Max combo {evidence.MaxCombo} below required {trackReq.MinCombo.Value}.");

            return new DanTrackEvaluationResult
            {
                TrackOrder = expectedTrackOrder,
                Status = CourseTrackEvaluationStatus.Passed,
            };
        }

        public DanRunEvaluationResult EvaluateRun(
            CourseDefinition definition,
            DanRuleDefinition rule,
            CourseRunRecord run,
            IReadOnlyList<DanScoreEvidence> trackEvidences,
            Func<Guid, CourseScoreLookupResult?>? scoreResolver = null)
        {
            ArgumentNullException.ThrowIfNull(definition);
            ArgumentNullException.ThrowIfNull(rule);
            ArgumentNullException.ThrowIfNull(run);
            ArgumentNullException.ThrowIfNull(trackEvidences);

            var consistencyErrors = new List<string>();
            var failureReasons = new List<string>();
            var trackResults = new List<DanTrackEvaluationResult>();

            if (definition.Kind != CourseDefinitionKind.Dan)
                consistencyErrors.Add("Definition kind must be Dan.");

            if (rule.DanId != Guid.Empty && rule.DanId != definition.Id)
                consistencyErrors.Add("DanRuleDefinition.DanId does not match CourseDefinition.Id.");

            if (run.DefinitionId != definition.Id)
                consistencyErrors.Add("Run DefinitionId does not match CourseDefinition.Id.");

            string expectedContentVersion = !string.IsNullOrWhiteSpace(rule.ExpectedContentVersion)
                ? rule.ExpectedContentVersion
                : definition.ContentVersion;

            if (!string.IsNullOrWhiteSpace(expectedContentVersion)
                && !string.Equals(run.DefinitionContentVersion, expectedContentVersion, StringComparison.Ordinal))
            {
                consistencyErrors.Add("Run DefinitionContentVersion does not match expected Course content version.");
            }

            if (run.RuleVersion != rule.RuleVersion || definition.RuleVersion != rule.RuleVersion)
                consistencyErrors.Add("RuleVersion mismatch between run, definition, and Dan rule.");

            var evidenceByOrder = new Dictionary<int, DanScoreEvidence>();
            foreach (var ev in trackEvidences)
            {
                if (!evidenceByOrder.TryAdd(ev.TrackOrder, ev))
                    consistencyErrors.Add($"Duplicate track evidence for track order {ev.TrackOrder}.");
            }

            double expectedStartHealth = definition.Environment != null
                ? Math.Clamp(definition.Environment.InitialHealth, 0.0, 1.0)
                : Math.Clamp(run.InitialHealth, 0.0, 1.0);

            double totalAccuracy = 0;
            int evaluatedCount = 0;
            int totalMisses = 0;
            double finalHealth = expectedStartHealth;

            for (int i = 0; i < definition.Tracks.Count; i++)
            {
                evidenceByOrder.TryGetValue(i, out var ev);
                var result = EvaluateTrack(definition, rule, i, expectedStartHealth, ev, scoreResolver);
                trackResults.Add(result);

                if (ev != null)
                {
                    totalAccuracy += ev.Accuracy;
                    evaluatedCount++;
                    totalMisses += ev.MissCount;
                    finalHealth = ev.EndHealth;
                    expectedStartHealth = ev.EndHealth;
                }

                if (result.Status == CourseTrackEvaluationStatus.Invalid)
                    consistencyErrors.Add($"Track {i}: {result.Reason}");
                else if (result.Status == CourseTrackEvaluationStatus.Failed)
                    failureReasons.Add($"Track {i}: {result.Reason}");
                else if (result.Status == CourseTrackEvaluationStatus.Pending)
                    failureReasons.Add($"Track {i}: incomplete.");
            }

            double overallAccuracy = evaluatedCount > 0 ? totalAccuracy / evaluatedCount : 0;

            if (consistencyErrors.Count > 0)
            {
                return new DanRunEvaluationResult
                {
                    RunId = run.RunId,
                    DefinitionId = definition.Id,
                    EvaluatedStatus = CourseRunStatus.Invalid,
                    Unlocked = false,
                    OverallAccuracy = overallAccuracy,
                    TotalMissCount = totalMisses,
                    FinalHealth = finalHealth,
                    TrackResults = trackResults,
                    ConsistencyErrors = consistencyErrors,
                    FailureReasons = failureReasons,
                };
            }

            if (run.Status == CourseRunStatus.Aborted)
            {
                return new DanRunEvaluationResult
                {
                    RunId = run.RunId,
                    DefinitionId = definition.Id,
                    EvaluatedStatus = CourseRunStatus.Aborted,
                    Unlocked = false,
                    OverallAccuracy = overallAccuracy,
                    TotalMissCount = totalMisses,
                    FinalHealth = finalHealth,
                    TrackResults = trackResults,
                    ConsistencyErrors = consistencyErrors,
                    FailureReasons = new[] { "Run was aborted." },
                };
            }

            bool allTracksCompleted = evaluatedCount == definition.Tracks.Count;
            if (!allTracksCompleted)
                failureReasons.Add("Not all required tracks were completed.");

            if (rule.OverallRequirement.RequireAllTracksPassed && trackResults.Any(r => !r.Passed))
                failureReasons.Add("One or more tracks did not meet pass criteria.");

            if (rule.OverallRequirement.RequirePositiveHealthThroughout && finalHealth <= 0)
                failureReasons.Add("Final health reached zero.");

            if (rule.OverallRequirement.MinOverallAccuracy.HasValue
                && overallAccuracy + numeric_epsilon < rule.OverallRequirement.MinOverallAccuracy.Value)
            {
                failureReasons.Add($"Overall accuracy {overallAccuracy:P2} below required {rule.OverallRequirement.MinOverallAccuracy.Value:P2}.");
            }

            if (rule.OverallRequirement.MaxTotalMissCount.HasValue
                && totalMisses > rule.OverallRequirement.MaxTotalMissCount.Value)
            {
                failureReasons.Add($"Total miss count {totalMisses} exceeded limit {rule.OverallRequirement.MaxTotalMissCount.Value}.");
            }

            if (rule.OverallRequirement.MinFinalHealth.HasValue
                && finalHealth + health_epsilon < rule.OverallRequirement.MinFinalHealth.Value)
            {
                failureReasons.Add($"Final health {finalHealth:P1} below required {rule.OverallRequirement.MinFinalHealth.Value:P1}.");
            }

            if (failureReasons.Count > 0)
            {
                return new DanRunEvaluationResult
                {
                    RunId = run.RunId,
                    DefinitionId = definition.Id,
                    EvaluatedStatus = CourseRunStatus.Failed,
                    Unlocked = false,
                    OverallAccuracy = overallAccuracy,
                    TotalMissCount = totalMisses,
                    FinalHealth = finalHealth,
                    TrackResults = trackResults,
                    ConsistencyErrors = consistencyErrors,
                    FailureReasons = failureReasons,
                };
            }

            var tier = resolveHighestMatchingTier(rule.GradeTiers, overallAccuracy, finalHealth, totalMisses);
            string gradeCode = tier?.GradeCode ?? "Clear";
            int gradeRank = tier?.GradeRank ?? 1;
            string badgeSuffix = !string.IsNullOrWhiteSpace(tier?.BadgeIdSuffix)
                ? tier!.BadgeIdSuffix
                : gradeCode.ToLowerInvariant().Replace(" ", "-", StringComparison.Ordinal);
            string badgeId = $"dan:{definition.Id:N}:v{rule.RuleVersion}:{badgeSuffix}";
            string badgeDisplayName = !string.IsNullOrWhiteSpace(tier?.BadgeDisplayName)
                ? tier!.BadgeDisplayName
                : $"{definition.Name} {gradeCode}";

            return new DanRunEvaluationResult
            {
                RunId = run.RunId,
                DefinitionId = definition.Id,
                EvaluatedStatus = CourseRunStatus.Cleared,
                Unlocked = true,
                AchievedGrade = gradeCode,
                AchievedGradeRank = gradeRank,
                AwardedBadgeId = badgeId,
                AwardedBadgeDisplayName = badgeDisplayName,
                OverallAccuracy = overallAccuracy,
                TotalMissCount = totalMisses,
                FinalHealth = finalHealth,
                TrackResults = trackResults,
                ConsistencyErrors = consistencyErrors,
                FailureReasons = failureReasons,
            };
        }

        /// <summary>
        /// Updates <c>player_dan_progress</c> and <c>dan_badges</c> in <see cref="EzCourseDanStore"/>
        /// when <paramref name="evaluation"/> unlocked the Dan. Failed, aborted, or invalid runs
        /// never unlock progress or award clear badges.
        /// </summary>
        public void ApplyEvaluationToProgress(
            EzCourseDanStore store,
            string playerKey,
            CourseDefinition definition,
            DanRunEvaluationResult evaluation,
            long? nowMs = null)
        {
            ArgumentNullException.ThrowIfNull(store);
            ArgumentNullException.ThrowIfNull(definition);
            ArgumentNullException.ThrowIfNull(evaluation);

            if (string.IsNullOrWhiteSpace(playerKey))
                throw new ArgumentException("PlayerKey must be non-empty.", nameof(playerKey));

            if (!evaluation.Unlocked || evaluation.EvaluatedStatus != CourseRunStatus.Cleared)
                return;

            long timestamp = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var existingProgress = store.GetPlayerProgress(playerKey, definition.Id);

            bool shouldUpgrade = existingProgress == null
                                 || !existingProgress.Unlocked
                                 || evaluation.AchievedGradeRank > existingProgress.HighestGradeRank;

            var progress = new PlayerDanProgressRecord
            {
                PlayerKey = playerKey,
                DefinitionId = definition.Id,
                RuleVersion = definition.RuleVersion,
                Unlocked = true,
                HighestGrade = shouldUpgrade ? evaluation.AchievedGrade : existingProgress!.HighestGrade,
                HighestGradeRank = shouldUpgrade ? evaluation.AchievedGradeRank : existingProgress!.HighestGradeRank,
                BestRunId = shouldUpgrade ? evaluation.RunId : existingProgress!.BestRunId,
                UnlockedAtMs = existingProgress?.UnlockedAtMs ?? timestamp,
                UpdatedAtMs = timestamp,
                BadgeId = shouldUpgrade ? evaluation.AwardedBadgeId : existingProgress!.BadgeId,
            };

            store.UpsertPlayerProgress(progress);

            if (!string.IsNullOrWhiteSpace(evaluation.AwardedBadgeId))
            {
                var existingBadge = store.GetBadge(playerKey, evaluation.AwardedBadgeId);
                var displayState = existingBadge?.DisplayState == DanBadgeDisplayState.Equipped
                    ? DanBadgeDisplayState.Equipped
                    : DanBadgeDisplayState.Unlocked;

                store.UpsertBadge(new DanBadgeRecord
                {
                    BadgeId = evaluation.AwardedBadgeId,
                    PlayerKey = playerKey,
                    DefinitionId = definition.Id,
                    Grade = evaluation.AchievedGrade,
                    DisplayName = evaluation.AwardedBadgeDisplayName,
                    DisplayState = displayState,
                    AwardedRunId = existingBadge?.AwardedRunId ?? evaluation.RunId,
                    AwardedAtMs = existingBadge?.AwardedAtMs ?? timestamp,
                    UpdatedAtMs = timestamp,
                });
            }
        }

        private static DanGradeTier? resolveHighestMatchingTier(
            IReadOnlyList<DanGradeTier> tiers,
            double overallAccuracy,
            double finalHealth,
            int totalMisses)
        {
            if (tiers == null || tiers.Count == 0)
                return null;

            return tiers
                .Where(t => overallAccuracy + numeric_epsilon >= t.MinOverallAccuracy
                            && finalHealth + health_epsilon >= t.MinFinalHealth
                            && (!t.MaxTotalMissCount.HasValue || totalMisses <= t.MaxTotalMissCount.Value))
                .OrderByDescending(t => t.GradeRank)
                .ThenByDescending(t => t.MinOverallAccuracy)
                .FirstOrDefault();
        }

        private static string? checkEnvironmentMatch(CourseEnvironmentSnapshot expected, CourseEnvironmentSnapshot? actual)
        {
            if (actual == null)
                return "Frozen environment snapshot is missing.";

            if (!string.Equals(expected.HitMode?.Trim() ?? string.Empty, actual.HitMode?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                return $"HitMode mismatch: expected '{expected.HitMode}', got '{actual.HitMode}'.";

            if (!string.Equals(expected.HealthMode?.Trim() ?? string.Empty, actual.HealthMode?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                return $"HealthMode mismatch: expected '{expected.HealthMode}', got '{actual.HealthMode}'.";

            if (Math.Abs(expected.Rate - actual.Rate) > numeric_epsilon)
                return $"Rate mismatch: expected {expected.Rate:F3}, got {actual.Rate:F3}.";

            if (Math.Abs(expected.TimingOffsetMs - actual.TimingOffsetMs) > numeric_epsilon)
                return $"TimingOffsetMs mismatch: expected {expected.TimingOffsetMs:F2}, got {actual.TimingOffsetMs:F2}.";

            if (expected.RuleVersion != actual.RuleVersion)
                return $"Environment RuleVersion mismatch: expected {expected.RuleVersion}, got {actual.RuleVersion}.";

            return null;
        }

        private static DanTrackEvaluationResult invalid(int order, string reason) => new DanTrackEvaluationResult
        {
            TrackOrder = order,
            Status = CourseTrackEvaluationStatus.Invalid,
            Reason = reason,
        };

        private static DanTrackEvaluationResult failed(int order, string reason) => new DanTrackEvaluationResult
        {
            TrackOrder = order,
            Status = CourseTrackEvaluationStatus.Failed,
            Reason = reason,
        };

        private static string normaliseMd5(string? md5) =>
            string.IsNullOrWhiteSpace(md5) ? string.Empty : md5.Trim().ToLowerInvariant();
    }
}
