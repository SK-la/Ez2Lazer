// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public partial class CourseGameplayLoopTest
    {
        private static CourseDefinition createCourseDefinition(
            int trackCount,
            double initialHealth = 1.0,
            CourseIntermissionPolicy policy = CourseIntermissionPolicy.ManualContinue,
            int countdownSec = 5,
            IReadOnlyList<string>? allowedMods = null)
        {
            var tracks = Enumerable.Range(0, trackCount)
                                   .Select(i => new CourseTrackEntry
                                   {
                                       Order = i,
                                       BeatmapMd5 = $"md5-track-{i}",
                                       RulesetShortName = "mania",
                                       TitleSnapshot = $"Track {i + 1}",
                                       KeyCount = 4,
                                   })
                                   .ToArray();

            var def = new CourseDefinition
            {
                Id = Guid.NewGuid(),
                Kind = CourseDefinitionKind.Course,
                Name = $"Test {trackCount}-Track Course",
                Tracks = tracks,
                Environment = new CourseEnvironmentSnapshot
                {
                    HitMode = "Lazer",
                    HealthMode = "Lazer",
                    InitialHealth = initialHealth,
                    Rate = 1.0,
                    AllowedModAcronyms = allowedMods ?? Array.Empty<string>(),
                    RuleVersion = 1,
                },
                IntermissionPolicy = policy,
                IntermissionCountdownSeconds = countdownSec,
                RuleVersion = 1,
                ContentVersion = CourseContentHash.Compute(tracks),
            };

            return def;
        }

        [Test]
        public void TestSequentialFiveTrackPlaybackCarryoverAndStartHealthRecording()
        {
            using var storage = new TemporaryNativeStorage(nameof(TestSequentialFiveTrackPlaybackCarryoverAndStartHealthRecording));
            using var database = new EzLocalProfileDatabase(storage);
            var store = new EzCourseDanStore(database);
            using var coordinator = new CourseCoordinator(store);

            var def = store.SaveDefinition(createCourseDefinition(5, initialHealth: 0.85));
            var start = coordinator.StartRun(def, Array.Empty<string>(), nowMs: 1000);
            Assert.That(start.Started, Is.True);
            Assert.That(coordinator.ActiveCarryoverHealth, Is.EqualTo(0.85).Within(1e-6));

            double[] endHealths = { 0.72, 0.55, 0.90, 0.40, 0.63 };
            double expectedStart = 0.85;

            for (int i = 0; i < 5; i++)
            {
                var launch = coordinator.BeginCurrentTrack();
                Assert.That(launch.TrackOrder, Is.EqualTo(i));
                Assert.That(launch.StartHealth, Is.EqualTo(expectedStart).Within(1e-6));
                Assert.That(launch.AllowRestart, Is.False);

                var record = coordinator.RecordTrackCompleted(new CourseTrackCompletionInput
                {
                    ScoreId = Guid.NewGuid(),
                    ScoreHash = $"hash-{i}",
                    EndHealth = endHealths[i],
                    Accuracy = 0.95 - i * 0.01,
                    MaxCombo = 300 + i * 20,
                }, nowMs: 2000 + i * 1000);

                // Regression check: StartHealth must be recorded accurately (never 0).
                Assert.That(record.StartHealth, Is.EqualTo(expectedStart).Within(1e-6));
                Assert.That(record.EndHealth, Is.EqualTo(endHealths[i]).Within(1e-6));

                expectedStart = endHealths[i];

                if (i < 4)
                {
                    Assert.That(coordinator.ActiveSession!.Status, Is.EqualTo(CourseRunStatus.InProgress));
                    Assert.That(coordinator.ActiveSession.IsWaitingForIntermission, Is.True);
                    Assert.That(coordinator.ActiveCarryoverHealth, Is.EqualTo(endHealths[i]).Within(1e-6));
                    Assert.That(coordinator.ActiveSession.ActiveIntermission!.TryAdvanceManually(), Is.True);
                }
            }

            // Reset point 2: Cleared resets ActiveCarryoverHealth to null.
            Assert.That(coordinator.ActiveSession!.Status, Is.EqualTo(CourseRunStatus.Cleared));
            Assert.That(coordinator.ActiveCarryoverHealth, Is.Null);

            var persisted = store.GetRun(coordinator.ActiveSession.RunId);
            Assert.That(persisted, Is.Not.Null);
            Assert.That(persisted!.Status, Is.EqualTo(CourseRunStatus.Cleared));
            Assert.That(persisted.Tracks.Count, Is.EqualTo(5));
            Assert.That(persisted.Tracks[0].StartHealth, Is.EqualTo(0.85).Within(1e-6));
            Assert.That(persisted.Tracks[1].StartHealth, Is.EqualTo(0.72).Within(1e-6));
            Assert.That(persisted.Tracks[4].EndHealth, Is.EqualTo(0.63).Within(1e-6));
        }

        [Test]
        public void TestHealthCarryoverResetsOnFailAndAbortWhilePreservingCompletedScores()
        {
            using var storage = new TemporaryNativeStorage(nameof(TestHealthCarryoverResetsOnFailAndAbortWhilePreservingCompletedScores));
            using var database = new EzLocalProfileDatabase(storage);
            var store = new EzCourseDanStore(database);
            using var coordinator = new CourseCoordinator(store);

            var def = store.SaveDefinition(createCourseDefinition(3, initialHealth: 0.90));

            // Case 1: Fail on track 2 resets carryover health and preserves track 1 score.
            coordinator.StartRun(def, Array.Empty<string>(), nowMs: 1000);
            var score1 = Guid.NewGuid();
            var score2 = Guid.NewGuid();

            coordinator.BeginCurrentTrack();
            coordinator.RecordTrackCompleted(new CourseTrackCompletionInput
            {
                ScoreId = score1,
                ScoreHash = "h1",
                EndHealth = 0.60,
                Accuracy = 0.96,
            }, nowMs: 2000);
            coordinator.ActiveSession!.ActiveIntermission!.TryAdvanceManually();

            coordinator.BeginCurrentTrack();
            coordinator.RecordTrackCompleted(new CourseTrackCompletionInput
            {
                ScoreId = score2,
                ScoreHash = "h2",
                EndHealth = 0.0,
                Failed = true,
                Accuracy = 0.70,
            }, nowMs: 3000);

            Assert.That(coordinator.ActiveSession.Status, Is.EqualTo(CourseRunStatus.Failed));
            Assert.That(coordinator.ActiveCarryoverHealth, Is.Null);
            Assert.That(store.IsDanScore(score1), Is.True);
            Assert.That(store.IsDanScore(score2), Is.True);

            // Case 2: Abort during intermission resets carryover health and preserves track 1 score.
            var start2 = coordinator.StartRun(def, Array.Empty<string>(), nowMs: 4000);
            Assert.That(start2.Started, Is.True);
            Assert.That(coordinator.ActiveCarryoverHealth, Is.EqualTo(0.90).Within(1e-6));

            var score3 = Guid.NewGuid();
            coordinator.BeginCurrentTrack();
            coordinator.RecordTrackCompleted(new CourseTrackCompletionInput
            {
                ScoreId = score3,
                ScoreHash = "h3",
                EndHealth = 0.50,
                Accuracy = 0.94,
            }, nowMs: 5000);

            Assert.That(coordinator.AbortRun(nowMs: 5500), Is.True);
            Assert.That(coordinator.ActiveSession!.Status, Is.EqualTo(CourseRunStatus.Aborted));
            Assert.That(coordinator.ActiveCarryoverHealth, Is.Null);
            Assert.That(store.IsDanScore(score3), Is.True);
        }

        [Test]
        public void TestIntermissionSingleAdvanceLockForBothPolicies()
        {
            // Manual policy: duplicate manual confirms and subsequent abort only resolve once.
            int manualAdvances = 0;
            int manualAborts = 0;
            var manual = new CourseIntermissionController(CourseIntermissionPolicy.ManualContinue);
            manual.Advanced += () => manualAdvances++;
            manual.Aborted += () => manualAborts++;

            Assert.That(manual.Tick(10.0), Is.False);
            Assert.That(manual.TryAdvanceManually(), Is.True);
            Assert.That(manual.TryAdvanceManually(), Is.False);
            Assert.That(manual.TryAbort(), Is.False);
            Assert.That(manualAdvances, Is.EqualTo(1));
            Assert.That(manualAborts, Is.EqualTo(0));

            // Forced countdown policy: manual advance is ignored; countdown expiry advances exactly once.
            int autoAdvances = 0;
            int autoAborts = 0;
            var countdown = new CourseIntermissionController(CourseIntermissionPolicy.AutoContinueCountdown, countdownSeconds: 5);
            countdown.Advanced += () => autoAdvances++;
            countdown.Aborted += () => autoAborts++;

            Assert.That(countdown.TryAdvanceManually(), Is.False);
            Assert.That(countdown.Tick(2.5), Is.False);
            Assert.That(countdown.RemainingSeconds, Is.EqualTo(2.5).Within(1e-6));
            Assert.That(countdown.Tick(3.0), Is.True);
            Assert.That(countdown.Tick(1.0), Is.False);
            Assert.That(countdown.TryAbort(), Is.False);
            Assert.That(autoAdvances, Is.EqualTo(1));
            Assert.That(autoAborts, Is.EqualTo(0));

            // Abort before countdown expiry prevents later countdown advance.
            int abortCaseAdvances = 0;
            int abortCaseAborts = 0;
            var abortFirst = new CourseIntermissionController(CourseIntermissionPolicy.AutoContinueCountdown, countdownSeconds: 3);
            abortFirst.Advanced += () => abortCaseAdvances++;
            abortFirst.Aborted += () => abortCaseAborts++;

            Assert.That(abortFirst.TryAbort(), Is.True);
            Assert.That(abortFirst.Tick(10.0), Is.False);
            Assert.That(abortCaseAdvances, Is.EqualTo(0));
            Assert.That(abortCaseAborts, Is.EqualTo(1));
        }

        [Test]
        public void TestModValidatorBlocksHealthAndAutomationModsAndRespectsAllowlist()
        {
            var env = new CourseEnvironmentSnapshot
            {
                Rate = 1.0,
                AllowedModAcronyms = Array.Empty<string>(),
            };

            Assert.That(CourseModValidator.ValidateAcronyms(new[] { "NF" }, env).IsValid, Is.False);
            Assert.That(CourseModValidator.ValidateAcronyms(new[] { "AT" }, env).IsValid, Is.False);
            Assert.That(CourseModValidator.ValidateAcronyms(new[] { "RX" }, env).IsValid, Is.False);
            Assert.That(CourseModValidator.ValidateAcronyms(new[] { "DT" }, env).IsValid, Is.False);
            Assert.That(CourseModValidator.ValidateAcronyms(new[] { "DT" }, new CourseEnvironmentSnapshot { Rate = 1.2 }).IsValid, Is.False);
            Assert.That(CourseModValidator.ValidateAcronyms(new[] { "MR" }, env).IsValid, Is.True);

            var restricted = CourseModValidator.ValidateAcronyms(
                new[] { "MR", "HD" },
                env,
                explicitAllowedAcronyms: new[] { "MR" },
                restrictToAllowedList: true);
            Assert.That(restricted.IsValid, Is.False);
            Assert.That(restricted.RejectedModAcronyms, Is.EqualTo(new[] { "HD" }));

            var allowed = CourseModValidator.ValidateAcronyms(
                new[] { "MR" },
                env,
                explicitAllowedAcronyms: new[] { "MR" },
                restrictToAllowedList: true);
            Assert.That(allowed.IsValid, Is.True);
        }

        [Test]
        public void TestHealthProcessorAppliesInitialHealthAndNormalProcessorResetsToFull()
        {
            var beatmap = new TestBeatmap(new OsuRuleset().RulesetInfo);

            var carryoverHp = new TestHealthProcessor();
            carryoverHp.ApplyInitialHealth(0.57);
            carryoverHp.ApplyBeatmap(beatmap);
            Assert.That(carryoverHp.Health.Value, Is.EqualTo(0.57).Within(1e-6));

            // A fresh normal gameplay processor must always start at 1.0 (no residual Course carryover).
            var normalHp = new TestHealthProcessor();
            normalHp.ApplyBeatmap(beatmap);
            Assert.That(normalHp.Health.Value, Is.EqualTo(1.0).Within(1e-6));
        }

        [Test]
        public void TestPersistenceFailureOnCourseClearDoesNotCrashStage()
        {
            using var storage = new TemporaryNativeStorage(nameof(TestPersistenceFailureOnCourseClearDoesNotCrashStage));
            using var database = new EzLocalProfileDatabase(storage);
            var store = new EzCourseDanStore(database);
            using var coordinator = new CourseCoordinator(store);

            var def = store.SaveDefinition(createCourseDefinition(1, initialHealth: 1.0));
            coordinator.StartRun(def, Array.Empty<string>(), nowMs: 1000);
            coordinator.BeginCurrentTrack();

            // Force SQLite write failure by dropping the dan_runs table underneath before completion.
            database.Write((conn, tx) =>
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "DROP TABLE dan_run_tracks; DROP TABLE dan_runs;";
                cmd.ExecuteNonQuery();
            });

            Exception? capturedError = null;
            coordinator.PersistenceFailed += ex => capturedError = ex;

            // Must NOT throw on course clear.
            try
            {
                coordinator.RecordTrackCompleted(new CourseTrackCompletionInput
                {
                    ScoreId = Guid.NewGuid(),
                    ScoreHash = "final-hash",
                    EndHealth = 0.80,
                    Accuracy = 0.98,
                }, nowMs: 2000);
            }
            catch (Exception ex)
            {
                Assert.Fail($"Completing the course should not throw: {ex}");
            }

            Assert.That(coordinator.ActiveSession!.Status, Is.EqualTo(CourseRunStatus.Cleared));
            Assert.That(coordinator.ActiveCarryoverHealth, Is.Null);
            Assert.That(capturedError, Is.Not.Null);
            Assert.That(coordinator.LastPersistenceException, Is.Not.Null);
        }

        private sealed partial class TestHealthProcessor : HealthProcessor
        {
            protected override double GetHealthIncreaseFor(JudgementResult result) => 0;
        }
    }
}
