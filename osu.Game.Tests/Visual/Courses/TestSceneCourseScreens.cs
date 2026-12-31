// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Platform;
using osu.Game.EzOsuGame.Courses.Evaluation;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.Courses.UI;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Tests.Visual;

namespace osu.Game.Tests.Visual.Courses
{
    public partial class TestSceneCourseScreens : ScreenTestScene
    {
        private string tempDir = null!;
        private EzLocalProfileDatabase database = null!;

        [Cached]
        private EzCourseDanStore courseStore = null!;

        [Cached]
        private DanEvaluationService evaluationService = new DanEvaluationService();

        public TestSceneCourseScreens()
        {
            tempDir = Path.Combine(Path.GetTempPath(), $"ez-course-ui-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            database = new EzLocalProfileDatabase(new NativeStorage(tempDir));
            courseStore = new EzCourseDanStore(database);
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
            catch
            {
                // Best-effort cleanup of temp sqlite folder.
            }
        }

        [Test]
        public void TestSelectBuilderAndStageFlow()
        {
            CourseSelectScreen selectScreen = null!;
            CourseBuilderScreen builderScreen = null!;
            CourseStageScreen stageScreen = null!;
            CourseDefinition savedDef = null!;

            AddStep("open course builder", () => LoadScreen(builderScreen = new CourseBuilderScreen()));
            AddUntilStep("builder loaded", () => builderScreen.IsLoaded);

            AddStep("validate empty builder fails", () =>
            {
                var failed = builderScreen.TrySave(exitOnSuccess: false);
                Assert.That(failed, Is.Null);
                Assert.That(builderScreen.LastValidationError, Is.EqualTo(EzCourseStrings.VALIDATION_NAME_REQUIRED));
            });

            AddStep("populate 5-track Dan definition and reorder", () =>
            {
                builderScreen.SetName("5-Track QA Dan");
                builderScreen.SetDescription("Arbitrary-length test course");
                builderScreen.SetKind(CourseDefinitionKind.Dan);
                builderScreen.SetIntermissionPolicy(CourseIntermissionPolicy.ManualContinue);

                for (int i = 0; i < 5; i++)
                {
                    builderScreen.AddTrack(new CourseTrackEntry
                    {
                        BeatmapMd5 = $"ui-track-md5-{i}",
                        RulesetShortName = "mania",
                        TitleSnapshot = $"Track {i + 1}",
                        ArtistSnapshot = "Artist",
                        DifficultyNameSnapshot = "4K",
                        KeyCount = 4,
                    });
                }

                Assert.That(builderScreen.MoveTrackUp(1), Is.True);
                Assert.That(builderScreen.MoveTrackDown(0), Is.True);
                Assert.That(builderScreen.Tracks.Count, Is.EqualTo(5));

                savedDef = builderScreen.TrySave(exitOnSuccess: false)!;
                Assert.That(savedDef, Is.Not.Null);
                Assert.That(savedDef.Tracks.Count, Is.EqualTo(5));
            });

            AddStep("open course select lobby", () => LoadScreen(selectScreen = new CourseSelectScreen()));
            AddUntilStep("lobby loaded with definition", () => selectScreen.IsLoaded && selectScreen.CourseDefinitions.Count >= 1);
            AddAssert("selected definition matches saved", () => selectScreen.SelectedDefinition?.Id == savedDef.Id);

            AddStep("open course stage and run sequential tracks", () => LoadScreen(stageScreen = new CourseStageScreen(savedDef)));
            AddUntilStep("stage loaded", () => stageScreen.IsLoaded);

            AddStep("start run and complete all 5 tracks with health carryover", () =>
            {
                var syntheticScores = new System.Collections.Generic.Dictionary<Guid, CourseScoreLookupResult>();
                stageScreen.ScoreLookupOverride = id => syntheticScores.TryGetValue(id, out var hit) ? hit : null;
                var start = stageScreen.StartNewRun();
                Assert.That(start.Started, Is.True);
                Assert.That(stageScreen.Coordinator.ActiveCarryoverHealth, Is.EqualTo(1.0).Within(1e-6));

                double health = 1.0;

                for (int i = 0; i < 5; i++)
                {
                    var ctx = stageScreen.Coordinator.BeginCurrentTrack();
                    Assert.That(ctx.TrackOrder, Is.EqualTo(i));
                    Assert.That(ctx.StartHealth, Is.EqualTo(health).Within(1e-6));

                    double nextHealth = Math.Max(0.25, health - 0.12);
                    var scoreInfo = new ScoreInfo
                    {
                        ID = Guid.NewGuid(),
                        Hash = $"ui-score-hash-{i}",
                        Accuracy = 0.96,
                        MaxCombo = 500,
                    };

                    syntheticScores[scoreInfo.ID] = new CourseScoreLookupResult
                    {
                        ScoreId = scoreInfo.ID,
                        ScoreHash = scoreInfo.Hash,
                        BeatmapMd5 = ctx.Track.BeatmapMd5,
                        BeatmapExists = true,
                    };

                    var evidence = new DanScoreEvidence
                    {
                        ScoreId = scoreInfo.ID,
                        ScoreHash = scoreInfo.Hash,
                        IsDanMode = true,
                        TrackOrder = i,
                        BeatmapMd5 = ctx.Track.BeatmapMd5,
                        RulesetShortName = "mania",
                        Accuracy = 0.96,
                        MaxCombo = 500,
                        MissCount = 1,
                        FrozenEnvironment = ctx.FrozenEnvironment,
                        StartHealth = ctx.StartHealth,
                        EndHealth = nextHealth,
                        Failed = false,
                    };

                    stageScreen.ApplyTrackOutcome(new CourseTrackPlayOutcome
                    {
                        LaunchContext = ctx,
                        ScoreInfo = scoreInfo,
                        EndHealth = nextHealth,
                        Failed = false,
                        Aborted = false,
                        DanEvidence = evidence,
                    });

                    health = nextHealth;

                    if (i < 4)
                    {
                        Assert.That(stageScreen.Coordinator.ActiveSession?.IsWaitingForIntermission, Is.True);
                        // Single-advance lock: first succeeds, second returns false.
                        Assert.That(stageScreen.Coordinator.ActiveSession!.ActiveIntermission!.TryAdvanceManually(), Is.True);
                        Assert.That(stageScreen.Coordinator.ActiveSession!.ActiveIntermission!.TryAdvanceManually(), Is.False);
                    }
                }
            });

            AddAssert("dan run cleared and carryover health reset", () =>
                stageScreen.Coordinator.ActiveSession?.Status == CourseRunStatus.Cleared
                && stageScreen.Coordinator.ActiveCarryoverHealth == null
                && !string.IsNullOrWhiteSpace(stageScreen.Coordinator.ActiveSession.AchievedGrade));

            AddAssert("player dan progress and badge persisted", () =>
            {
                var progress = courseStore.GetPlayerProgress("local", savedDef.Id);
                var badges = courseStore.ListBadges("local", definitionId: savedDef.Id);
                return progress != null && progress.Unlocked && badges.Count > 0;
            });
        }
    }
}
