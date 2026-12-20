// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.Screens.Ranking.Statistics;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual.Ranking;
using osuTK;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneEzResultsAnalysisComponents : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        [Test]
        public void TestJudgementDistributionShowsBarsOnly()
        {
            EzResultsJudgementDistribution distributor = null!;

            AddStep("set score", () => score.Value = createScore());
            AddStep("create distributor", () => Child = distributor = new EzResultsJudgementDistribution
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("bars loaded", () => distributor.ChildrenOfType<Circle>().Any());
            AddAssert("no health curve", () => !distributor.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("perfect count matches score", () => distributor.GetDisplayedCount(HitResult.Perfect) == 320);
        }

        [Test]
        public void TestJudgementDistributionPreviewFallback()
        {
            EzResultsJudgementDistribution distributor = null!;

            AddStep("enable preview", () => previewState.IsLayoutEditorPreview = true);
            AddStep("set empty score", () =>
            {
                var empty = TestResources.CreateTestScoreInfo();
                empty.Statistics.Clear();
                empty.MaximumStatistics.Clear();
                score.Value = empty;
            });
            AddStep("create distributor", () => Child = distributor = new EzResultsJudgementDistribution
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("preview bars loaded", () => distributor.ChildrenOfType<Circle>().Any());
            AddAssert("no health curve", () => !distributor.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
        }

        [Test]
        public void TestHealthGraphDoesNotFabricatePreviewForRealScore()
        {
            EzResultsHealthGraph healthGraph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set score without health", () =>
            {
                var empty = createScore();
                empty.HitEvents.Clear();
                empty.HealthGraph.Clear();
                score.Value = empty;
            });
            AddStep("create health graph", () => Child = healthGraph = new EzResultsHealthGraph
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddWaitStep("wait for load", 5);
            AddAssert("no fabricated health curve", () => !healthGraph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
        }

        [Test]
        public void TestHitResultCountIsNumericOnly()
        {
            EzResultsHitResultCount hitResultCount = null!;

            AddStep("set score", () => score.Value = createScore());
            AddStep("create hit result count", () => Child = hitResultCount = new EzResultsHitResultCount
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("numeric table loaded", () => hitResultCount.ChildrenOfType<SimpleStatisticTable>().Any());
            AddAssert("no timing distribution graph", () => !hitResultCount.ChildrenOfType<HitEventTimingDistributionGraph>().Any());
        }

        [Test]
        public void TestAnalysisComponentsLoadFromScore()
        {
            AddStep("set mania score", () => score.Value = createScore(new ManiaRuleset().RulesetInfo));
            AddStep("show analysis components", () => Child = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding(20),
                Spacing = new Vector2(12),
                Children = new Drawable[]
                {
                    new EzResultsTimingDistribution { Size = new Vector2(360, 180) },
                    new EzResultsTimingStatistics(),
                    new EzResultsHitResultCount { Size = new Vector2(360, 220) },
                    new EzResultsColumnTimingGraphs { Size = new Vector2(360, 180) },
                    new EzResultsAccuracyHeatmap { Size = new Vector2(360, 180) },
                    new EzResultsPerformanceBreakdown { Size = new Vector2(360, 180) },
                    new EzResultsHealthGraph(),
                    new EzResultsJudgementDistribution(),
                    new EzResultsScoreComparison(),
                    new EzResultsOffsetGraph { Size = new Vector2(360, 180) },
                    new EzResultsSimpleStatistics(),
                },
            });
            AddUntilStep("timing statistics present", () => this.ChildrenOfType<EzResultsTimingStatistics>().Any());
            AddUntilStep("health graph present", () => this.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddUntilStep("timing distribution loaded", () => this.ChildrenOfType<HitEventTimingDistributionGraph>().Any());
            AddUntilStep("hit result count loaded", () => this.ChildrenOfType<EzResultsHitResultCount>().Any(c => c.ChildrenOfType<SimpleStatisticTable>().Any()));
            AddUntilStep("offset graph loaded", () => this.ChildrenOfType<EzScoreGraphBase>().Any());
            AddUntilStep("score comparison loaded", () => this.ChildrenOfType<EzResultsScoreComparison>().Any(c => c.ChildrenOfType<SimpleStatisticTable>().Any()));
            AddAssert("offset graph hides mixed text and health", () =>
            {
                var offsetGraphs = this.ChildrenOfType<EzResultsOffsetGraph>().ToArray();
                return offsetGraphs.Length == 1
                       && offsetGraphs[0].ChildrenOfType<EzScoreGraphBase>().All(g => !g.ShowText && !g.ShowHealthGraph && !g.ShowBoundaryLabels)
                       && !offsetGraphs[0].ChildrenOfType<EzScoreGraphBase.HealthLine>().Any();
            });
            AddAssert("health graph stays curve only", () =>
            {
                var healthGraphs = this.ChildrenOfType<EzResultsHealthGraph>().ToArray();
                return healthGraphs.Length == 1
                       && healthGraphs[0].ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any()
                       && !healthGraphs[0].ChildrenOfType<SimpleStatisticTable>().Any()
                       && !healthGraphs[0].ChildrenOfType<EzScoreGraphBase>().Any();
            });
            AddAssert("score comparison stays numeric only", () =>
            {
                var comparisons = this.ChildrenOfType<EzResultsScoreComparison>().ToArray();
                return comparisons.Length == 1
                       && comparisons[0].ChildrenOfType<SimpleStatisticTable>().Any()
                       && !comparisons[0].ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any()
                       && !comparisons[0].ChildrenOfType<EzScoreGraphBase>().Any();
            });
        }

        [Test]
        public void TestScoreChangeKeepsLatestContent()
        {
            EzResultsJudgementDistribution distributor = null!;
            ScoreInfo first = null!;
            ScoreInfo second = null!;

            AddStep("create distributor", () =>
            {
                first = createScore();
                second = createScore();
                second.Statistics[HitResult.Perfect] = 12;
                score.Value = first;
                Child = distributor = new EzResultsJudgementDistribution
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                };
            });
            AddUntilStep("first score counts", () => distributor.GetDisplayedCount(HitResult.Perfect) == 320);
            AddStep("switch score", () => score.Value = second);
            AddUntilStep("second score counts", () => distributor.GetDisplayedCount(HitResult.Perfect) == 12);
        }

        private ScoreInfo createScore(RulesetInfo? ruleset = null)
        {
            var created = TestResources.CreateTestScoreInfo(ruleset ?? new OsuRuleset().RulesetInfo);
            created.BeatmapInfo = Beatmap.Value.BeatmapInfo;
            created.Ruleset = ruleset ?? created.BeatmapInfo.Ruleset;
            created.HitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();

            for (int i = 0; i < 40; ++i)
                created.HealthGraph.Add(new HealthValue(250 * i, 1 - i / 80.0));

            return created;
        }
    }
}
