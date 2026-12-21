// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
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
using osu.Game.Screens.Ranking.Statistics;
using osuTK;

namespace osu.Game.Tests.Visual.RankingV2
{
    [NonParallelizable]
    public partial class TestSceneEzResultsEnvironmentHud : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        [Cached]
        private readonly EzResultsEnvironmentAnalysis environmentAnalysis = new EzResultsEnvironmentAnalysis();

        [Cached]
        private readonly EzResultsScoreDataCache scoreDataCache = new EzResultsScoreDataCache();

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        private FakeReplaySession replaySession = null!;
        private ScoreInfo currentScore = null!;
        private ManiaBeatmap playableBeatmap = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            replaySession = new FakeReplaySession();
            playableBeatmap = createManiaBeatmap();
            environmentAnalysis.BeatmapLoader = (_, _) => Task.FromResult<IBeatmap?>(playableBeatmap);
            environmentAnalysis.ScoreResolver = info => new Score { ScoreInfo = info, Replay = new Replay() };
            environmentAnalysis.OffsetDebounceMilliseconds = 0;
            environmentAnalysis.Attach(ezConfig, null, null, replaySession, Scheduler);
            environmentAnalysis.ObserveBackfill(scoreDataCache.BackfillVersion);
        }

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("reset environment", () =>
            {
                resetEnvironment();
                environmentAnalysis.OffsetDebounceMilliseconds = 0;
            });
            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
        }

        [TearDownSteps]
        public void TearDownSteps()
        {
            AddStep("reset environment", resetEnvironment);
        }

        [Test]
        public void TestHypotheticalJudgeModeUpdatesAnalysisHud()
        {
            EzResultsHealthGraph health = null!;
            EzResultsJudgementDistribution judgement = null!;
            EzResultsHitResultCount hitCount = null!;
            EzResultsScoreComparison comparison = null!;
            EzResultsTimingStatistics timing = null!;
            EzResultsOffsetGraph offset = null!;
            EzResultsTimingDistribution timingDistribution = null!;
            double storedAccuracy = 0;
            long storedTotal = 0;
            int storedHitEvents = 0;
            int storedHealth = 0;
            int storedJudge = 0;

            AddStep("set stored mania score", () =>
            {
                currentScore = createManiaScore();
                storedAccuracy = currentScore.Accuracy;
                storedTotal = currentScore.TotalScore;
                storedHitEvents = currentScore.HitEvents.Count;
                storedHealth = currentScore.HealthGraph.Count;
                storedJudge = currentScore.JudgeMode;
                score.Value = currentScore;
                environmentAnalysis.SetScore(currentScore);
            });
            AddStep("show analysis hud", () => Child = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding(12),
                Spacing = new Vector2(8),
                Children = new Drawable[]
                {
                    health = new EzResultsHealthGraph { Size = new Vector2(360, 140) },
                    judgement = new EzResultsJudgementDistribution { Size = new Vector2(360, 140) },
                    hitCount = new EzResultsHitResultCount { Size = new Vector2(360, 180) },
                    comparison = new EzResultsScoreComparison(),
                    timing = new EzResultsTimingStatistics(),
                    offset = new EzResultsOffsetGraph { Size = new Vector2(360, 140) },
                    timingDistribution = new EzResultsTimingDistribution { Size = new Vector2(360, 140) },
                },
            });
            AddUntilStep("stored hud loaded", () => health.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any()
                                                   && judgement.GetDisplayedCount(HitResult.Perfect) == 1
                                                   && hitCount.ChildrenOfType<SimpleStatisticTable>().Any()
                                                   && comparison.ChildrenOfType<SimpleStatisticTable>().Any()
                                                   && timing.DisplayedHitEvents.Count == 2
                                                   && offset.DisplayedHitEvents.Count == 2);
            AddAssert("stored timing uses original offsets", () => timing.DisplayedHitEvents.All(e => e.TimeOffset == 0));

            AddStep("switch judge mode", () => ezConfig.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.EZ2AC));
            AddUntilStep("hypothetical hud loaded", () => environmentAnalysis.CurrentSnapshot.Value?.IsHypothetical == true
                                                         && judgement.GetDisplayedCount(HitResult.Great) == 1
                                                         && judgement.GetDisplayedCount(HitResult.Perfect) == 0
                                                         && timing.DisplayedHitEvents.Any(e => e.TimeOffset == 40)
                                                         && offset.DisplayedHitEvents.Any(e => e.TimeOffset == 40)
                                                         && comparison.DisplayedNowScore > 0);
            AddAssert("original column stays stored", () => comparison.ChildrenOfType<SimpleStatisticItem<string>>().Single(item => item.Name == "Acc Original").Value == "95.0%"
                                                            && comparison.ChildrenOfType<SimpleStatisticItem<string>>().Single(item => item.Name == "Score Original").Value == "950k");
            AddAssert("hit result names follow ez2ac", () => hitCount.ChildrenOfType<SimpleStatisticItem<string>>().Any(item => item.Name == "Kool" || item.Name == "Cool"));
            AddAssert("named timing distribution still present", () => timingDistribution.ChildrenOfType<HitEventTimingDistributionGraph>().Any());
            AddAssert("stored score remains unmodified", () => storedScoreUnchanged(storedAccuracy, storedTotal, storedHitEvents, storedHealth, storedJudge));
        }

        [Test]
        public void TestHypotheticalHealthModeUpdatesHealthGraph()
        {
            EzResultsHealthGraph health = null!;
            double storedLastHealth = 0;
            double storedAccuracy = 0;
            long storedTotal = 0;
            int storedHitEvents = 0;
            int storedHealth = 0;
            int storedJudge = 0;

            AddStep("set stored mania score", () =>
            {
                currentScore = createManiaScore();
                storedAccuracy = currentScore.Accuracy;
                storedTotal = currentScore.TotalScore;
                storedHitEvents = currentScore.HitEvents.Count;
                storedHealth = currentScore.HealthGraph.Count;
                storedJudge = currentScore.JudgeMode;
                score.Value = currentScore;
                environmentAnalysis.SetScore(currentScore);
            });
            AddStep("create health graph", () => Child = health = new EzResultsHealthGraph
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("stored health loaded", () => health.DisplayedSeries.Count > 0);
            AddStep("capture stored health", () => storedLastHealth = health.DisplayedSeries[^1].Health);
            AddStep("switch health mode", () => ezConfig.SetValue(Ez2Setting.ManiaHealthMode, EzEnumHealthMode.IIDX_HD));
            AddUntilStep("hypothetical health loaded", () => environmentAnalysis.CurrentSnapshot.Value is { IsHypothetical: true, HealthMode: EzEnumHealthMode.IIDX_HD }
                                                            && health.DisplayedSeries.Count > 0
                                                            && Math.Abs(health.DisplayedSeries[^1].Health - storedLastHealth) > 0.0001);
            AddAssert("health graph uses snapshot series", () =>
            {
                var snapshot = environmentAnalysis.CurrentSnapshot.Value!;
                return health.DisplayedSeries.Select(v => v.Health).SequenceEqual(EzResultsHealthGraph.HealthCurve.Sanitise(snapshot.HealthGraph).Select(v => v.Health));
            });
            AddAssert("stored score remains unmodified", () => storedScoreUnchanged(storedAccuracy, storedTotal, storedHitEvents, storedHealth, storedJudge));
        }

        [Test]
        public void TestHypotheticalOffsetPlusUpdatesTimingAndOffsetGraph()
        {
            EzResultsTimingStatistics timing = null!;
            EzResultsOffsetGraph offset = null!;
            EzResultsScoreComparison comparison = null!;
            double storedAccuracy = 0;
            long storedTotal = 0;
            int storedHitEvents = 0;
            int storedHealth = 0;
            int storedJudge = 0;

            AddStep("set stored mania score", () =>
            {
                currentScore = createManiaScore();
                storedAccuracy = currentScore.Accuracy;
                storedTotal = currentScore.TotalScore;
                storedHitEvents = currentScore.HitEvents.Count;
                storedHealth = currentScore.HealthGraph.Count;
                storedJudge = currentScore.JudgeMode;
                score.Value = currentScore;
                environmentAnalysis.SetScore(currentScore);
            });
            AddStep("show timing and offset", () => Child = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    timing = new EzResultsTimingStatistics(),
                    offset = new EzResultsOffsetGraph { Size = new Vector2(360, 140) },
                    comparison = new EzResultsScoreComparison(),
                },
            });
            AddUntilStep("stored graphs loaded", () => timing.DisplayedHitEvents.Count == 2
                                                       && offset.DisplayedHitEvents.Count == 2
                                                       && timing.DisplayedHitEvents.All(e => e.TimeOffset == 0));
            AddStep("change offset plus", () =>
            {
                ezConfig.SetValue(Ez2Setting.OffsetPlusMania, 21.0);
                environmentAnalysis.NotifyScoreDataChanged();
            });
            AddUntilStep("analysis published hypothetical offset", () => environmentAnalysis.CurrentSnapshot.Value is { IsHypothetical: true, OffsetPlus: 21 });
            AddUntilStep("hypothetical offset applied", () => timing.DisplayedHitEvents.Any(e => e.TimeOffset == 40)
                                                             && offset.DisplayedHitEvents.Any(e => e.TimeOffset == 40)
                                                             && comparison.ChildrenOfType<SimpleStatisticTable>().Any());
            AddAssert("stored score remains unmodified", () => storedScoreUnchanged(storedAccuracy, storedTotal, storedHitEvents, storedHealth, storedJudge));
        }

        [Test]
        public void TestOffsetDragShowsCoarsePreviewBeforeFineSnapshot()
        {
            EzResultsOffsetGraph offset = null!;
            EzResultsHealthGraph health = null!;
            double storedAccuracy = 0;
            long storedTotal = 0;
            int storedHitEvents = 0;
            int storedHealth = 0;
            int storedJudge = 0;
            double storedLastHealth = 0;

            AddStep("hold fine analysis", () => environmentAnalysis.OffsetDebounceMilliseconds = 60_000);
            AddStep("set stored mania score", () =>
            {
                currentScore = createManiaScore();
                storedAccuracy = currentScore.Accuracy;
                storedTotal = currentScore.TotalScore;
                storedHitEvents = currentScore.HitEvents.Count;
                storedHealth = currentScore.HealthGraph.Count;
                storedJudge = currentScore.JudgeMode;
                score.Value = currentScore;
                environmentAnalysis.SetScore(currentScore);
            });
            AddStep("show offset and health", () => Child = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    offset = new EzResultsOffsetGraph { Size = new Vector2(360, 140) },
                    health = new EzResultsHealthGraph { Size = new Vector2(360, 140) },
                },
            });
            AddUntilStep("stored graphs loaded", () => offset.ChildrenOfType<EzScoreGraphBase>().Any()
                                                       && offset.DisplayedPreviewOffsets.Count == 2
                                                       && offset.DisplayedPreviewOffsets.All(value => value == 0)
                                                       && health.DisplayedSeries.Count > 0);
            AddStep("capture stored health", () => storedLastHealth = health.DisplayedSeries[^1].Health);
            AddStep("drag offset plus", () => ezConfig.SetValue(Ez2Setting.OffsetPlusMania, 180.0));
            AddUntilStep("coarse preview follows drag", () => environmentAnalysis.CurrentSnapshot.Value is not { IsHypothetical: true, OffsetPlus: 180 }
                                                             && offset.DisplayedPreviewOffsets.Count == 2
                                                             && offset.DisplayedPreviewOffsets.All(value => Math.Abs(value - 180) < 0.001)
                                                             && health.DisplayedSeries.Count > 0
                                                             && Math.Abs(health.DisplayedSeries[^1].Health - storedLastHealth) > 0.0001);
            AddAssert("stored score remains unmodified during preview", () => storedScoreUnchanged(storedAccuracy, storedTotal, storedHitEvents, storedHealth, storedJudge));
            AddStep("publish fine snapshot", () =>
            {
                environmentAnalysis.OffsetDebounceMilliseconds = 0;
                environmentAnalysis.NotifyScoreDataChanged();
            });
            AddUntilStep("fine snapshot replaces preview", () => environmentAnalysis.CurrentSnapshot.Value is { IsHypothetical: true, OffsetPlus: 180 }
                                                                && offset.DisplayedHitEvents.Any(e => e.TimeOffset == 40)
                                                                && offset.DisplayedPreviewOffsets.Any(value => value == 40)
                                                                && health.DisplayedSeries.Select(v => v.Health).SequenceEqual(
                                                                    EzResultsHealthGraph.HealthCurve.Sanitise(environmentAnalysis.CurrentSnapshot.Value!.HealthGraph).Select(v => v.Health)));
            AddAssert("stored score remains unmodified", () => storedScoreUnchanged(storedAccuracy, storedTotal, storedHitEvents, storedHealth, storedJudge));
            AddStep("restore debounce", () => environmentAnalysis.OffsetDebounceMilliseconds = 0);
        }

        [Test]
        public void TestHudFallsBackWhenEnvironmentAnalysisIsUnused()
        {
            EzResultsJudgementDistribution judgement = null!;

            AddStep("isolate unused analysis", () =>
            {
                previewState.IsLayoutEditorPreview = true;
                var created = createManiaScore();
                created.Statistics[HitResult.Perfect] = 4;
                created.Statistics[HitResult.Great] = 0;
                score.Value = created;
            });
            AddStep("create judgement distribution", () => Child = judgement = new EzResultsJudgementDistribution
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("stored perfect count loaded", () => judgement.GetDisplayedCount(HitResult.Perfect) == 4
                                                             && judgement.GetDisplayedCount(HitResult.Great) == 0);
            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
        }

        private bool storedScoreUnchanged(double accuracy, long total, int hitEvents, int health, int judge)
            => currentScore.Accuracy == accuracy
               && currentScore.TotalScore == total
               && currentScore.HitEvents.Count == hitEvents
               && currentScore.HealthGraph.Count == health
               && currentScore.JudgeMode == judge
               && currentScore.HitEvents.All(e => e.TimeOffset == 0);

        private void resetEnvironment()
        {
            ezConfig.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.Lazer);
            ezConfig.SetValue(Ez2Setting.StdJudgeMode, EzEnumJudgeMode.Lazer);
            ezConfig.SetValue(Ez2Setting.ManiaHealthMode, EzEnumHealthMode.Lazer);
            ezConfig.SetValue(Ez2Setting.OffsetPlusMania, 0.0);
            ezConfig.SetValue(Ez2Setting.OffsetPlusNonMania, 0.0);
            ezConfig.SetValue(Ez2Setting.JudgePrecedence, EzEnumJudgePrecedence.Earliest);
            ezConfig.SetValue(Ez2Setting.BmsPoorHitResultEnable, false);
        }

        private ScoreInfo createManiaScore()
        {
            var ruleset = new ManiaRuleset().RulesetInfo;
            var notes = playableBeatmap.HitObjects.Cast<Note>().ToList();

            var created = new ScoreInfo
            {
                Ruleset = ruleset,
                BeatmapInfo = Beatmap.Value.BeatmapInfo,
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
