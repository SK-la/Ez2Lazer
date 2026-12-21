// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;
using osu.Game.Screens.RankingV2;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual.Ranking;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneEzResultsOffsetGraphResultsPath : OsuGameTestScene
    {
        private EzSoloResultsScreenV2 resultsScreen = null!;
        private EzConfigLayoutStore store = null!;
        private ScoreInfo currentScore = null!;

        [Test]
        public void TestSavedLayoutShowsOsuOffsetGraphOnRealResults()
        {
            AddStep("save layout with offset graph", saveLayoutWithOffsetGraph);
            AddStep("push osu results", () => pushResults(mania: false, clearHitEvents: false));
            AddUntilStep("results loaded", resultsReady);
            AddUntilStep("hud offset scatter loaded", () => hudOffsetGraph()?.ChildrenOfType<GirdPoints>().Any() == true);
            AddAssert("preview is off", () => !resultsScreen.IsLayoutEditorPreview);
            AddAssert("osu offset graph has usable size", () => offsetGraphHasUsableSize(hudOffsetGraph()!));
            AddAssert("osu offset graph complete inside host", () => offsetGraphComplete(hudOffsetGraph()!));
        }

        [Test]
        public void TestSavedLayoutShowsManiaOffsetGraphOnRealResults()
        {
            AddStep("save layout with offset graph", saveLayoutWithOffsetGraph);
            AddStep("push mania results", () => pushResults(mania: true, clearHitEvents: false));
            AddUntilStep("results loaded", resultsReady);
            AddUntilStep("hud mania scatter loaded", () => hudOffsetGraph()?.ChildrenOfType<GirdPoints>().Any() == true);
            AddAssert("mania offset graph has usable size", () => offsetGraphHasUsableSize(hudOffsetGraph()!));
            AddAssert("mania offset graph complete inside host", () => offsetGraphComplete(hudOffsetGraph()!));
        }

        [Test]
        public void TestBackfilledHitEventsShowOffsetGraphOnRealResults()
        {
            AddStep("save layout with offset graph", saveLayoutWithOffsetGraph);
            AddStep("push results without hit events", () => pushResults(mania: false, clearHitEvents: true));
            AddUntilStep("results loaded", resultsReady);
            AddAssert("preview is off", () => !resultsScreen.IsLayoutEditorPreview);
            AddUntilStep("empty score leaves offset graph unloaded", () => hudOffsetGraph() != null && hudOffsetGraph()!.ChildrenOfType<EzScoreGraphBase>().Any() == false);
            AddStep("backfill live score like cache", backfillCurrentScore);
            AddUntilStep("hud offset scatter loaded", () => hudOffsetGraph()?.ChildrenOfType<GirdPoints>().Any() == true);
            AddAssert("backfilled offset graph has usable size", () => offsetGraphHasUsableSize(hudOffsetGraph()!));
            AddAssert("backfilled offset graph complete inside host", () => offsetGraphComplete(hudOffsetGraph()!));
        }

        [Test]
        public void TestBackfilledManiaHitEventsShowOffsetGraphOnRealResults()
        {
            AddStep("save layout with offset graph", saveLayoutWithOffsetGraph);
            AddStep("push mania results without hit events", () => pushResults(mania: true, clearHitEvents: true));
            AddUntilStep("results loaded", resultsReady);
            AddUntilStep("empty mania score leaves offset graph unloaded", () => hudOffsetGraph() != null && hudOffsetGraph()!.ChildrenOfType<EzScoreGraphBase>().Any() == false);
            AddStep("backfill live mania score like cache", backfillCurrentScore);
            AddUntilStep("hud mania scatter loaded", () => hudOffsetGraph()?.ChildrenOfType<GirdPoints>().Any() == true);
            AddAssert("backfilled mania offset graph has usable size", () => offsetGraphHasUsableSize(hudOffsetGraph()!));
            AddAssert("backfilled mania offset graph complete inside host", () => offsetGraphComplete(hudOffsetGraph()!));
        }

        [Test]
        public void TestZeroSizedSavedLayoutRecoversOffsetGraphOnRealResults()
        {
            AddStep("save zero-sized offset graph layout", saveZeroSizedOffsetGraphLayout);
            AddStep("push osu results", () => pushResults(mania: false, clearHitEvents: false));
            AddUntilStep("results loaded", resultsReady);
            AddUntilStep("hud offset scatter loaded", () => hudOffsetGraph()?.ChildrenOfType<GirdPoints>().Any() == true);
            AddAssert("zero-sized layout recovered usable size", () => offsetGraphHasUsableSize(hudOffsetGraph()!));
            AddAssert("recovered offset graph complete inside host", () => offsetGraphComplete(hudOffsetGraph()!));
        }

        private void saveLayoutWithOffsetGraph()
        {
            store = Game.Dependencies.Get<EzConfigLayoutStore>();
            var layout = new SkinLayoutInfo();
            var page = new EzResultsV2Page
            {
                new EzResultsOffsetGraph
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                }
            };
            layout.Update(null, new[] { new SerialisedDrawableInfo(page) });
            store.Save(EzLayoutFiles.RESULTS, layout, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
        }

        private void saveZeroSizedOffsetGraphLayout()
        {
            store = Game.Dependencies.Get<EzConfigLayoutStore>();
            var layout = new SkinLayoutInfo();
            var page = new EzResultsV2Page
            {
                new EzResultsOffsetGraph
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Width = 0,
                    Height = 0,
                }
            };
            layout.Update(null, new[] { new SerialisedDrawableInfo(page) });
            store.Save(EzLayoutFiles.RESULTS, layout, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
        }

        private void pushResults(bool mania, bool clearHitEvents)
        {
            var ruleset = mania ? new ManiaRuleset().RulesetInfo : new OsuRuleset().RulesetInfo;
            currentScore = TestResources.CreateTestScoreInfo(ruleset);
            currentScore.BeatmapInfo = Game.Beatmap.Value.BeatmapInfo;
            currentScore.Ruleset = ruleset;
            currentScore.HitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();

            if (clearHitEvents)
                currentScore.HitEvents.Clear();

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

            var cacheField = typeof(SoloResultsScreenV2).GetField("scoreDataCache", BindingFlags.Instance | BindingFlags.NonPublic);
            ((EzResultsScoreDataCache)cacheField!.GetValue(resultsScreen)!).NotifyBackfilled();
        }

        private EzResultsOffsetGraph? hudOffsetGraph()
            => Game.ChildrenOfType<EzResultsOffsetGraph>().FirstOrDefault(graph => graph.FindClosestParent<EzLayoutContainer>() != null);

        private static bool offsetGraphHasUsableSize(EzResultsOffsetGraph graph)
            => graph.DrawSize.X >= 200 && graph.DrawSize.Y >= 100;

        private static bool offsetGraphComplete(EzResultsOffsetGraph graph)
            => offsetGraphHasUsableSize(graph)
               && TestSceneEzResultsOffsetGraph.innerGraphFillsHost(graph)
               && TestSceneEzResultsOffsetGraph.judgementLinesInside(graph)
               && TestSceneEzResultsOffsetGraph.boundaryLabelsInside(graph)
               && TestSceneEzResultsOffsetGraph.scatterVisibleInside(graph);
    }
}
