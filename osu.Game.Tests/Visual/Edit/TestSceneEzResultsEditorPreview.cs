// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.Edit
{
    public partial class TestSceneEzResultsEditorPreview : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        [Test]
        public void TestDummyWorkingBeatmapPreviewScoreHasOffsetsAndHealth()
        {
            ScoreInfo? preview = null;

            AddStep("create dummy preview score", () =>
            {
                var dummy = new DummyWorkingBeatmap(Audio, null);
                preview = EzResultsEditorPreviewScore.Create(dummy, new OsuRuleset().RulesetInfo, Array.Empty<Mod>());
            });

            AddAssert("hit events have spread offsets", () => preview!.HitEvents.Any(hitEvent => hitEvent.TimeOffset != 0));
            AddAssert("health graph populated", () => preview!.HealthGraph.Count > 1);
            AddAssert("rank assigned", () => preview!.Rank != default);
        }

        [Test]
        public void TestAnalysisComponentsRenderInEditorPreview()
        {
            AddStep("enable preview", () =>
            {
                previewState.IsLayoutEditorPreview = true;
                score.Value = EzResultsEditorPreviewScore.CreateSynthetic(new OsuRuleset().RulesetInfo, new BeatmapInfo());
            });

            showAndAssertVisible(typeof(EzResultsOffsetGraph));
            showAndAssertVisible(typeof(EzResultsTimingStatistics));
            showAndAssertVisible(typeof(EzResultsSimpleStatistics));
            showAndAssertVisible(typeof(EzResultsHealthGraph));
            showAndAssertVisible(typeof(EzResultsJudgementDistribution));
            showAndAssertVisible(typeof(EzResultsHitResultCount));
            showAndAssertVisible(typeof(EzResultsScoreComparison));
            showAndAssertVisible(typeof(EzResultsTimingDistribution));
            showAndAssertVisible(typeof(EzResultsAccuracyHeatmap));
            showAndAssertVisible(typeof(EzResultsPerformanceBreakdown));
            showAndAssertVisible(typeof(EzResultsColumnTimingGraphs));
        }

        [Test]
        public void TestOffsetGraphPreviewRendersForOsuAndMania()
        {
            EzResultsOffsetGraph graph = null!;

            AddStep("enable preview", () => previewState.IsLayoutEditorPreview = true);
            AddStep("set empty osu score", () => score.Value = emptyScore(new OsuRuleset().RulesetInfo));
            AddStep("create osu offset graph", () => Child = graph = new EzResultsOffsetGraph
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("osu preview scatter visible", () => graph.ChildrenOfType<Box>().Count() >= 5);
            AddAssert("osu graph has size", () => graph.DrawWidth > 0 && graph.DrawHeight > 0);

            AddStep("set empty mania score", () => score.Value = emptyScore(new ManiaRuleset().RulesetInfo));
            AddStep("create mania offset graph", () => Child = graph = new EzResultsOffsetGraph
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("mania preview scatter visible", () => graph.ChildrenOfType<Box>().Count() >= 5);
            AddAssert("mania graph has size", () => graph.DrawWidth > 0 && graph.DrawHeight > 0);
            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
        }

        [Test]
        public void TestTimingAndSimpleStatisticsRenderPreviews()
        {
            EzResultsTimingStatistics timing = null!;
            EzResultsSimpleStatistics simple = null!;

            AddStep("enable preview", () => previewState.IsLayoutEditorPreview = true);
            AddStep("set empty osu score", () => score.Value = emptyScore(new OsuRuleset().RulesetInfo));
            AddStep("create timing statistics", () => Child = timing = new EzResultsTimingStatistics
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("timing preview loaded", () => timing.ChildrenOfType<SimpleStatisticItem>().Count() >= 3);
            AddAssert("timing has size", () => timing.DrawWidth > 0 && timing.DrawHeight > 0);

            AddStep("create simple statistics", () => Child = simple = new EzResultsSimpleStatistics
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("simple preview loaded", () => simple.ChildrenOfType<SimpleStatisticTable>().Any());
            AddAssert("simple has size", () => simple.DrawWidth > 0 && simple.DrawHeight > 0);

            AddStep("disable preview and set osu score", () =>
            {
                previewState.IsLayoutEditorPreview = false;
                score.Value = TestResources.CreateTestScoreInfo();
            });
            AddStep("create simple statistics for osu score", () => Child = simple = new EzResultsSimpleStatistics
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("osu summary loaded", () => simple.ChildrenOfType<SimpleStatisticTable>().Any());
        }

        private void showAndAssertVisible(Type type)
        {
            Drawable component = null!;

            AddStep($"create {type.Name}", () =>
            {
                component = (Drawable)Activator.CreateInstance(type)!;
                component.Anchor = Anchor.Centre;
                component.Origin = Anchor.Centre;
                Child = component;
            });
            AddUntilStep($"{type.Name} has content", () => component.IsLoaded && component.ChildrenOfType<Drawable>().Any());
            AddAssert($"{type.Name} has size", () => component.DrawWidth > 0 && component.DrawHeight > 0);
        }

        private static ScoreInfo emptyScore(osu.Game.Rulesets.RulesetInfo ruleset)
        {
            var empty = TestResources.CreateTestScoreInfo(ruleset);
            empty.Statistics.Clear();
            empty.MaximumStatistics.Clear();
            empty.HitEvents.Clear();
            empty.HealthGraph.Clear();
            empty.Accuracy = 0;
            empty.MaxCombo = 0;
            empty.TotalScore = 0;
            return empty;
        }
    }
}
