// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Platform;
using osu.Game.Database;
using osu.Game.EzOsuGame.Courses.Evaluation;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.Scoring;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseEndToEndQaRegressionTest
    {
        private string tempDir = null!;
        private EzLocalProfileDatabase database = null!;
        private EzCourseDanStore store = null!;

        [SetUp]
        public void SetUp()
        {
            tempDir = Path.Combine(Path.GetTempPath(), $"ez-course-qa-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            database = new EzLocalProfileDatabase(new NativeStorage(tempDir));
            store = new EzCourseDanStore(database);
        }

        [TearDown]
        public void TearDown()
        {
            database.Dispose();

            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
            catch
            {
                // Best-effort cleanup.
            }
        }

        [Test]
        public void TestRealmSchemaUnchangedAndScoreInfoUntouched()
        {
            Assert.That(RealmAccess.EZ_REALM_SCHEMA_VERSION, Is.EqualTo(12));
            Assert.That(typeof(ScoreInfo).GetProperty("DanMode"), Is.Null);
        }

        [Test]
        public void TestDebugEntryGatingMatchesBuildConfiguration()
        {
            FieldInfo? onCourseField = typeof(ButtonSystem).GetField("OnCourse", BindingFlags.Instance | BindingFlags.Public);
#if DEBUG
            Assert.That(onCourseField, Is.Not.Null, "DEBUG build should expose temporary ButtonSystem.OnCourse entry.");
#else
            Assert.That(onCourseField, Is.Null, "Release build MUST NOT expose any Course entry point in ButtonSystem.");
#endif
        }

        [Test]
        public void TestNormalGameplayConfigurationUnaffectedAndReplayClampsStartHealth()
        {
            var defaultConfig = new PlayerConfiguration();
            Assert.That(defaultConfig.AllowRestart, Is.True);

            var env = new CourseEnvironmentSnapshot
            {
                HitMode = "Lazer",
                HealthMode = "Lazer",
                InitialHealth = 1.0,
                Rate = 1.0,
            };

            var dummyScore = new Score { ScoreInfo = new ScoreInfo { ID = Guid.NewGuid() } };
            var replayPlayer = new CourseReplayPlayer(dummyScore, env, startHealth: 1.5);
            Assert.That(replayPlayer.StartHealth, Is.EqualTo(1.0));
            Assert.That(replayPlayer.FrozenEnvironment, Is.SameAs(env));

            var lowHealthReplay = new CourseReplayPlayer(dummyScore, env, startHealth: -0.2);
            Assert.That(lowHealthReplay.StartHealth, Is.EqualTo(0.0));
        }

        [Test]
        public void TestDeletedScoreDeletedBeatmapAndDeletedDefinitionFallbacks()
        {
            var tracks = new[]
            {
                new CourseTrackEntry { Order = 0, BeatmapMd5 = "qa-md5-0", RulesetShortName = "mania", TitleSnapshot = "Song A" },
                new CourseTrackEntry { Order = 1, BeatmapMd5 = "qa-md5-1", RulesetShortName = "mania", TitleSnapshot = "Song B" },
            };

            var def = store.SaveDefinition(new CourseDefinition
            {
                Id = Guid.NewGuid(),
                Kind = CourseDefinitionKind.Course,
                Name = "QA Fallback Course",
                Tracks = tracks,
                Environment = new CourseEnvironmentSnapshot { HitMode = "Lazer", HealthMode = "Lazer", InitialHealth = 1.0, Rate = 1.0 },
                IntermissionPolicy = CourseIntermissionPolicy.AutoContinueCountdown,
                IntermissionCountdownSeconds = 3,
            });

            Guid score0 = Guid.NewGuid();
            Guid score1 = Guid.NewGuid();

            using var coordinator = new CourseCoordinator(store, new DanEvaluationService());
            var start = coordinator.StartRun(def, Array.Empty<string>());
            Assert.That(start.Started, Is.True);

            coordinator.BeginCurrentTrack();
            coordinator.RecordTrackCompleted(new CourseTrackCompletionInput
            {
                ScoreId = score0,
                ScoreHash = "hash-0",
                EndHealth = 0.72,
                Failed = false,
                Accuracy = 0.95,
                MaxCombo = 300,
            });

            // Auto-continue countdown ticks down and fires exactly once.
            var intermission = coordinator.ActiveSession!.ActiveIntermission!;
            Assert.That(intermission.Tick(1.5), Is.False);
            Assert.That(intermission.Tick(1.5), Is.True);
            Assert.That(intermission.Tick(1.0), Is.False);

            coordinator.BeginCurrentTrack();
            coordinator.RecordTrackCompleted(new CourseTrackCompletionInput
            {
                ScoreId = score1,
                ScoreHash = "hash-1",
                EndHealth = 0.58,
                Failed = false,
                Accuracy = 0.93,
                MaxCombo = 280,
            });

            Guid runId = coordinator.ActiveSession.RunId;
            Assert.That(coordinator.ActiveSession.Status, Is.EqualTo(CourseRunStatus.Cleared));
            Assert.That(coordinator.ActiveCarryoverHealth, Is.Null);

            // 1. All live scores & beatmaps exist
            var allLive = new Dictionary<Guid, CourseScoreLookupResult>
            {
                [score0] = new CourseScoreLookupResult { ScoreId = score0, ScoreHash = "hash-0", BeatmapMd5 = "qa-md5-0", BeatmapExists = true },
                [score1] = new CourseScoreLookupResult { ScoreId = score1, ScoreHash = "hash-1", BeatmapMd5 = "qa-md5-1", BeatmapExists = true },
            };

            var okVerify = store.ReconcileScoreAvailability(runId, allLive.GetValueOrDefault);
            Assert.That(okVerify.FingerprintValid, Is.True);
            Assert.That(okVerify.AllLinkedTracksVerified, Is.True);

            // 2. Score 0 deleted, Score 1 beatmap deleted -> run stays readable with explicit fallback flags
            var degraded = new Dictionary<Guid, CourseScoreLookupResult>
            {
                [score1] = new CourseScoreLookupResult { ScoreId = score1, ScoreHash = "hash-1", BeatmapMd5 = "qa-md5-1", BeatmapExists = false },
            };

            var degradedVerify = store.ReconcileScoreAvailability(runId, degraded.GetValueOrDefault);
            Assert.That(degradedVerify.RunExists, Is.True);
            Assert.That(degradedVerify.AllLinkedTracksVerified, Is.False);
            Assert.That(degradedVerify.Tracks[0].ScoreExists, Is.False);
            Assert.That(degradedVerify.Tracks[1].ScoreExists, Is.True);
            Assert.That(degradedVerify.Tracks[1].BeatmapExists, Is.False);

            // 3. Definition deleted -> score associations degrade gracefully without losing run history
            Assert.That(store.DeleteDefinition(def.Id), Is.True);
            var associations = store.GetScoreAssociations(score0);
            Assert.That(associations.Count, Is.EqualTo(1));
            Assert.That(associations[0].DefinitionDeleted, Is.True);
        }
    }
}
