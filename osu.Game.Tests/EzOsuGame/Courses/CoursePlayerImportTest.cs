// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Extensions;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    public partial class CoursePlayerImportTest : PlayerTestScene
    {
        private BeatmapManager beatmaps = null!;
        private RulesetStore rulesets = null!;
        private BeatmapSetInfo? importedSet;
        private CourseStore? courseStore;
        private CourseDatabase? courseDatabase;
        private DanCourseRelationStore? relationStore;
        private CourseCoordinator? coordinator;
        private TestCoursePlayer? coursePlayer;
        private TestCoursePlayer? secondCoursePlayer;
        private CourseDefinition? definition;
        private Task? forcedImport;
        private readonly List<CourseRunResult> persistedSnapshots = new List<CourseRunResult>();

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load(GameHost host, AudioManager audio)
        {
            Dependencies.Cache(rulesets = new RealmRulesetStore(realm));
            Dependencies.Cache(beatmaps = new BeatmapManager(LocalStorage, realm, null, audio, Resources, host, Beatmap.Default));
            Dependencies.Cache(new ScoreManager(rulesets, () => beatmaps, LocalStorage, realm, API));
            Dependencies.Cache(realm);
        }

        protected override bool HasCustomSteps => true;

        public override void SetUpSteps()
        {
            base.SetUpSteps();

            AddStep("import test beatmap", () =>
            {
                beatmaps.Import(TestResources.GetQuickTestBeatmapForImport()).WaitSafely();
                importedSet = beatmaps.GetAllUsableBeatmapSets().First();
            });
        }

        [Test]
        public void PassedCourseTrackImportsDanScoreAndRelationship()
        {
            AddStep("load CoursePlayer", () => createCoursePlayer());
            AddUntilStep("player loaded", () => coursePlayer!.IsLoaded && coursePlayer.Alpha == 1);
            AddUntilStep("track running", () => Beatmap.Value.Track.IsRunning);
            AddStep("simulate passed import", () =>
            {
                coursePlayer!.MarkPassedForTest();
                Assert.That(coursePlayer.GameplayState.HasPassed, Is.True);
                Assert.That(coordinator!.Session!.State, Is.EqualTo(CourseSessionState.PlayingTrack));
                forcedImport = Task.Run(async () => await coursePlayer.InvokeImportScoreForTest(coursePlayer.Score));
            });
            AddUntilStep("Course score import finished", () => forcedImport!.IsCompleted);
            AddStep("surface Course import failure", () => forcedImport!.GetAwaiter().GetResult());
            AddUntilStep("score imported", () => realm.Run(r => r.Find<ScoreInfo>(coursePlayer!.Score.ScoreInfo.ID) != null));

            AddAssert("Realm score is DanMode and retains replay", () => realm.Run(r =>
            {
                ScoreInfo? score = r.Find<ScoreInfo>(coursePlayer!.Score.ScoreInfo.ID);
                return score?.DanMode == true
                       && score.Files.Count > 0
                       && score.JudgeMode == (int)coordinator!.Session!.FrozenEnvironment.JudgeMode
                       && score.HealthMode == (int)coordinator.Session.FrozenEnvironment.HealthMode;
            }));

            AddAssert("transient environment snapshot remains attached to the imported ScoreInfo", () =>
                ReferenceEquals(coursePlayer!.Score.ScoreInfo.GameplayEnvironmentSnapshot, coordinator!.Session!.FrozenEnvironment));

            AddAssert("in-progress Course relation points to imported score", () =>
            {
                var run = relationStore!.LoadRuns(definition!.CourseId).Single();
                var track = relationStore.LoadTracks(run.RunId).Single();
                var scoreInfo = realm.Run(r => r.Find<ScoreInfo>(coursePlayer!.Score.ScoreInfo.ID));

                Assert.That(run.Status, Is.EqualTo(DanCourseRunStatus.InProgress));
                Assert.That(track.Status, Is.EqualTo(DanCourseTrackStatus.Passed));
                Assert.That(track.ScoreId, Is.EqualTo(scoreInfo!.ID));
                Assert.That(track.ScoreHash, Is.EqualTo(scoreInfo.Hash));
                Assert.That(track.DanMode, Is.True);
                Assert.That(track.BeatmapMd5, Is.EqualTo(scoreInfo.BeatmapInfo!.MD5Hash));

                using var evidence = JsonDocument.Parse(track.EvidenceJson);
                string? environmentJson = evidence.RootElement.GetProperty("EnvironmentSnapshotJson").GetString();
                Assert.That(environmentJson, Is.Not.Null.And.Not.Empty);
                Assert.That(JsonConvert.DeserializeObject<GameplayEnvironment>(environmentJson!), Is.EqualTo(coordinator!.Session!.FrozenEnvironment));
                return true;
            });
        }

        [Test]
        public void UnpassedOrAbortedTrackDoesNotImportScore()
        {
            AddStep("load CoursePlayer", () => createCoursePlayer());
            AddUntilStep("player loaded", () => coursePlayer!.IsLoaded && coursePlayer.Alpha == 1);
            AddUntilStep("track running", () => Beatmap.Value.Track.IsRunning);
            AddStep("attempt import before passing", () =>
                forcedImport = Task.Run(async () => await coursePlayer!.InvokeImportScoreForTest(coursePlayer.Score)));
            AddUntilStep("unpassed import finished", () => forcedImport!.IsCompleted);
            AddStep("surface unpassed import failure", () => forcedImport!.GetAwaiter().GetResult());
            AddStep("abort Course session", () => coordinator!.NotifyAborted());
            AddStep("attempt score import after abort", () =>
                forcedImport = Task.Run(async () => await coursePlayer!.InvokeImportScoreForTest(coursePlayer.Score)));
            AddUntilStep("aborted import finished", () => forcedImport!.IsCompleted);
            AddStep("surface aborted import failure", () => forcedImport!.GetAwaiter().GetResult());

            AddAssert("no Realm score or relation was saved", () =>
            {
                Assert.That(realm.Run(r => r.Find<ScoreInfo>(coursePlayer!.Score.ScoreInfo.ID)), Is.Null);
                Assert.That(relationStore!.LoadRuns(definition!.CourseId), Is.Empty);
                return true;
            });
        }

        [Test]
        public void FailedCourseTrackDoesNotImportScore()
        {
            AddStep("load CoursePlayer", () => createCoursePlayer());
            AddUntilStep("player loaded", () => coursePlayer!.IsLoaded && coursePlayer.Alpha == 1);
            AddUntilStep("track running", () => Beatmap.Value.Track.IsRunning);
            AddStep("attempt score import after failure", () =>
            {
                coursePlayer!.MarkFailedForTest();
                coordinator!.NotifyTrackFailed();
                forcedImport = Task.Run(async () => await coursePlayer.InvokeImportScoreForTest(coursePlayer.Score));
            });
            AddUntilStep("failed import finished", () => forcedImport!.IsCompleted);
            AddStep("surface failed import failure", () => forcedImport!.GetAwaiter().GetResult());

            AddAssert("failed score and Course relation were not saved", () =>
            {
                Assert.That(realm.Run(r => r.Find<ScoreInfo>(coursePlayer!.Score.ScoreInfo.ID)), Is.Null);
                Assert.That(relationStore!.LoadRuns(definition!.CourseId), Is.Empty);
                return true;
            });
        }

        [Test]
        public void TwoPassedTracksImportDistinctRealmScoresAndCompleteOneRun()
        {
            AddStep("load two-track CoursePlayer", () => createCoursePlayer(trackCount: 2));
            AddUntilStep("first player loaded", () => coursePlayer!.IsLoaded && coursePlayer.Alpha == 1);
            AddUntilStep("first track running", () => Beatmap.Value.Track.IsRunning);
            AddStep("import first passed track", () =>
            {
                coursePlayer!.MarkPassedForTest();
                forcedImport = Task.Run(async () => await coursePlayer.InvokeImportScoreForTest(coursePlayer.Score));
            });
            AddUntilStep("first score import finished", () => forcedImport!.IsCompleted);
            AddStep("surface first import result", () => forcedImport!.GetAwaiter().GetResult());
            AddAssert("first track relation was saved", () =>
            {
                var savedTrack = relationStore!.LoadTracks(coordinator!.CurrentRunId).Single();
                var score = realm.Run(r => r.Find<ScoreInfo>(coursePlayer!.Score.ScoreInfo.ID));

                Assert.That(savedTrack.Order, Is.EqualTo(1));
                Assert.That(savedTrack.Status, Is.EqualTo(DanCourseTrackStatus.Passed));
                Assert.That(savedTrack.ScoreId, Is.EqualTo(score!.ID));
                Assert.That(savedTrack.ScoreHash, Is.EqualTo(score.Hash));
                Assert.That(savedTrack.DanMode, Is.True);
                return true;
            });
            AddStep("start second track in same run", () =>
            {
                coordinator!.NotifyTrackResultsReturned();
                coordinator.RequestStartTrack(1);
                secondCoursePlayer = new TestCoursePlayer(coordinator.Session!, coordinator);
                LoadScreen(secondCoursePlayer);
            });
            AddUntilStep("second player loaded", () => secondCoursePlayer!.IsLoaded && secondCoursePlayer.Alpha == 1);
            AddUntilStep("second track running", () => Beatmap.Value.Track.IsRunning);
            AddStep("import second passed track with a distinct replay frame", () =>
            {
                secondCoursePlayer!.MarkPassedForTest();
                secondCoursePlayer.AddUniqueReplayFrameForTest();
                forcedImport = Task.Run(async () => await secondCoursePlayer.InvokeImportScoreForTest(secondCoursePlayer.Score));
            });
            AddUntilStep("second score import finished", () => forcedImport!.IsCompleted);
            AddStep("surface second import result", () => forcedImport!.GetAwaiter().GetResult());
            AddStep("complete the same Course run", () => coordinator!.NotifyTrackResultsReturned());
            AddAssert("both real scores and ordered relationships remain in one cleared run", () =>
            {
                ScoreInfo firstDetached = coursePlayer!.Score.ScoreInfo;
                ScoreInfo secondDetached = secondCoursePlayer!.Score.ScoreInfo;
                Assert.That(firstDetached.ID, Is.Not.EqualTo(secondDetached.ID));
                Assert.That(firstDetached.Hash, Is.Not.Empty);
                Assert.That(secondDetached.Hash, Is.Not.Empty);
                Assert.That(firstDetached.Hash, Is.Not.EqualTo(secondDetached.Hash));

                var persistedRun = relationStore!.LoadRuns(definition!.CourseId).Single();
                Assert.That(persistedRun.RunId, Is.EqualTo(coordinator!.CurrentRunId));
                Assert.That(persistedRun.Status, Is.EqualTo(DanCourseRunStatus.Cleared));
                Assert.That(persistedRun.Tracks.Select(track => track.Order), Is.EqualTo(new[] { 1, 2 }));
                Assert.That(persistedRun.Tracks.Select(track => track.Status), Is.All.EqualTo(DanCourseTrackStatus.Passed));
                Assert.That(persistedRun.Tracks.Select(track => track.ScoreId), Is.EqualTo(new[] { firstDetached.ID, secondDetached.ID }));
                Assert.That(persistedRun.Tracks.Select(track => track.ScoreHash), Is.EqualTo(new[] { firstDetached.Hash, secondDetached.Hash }));
                Assert.That(persistedRun.Tracks.Select(track => track.DanMode), Is.All.EqualTo(true));
                Assert.That(persistedSnapshots.Select(snapshot => snapshot.Status), Is.EqualTo(new[]
                {
                    CourseRunStatus.InProgress,
                    CourseRunStatus.InProgress,
                    CourseRunStatus.Cleared,
                }));
                Assert.That(persistedSnapshots.Select(snapshot => snapshot.RunId), Is.All.EqualTo(coordinator.CurrentRunId));
                Assert.That(persistedSnapshots.Count(snapshot => snapshot.Status == CourseRunStatus.Cleared), Is.EqualTo(1));
                Assert.Throws<InvalidOperationException>(() => coordinator.NotifyTrackResultsReturned());

                var realmScores = realm.Run(r => new[]
                {
                    r.Find<ScoreInfo>(firstDetached.ID),
                    r.Find<ScoreInfo>(secondDetached.ID),
                });
                Assert.That(realmScores, Has.All.Not.Null);
                Assert.That(realmScores.Select(score => score!.ID), Is.EqualTo(new[] { firstDetached.ID, secondDetached.ID }));
                Assert.That(realmScores.Select(score => score!.Hash), Is.EqualTo(new[] { firstDetached.Hash, secondDetached.Hash }));
                Assert.That(realmScores.Select(score => score!.DanMode), Is.All.EqualTo(true));
                return true;
            });
        }

        protected override IBeatmap CreateBeatmap(RulesetInfo ruleset) =>
            beatmaps.GetWorkingBeatmap(importedSet?.Beatmaps.First()).Beatmap;

        private void createCoursePlayer(int trackCount = 1)
        {
            var ruleset = new OsuRuleset();
            Ruleset.Value = ruleset.RulesetInfo;
            Beatmap.Value = CreateWorkingBeatmap(CreateBeatmap(ruleset.RulesetInfo));
            SelectedMods.Value = Array.Empty<Mod>();

            string beatmapMd5 = Beatmap.Value.BeatmapInfo.MD5Hash;
            definition = new CourseDefinition
            {
                CourseId = Guid.NewGuid(),
                Name = "CoursePlayer import test",
                ContentHash = "course-player-import-test",
                Tracks = Enumerable.Range(0, trackCount)
                                   .Select(_ => new CourseTrackEntry { BeatmapMd5 = beatmapMd5 })
                                   .ToList(),
            };

            courseDatabase = new CourseDatabase(LocalStorage);
            relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(LocalStorage));
            courseStore = new CourseStore(LocalStorage, courseDatabase, null, relationStore, realm);
            persistedSnapshots.Clear();
            coordinator = new CourseCoordinator(runPersister: run =>
            {
                persistedSnapshots.Add(run);
                courseStore.SaveRunResult(run);
            });
            CourseSession session = coordinator.BeginSession(definition, SelectedMods.Value, ruleset.RulesetInfo);
            coordinator.RequestStartTrack(0);

            coursePlayer = new TestCoursePlayer(session, coordinator);
            LoadScreen(coursePlayer);
        }

        protected override Ruleset CreatePlayerRuleset() => new OsuRuleset();

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (!isDisposing)
                return;

            courseStore?.Dispose();
            courseDatabase?.Dispose();

            if (rulesets != null)
                rulesets.Dispose();
        }

        private sealed partial class TestCoursePlayer : CoursePlayer
        {
            public new DrawableRuleset DrawableRuleset => base.DrawableRuleset;

            public new GameplayClockContainer GameplayClockContainer => base.GameplayClockContainer;

            public TestCoursePlayer(CourseSession session, CourseCoordinator coordinator)
                : base(session, coordinator, new PlayerConfiguration { AllowPause = false, ShowResults = true })
            {
            }

            public Task InvokeImportScoreForTest(Score score) => base.ImportScore(score);

            public void MarkPassedForTest()
            {
                base.GameplayClockContainer.Stop();
                base.GameplayState.HasPassed = true;
            }

            public void MarkFailedForTest()
            {
                base.GameplayClockContainer.Stop();
                base.GameplayState.HasFailed = true;
            }

            public void AddUniqueReplayFrameForTest()
                => Score.Replay.Frames.Add(new OsuReplayFrame(123456, Vector2.Zero));
        }
    }
}
