// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Courses.Evaluation;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class DanEvaluationServiceTest
    {
        private static (CourseDefinition def, DanRuleDefinition rule) createDanDefinition(Guid? id = null)
        {
            Guid danId = id ?? Guid.NewGuid();
            var tracks = new[]
            {
                new CourseTrackEntry { Order = 0, BeatmapMd5 = "dan-md5-0", RulesetShortName = "mania", TitleSnapshot = "Dan Track 1", KeyCount = 4 },
                new CourseTrackEntry { Order = 1, BeatmapMd5 = "dan-md5-1", RulesetShortName = "mania", TitleSnapshot = "Dan Track 2", KeyCount = 4 },
                new CourseTrackEntry { Order = 2, BeatmapMd5 = "dan-md5-2", RulesetShortName = "mania", TitleSnapshot = "Dan Track 3", KeyCount = 4 },
            };

            string contentVersion = CourseContentHash.Compute(tracks);

            var rule = new DanRuleDefinition
            {
                DanId = danId,
                RuleVersion = 1,
                ExpectedContentVersion = contentVersion,
                RequireFrozenEnvironmentMatch = true,
                RestrictToAllowedMods = true,
                AllowedModAcronyms = new[] { "MR" },
                TrackRequirements = new[]
                {
                    new DanTrackRequirement { MinAccuracy = 0.90, MaxMissCount = 30, MinEndHealth = 0.20 },
                    new DanTrackRequirement { MinAccuracy = 0.92, MaxMissCount = 25, MinEndHealth = 0.20 },
                    new DanTrackRequirement { MinAccuracy = 0.93, MaxMissCount = 20, MinEndHealth = 0.25 },
                },
                OverallRequirement = new DanOverallRequirement
                {
                    MinOverallAccuracy = 0.94,
                    MaxTotalMissCount = 50,
                    MinFinalHealth = 0.30,
                    RequireAllTracksPassed = true,
                    RequirePositiveHealthThroughout = true,
                },
                GradeTiers = new[]
                {
                    new DanGradeTier { GradeCode = "Clear", GradeRank = 1, MinOverallAccuracy = 0.94, MinFinalHealth = 0.30, BadgeIdSuffix = "clear", BadgeDisplayName = "Dan 1 Clear" },
                    new DanGradeTier { GradeCode = "Clear+", GradeRank = 2, MinOverallAccuracy = 0.96, MinFinalHealth = 0.50, MaxTotalMissCount = 20, BadgeIdSuffix = "clear-plus", BadgeDisplayName = "Dan 1 Clear+" },
                    new DanGradeTier { GradeCode = "EX", GradeRank = 3, MinOverallAccuracy = 0.98, MinFinalHealth = 0.70, MaxTotalMissCount = 5, BadgeIdSuffix = "ex", BadgeDisplayName = "Dan 1 EX" },
                },
            };

            var def = new CourseDefinition
            {
                Id = danId,
                Kind = CourseDefinitionKind.Dan,
                Name = "Test Dan 1",
                Tracks = tracks,
                Environment = new CourseEnvironmentSnapshot
                {
                    HitMode = "Lazer",
                    HealthMode = "Lazer",
                    InitialHealth = 1.0,
                    Rate = 1.0,
                    TimingOffsetMs = 0,
                    AllowedModAcronyms = new[] { "MR" },
                    RuleVersion = 1,
                },
                IntermissionPolicy = CourseIntermissionPolicy.ManualContinue,
                RuleVersion = 1,
                ContentVersion = contentVersion,
                RequirementsJson = rule.ToJson(),
            };

            return (def, rule);
        }

        [Test]
        public void TestEndToEndDanClearProgressUpgradeAndIsolationFromAnalyticalDan()
        {
            using var storage = new TemporaryNativeStorage(nameof(TestEndToEndDanClearProgressUpgradeAndIsolationFromAnalyticalDan));
            using var database = new EzLocalProfileDatabase(storage);
            var store = new EzCourseDanStore(database);
            using var coordinator = new CourseCoordinator(store);

            var (def, _) = createDanDefinition();
            def = store.SaveDefinition(def);

            var liveScores = new Dictionary<Guid, CourseScoreLookupResult>();

            // Run 1: passes at Clear+ tier.
            var start1 = coordinator.StartRun(def, new[] { "MR" }, playerKey: "player-a", nowMs: 1000);
            Assert.That(start1.Started, Is.True);

            double[] run1Health = { 0.80, 0.65, 0.55 };
            double[] run1Acc = { 0.96, 0.965, 0.97 };
            double prevHp = 1.0;

            for (int i = 0; i < 3; i++)
            {
                coordinator.BeginCurrentTrack();
                Guid scoreId = Guid.NewGuid();
                string hash = $"run1-hash-{i}";
                liveScores[scoreId] = new CourseScoreLookupResult
                {
                    ScoreId = scoreId,
                    ScoreHash = hash,
                    BeatmapMd5 = def.Tracks[i].BeatmapMd5,
                    BeatmapExists = true,
                };

                coordinator.RecordTrackCompleted(
                    new CourseTrackCompletionInput
                    {
                        ScoreId = scoreId,
                        ScoreHash = hash,
                        EndHealth = run1Health[i],
                        Accuracy = run1Acc[i],
                        MaxCombo = 400,
                    },
                    danEvidence: new DanScoreEvidence
                    {
                        ScoreId = scoreId,
                        ScoreHash = hash,
                        IsDanMode = true,
                        TrackOrder = i,
                        BeatmapMd5 = def.Tracks[i].BeatmapMd5,
                        RulesetShortName = "mania",
                        Accuracy = run1Acc[i],
                        MaxCombo = 400,
                        MissCount = 4,
                        AppliedModAcronyms = new[] { "MR" },
                        FrozenEnvironment = def.Environment,
                        StartHealth = prevHp,
                        EndHealth = run1Health[i],
                    },
                    scoreResolver: liveScores.GetValueOrDefault,
                    nowMs: 2000 + i * 1000);

                prevHp = run1Health[i];
                if (i < 2)
                    coordinator.ActiveSession!.ActiveIntermission!.TryAdvanceManually();
            }

            Assert.That(coordinator.LastEvaluationResult, Is.Not.Null);
            Assert.That(coordinator.LastEvaluationResult!.Unlocked, Is.True);
            Assert.That(coordinator.LastEvaluationResult.AchievedGrade, Is.EqualTo("Clear+"));
            Assert.That(coordinator.LastEvaluationResult.AchievedGradeRank, Is.EqualTo(2));

            var progress = store.GetPlayerProgress("player-a", def.Id);
            Assert.That(progress, Is.Not.Null);
            Assert.That(progress!.Unlocked, Is.True);
            Assert.That(progress.HighestGrade, Is.EqualTo("Clear+"));
            Assert.That(progress.HighestGradeRank, Is.EqualTo(2));

            var badge = store.GetBadge("player-a", coordinator.LastEvaluationResult.AwardedBadgeId);
            Assert.That(badge, Is.Not.Null);
            Assert.That(badge!.DisplayState, Is.EqualTo(DanBadgeDisplayState.Unlocked));

            // Strict isolation from analytical Dan tables in ez-local-profile.sqlite.
            long analyticalEvidenceCount = database.Read(conn =>
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT (SELECT COUNT(*) FROM dan_clear_evidence) + (SELECT COUNT(*) FROM dan_score_cache);";
                return Convert.ToInt64(cmd.ExecuteScalar());
            });
            Assert.That(analyticalEvidenceCount, Is.EqualTo(0));
        }

        [Test]
        public void TestFailedOrAbortedDanRunDoesNotUnlockOrAwardBadge()
        {
            using var storage = new TemporaryNativeStorage(nameof(TestFailedOrAbortedDanRunDoesNotUnlockOrAwardBadge));
            using var database = new EzLocalProfileDatabase(storage);
            var store = new EzCourseDanStore(database);
            var evaluator = new DanEvaluationService();

            var (def, rule) = createDanDefinition();
            def = store.SaveDefinition(def);

            // Track 2 accuracy below 0.92 -> Failed.
            var run = new CourseRunRecord
            {
                RunId = Guid.NewGuid(),
                DefinitionId = def.Id,
                DefinitionContentVersion = def.ContentVersion,
                RuleVersion = 1,
                Status = CourseRunStatus.Cleared,
                InitialHealth = 1.0,
                FinalHealth = 0.60,
            };

            var evidences = new[]
            {
                new DanScoreEvidence { ScoreId = Guid.NewGuid(), ScoreHash = "h0", IsDanMode = true, TrackOrder = 0, BeatmapMd5 = "dan-md5-0", RulesetShortName = "mania", Accuracy = 0.96, MissCount = 3, FrozenEnvironment = def.Environment, StartHealth = 1.0, EndHealth = 0.80 },
                new DanScoreEvidence { ScoreId = Guid.NewGuid(), ScoreHash = "h1", IsDanMode = true, TrackOrder = 1, BeatmapMd5 = "dan-md5-1", RulesetShortName = "mania", Accuracy = 0.88, MissCount = 10, FrozenEnvironment = def.Environment, StartHealth = 0.80, EndHealth = 0.70 },
                new DanScoreEvidence { ScoreId = Guid.NewGuid(), ScoreHash = "h2", IsDanMode = true, TrackOrder = 2, BeatmapMd5 = "dan-md5-2", RulesetShortName = "mania", Accuracy = 0.97, MissCount = 2, FrozenEnvironment = def.Environment, StartHealth = 0.70, EndHealth = 0.60 },
            };

            var result = evaluator.EvaluateRun(def, rule, run, evidences);
            Assert.That(result.EvaluatedStatus, Is.EqualTo(CourseRunStatus.Failed));
            Assert.That(result.Unlocked, Is.False);
            Assert.That(result.TrackResults[1].Status, Is.EqualTo(CourseTrackEvaluationStatus.Failed));

            evaluator.ApplyEvaluationToProgress(store, "player-b", def, result, nowMs: 5000);
            Assert.That(store.GetPlayerProgress("player-b", def.Id), Is.Null);
            Assert.That(store.ListBadges("player-b"), Is.Empty);
        }

        [Test]
        public void TestConsistencyRejectsDeletedScoreVersionMismatchAndEnvironmentMismatch()
        {
            var evaluator = new DanEvaluationService();
            var (def, rule) = createDanDefinition();

            Guid s0 = Guid.NewGuid();
            Guid s1 = Guid.NewGuid();
            Guid s2 = Guid.NewGuid();

            var validRun = new CourseRunRecord
            {
                RunId = Guid.NewGuid(),
                DefinitionId = def.Id,
                DefinitionContentVersion = def.ContentVersion,
                RuleVersion = 1,
                Status = CourseRunStatus.Cleared,
                InitialHealth = 1.0,
                FinalHealth = 0.75,
            };

            DanScoreEvidence[] buildValidEvidences() => new[]
            {
                new DanScoreEvidence { ScoreId = s0, ScoreHash = "h0", IsDanMode = true, TrackOrder = 0, BeatmapMd5 = "dan-md5-0", RulesetShortName = "mania", Accuracy = 0.97, MissCount = 2, FrozenEnvironment = def.Environment, StartHealth = 1.0, EndHealth = 0.85 },
                new DanScoreEvidence { ScoreId = s1, ScoreHash = "h1", IsDanMode = true, TrackOrder = 1, BeatmapMd5 = "dan-md5-1", RulesetShortName = "mania", Accuracy = 0.97, MissCount = 2, FrozenEnvironment = def.Environment, StartHealth = 0.85, EndHealth = 0.80 },
                new DanScoreEvidence { ScoreId = s2, ScoreHash = "h2", IsDanMode = true, TrackOrder = 2, BeatmapMd5 = "dan-md5-2", RulesetShortName = "mania", Accuracy = 0.97, MissCount = 2, FrozenEnvironment = def.Environment, StartHealth = 0.80, EndHealth = 0.75 },
            };

            // 1. Deleted score -> Invalid
            var deletedRes = evaluator.EvaluateRun(def, rule, validRun, buildValidEvidences(), scoreResolver: id => id == s1
                ? null
                : new CourseScoreLookupResult
                {
                    ScoreId = id,
                    ScoreHash = id == s0 ? "h0" : "h2",
                    BeatmapMd5 = id == s0 ? "dan-md5-0" : "dan-md5-2",
                    BeatmapExists = true,
                });
            Assert.That(deletedRes.EvaluatedStatus, Is.EqualTo(CourseRunStatus.Invalid));
            Assert.That(deletedRes.TrackResults[1].Status, Is.EqualTo(CourseTrackEvaluationStatus.Invalid));

            // 2. Content version mismatch -> Invalid
            var staleRun = new CourseRunRecord
            {
                RunId = validRun.RunId,
                DefinitionId = def.Id,
                DefinitionContentVersion = "outdated-version-hash",
                RuleVersion = 1,
                Status = CourseRunStatus.Cleared,
                InitialHealth = 1.0,
                FinalHealth = 0.75,
            };
            var versionRes = evaluator.EvaluateRun(def, rule, staleRun, buildValidEvidences());
            Assert.That(versionRes.EvaluatedStatus, Is.EqualTo(CourseRunStatus.Invalid));
            Assert.That(versionRes.Unlocked, Is.False);

            // 3. Environment mismatch (different HitMode) -> Invalid
            var envTampered = buildValidEvidences();
            envTampered[0] = new DanScoreEvidence
            {
                ScoreId = s0,
                ScoreHash = "h0",
                IsDanMode = true,
                TrackOrder = 0,
                BeatmapMd5 = "dan-md5-0",
                RulesetShortName = "mania",
                Accuracy = 0.97,
                MissCount = 2,
                FrozenEnvironment = new CourseEnvironmentSnapshot { HitMode = "StableClassic", HealthMode = "Lazer", InitialHealth = 1.0, Rate = 1.0, RuleVersion = 1 },
                StartHealth = 1.0,
                EndHealth = 0.85,
            };
            var envRes = evaluator.EvaluateRun(def, rule, validRun, envTampered);
            Assert.That(envRes.EvaluatedStatus, Is.EqualTo(CourseRunStatus.Invalid));
            Assert.That(envRes.TrackResults[0].Status, Is.EqualTo(CourseTrackEvaluationStatus.Invalid));

            // 4. Broken health carryover chain (StartHealth != previous EndHealth) -> Invalid
            var brokenChain = buildValidEvidences();
            brokenChain[1] = new DanScoreEvidence
            {
                ScoreId = s1,
                ScoreHash = "h1",
                IsDanMode = true,
                TrackOrder = 1,
                BeatmapMd5 = "dan-md5-1",
                RulesetShortName = "mania",
                Accuracy = 0.97,
                MissCount = 2,
                FrozenEnvironment = def.Environment,
                StartHealth = 1.0, // Should be 0.85!
                EndHealth = 0.80,
            };
            var chainRes = evaluator.EvaluateRun(def, rule, validRun, brokenChain);
            Assert.That(chainRes.EvaluatedStatus, Is.EqualTo(CourseRunStatus.Invalid));
            Assert.That(chainRes.TrackResults[1].Status, Is.EqualTo(CourseTrackEvaluationStatus.Invalid));
        }

        [Test]
        public void TestCoordinatorRejectsInvalidDanRuleJsonAndFallsBackToEnvironmentModAllowlist()
        {
            using var storage = new TemporaryNativeStorage(nameof(TestCoordinatorRejectsInvalidDanRuleJsonAndFallsBackToEnvironmentModAllowlist));
            using var database = new EzLocalProfileDatabase(storage);
            var store = new EzCourseDanStore(database);
            using var coordinator = new CourseCoordinator(store);

            var (validDef, _) = createDanDefinition();

            // Invalid RequirementsJson must be rejected rather than silently skipping evaluation.
            var brokenDan = new CourseDefinition
            {
                Id = Guid.NewGuid(),
                Kind = CourseDefinitionKind.Dan,
                Name = "Broken Dan",
                Tracks = validDef.Tracks,
                Environment = validDef.Environment,
                ContentVersion = validDef.ContentVersion,
                RequirementsJson = "{not-valid-json",
            };
            Exception? startError = null;

            try
            {
                coordinator.StartRun(brokenDan, Array.Empty<string>());
            }
            catch (InvalidOperationException ex)
            {
                startError = ex;
            }

            Assert.That(startError, Is.TypeOf<InvalidOperationException>());

            // Dan rule omitting AllowedModAcronyms falls back to definition.Environment.AllowedModAcronyms ("MR").
            var ruleWithoutMods = new DanRuleDefinition
            {
                DanId = validDef.Id,
                RuleVersion = 1,
                ExpectedContentVersion = validDef.ContentVersion,
                RestrictToAllowedMods = true,
                AllowedModAcronyms = Array.Empty<string>(),
            };
            var fallbackDef = new CourseDefinition
            {
                Id = validDef.Id,
                Kind = CourseDefinitionKind.Dan,
                Name = validDef.Name,
                Tracks = validDef.Tracks,
                Environment = validDef.Environment,
                ContentVersion = validDef.ContentVersion,
                RequirementsJson = ruleWithoutMods.ToJson(),
            };

            var start = coordinator.StartRun(fallbackDef, new[] { "MR" });
            Assert.That(start.Started, Is.True);
        }
    }
}
