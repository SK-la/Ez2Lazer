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
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Sprites;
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
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Tests.Visual.RankingV2
{
    [NonParallelizable]
    public partial class TestSceneEzResultsHealthGraphAccuracy : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        [Cached]
        private readonly EzResultsEnvironmentAnalysis environmentAnalysis = new EzResultsEnvironmentAnalysis();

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
        }

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("reset environment", () =>
            {
                resetEnvironment();
                previewState.IsLayoutEditorPreview = false;
                environmentAnalysis.OffsetDebounceMilliseconds = 0;
            });
        }

        [TearDownSteps]
        public void TearDownSteps()
        {
            AddStep("reset environment", resetEnvironment);
        }

        [Test]
        public void TestDefaultShowsHealthOnly()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("set mania score", setStoredScore);
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("default health curve loaded", () => graph.DisplayedSeries.Count > 0 && healthPathVisible(graph));
            AddAssert("default toggles", () => graph.ShowHealth.Value && !graph.ShowAccuracy.Value);
            AddAssert("accuracy path hidden", () => !accuracyPathVisible(graph));
            AddAssert("health legend visible", () => legendLabels(graph).SequenceEqual(new[] { "Health" }));
            AddAssert("graph keeps size", () => graph.DrawWidth > 1 && graph.DrawHeight > 1);
        }

        [Test]
        public void TestToggleCombinationsShowExpectedCurves()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("set mania score", setStoredScore);
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("default health curve loaded", () => healthPathVisible(graph));

            AddStep("health only", () =>
            {
                graph.ShowHealth.Value = true;
                graph.ShowAccuracy.Value = false;
            });
            AddAssert("health only curves", () => healthPathVisible(graph) && !accuracyPathVisible(graph) && !hintVisible(graph));
            AddAssert("health only legend", () => legendLabels(graph).SequenceEqual(new[] { "Health" }));

            AddStep("accuracy only", () =>
            {
                graph.ShowHealth.Value = false;
                graph.ShowAccuracy.Value = true;
            });
            AddUntilStep("accuracy only curve loaded", () => accuracyPathVisible(graph));
            AddAssert("accuracy only curves", () => !healthPathVisible(graph) && accuracyPathVisible(graph) && !hintVisible(graph));
            AddAssert("accuracy only legend", () => legendLabels(graph).SequenceEqual(new[] { "Accuracy" }));
            AddAssert("accuracy series populated", () => graph.DisplayedAccuracySeries.Count > 0);

            AddStep("both overlaid", () =>
            {
                graph.ShowHealth.Value = true;
                graph.ShowAccuracy.Value = true;
            });
            AddUntilStep("both curves loaded", () => healthPathVisible(graph) && accuracyPathVisible(graph));
            AddAssert("both legend", () => legendLabels(graph).SequenceEqual(new[] { "Health", "Accuracy" }));
            AddAssert("overlay keeps size", () => graph.DrawWidth > 1 && graph.DrawHeight > 1);

            AddStep("both off", () =>
            {
                graph.ShowHealth.Value = false;
                graph.ShowAccuracy.Value = false;
            });
            AddUntilStep("hint shown", () => hintVisible(graph));
            AddAssert("both off hides curves", () => !healthPathVisible(graph) && !accuracyPathVisible(graph));
            AddAssert("hint graph keeps size", () => graph.DrawWidth > 1 && graph.DrawHeight > 1);
        }

        [Test]
        public void TestSerialisedTogglesKeepAccuracyCurve()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("set mania score", setStoredScore);
            AddStep("round trip accuracy graph", () =>
            {
                var original = createGraph();
                original.ShowHealth.Value = false;
                original.ShowAccuracy.Value = true;
                var restored = (EzResultsHealthGraph)new SerialisedDrawableInfo(original).CreateInstance();
                restored.Anchor = Anchor.Centre;
                restored.Origin = Anchor.Centre;
                Child = graph = restored;
            });
            AddUntilStep("serialised accuracy curve loaded", () => accuracyPathVisible(graph));
            AddAssert("serialised toggles restored", () => !graph.ShowHealth.Value && graph.ShowAccuracy.Value);
            AddAssert("serialised graph keeps size", () => graph.DrawWidth > 1 && graph.DrawHeight > 1);
        }

        [Test]
        public void TestFallbackAccuracyUsesStoredHitEventsWhenAnalysisUnused()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("enable preview fallback path", () =>
            {
                previewState.IsLayoutEditorPreview = true;
                setStoredScore();
            });
            AddStep("create accuracy graph", () =>
            {
                graph = createGraph();
                graph.ShowHealth.Value = false;
                graph.ShowAccuracy.Value = true;
                Child = graph;
            });
            AddUntilStep("stored accuracy curve loaded", () => graph.DisplayedAccuracySeries.Count == 2);
            AddAssert("fallback uses stored mania weights", () =>
            {
                double expected = weightedAccuracy(EzEnumJudgeMode.Lazer, HitResult.Perfect, HitResult.Miss);
                return Math.Abs(graph.DisplayedAccuracySeries[^1].Accuracy - expected) < 0.0001;
            });
            AddAssert("stored score remains unmodified", () => currentScore.Accuracy == 0.95 && currentScore.HitEvents.All(e => e.TimeOffset == 0));
            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
        }

        [Test]
        public void TestHypotheticalJudgeModeUpdatesAccuracyCurve()
        {
            EzResultsHealthGraph graph = null!;
            double storedAccuracy = 0;
            double storedLastAccuracy = 0;

            AddStep("set stored mania score", () =>
            {
                setStoredScore();
                storedAccuracy = currentScore.Accuracy;
                environmentAnalysis.SetScore(currentScore);
            });
            AddStep("create accuracy graph", () =>
            {
                graph = createGraph();
                graph.ShowHealth.Value = false;
                graph.ShowAccuracy.Value = true;
                Child = graph;
            });
            AddUntilStep("stored accuracy loaded", () => graph.DisplayedAccuracySeries.Count == 2);
            AddStep("capture stored running accuracy", () => storedLastAccuracy = graph.DisplayedAccuracySeries[^1].Accuracy);
            AddStep("switch judge mode", () => ezConfig.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.EZ2AC));
            AddUntilStep("hypothetical accuracy loaded", () => environmentAnalysis.CurrentSnapshot.Value is { IsHypothetical: true, JudgeMode: EzEnumJudgeMode.EZ2AC }
                                                             && graph.DisplayedAccuracySeries.Count == 2
                                                             && Math.Abs(graph.DisplayedAccuracySeries[^1].Accuracy - storedLastAccuracy) > 0.0001);
            AddAssert("accuracy follows snapshot judge mode", () =>
            {
                var snapshot = environmentAnalysis.CurrentSnapshot.Value!;
                double expected = weightedAccuracy(EzEnumJudgeMode.EZ2AC, HitResult.Great, HitResult.Miss);
                return Math.Abs(graph.DisplayedAccuracySeries[^1].Accuracy - expected) < 0.0001
                       && snapshot.HitEvents.Select(e => e.Result).SequenceEqual(new[] { HitResult.Great, HitResult.Miss });
            });
            AddAssert("stored score remains unmodified", () => currentScore.Accuracy == storedAccuracy
                                                              && currentScore.HitEvents.All(e => e.Result is HitResult.Perfect or HitResult.Miss)
                                                              && currentScore.JudgeMode == (int)EzEnumJudgeMode.Lazer);
        }

        [Test]
        public void TestOffsetDragPreviewUpdatesAccuracyCurve()
        {
            EzResultsHealthGraph graph = null!;
            double storedLastAccuracy = 0;

            AddStep("hold fine analysis", () => environmentAnalysis.OffsetDebounceMilliseconds = 60_000);
            AddStep("set stored mania score", () =>
            {
                setStoredScore();
                environmentAnalysis.SetScore(currentScore);
            });
            AddStep("create accuracy graph", () =>
            {
                graph = createGraph();
                graph.ShowHealth.Value = true;
                graph.ShowAccuracy.Value = true;
                Child = graph;
            });
            AddUntilStep("stored curves loaded", () => graph.DisplayedAccuracySeries.Count == 2 && graph.DisplayedSeries.Count > 0);
            AddStep("capture stored running accuracy", () => storedLastAccuracy = graph.DisplayedAccuracySeries[^1].Accuracy);
            AddStep("drag offset plus", () => ezConfig.SetValue(Ez2Setting.OffsetPlusMania, 180.0));
            AddUntilStep("coarse preview follows drag", () => environmentAnalysis.CurrentSnapshot.Value is not { IsHypothetical: true, OffsetPlus: 180 }
                                                             && graph.DisplayedAccuracySeries.Count == 2
                                                             && Math.Abs(graph.DisplayedAccuracySeries[^1].Accuracy - storedLastAccuracy) > 0.0001);
            AddAssert("stored score remains unmodified during preview", () => currentScore.Accuracy == 0.95 && currentScore.HitEvents.All(e => e.TimeOffset == 0));
            AddStep("restore debounce", () => environmentAnalysis.OffsetDebounceMilliseconds = 0);
        }

        [Test]
        public void TestBothOffHintVisibleInPreview()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("enable preview", () =>
            {
                previewState.IsLayoutEditorPreview = true;
                score.Value = currentScore = createManiaScore();
            });
            AddStep("create empty toggle graph", () =>
            {
                graph = createGraph();
                graph.ShowHealth.Value = false;
                graph.ShowAccuracy.Value = false;
                Child = graph;
            });
            AddUntilStep("preview hint shown", () => hintVisible(graph));
            AddAssert("preview graph keeps default size", () => graph.DrawWidth > 1 && graph.DrawHeight > 1);
            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
        }

        private void setStoredScore()
        {
            currentScore = createManiaScore();
            currentScore.BeatmapInfo = Beatmap.Value.BeatmapInfo;
            score.Value = currentScore;
            environmentAnalysis.SetScore(currentScore);
        }

        private static EzResultsHealthGraph createGraph() => new EzResultsHealthGraph
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            Size = new Vector2(420, 120),
        };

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
            created.HealthGraph.Add(new HealthValue(2000, 0.75));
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

        private static bool healthPathVisible(EzResultsHealthGraph graph)
            => pathVisible(graph, EzResultsHealthGraph.HealthCurve.HEALTH_PATH_NAME);

        private static bool accuracyPathVisible(EzResultsHealthGraph graph)
            => pathVisible(graph, EzResultsHealthGraph.HealthCurve.ACCURACY_PATH_NAME);

        private static bool pathVisible(EzResultsHealthGraph graph, string name)
        {
            var path = graph.ChildrenOfType<SmoothPath>().FirstOrDefault(p => p.Name == name);
            return path != null && path.Vertices.Count > 0 && path.Alpha > 0 && graph.DrawWidth > 1 && graph.DrawHeight > 1;
        }

        private static bool hintVisible(EzResultsHealthGraph graph)
            => graph.ChildrenOfType<SpriteText>().Any(text => text.Text.ToString() == EzResultsHealthGraph.EMPTY_HINT)
               && graph.DrawWidth > 1 && graph.DrawHeight > 1;

        private static string[] legendLabels(EzResultsHealthGraph graph)
            => graph.ChildrenOfType<SpriteText>()
                    .Select(text => text.Text.ToString())
                    .Where(text => text is "Health" or "Accuracy")
                    .ToArray();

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
