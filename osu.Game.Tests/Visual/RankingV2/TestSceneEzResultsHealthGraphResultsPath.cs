// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.RankingV2.Extended;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual.Ranking;
using osuTK;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneEzResultsHealthGraphResultsPath : OsuGameTestScene
    {
        private EzSoloResultsScreenV2 resultsScreen = null!;
        private EzConfigLayoutStore store = null!;
        private ScoreInfo currentScore = null!;

        [Test]
        public void TestSavedLayoutShowsHealthCurveOnRealResults()
        {
            AddStep("save layout with health graph", saveLayoutWithHealthGraph);
            AddStep("push results with fluctuating health", () => pushResults(fullHealth: false, clearHitEvents: false));
            AddUntilStep("results loaded", resultsReady);
            AddUntilStep("hud health graph loaded", () => hudHealthGraph()?.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any() == true);
            AddAssert("preview is off", () => !resultsScreen.IsLayoutEditorPreview);
            AddAssert("hud curve visible inside graph", () => TestSceneEzResultsHealthGraph.curveVisibleInside(hudHealthGraph()!));
            AddAssert("upstream health panel present", () => resultsScreen.ChildrenOfType<HealthGraphPanel>().Any() || layoutLayerHasHealthGraph());
        }

        [Test]
        public void TestSavedLayoutShowsFullHealthCurveOnRealResults()
        {
            AddStep("save layout with health graph", saveLayoutWithHealthGraph);
            AddStep("push results with full health", () => pushResults(fullHealth: true, clearHitEvents: false));
            AddUntilStep("results loaded", resultsReady);
            AddUntilStep("hud health graph loaded", () => hudHealthGraph()?.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any() == true);
            AddAssert("full health curve visible inside graph", () => TestSceneEzResultsHealthGraph.curveVisibleInside(hudHealthGraph()!));
        }

        [Test]
        public void TestStoredHealthGraphShowsWhenHitEventsAreMissing()
        {
            AddStep("save layout with health graph", saveLayoutWithHealthGraph);
            AddStep("push results with health graph only", () => pushResults(fullHealth: false, clearHitEvents: true, keepHealthGraph: true));
            AddUntilStep("results loaded", resultsReady);
            AddUntilStep("hud health graph loaded", () => hudHealthGraph()?.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any() == true);
            AddAssert("stored health curve visible inside graph", () => TestSceneEzResultsHealthGraph.curveVisibleInside(hudHealthGraph()!));
        }

        [Test]
        public void TestBackfilledHitEventsShowHealthCurveOnRealResults()
        {
            AddStep("save layout with health graph", saveLayoutWithHealthGraph);
            AddStep("push results without hit events or health", () => pushResults(fullHealth: false, clearHitEvents: true, keepHealthGraph: false));
            AddUntilStep("results loaded", resultsReady);
            AddAssert("preview is off", () => !resultsScreen.IsLayoutEditorPreview);
            AddUntilStep("empty score leaves health curve unloaded", () => hudHealthGraph() != null && hudHealthGraph()!.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any() == false);
            AddStep("backfill live score like cache", backfillCurrentScore);
            AddUntilStep("hud health graph loaded", () => hudHealthGraph()?.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any() == true);
            AddAssert("backfilled curve visible inside graph", () => TestSceneEzResultsHealthGraph.curveVisibleInside(hudHealthGraph()!));
        }

        [Test]
        public void TestLeavingAndReenteringRealResultsKeepsHealthCurve()
        {
            AddStep("save layout with health graph", saveLayoutWithHealthGraph);
            AddStep("push results with fluctuating health", () => pushResults(fullHealth: false, clearHitEvents: false));
            AddUntilStep("results loaded", resultsReady);
            AddUntilStep("hud health graph loaded", () => hudHealthGraph()?.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any() == true);
            AddAssert("curve visible before leaving", () => TestSceneEzResultsHealthGraph.curveVisibleInside(hudHealthGraph()!));
            AddStep("leave results", () => resultsScreen.Exit());
            AddUntilStep("left results", () => Game.ScreenStack.CurrentScreen is not EzSoloResultsScreenV2);
            AddStep("re-enter real results", () => Game.ScreenStack.Push(resultsScreen = new EzSoloResultsScreenV2(currentScore)));
            AddUntilStep("results reloaded", resultsReady);
            AddUntilStep("re-entered hud health graph loaded", () => hudHealthGraph()?.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any() == true);
            AddAssert("re-entered curve visible inside graph", () => TestSceneEzResultsHealthGraph.curveVisibleInside(hudHealthGraph()!));
        }

        private void saveLayoutWithHealthGraph()
        {
            store = Game.Dependencies.Get<EzConfigLayoutStore>();
            var layout = new SkinLayoutInfo();
            var page = new EzResultsV2Page
            {
                new EzResultsHealthGraph
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(420, 120),
                }
            };
            layout.Update(null, new[] { new SerialisedDrawableInfo(page) });
            store.Save(EzLayoutFiles.RESULTS, layout, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
        }

        private void pushResults(bool fullHealth, bool clearHitEvents, bool keepHealthGraph = false)
        {
            currentScore = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
            currentScore.BeatmapInfo = Game.Beatmap.Value.BeatmapInfo;
            currentScore.Ruleset = currentScore.BeatmapInfo.Ruleset;
            currentScore.HitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();

            for (int i = 0; i < 80; ++i)
                currentScore.HealthGraph.Add(new HealthValue(250 * i, fullHealth ? 1 : 1 - i / 160.0));

            if (clearHitEvents)
            {
                currentScore.HitEvents.Clear();

                if (!keepHealthGraph)
                    currentScore.HealthGraph.Clear();
            }

            Game.ScreenStack.Push(resultsScreen = new EzSoloResultsScreenV2(currentScore));
        }

        private bool resultsReady()
        {
            var layoutLayer = Game.ChildrenOfType<EzLayoutLayer>().SingleOrDefault();
            return resultsScreen.IsLoaded
                   && layoutLayer?.ResultsContainer?.ComponentsLoaded == true
                   && layoutLayer.ResultsContainer.Components.OfType<EzResultsV2Page>().Any();
        }

        private void backfillCurrentScore()
        {
            currentScore.HitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();

            for (int i = 0; i < 80; ++i)
                currentScore.HealthGraph.Add(new HealthValue(250 * i, 1 - i / 160.0));

            var field = typeof(SoloResultsScreenV2).GetField("score", BindingFlags.Instance | BindingFlags.NonPublic);
            var bindable = (Bindable<IScoreInfo>)field!.GetValue(resultsScreen)!;
            bindable.TriggerChange();
        }

        private EzResultsHealthGraph? hudHealthGraph()
            => Game.ChildrenOfType<EzResultsHealthGraph>().FirstOrDefault(graph => graph.FindClosestParent<EzLayoutContainer>() != null);

        private bool layoutLayerHasHealthGraph()
            => Game.ChildrenOfType<EzLayoutLayer>().SingleOrDefault()?.ResultsContainer?.ChildrenOfType<EzResultsHealthGraph>().Any() == true;
    }
}
