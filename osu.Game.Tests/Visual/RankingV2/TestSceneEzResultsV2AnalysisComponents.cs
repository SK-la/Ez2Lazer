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
    public partial class TestSceneEzResultsV2AnalysisComponents : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        [Test]
        public void TestJudgementDistributionShowsBarsOnly()
        {
            EzResultsV2JudgementDistribution distributor = null!;

            AddStep("set score", () => score.Value = createScore());
            AddStep("create distributor", () => Child = distributor = new EzResultsV2JudgementDistribution
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("bars loaded", () => distributor.ChildrenOfType<Circle>().Any());
            AddAssert("no health curve", () => !distributor.ChildrenOfType<EzResultsV2HealthGraph.HealthCurve>().Any());
            AddAssert("perfect count matches score", () => distributor.GetDisplayedCount(HitResult.Perfect) == 320);
        }

        [Test]
        public void TestJudgementDistributionPreviewFallback()
        {
            EzResultsV2JudgementDistribution distributor = null!;

            AddStep("enable preview", () => previewState.IsLayoutEditorPreview = true);
            AddStep("set empty score", () =>
            {
                var empty = TestResources.CreateTestScoreInfo();
                empty.Statistics.Clear();
                empty.MaximumStatistics.Clear();
                score.Value = empty;
            });
            AddStep("create distributor", () => Child = distributor = new EzResultsV2JudgementDistribution
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("preview bars loaded", () => distributor.ChildrenOfType<Circle>().Any());
            AddAssert("no health curve", () => !distributor.ChildrenOfType<EzResultsV2HealthGraph.HealthCurve>().Any());
            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
        }

        [Test]
        public void TestHealthGraphDoesNotFabricatePreviewForRealScore()
        {
            EzResultsV2HealthGraph healthGraph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set score without health", () =>
            {
                var empty = createScore();
                empty.HitEvents.Clear();
                empty.HealthGraph.Clear();
                score.Value = empty;
            });
            AddStep("create health graph", () => Child = healthGraph = new EzResultsV2HealthGraph
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddWaitStep("wait for load", 5);
            AddAssert("no fabricated health curve", () => !healthGraph.ChildrenOfType<EzResultsV2HealthGraph.HealthCurve>().Any());
        }

        [Test]
        public void TestHitResultCountIsNumericOnly()
        {
            EzResultsV2HitResultCount hitResultCount = null!;

            AddStep("set score", () => score.Value = createScore());
            AddStep("create hit result count", () => Child = hitResultCount = new EzResultsV2HitResultCount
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
                    new EzResultsV2TimingDistribution { Size = new Vector2(360, 180) },
                    new EzResultsV2TimingStatistics(),
                    new EzResultsV2HitResultCount { Size = new Vector2(360, 220) },
                    new EzResultsV2ColumnTimingGraphs { Size = new Vector2(360, 180) },
                    new EzResultsV2AccuracyHeatmap { Size = new Vector2(360, 180) },
                    new EzResultsV2PerformanceBreakdown { Size = new Vector2(360, 180) },
                    new EzResultsV2HealthGraph(),
                    new EzResultsV2JudgementDistribution(),
                    new EzResultsV2OffsetGraph { Size = new Vector2(360, 180) },
                    new EzResultsV2SimpleStatistics(),
                },
            });
            AddUntilStep("timing statistics present", () => this.ChildrenOfType<EzResultsV2TimingStatistics>().Any());
            AddUntilStep("health graph present", () => this.ChildrenOfType<EzResultsV2HealthGraph.HealthCurve>().Any());
            AddUntilStep("timing distribution loaded", () => this.ChildrenOfType<HitEventTimingDistributionGraph>().Any());
            AddUntilStep("hit result count loaded", () => this.ChildrenOfType<EzResultsV2HitResultCount>().Any(c => c.ChildrenOfType<SimpleStatisticTable>().Any()));
            AddUntilStep("offset graph loaded", () => this.ChildrenOfType<EzScoreGraphBase>().Any());
        }

        [Test]
        public void TestScoreChangeKeepsLatestContent()
        {
            EzResultsV2JudgementDistribution distributor = null!;
            ScoreInfo first = null!;
            ScoreInfo second = null!;

            AddStep("create distributor", () =>
            {
                first = createScore();
                second = createScore();
                second.Statistics[HitResult.Perfect] = 12;
                score.Value = first;
                Child = distributor = new EzResultsV2JudgementDistribution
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
