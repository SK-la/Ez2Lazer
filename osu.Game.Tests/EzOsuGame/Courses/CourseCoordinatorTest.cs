// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Mania.Mods;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseCoordinatorTest
    {
        private static readonly DateTimeOffset date = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.FromHours(8));

        private static CourseDefinition createDefinition(int trackCount = 2, string contentHash = "hash") => new CourseDefinition
        {
            CourseId = Guid.Parse("44444444-4444-4444-4444-444444444444"),
            Name = "状态机卡组",
            ContentHash = contentHash,
            Tracks = Enumerable.Range(0, trackCount)
                               .Select(i => new CourseTrackEntry { BeatmapMd5 = $"md5-{i}" })
                               .ToList(),
        };

        private static GameplayEnvironment createEnvironment() => new GameplayEnvironment
        {
            JudgeMode = EzEnumJudgeMode.Lazer,
            HealthMode = EzEnumHealthMode.Lazer,
            JudgePrecedence = EzEnumJudgePrecedence.Combo,
            OffsetPlusMania = 0.25,
        };

        private static CourseTrackResult createTrackResult(int order, long totalScore, double endHealth) => new CourseTrackResult
        {
            Order = order,
            BeatmapMd5 = $"md5-{order - 1}",
            ScoreId = Guid.NewGuid(),
            ScoreHash = $"score-hash-{order}",
            State = CourseTrackState.Passed,
            TotalScore = totalScore,
            EndHealth = endHealth,
            Date = date,
            Statistics = new Dictionary<HitResult, int> { { HitResult.Perfect, 10 } },
            MaximumStatistics = new Dictionary<HitResult, int> { { HitResult.Perfect, 10 } },
        };

        private static (CourseCoordinator Coordinator, TestNavigation Navigation, List<CourseRunResult> Persisted) createCoordinator(GameplayEnvironment? environment = null)
        {
            var persisted = new List<CourseRunResult>();
            var navigation = new TestNavigation();

            var coordinator = new CourseCoordinator(
                environmentProvider: () => environment ?? createEnvironment(),
                runPersister: persisted.Add);
            coordinator.Navigation = navigation;

            return (coordinator, navigation, persisted);
        }

        private static void playTrack(CourseCoordinator coordinator, int trackIndex, double endHealth)
        {
            coordinator.RequestStartTrack(trackIndex);
            coordinator.NotifyTrackPlaying();
            coordinator.NotifyTrackCompleted(createTrackResult(trackIndex + 1, 100 * (trackIndex + 1), endHealth));
        }

        private static void assertEnvironmentSnapshot(CourseRunResult run, GameplayEnvironment expectedEnvironment)
        {
            Assert.That(run.EnvironmentSnapshotJson, Is.Not.Empty);
            Assert.That(JsonConvert.DeserializeObject<GameplayEnvironment>(run.EnvironmentSnapshotJson), Is.EqualTo(expectedEnvironment));
        }

        [Test]
        public void BeginSessionFreezesEnvironmentModsAndResetsHealth()
        {
            var environment = createEnvironment();
            var (coordinator, _, _) = createCoordinator(environment);

            var requested = new Mod[] { new ManiaModDoubleTime() };
            var session = coordinator.BeginSession(createDefinition(contentHash: "abc"), requested);

            Assert.That(coordinator.Session, Is.EqualTo(session));
            Assert.That(session.State, Is.EqualTo(CourseSessionState.StageReady));
            Assert.That(session.CarriedHealth, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(session.ContentHash, Is.EqualTo("abc"));
            Assert.That(session.FrozenEnvironment, Is.EqualTo(environment));
            // 冻结 Mod 与外部请求隔离：不同实例（Mod.Equals 为值语义，须用引用比对）、同 acronym。
            Assert.That(session.FrozenMods.Single(), Is.Not.SameAs(requested.Single()));
            Assert.That(session.FrozenMods.Single().Acronym, Is.EqualTo(requested.Single().Acronym));
        }

        [Test]
        public void BeginSessionAppliesIIDXPresetToFrozenEnvironment()
        {
            var definition = createDefinition();
            definition.DanPreset = CourseDanPreset.IIDX;
            var (coordinator, _, persisted) = createCoordinator();

            var session = coordinator.BeginSession(definition, Array.Empty<Mod>());

            Assert.That(session.FrozenEnvironment.JudgeMode, Is.EqualTo(EzEnumJudgeMode.IIDX_HD));
            Assert.That(session.FrozenEnvironment.HealthMode, Is.EqualTo(EzEnumHealthMode.IIDX_HD));
            Assert.That(session.FrozenEnvironment.DanHealthMode, Is.True);
            // 预设只覆盖判定档 / 血量档 / Dan 扣血三件套，玩家其余环境字段保持基线全局值。
            Assert.That(session.FrozenEnvironment.OffsetPlusMania, Is.EqualTo(0.25).Within(1e-9));
            Assert.That(session.FrozenEnvironment.JudgePrecedence, Is.EqualTo(EzEnumJudgePrecedence.Combo));

            playTrack(coordinator, 0, 0.6);
            assertEnvironmentSnapshot(persisted.Single(), session.FrozenEnvironment);
        }

        [Test]
        public void BeginSessionKeepsBaselineWithoutDanPreset()
        {
            // null 与 FollowGlobal：保持基线全局设置，且钉死 Dan 扣血关闭。
            foreach (var preset in new CourseDanPreset?[] { null, CourseDanPreset.FollowGlobal })
            {
                var baseline = createEnvironment() with { DanHealthMode = true };
                var definition = createDefinition();
                definition.DanPreset = preset;
                var (coordinator, _, _) = createCoordinator(baseline);

                var session = coordinator.BeginSession(definition, Array.Empty<Mod>());

                Assert.That(session.FrozenEnvironment, Is.EqualTo(createEnvironment()));
                Assert.That(session.FrozenEnvironment.DanHealthMode, Is.False);
            }
        }

        [Test]
        public void BeginSessionThrowsOnDisabledMod()
        {
            var (coordinator, _, _) = createCoordinator();

            Assert.Throws<InvalidOperationException>(() =>
                coordinator.BeginSession(createDefinition(), new Mod[] { new ManiaModNoFail() }));
        }

        [Test]
        public void BeginSessionThrowsWhileActiveAndRecoversAfterAbort()
        {
            var (coordinator, _, _) = createCoordinator();
            coordinator.BeginSession(createDefinition(), Array.Empty<Mod>());
            coordinator.RequestStartTrack(0);
            coordinator.NotifyTrackPlaying();

            Assert.Throws<InvalidOperationException>(() => coordinator.BeginSession(createDefinition(), Array.Empty<Mod>()));

            coordinator.NotifyAborted();

            var session = coordinator.BeginSession(createDefinition(), Array.Empty<Mod>());

            Assert.That(session.State, Is.EqualTo(CourseSessionState.StageReady));
        }

        [Test]
        public void RequestStartTrackAdvancesToLoadingTrackAndCallsNavigation()
        {
            var (coordinator, navigation, _) = createCoordinator();
            var session = coordinator.BeginSession(createDefinition(), Array.Empty<Mod>());

            coordinator.RequestStartTrack(0);

            Assert.That(session.State, Is.EqualTo(CourseSessionState.LoadingTrack));
            Assert.That(session.CurrentTrackIndex, Is.EqualTo(0));
            Assert.That(navigation.LoadTrackCalls, Has.Count.EqualTo(1));
            Assert.That(navigation.LoadTrackCalls[0].TrackIndex, Is.EqualTo(0));
            Assert.That(navigation.LoadTrackCalls[0].Session, Is.EqualTo(session));
        }

        [Test]
        public void RequestStartTrackThrowsOnCompletedOrInvalidTrack()
        {
            var (coordinator, _, _) = createCoordinator();
            coordinator.BeginSession(createDefinition(trackCount: 2), Array.Empty<Mod>());

            Assert.Throws<ArgumentOutOfRangeException>(() => coordinator.RequestStartTrack(5));

            playTrack(coordinator, 0, 0.6);
            coordinator.NotifyTrackResultsReturned();

            Assert.Throws<InvalidOperationException>(() => coordinator.RequestStartTrack(0));
        }

        [Test]
        public void NotifyTrackPlayingAdvancesAndThrowsWhenIllegal()
        {
            var (coordinator, _, _) = createCoordinator();
            coordinator.BeginSession(createDefinition(), Array.Empty<Mod>());

            // StageReady 直接回报游玩属于非法时序。
            Assert.Throws<InvalidOperationException>(coordinator.NotifyTrackPlaying);

            coordinator.RequestStartTrack(0);
            coordinator.NotifyTrackPlaying();

            Assert.That(coordinator.Session!.State, Is.EqualTo(CourseSessionState.PlayingTrack));
        }

        [Test]
        public void AbortedSessionDuringLoadingTrackCanRestart()
        {
            // 回归：加载失败离场（未进入游玩即退出）时，会话必须能中止后重开，
            // 否则卡死在 LoadingTrack，后续所有 BeginSession 报"已有进行中的会话"。
            var (coordinator, _, _) = createCoordinator();
            coordinator.BeginSession(createDefinition(), Array.Empty<Mod>());
            coordinator.RequestStartTrack(0);

            coordinator.NotifyAborted();

            Assert.That(coordinator.Session!.State, Is.EqualTo(CourseSessionState.Aborted));
            Assert.That(coordinator.Session!.CarriedHealth, Is.EqualTo(1.0).Within(1e-9));

            var reopened = coordinator.BeginSession(createDefinition(), Array.Empty<Mod>());

            Assert.That(reopened.State, Is.EqualTo(CourseSessionState.StageReady));
        }

        [Test]
        public void NotifyTrackCompletedCollectsResultAndCarriesHealth()
        {
            var (coordinator, _, _) = createCoordinator();
            coordinator.BeginSession(createDefinition(), Array.Empty<Mod>());

            playTrack(coordinator, 0, 0.6);

            var session = coordinator.Session!;

            Assert.That(session.State, Is.EqualTo(CourseSessionState.TrackResults));
            Assert.That(session.TrackResults, Has.Count.EqualTo(1));
            Assert.That(session.TrackResults[0].Order, Is.EqualTo(1));
            Assert.That(session.CompletedTrackIndexes, Does.Contain(0));
            // 跨曲血量链：下一曲 CoursePlayer 应以该值注入。
            Assert.That(session.CarriedHealth, Is.EqualTo(0.6).Within(1e-9));
        }

        [Test]
        public void NotifyTrackResultsReturnedAdvancesToNextTrack()
        {
            var (coordinator, navigation, persisted) = createCoordinator();
            coordinator.BeginSession(createDefinition(trackCount: 2), Array.Empty<Mod>());

            playTrack(coordinator, 0, 0.6);
            coordinator.NotifyTrackResultsReturned();

            var session = coordinator.Session!;

            Assert.That(session.State, Is.EqualTo(CourseSessionState.StageReady));
            Assert.That(session.CurrentTrackIndex, Is.EqualTo(1));
            // 未全通时立即保留 in-progress 关系，但不进总成绩页。
            Assert.That(persisted, Has.Count.EqualTo(1));
            Assert.That(persisted[0].Status, Is.EqualTo(CourseRunStatus.InProgress));
            Assert.That(persisted[0].TrackResults, Has.Count.EqualTo(1));
            assertEnvironmentSnapshot(persisted[0], session.FrozenEnvironment);
            Assert.That(navigation.CourseResultsCalls, Is.Empty);
        }

        [Test]
        public void NotifyTrackResultsReturnedPersistsAndClearsOnFinalTrack()
        {
            var (coordinator, navigation, persisted) = createCoordinator();
            coordinator.BeginSession(createDefinition(trackCount: 2), Array.Empty<Mod>());

            playTrack(coordinator, 0, 0.6);
            coordinator.NotifyTrackResultsReturned();
            playTrack(coordinator, 1, 0.4);
            coordinator.NotifyTrackResultsReturned();

            var session = coordinator.Session!;

            Assert.That(session.State, Is.EqualTo(CourseSessionState.CourseCleared));
            // 重置点 2：全曲通关落盘后归位 1.0。
            Assert.That(session.CarriedHealth, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(persisted, Has.Count.EqualTo(3));
            Assert.That(navigation.CourseResultsCalls, Has.Count.EqualTo(1));

            var run = persisted[2];

            Assert.That(run, Is.EqualTo(navigation.CourseResultsCalls[0].Run));
            Assert.That(run.CourseId, Is.EqualTo(session.Definition.CourseId));
            Assert.That(persisted.Select(snapshot => snapshot.RunId), Is.All.EqualTo(persisted[0].RunId));
            Assert.That(persisted[0].Status, Is.EqualTo(CourseRunStatus.InProgress));
            Assert.That(persisted[1].Status, Is.EqualTo(CourseRunStatus.InProgress));
            Assert.That(run.Status, Is.EqualTo(CourseRunStatus.Cleared));
            foreach (var snapshot in persisted)
                assertEnvironmentSnapshot(snapshot, session.FrozenEnvironment);
            Assert.That(run.Aggregate.TotalScore, Is.EqualTo(100 + 200));
            Assert.That(run.Aggregate.EndHealth, Is.EqualTo(0.4).Within(1e-9));
            Assert.That(run.TrackResults, Has.Count.EqualTo(2));
            Assert.That(run.TrackResults.Select(track => track.Order), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(persisted.Count(snapshot => snapshot.Status == CourseRunStatus.Cleared), Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => coordinator.NotifyTrackResultsReturned());
        }

        [Test]
        public void FailureAfterPassPersistsTerminalSnapshotWithPriorPassedTrack()
        {
            var (coordinator, _, persisted) = createCoordinator();
            coordinator.BeginSession(createDefinition(trackCount: 2), Array.Empty<Mod>());

            playTrack(coordinator, 0, 0.6);
            coordinator.NotifyTrackResultsReturned();
            coordinator.RequestStartTrack(1);
            coordinator.NotifyTrackPlaying();
            coordinator.NotifyTrackFailed();

            Assert.That(persisted, Has.Count.EqualTo(2));
            Assert.That(persisted[0].Status, Is.EqualTo(CourseRunStatus.InProgress));
            Assert.That(persisted[1].Status, Is.EqualTo(CourseRunStatus.Failed));
            Assert.That(persisted[1].RunId, Is.EqualTo(persisted[0].RunId));
            Assert.That(persisted[1].FailedTrackIndex, Is.EqualTo(2));
            Assert.That(persisted[1].TrackResults, Has.Count.EqualTo(1));
            Assert.That(persisted[1].TrackResults[0].ScoreId, Is.EqualTo(persisted[0].TrackResults[0].ScoreId));
            Assert.That(persisted[1].TrackResults[0].ScoreHash, Is.EqualTo(persisted[0].TrackResults[0].ScoreHash));
            assertEnvironmentSnapshot(persisted[0], coordinator.Session!.FrozenEnvironment);
            assertEnvironmentSnapshot(persisted[1], coordinator.Session.FrozenEnvironment);
        }

        [Test]
        public void AbortAfterPassPersistsTerminalSnapshotWithPriorPassedTrack()
        {
            var (coordinator, _, persisted) = createCoordinator();
            coordinator.BeginSession(createDefinition(trackCount: 2), Array.Empty<Mod>());

            playTrack(coordinator, 0, 0.6);
            coordinator.NotifyTrackResultsReturned();
            coordinator.NotifyAborted();

            Assert.That(persisted, Has.Count.EqualTo(2));
            Assert.That(persisted[0].Status, Is.EqualTo(CourseRunStatus.InProgress));
            Assert.That(persisted[1].Status, Is.EqualTo(CourseRunStatus.Aborted));
            Assert.That(persisted[1].RunId, Is.EqualTo(persisted[0].RunId));
            Assert.That(persisted[1].TrackResults, Has.Count.EqualTo(1));
            Assert.That(persisted[1].TrackResults[0].ScoreId, Is.EqualTo(persisted[0].TrackResults[0].ScoreId));
            assertEnvironmentSnapshot(persisted[0], coordinator.Session!.FrozenEnvironment);
            assertEnvironmentSnapshot(persisted[1], coordinator.Session.FrozenEnvironment);
        }

        [Test]
        public void NotifyTrackFailedMarksFailedAndResetsHealth()
        {
            var (coordinator, navigation, persisted) = createCoordinator();
            coordinator.BeginSession(createDefinition(), Array.Empty<Mod>());
            coordinator.RequestStartTrack(0);
            coordinator.NotifyTrackPlaying();

            coordinator.NotifyTrackFailed();

            var session = coordinator.Session!;

            Assert.That(session.State, Is.EqualTo(CourseSessionState.CourseFailed));
            // 重置点 3：中途 Fail / 血量归零后归位 1.0。
            Assert.That(session.CarriedHealth, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(persisted, Is.Empty);
            Assert.That(navigation.CourseResultsCalls, Is.Empty);

            // 幂等：重复回报不改变状态。
            coordinator.NotifyTrackFailed();

            Assert.That(session.State, Is.EqualTo(CourseSessionState.CourseFailed));
        }

        [Test]
        public void NotifyAbortedFromStageReadyResetsHealth()
        {
            var (coordinator, _, _) = createCoordinator();
            coordinator.BeginSession(createDefinition(), Array.Empty<Mod>());

            var session = coordinator.Session!;
            session.CarriedHealth = 0.2; // 模拟残留，验证任意路径收尾都归位。

            coordinator.NotifyAborted();

            Assert.That(session.State, Is.EqualTo(CourseSessionState.Aborted));
            // 重置点 4：主动退出归位 1.0。
            Assert.That(session.CarriedHealth, Is.EqualTo(1.0).Within(1e-9));
        }

        [Test]
        public void NotifyAbortedFromPlayingTrackResetsHealth()
        {
            var (coordinator, _, _) = createCoordinator();
            coordinator.BeginSession(createDefinition(), Array.Empty<Mod>());
            coordinator.RequestStartTrack(0);
            coordinator.NotifyTrackPlaying();
            coordinator.Session!.CarriedHealth = 0.2;

            coordinator.NotifyAborted();

            Assert.That(coordinator.Session!.State, Is.EqualTo(CourseSessionState.Aborted));
            Assert.That(coordinator.Session!.CarriedHealth, Is.EqualTo(1.0).Within(1e-9));
        }

        [Test]
        public void NotifyAbortedFromTrackResultsResetsHealth()
        {
            var (coordinator, _, _) = createCoordinator();
            coordinator.BeginSession(createDefinition(trackCount: 2), Array.Empty<Mod>());
            playTrack(coordinator, 0, 0.6);

            coordinator.NotifyAborted();

            Assert.That(coordinator.Session!.State, Is.EqualTo(CourseSessionState.Aborted));
            Assert.That(coordinator.Session!.CarriedHealth, Is.EqualTo(1.0).Within(1e-9));
        }

        [Test]
        public void CarriedHealthFlowsAcrossTracksEndToEnd()
        {
            var (coordinator, _, _) = createCoordinator();
            var session = coordinator.BeginSession(createDefinition(trackCount: 2), Array.Empty<Mod>());

            playTrack(coordinator, 0, 0.6);
            coordinator.NotifyTrackResultsReturned();

            // 曲 2 开局时 CoursePlayer 将注入的继承残血。
            coordinator.RequestStartTrack(1);
            coordinator.NotifyTrackPlaying();

            Assert.That(session.CarriedHealth, Is.EqualTo(0.6).Within(1e-9));
            Assert.That(session.State, Is.EqualTo(CourseSessionState.PlayingTrack));

            coordinator.NotifyTrackCompleted(createTrackResult(2, 500, 0.4));

            Assert.That(session.CarriedHealth, Is.EqualTo(0.4).Within(1e-9));
        }

        [Test]
        public void ClearedSessionPersistsWithoutPersisterOrNavigation()
        {
            // 无 runPersister / 无 Navigation 装配时（UI 接线未完成），通关流转不应崩溃。
            var coordinator = new CourseCoordinator(environmentProvider: createEnvironment);

            coordinator.BeginSession(createDefinition(trackCount: 1), Array.Empty<Mod>());
            playTrack(coordinator, 0, 1.0);
            coordinator.NotifyTrackResultsReturned();

            Assert.That(coordinator.Session!.State, Is.EqualTo(CourseSessionState.CourseCleared));
        }

        private class TestNavigation : ICourseNavigation
        {
            public List<(CourseSession Session, int TrackIndex)> LoadTrackCalls { get; } = new List<(CourseSession, int)>();

            public List<(CourseSession Session, CourseRunResult Run)> CourseResultsCalls { get; } = new List<(CourseSession, CourseRunResult)>();

            public void LoadTrack(CourseSession session, int trackIndex) => LoadTrackCalls.Add((session, trackIndex));

            public void EnterCourseResults(CourseSession session, CourseRunResult run) => CourseResultsCalls.Add((session, run));
        }
    }
}
