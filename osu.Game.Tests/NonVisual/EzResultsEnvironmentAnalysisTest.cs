// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzResultsEnvironmentAnalysisTest
    {
        private TemporaryNativeStorage storage = null!;
        private Ez2ConfigManager config = null!;

        [SetUp]
        public void Setup()
        {
            storage = new TemporaryNativeStorage($"ez-results-env-{Guid.NewGuid()}");
            config = new Ez2ConfigManager(storage);
            resetEnvironment();
        }

        [TearDown]
        public void TearDown()
        {
            storage.Dispose();
        }

        [Test]
        public void TestStoredPathWhenEnvironmentMatchesAndOffsetIsZero()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            var live = liveEnvironment(score);

            Assert.That(EzResultsEnvironmentAnalysis.IsHypothetical(score, live), Is.False);
        }

        [Test]
        public void TestHypotheticalWhenJudgeModeDiffers()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.StableClassic);

            Assert.That(EzResultsEnvironmentAnalysis.IsHypothetical(score, liveEnvironment(score)), Is.True);
        }

        [Test]
        public void TestHypotheticalWhenHealthModeDiffers()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            config.SetValue(Ez2Setting.ManiaHealthMode, EzEnumHealthMode.IIDX_HD);

            Assert.That(EzResultsEnvironmentAnalysis.IsHypothetical(score, liveEnvironment(score)), Is.True);
        }

        [Test]
        public void TestHypotheticalWhenOffsetPlusIsNonZero()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            config.SetValue(Ez2Setting.OffsetPlusMania, 12.0);

            Assert.That(EzResultsEnvironmentAnalysis.IsHypothetical(score, liveEnvironment(score)), Is.True);
        }

        [Test]
        public void TestCacheKeyIsolatesJudgeHealthAndOffset()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            var baseline = liveEnvironment(score);

            var judgeChanged = baseline with { JudgeMode = EzEnumJudgeMode.StableClassic };
            var healthChanged = baseline with { HealthMode = EzEnumHealthMode.IIDX_HD };
            var offsetChanged = baseline with { OffsetPlusMania = 8 };

            var baselineKey = EzResultsEnvironmentKey.From(score, baseline);

            Assert.That(EzResultsEnvironmentKey.From(score, judgeChanged), Is.Not.EqualTo(baselineKey));
            Assert.That(EzResultsEnvironmentKey.From(score, healthChanged), Is.Not.EqualTo(baselineKey));
            Assert.That(EzResultsEnvironmentKey.From(score, offsetChanged), Is.Not.EqualTo(baselineKey));
            Assert.That(EzResultsEnvironmentKey.From(score, baseline), Is.EqualTo(baselineKey));
        }

        [Test]
        public async Task TestStoredPathDoesNotRunReplay()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            var session = new FakeReplaySession();
            using var analysis = createAnalysis(session, score);

            var snapshot = await waitForSnapshot(analysis);

            Assert.That(snapshot.IsHypothetical, Is.False);
            Assert.That(analysis.ReplayRunCount, Is.Zero);
            Assert.That(session.RunCount, Is.Zero);
            Assert.That(snapshot.StoredScore, Is.SameAs(score));
            Assert.That(snapshot.HitEvents, Has.Count.EqualTo(score.HitEvents.Count));
        }

        [Test]
        public async Task TestJudgeModeChangeRunsLiveReplayWithGlobalOffset()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            var session = new FakeReplaySession();
            using var analysis = createAnalysis(session, score);
            await waitForSnapshot(analysis);

            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.StableClassic);
            var snapshot = await waitForSnapshot(analysis, s => s.IsHypothetical);

            Assert.That(session.RunCount, Is.EqualTo(1));
            Assert.That(session.LastRequest, Is.Not.Null);
            Assert.That(session.LastRequest!.Purpose, Is.EqualTo(ReplayRunPurpose.ForLive));
            Assert.That(session.LastRequest.IncludeGlobalManiaOffset, Is.True);
            Assert.That(snapshot.JudgeMode, Is.EqualTo(EzEnumJudgeMode.StableClassic));
            Assert.That(snapshot.Accuracy, Is.EqualTo(0.5));
            Assert.That(snapshot.TotalScore, Is.EqualTo(123456));
            Assert.That(snapshot.MaxCombo, Is.EqualTo(7));
            Assert.That(snapshot.Rank, Is.EqualTo(ScoreRank.B));
            Assert.That(snapshot.Passed, Is.False);
        }

        [Test]
        public async Task TestSwitchingBackToCachedEnvironmentIsInstant()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            var session = new FakeReplaySession();
            using var analysis = createAnalysis(session, score);
            await waitForSnapshot(analysis);

            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.StableClassic);
            await waitForSnapshot(analysis, s => s.JudgeMode == EzEnumJudgeMode.StableClassic);
            Assert.That(session.RunCount, Is.EqualTo(1));

            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.Lazer);
            var restored = await waitForSnapshot(analysis, s => !s.IsHypothetical);

            Assert.That(session.RunCount, Is.EqualTo(1));
            Assert.That(restored.JudgeMode, Is.EqualTo(EzEnumJudgeMode.Lazer));
        }

        [Test]
        public async Task TestFailedHypotheticalFallbackIsNotCached()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            var session = new FakeReplaySession { FailNextRun = true };
            using var analysis = createAnalysis(session, score);
            await waitForSnapshot(analysis);

            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.StableClassic);
            var fallback = await waitForSnapshot(analysis, s => s.JudgeMode == EzEnumJudgeMode.StableClassic);
            Assert.That(fallback.IsHypothetical, Is.False);
            Assert.That(session.RunCount, Is.EqualTo(1));

            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.Lazer);
            await waitForSnapshot(analysis, s => s.JudgeMode == EzEnumJudgeMode.Lazer && !s.IsHypothetical);

            session.FailNextRun = false;
            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.StableClassic);
            var recovered = await waitForSnapshot(analysis, s => s.IsHypothetical && s.JudgeMode == EzEnumJudgeMode.StableClassic);

            Assert.That(session.RunCount, Is.EqualTo(2));
            Assert.That(recovered.Accuracy, Is.EqualTo(0.5));
        }

        [Test]
        public async Task TestConfigChangesStillPublishAfterForcedGc()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            var session = new FakeReplaySession();
            using var analysis = createAnalysis(session, score);
            await waitForSnapshot(analysis);

            forceGc();

            config.SetValue(Ez2Setting.OffsetPlusMania, 15.0);
            var dragged = await waitForSnapshot(analysis, s => s.IsHypothetical && s.OffsetPlus == 15.0, timeoutMs: 2000);
            Assert.That(dragged.OffsetPlus, Is.EqualTo(15.0));

            config.GetBindable<double>(Ez2Setting.OffsetPlusMania).SetDefault();
            var reset = await waitForSnapshot(analysis, s => !s.IsHypothetical && s.OffsetPlus == 0, timeoutMs: 2000);
            Assert.That(reset.IsHypothetical, Is.False);

            forceGc();

            config.SetValue(Ez2Setting.OffsetPlusMania, 22.0);
            var draggedAgain = await waitForSnapshot(analysis, s => s.IsHypothetical && s.OffsetPlus == 22.0, timeoutMs: 2000);
            Assert.That(draggedAgain.OffsetPlus, Is.EqualTo(22.0));

            forceGc();

            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.StableClassic);
            var judgeChanged = await waitForSnapshot(analysis, s => s.JudgeMode == EzEnumJudgeMode.StableClassic);
            Assert.That(judgeChanged.JudgeMode, Is.EqualTo(EzEnumJudgeMode.StableClassic));
        }

        [Test]
        public async Task TestDisposeDoesNotDetachOtherConfigConsumers()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            var session = new FakeReplaySession();
            var analysis = createAnalysis(session, score);
            await waitForSnapshot(analysis);

            var otherOffset = new BindableDouble();
            config.BindWith(Ez2Setting.OffsetPlusMania, otherOffset);
            int otherChanges = 0;
            otherOffset.BindValueChanged(_ => otherChanges++);

            analysis.Dispose();

            config.SetValue(Ez2Setting.OffsetPlusMania, 18.0);

            Assert.That(otherOffset.Value, Is.EqualTo(18.0));
            Assert.That(otherChanges, Is.EqualTo(1));
            Assert.That(config.GetBindable<double>(Ez2Setting.OffsetPlusMania).Value, Is.EqualTo(18.0));
        }

        [Test]
        public async Task TestOffsetPlusIsDebouncedBy300Ms()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            var session = new FakeReplaySession();
            using var analysis = createAnalysis(session, score);
            await waitForSnapshot(analysis);

            config.SetValue(Ez2Setting.OffsetPlusMania, 15.0);

            await Task.Delay(120);
            Assert.That(session.RunCount, Is.Zero);
            Assert.That(analysis.CurrentSnapshot.Value?.IsHypothetical, Is.False);

            var snapshot = await waitForSnapshot(analysis, s => s.IsHypothetical, timeoutMs: 2000);
            Assert.That(session.RunCount, Is.EqualTo(1));
            Assert.That(snapshot.OffsetPlus, Is.EqualTo(15.0));
        }

        [Test]
        public async Task TestStaleAsyncResultIsDropped()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            var session = new FakeReplaySession { HoldNextRun = true };
            using var analysis = createAnalysis(session, score);
            await waitForSnapshot(analysis);

            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.StableClassic);
            await session.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

            session.HoldNextRun = false;
            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.EZ2AC);

            var snapshot = await waitForSnapshot(analysis, s => s.JudgeMode == EzEnumJudgeMode.EZ2AC);
            session.Release.TrySetResult();
            await Task.Delay(80);

            Assert.That(analysis.CurrentSnapshot.Value?.JudgeMode, Is.EqualTo(EzEnumJudgeMode.EZ2AC));
            Assert.That(snapshot.Accuracy, Is.EqualTo(0.5));
            Assert.That(analysis.CurrentSnapshot.Value?.DisplayScore.JudgeMode, Is.EqualTo((int)EzEnumJudgeMode.EZ2AC));
        }

        [Test]
        public async Task TestStoredScoreInfoIsNeverMutated()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            double originalAccuracy = score.Accuracy;
            long originalTotal = score.TotalScore;
            int originalCombo = score.MaxCombo;
            var originalRank = score.Rank;
            int originalHitEvents = score.HitEvents.Count;
            int originalHealth = score.HealthGraph.Count;
            int originalJudge = score.JudgeMode;
            int originalHealthMode = score.HealthMode;

            var session = new FakeReplaySession();
            using var analysis = createAnalysis(session, score);
            await waitForSnapshot(analysis);

            config.SetValue(Ez2Setting.ManiaHealthMode, EzEnumHealthMode.IIDX_HD);
            var snapshot = await waitForSnapshot(analysis, s => s.IsHypothetical);

            Assert.That(score.Accuracy, Is.EqualTo(originalAccuracy));
            Assert.That(score.TotalScore, Is.EqualTo(originalTotal));
            Assert.That(score.MaxCombo, Is.EqualTo(originalCombo));
            Assert.That(score.Rank, Is.EqualTo(originalRank));
            Assert.That(score.HitEvents, Has.Count.EqualTo(originalHitEvents));
            Assert.That(score.HealthGraph, Has.Count.EqualTo(originalHealth));
            Assert.That(score.JudgeMode, Is.EqualTo(originalJudge));
            Assert.That(score.HealthMode, Is.EqualTo(originalHealthMode));
            Assert.That(snapshot.DisplayScore, Is.Not.SameAs(score));
            Assert.That(snapshot.StoredScore, Is.SameAs(score));
        }

        [Test]
        public async Task TestManiaHealthModeRecomputesGraphWithManiaHealthProcessor()
        {
            var score = createManiaScore(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);
            var storedGraph = score.HealthGraph.ToList();
            var session = new FakeReplaySession();
            using var analysis = createAnalysis(session, score);
            await waitForSnapshot(analysis);

            config.SetValue(Ez2Setting.ManiaHealthMode, EzEnumHealthMode.IIDX_HD);
            var snapshot = await waitForSnapshot(analysis, s => s.IsHypothetical && s.HealthMode == EzEnumHealthMode.IIDX_HD);

            var processor = new ManiaRuleset().CreateHealthProcessor(1000);
            processor.ApplyHealthMode(EzEnumHealthMode.IIDX_HD);
            Assert.That(processor, Is.TypeOf<ManiaHealthProcessor>());
            Assert.That(snapshot.HealthGraph, Is.Not.Empty);
            Assert.That(snapshot.HealthGraph.Select(v => v.Health), Is.Not.EqualTo(storedGraph.Select(v => v.Health)));

            var lazerGraph = EzResultsHealthSimulator.Simulate(score, createManiaBeatmap(), session.LastHitEvents, EzEnumHealthMode.Lazer);
            var iidxGraph = EzResultsHealthSimulator.Simulate(score, createManiaBeatmap(), session.LastHitEvents, EzEnumHealthMode.IIDX_HD);

            Assert.That(iidxGraph.Select(v => v.Health), Is.Not.EqualTo(lazerGraph.Select(v => v.Health)));
            Assert.That(snapshot.HealthGraph.Select(v => v.Health), Is.EqualTo(iidxGraph.Select(v => v.Health)));
        }

        private EzResultsEnvironmentAnalysis createAnalysis(FakeReplaySession session, ScoreInfo score)
        {
            var beatmap = createManiaBeatmap();
            var analysis = new EzResultsEnvironmentAnalysis
            {
                BeatmapLoader = (_, _) => Task.FromResult<IBeatmap?>(beatmap),
                ScoreResolver = info => new Score { ScoreInfo = info, Replay = new osu.Game.Replays.Replay() },
            };

            analysis.Attach(config, null, null, session);
            analysis.SetScore(score);
            return analysis;
        }

        private GameplayEnvironment liveEnvironment(ScoreInfo score) => config.ResolveEnvironment(ReplayRunPurpose.ForLive, score);

        private static void forceGc()
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        }

        private void resetEnvironment()
        {
            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.Lazer);
            config.SetValue(Ez2Setting.StdJudgeMode, EzEnumJudgeMode.Lazer);
            config.SetValue(Ez2Setting.ManiaHealthMode, EzEnumHealthMode.Lazer);
            config.SetValue(Ez2Setting.OffsetPlusMania, 0.0);
            config.SetValue(Ez2Setting.OffsetPlusNonMania, 0.0);
            config.SetValue(Ez2Setting.JudgePrecedence, EzEnumJudgePrecedence.Earliest);
            config.SetValue(Ez2Setting.BmsPoorHitResultEnable, false);
        }

        private static ScoreInfo createManiaScore(EzEnumJudgeMode judgeMode, EzEnumHealthMode healthMode)
        {
            var ruleset = new ManiaRuleset().RulesetInfo;
            var beatmap = createManiaBeatmap();
            var notes = beatmap.HitObjects.Cast<Note>().ToList();

            var score = new ScoreInfo
            {
                Ruleset = ruleset,
                BeatmapInfo = new BeatmapInfo(ruleset, new BeatmapDifficulty(), new BeatmapMetadata()),
                Accuracy = 0.95,
                TotalScore = 950000,
                MaxCombo = 20,
                Rank = ScoreRank.S,
                Passed = true,
                JudgeMode = (int)judgeMode,
                HealthMode = (int)healthMode,
                GameplayEnvironmentSnapshot = new GameplayEnvironment
                {
                    JudgeMode = judgeMode,
                    HealthMode = healthMode,
                    JudgePrecedence = EzEnumJudgePrecedence.Earliest,
                    BmsPoorHitResultEnable = false,
                },
            };

            score.HitEvents.Add(new HitEvent(0, 1, HitResult.Perfect, notes[0], notes[0], null));
            score.HitEvents.Add(new HitEvent(0, 1, HitResult.Miss, notes[1], notes[0], null));
            score.HealthGraph.Add(new HealthValue(1000, 1));
            score.HealthGraph.Add(new HealthValue(2000, 1));
            score.Statistics[HitResult.Perfect] = 1;
            score.Statistics[HitResult.Miss] = 1;
            return score;
        }

        private static ManiaBeatmap createManiaBeatmap()
        {
            var beatmap = new ManiaBeatmap(new StageDefinition(4))
            {
                HitObjects =
                {
                    new Note { StartTime = 1000, Column = 0 },
                    new Note { StartTime = 2000, Column = 0 },
                },
            };

            foreach (var hitObject in beatmap.HitObjects)
                hitObject.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);

            return beatmap;
        }

        private static async Task<EzResultsEnvironmentSnapshot> waitForSnapshot(
            EzResultsEnvironmentAnalysis analysis,
            Func<EzResultsEnvironmentSnapshot, bool>? predicate = null,
            int timeoutMs = 5000)
        {
            var timeout = DateTime.UtcNow + TimeSpan.FromMilliseconds(timeoutMs);

            while (DateTime.UtcNow < timeout)
            {
                if (analysis.CurrentSnapshot.Value is { } snapshot && (predicate == null || predicate(snapshot)))
                    return snapshot;

                await Task.Delay(20);
            }

            Assert.Fail("Timed out waiting for environment analysis snapshot.");
            return null!;
        }

        private sealed class FakeReplaySession : IEzReplaySession
        {
            public int RunCount;
            public ReplayRunRequest? LastRequest;
            public List<HitEvent> LastHitEvents { get; } = new List<HitEvent>();
            public bool HoldNextRun;
            public bool FailNextRun;
            public readonly TaskCompletionSource Started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource Release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task<Score> RunAsync(Score score, IBeatmap beatmap, ReplayRunPurpose purpose, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<EzScoreTimeline> RunTimelineAsync(Score score, IBeatmap beatmap, ReplayRunPurpose purpose, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<EzScoreTimeline> RunTimelineDirectAsync(Score score, IBeatmap beatmap, ReplayRunPurpose purpose, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public EzScoreTimeline RunTimelineDirect(Score score, IBeatmap beatmap, ReplayRunPurpose purpose, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public async Task<ReplayRunResult> RunRequestAsync(ReplayRunRequest request, CancellationToken cancellationToken = default)
            {
                RunCount++;
                LastRequest = request;

                if (HoldNextRun)
                {
                    Started.TrySetResult();
                    await Release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                }

                if (FailNextRun)
                    return ReplayRunResult.InvalidReplay(request.Score);

                var notes = request.Beatmap.HitObjects.Cast<HitObject>().ToList();
                var info = request.Score.ScoreInfo.DeepClone();
                info.HitEvents =
                [
                    new HitEvent(0, 1, HitResult.Perfect, notes[0], notes[0], null),
                    new HitEvent(40, 1, HitResult.Miss, notes[1], notes[0], null),
                ];
                info.Accuracy = 0.5;
                info.TotalScore = 123456;
                info.MaxCombo = 7;
                info.Rank = ScoreRank.B;
                info.Passed = false;
                info.Statistics = new Dictionary<HitResult, int>
                {
                    [HitResult.Perfect] = 1,
                    [HitResult.Miss] = 1,
                };

                LastHitEvents.Clear();
                LastHitEvents.AddRange(info.HitEvents);

                return new ReplayRunResult(new Score { ScoreInfo = info, Replay = request.Score.Replay }, isValidReplay: true);
            }

            public Task<List<HitEvent>> RunHitEventsAsync(Score score, IBeatmap beatmap, ReplayRunPurpose purpose = ReplayRunPurpose.ForLive, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public void AttachBeatmaps(IWorkingBeatmapCache beatmapCache)
            {
            }
        }
    }
}
