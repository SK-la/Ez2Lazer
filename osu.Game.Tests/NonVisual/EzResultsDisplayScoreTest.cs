// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.Replays;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzResultsDisplayScoreTest
    {
        private TemporaryNativeStorage storage = null!;
        private Ez2ConfigManager config = null!;

        [SetUp]
        public void Setup()
        {
            storage = new TemporaryNativeStorage($"ez-results-display-{Guid.NewGuid()}");
            config = new Ez2ConfigManager(storage);
            resetEnvironment();
        }

        [TearDown]
        public void TearDown()
        {
            storage.Dispose();
        }

        [Test]
        public void TestFallsBackToStoredScoreWhenAnalysisIsAbsent()
        {
            var score = createManiaScore();

            Assert.That(EzResultsDisplayScore.Resolve(score, null), Is.SameAs(score));
            Assert.That(EzResultsDisplayScore.UsesEnvironmentAnalysis(null, null, null), Is.False);
        }

        [Test]
        public void TestFallsBackToStoredScoreWhenSnapshotIsMissing()
        {
            var score = createManiaScore();
            using var analysis = new EzResultsEnvironmentAnalysis();

            Assert.That(EzResultsDisplayScore.Resolve(score, analysis), Is.SameAs(score));
        }

        [Test]
        public void TestFallsBackToStoredScoreDuringLayoutEditorPreview()
        {
            var score = createManiaScore();
            using var analysis = createAnalysis(score);
            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.EZ2AC);
            waitForSnapshot(analysis, s => s.IsHypothetical);

            var preview = new EzResultsV2PreviewState { IsLayoutEditorPreview = true };

            Assert.That(EzResultsDisplayScore.Resolve(score, analysis, preview), Is.SameAs(score));
        }

        [Test]
        public async Task TestHypotheticalSnapshotSuppliesDisplayScoreWithoutMutatingStored()
        {
            var score = createManiaScore();
            double storedAccuracy = score.Accuracy;
            long storedTotal = score.TotalScore;
            int storedCombo = score.MaxCombo;
            var storedRank = score.Rank;

            using var analysis = createAnalysis(score);
            await waitForSnapshotAsync(analysis, snapshot => !snapshot.IsHypothetical);

            Assert.That(EzResultsDisplayScore.Resolve(score, analysis), Is.SameAs(score));

            config.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.EZ2AC);
            var snapshot = await waitForSnapshotAsync(analysis, s => s.IsHypothetical);
            var displayed = EzResultsDisplayScore.Resolve(score, analysis);

            Assert.That(displayed, Is.SameAs(snapshot.DisplayScore));
            Assert.That(displayed, Is.Not.SameAs(score));
            Assert.That(displayed.Rank, Is.EqualTo(ScoreRank.B));
            Assert.That(displayed.Accuracy, Is.EqualTo(0.5));
            Assert.That(displayed.TotalScore, Is.EqualTo(123456));
            Assert.That(displayed.MaxCombo, Is.EqualTo(7));
            Assert.That(score.Accuracy, Is.EqualTo(storedAccuracy));
            Assert.That(score.TotalScore, Is.EqualTo(storedTotal));
            Assert.That(score.MaxCombo, Is.EqualTo(storedCombo));
            Assert.That(score.Rank, Is.EqualTo(storedRank));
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

        private static ScoreInfo createManiaScore()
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

            created.HitEvents.Add(new HitEvent(0, 1, HitResult.Perfect, notes[0], notes[0], null));
            created.HitEvents.Add(new HitEvent(0, 1, HitResult.Miss, notes[1], notes[0], null));
            created.HealthGraph.Add(new HealthValue(1000, 1));
            created.HealthGraph.Add(new HealthValue(2000, 1));
            created.Statistics[HitResult.Perfect] = 1;
            created.Statistics[HitResult.Miss] = 1;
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
                var notes = request.Beatmap.HitObjects;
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
