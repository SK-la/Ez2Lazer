// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Replays;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.EzMania.Helper;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzResultsAccuracySeriesTest
    {
        private TemporaryNativeStorage storage = null!;
        private Ez2ConfigManager config = null!;

        [SetUp]
        public void Setup()
        {
            storage = new TemporaryNativeStorage($"ez-results-accuracy-{Guid.NewGuid()}");
            config = new Ez2ConfigManager(storage);
            resetEnvironment();
        }

        [TearDown]
        public void TearDown()
        {
            storage.Dispose();
        }

        [Test]
        public void TestRunningAccuracyUsesJudgeModeHelperWeights()
        {
            var score = createManiaScore(HitResult.Perfect, HitResult.Great);
            var lazer = EzResultsAccuracySeries.Compute(score.HitEvents, score, EzEnumJudgeMode.Lazer);
            var ez2ac = EzResultsAccuracySeries.Compute(score.HitEvents, score, EzEnumJudgeMode.EZ2AC);

            Assert.That(lazer, Has.Count.EqualTo(2));
            Assert.That(ez2ac, Has.Count.EqualTo(2));
            Assert.That(lazer[0].Accuracy, Is.EqualTo(1).Within(0.0001));
            Assert.That(ez2ac[0].Accuracy, Is.EqualTo(1).Within(0.0001));

            double lazerExpected = weightedAccuracy(EzEnumJudgeMode.Lazer, HitResult.Perfect, HitResult.Great);
            double ez2acExpected = weightedAccuracy(EzEnumJudgeMode.EZ2AC, HitResult.Perfect, HitResult.Great);

            Assert.That(lazer[^1].Accuracy, Is.EqualTo(lazerExpected).Within(0.0001));
            Assert.That(ez2ac[^1].Accuracy, Is.EqualTo(ez2acExpected).Within(0.0001));
            Assert.That(lazer[^1].Accuracy, Is.Not.EqualTo(ez2ac[^1].Accuracy).Within(0.0001));
            Assert.That(score.Accuracy, Is.EqualTo(0.95));
        }

        [Test]
        public void TestJudgeModeChangeUpdatesRunningAccuracy()
        {
            var score = createManiaScore(HitResult.Great, HitResult.Miss);
            var lazer = EzResultsAccuracySeries.Compute(score.HitEvents, score, EzEnumJudgeMode.Lazer);
            var classic = EzResultsAccuracySeries.Compute(score.HitEvents, score, EzEnumJudgeMode.StableClassic);

            Assert.That(lazer[^1].Accuracy, Is.EqualTo(weightedAccuracy(EzEnumJudgeMode.Lazer, HitResult.Great, HitResult.Miss)).Within(0.0001));
            Assert.That(classic[^1].Accuracy, Is.EqualTo(weightedAccuracy(EzEnumJudgeMode.StableClassic, HitResult.Great, HitResult.Miss)).Within(0.0001));
            Assert.That(score.HitEvents.Select(e => e.Result), Is.EqualTo(new[] { HitResult.Great, HitResult.Miss }));
        }

        [Test]
        public void TestHypotheticalSnapshotHitEventsDriveAccuracyWithoutMutatingStoredScore()
        {
            var score = createManiaScore(HitResult.Perfect, HitResult.Miss);
            double storedAccuracy = score.Accuracy;
            int storedEvents = score.HitEvents.Count;
            var storedResults = score.HitEvents.Select(e => e.Result).ToArray();

            using var analysis = createAnalysis(score);
            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.EZ2AC);

            var snapshot = waitForSnapshot(analysis, s => s.IsHypothetical && s.JudgeMode == EzEnumJudgeMode.EZ2AC);
            var storedSeries = EzResultsAccuracySeries.Compute(score.HitEvents, score, EzEnumJudgeMode.Lazer);
            var hypotheticalSeries = EzResultsAccuracySeries.Compute(snapshot.HitEvents, snapshot.DisplayScore, snapshot.JudgeMode);

            Assert.That(storedSeries[^1].Accuracy, Is.EqualTo(weightedAccuracy(EzEnumJudgeMode.Lazer, HitResult.Perfect, HitResult.Miss)).Within(0.0001));
            Assert.That(hypotheticalSeries[^1].Accuracy, Is.EqualTo(weightedAccuracy(EzEnumJudgeMode.EZ2AC, HitResult.Great, HitResult.Miss)).Within(0.0001));
            Assert.That(hypotheticalSeries[^1].Accuracy, Is.Not.EqualTo(storedSeries[^1].Accuracy).Within(0.0001));
            Assert.That(score.Accuracy, Is.EqualTo(storedAccuracy));
            Assert.That(score.HitEvents.Count, Is.EqualTo(storedEvents));
            Assert.That(score.HitEvents.Select(e => e.Result), Is.EqualTo(storedResults));
            Assert.That(snapshot.StoredScore, Is.SameAs(score));
        }

        [Test]
        public void TestFallsBackToStoredHitEventsWhenAnalysisIsAbsent()
        {
            var score = createManiaScore(HitResult.Perfect, HitResult.Good);
            var series = EzResultsAccuracySeries.Compute(score.HitEvents, score, EzResultsAccuracySeries.ResolveJudgeMode(score, null));

            Assert.That(EzResultsDisplayScore.UsesEnvironmentAnalysis(null, null, null), Is.False);
            Assert.That(series, Has.Count.EqualTo(2));
            Assert.That(series[^1].Accuracy, Is.EqualTo(weightedAccuracy(EzEnumJudgeMode.Lazer, HitResult.Perfect, HitResult.Good)).Within(0.0001));
            Assert.That(score.Accuracy, Is.EqualTo(0.95));
        }

        [Test]
        public void TestEmptyHitEventsReturnEmptySeries()
        {
            var score = createManiaScore(HitResult.Perfect, HitResult.Miss);
            score.HitEvents.Clear();

            Assert.That(EzResultsAccuracySeries.Compute(score.HitEvents, score, EzEnumJudgeMode.Lazer), Is.Empty);
        }

        private EzResultsEnvironmentAnalysis createAnalysis(ScoreInfo score)
        {
            var beatmap = createManiaBeatmap();
            var analysis = new EzResultsEnvironmentAnalysis
            {
                BeatmapLoader = (_, _) => Task.FromResult<IBeatmap?>(beatmap),
                ScoreResolver = info => new Score { ScoreInfo = info, Replay = new Replay() },
                OffsetDebounceMilliseconds = 0,
            };

            analysis.Attach(config, null, null, new FakeReplaySession());
            analysis.SetScore(score);
            return analysis;
        }

        private static EzResultsEnvironmentSnapshot waitForSnapshot(EzResultsEnvironmentAnalysis analysis, Func<EzResultsEnvironmentSnapshot, bool> predicate)
            => waitForSnapshotAsync(analysis, predicate).GetAwaiter().GetResult();

        private static async Task<EzResultsEnvironmentSnapshot> waitForSnapshotAsync(EzResultsEnvironmentAnalysis analysis, Func<EzResultsEnvironmentSnapshot, bool> predicate)
        {
            var timeout = DateTime.UtcNow + TimeSpan.FromSeconds(5);

            while (DateTime.UtcNow < timeout)
            {
                if (analysis.CurrentSnapshot.Value is { } snapshot && predicate(snapshot))
                    return snapshot;

                await Task.Delay(20).ConfigureAwait(false);
            }

            Assert.Fail("Timed out waiting for environment snapshot.");
            return null!;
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

        private static double weightedAccuracy(EzEnumJudgeMode judgeMode, params HitResult[] results)
        {
            double current = 0;
            double maximum = 0;

            foreach (var result in results)
            {
                maximum += JudgeModeHelper.GetBaseScoreForResult(judgeMode, HitResult.Perfect);

                if (result.AffectsAccuracy())
                    current += JudgeModeHelper.GetBaseScoreForResult(judgeMode, result);
            }

            return maximum > 0 ? current / maximum : 1;
        }

        private static ScoreInfo createManiaScore(HitResult first, HitResult second)
        {
            var ruleset = new ManiaRuleset().RulesetInfo;
            var beatmap = createManiaBeatmap();
            var notes = beatmap.HitObjects;

            var created = new ScoreInfo
            {
                Ruleset = ruleset,
                Accuracy = 0.95,
                TotalScore = 950000,
                MaxCombo = 20,
                Rank = ScoreRank.S,
                Passed = true,
                JudgeMode = (int)EzEnumJudgeMode.Lazer,
                HealthMode = (int)EzEnumHealthMode.Lazer,
                GameplayEnvironmentSnapshot = new GameplayEnvironment
                {
                    JudgeMode = EzEnumJudgeMode.Lazer,
                    HealthMode = EzEnumHealthMode.Lazer,
                    JudgePrecedence = EzEnumJudgePrecedence.Earliest,
                    BmsPoorHitResultEnable = false,
                },
            };

            created.HitEvents.Add(new HitEvent(0, 1, first, notes[0], notes[0], null));
            created.HitEvents.Add(new HitEvent(0, 1, second, notes[1], notes[0], null));
            created.HealthGraph.Add(new HealthValue(1000, 1));
            created.HealthGraph.Add(new HealthValue(2000, 0.8));
            created.Statistics[first] = created.Statistics.GetValueOrDefault(first) + 1;
            created.Statistics[second] = created.Statistics.GetValueOrDefault(second) + 1;
            return created;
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

        private sealed class FakeReplaySession : IEzReplaySession
        {
            public Task<Score> RunAsync(Score score, IBeatmap beatmap, ReplayRunPurpose purpose, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<EzScoreTimeline> RunTimelineAsync(Score score, IBeatmap beatmap, ReplayRunPurpose purpose, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<EzScoreTimeline> RunTimelineDirectAsync(Score score, IBeatmap beatmap, ReplayRunPurpose purpose, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public EzScoreTimeline RunTimelineDirect(Score score, IBeatmap beatmap, ReplayRunPurpose purpose, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<ReplayRunResult> RunRequestAsync(ReplayRunRequest request, CancellationToken cancellationToken = default)
            {
                var notes = request.Beatmap.HitObjects.Cast<HitObject>().ToList();
                var info = request.Score.ScoreInfo.DeepClone();
                info.HitEvents =
                [
                    new HitEvent(40, 1, HitResult.Great, notes[0], notes[0], null),
                    new HitEvent(40, 1, HitResult.Miss, notes[1], notes[0], null),
                ];
                info.Accuracy = 0.5;
                info.TotalScore = 123456;
                info.MaxCombo = 7;
                info.Rank = ScoreRank.B;
                info.Passed = false;
                info.Statistics = new Dictionary<HitResult, int>
                {
                    [HitResult.Great] = 1,
                    [HitResult.Miss] = 1,
                };

                return Task.FromResult(new ReplayRunResult(new Score { ScoreInfo = info, Replay = request.Score.Replay }, isValidReplay: true));
            }

            public Task<List<HitEvent>> RunHitEventsAsync(Score score, IBeatmap beatmap, ReplayRunPurpose purpose = ReplayRunPurpose.ForLive, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public void AttachBeatmaps(IWorkingBeatmapCache beatmapCache)
            {
            }
        }
    }
}
