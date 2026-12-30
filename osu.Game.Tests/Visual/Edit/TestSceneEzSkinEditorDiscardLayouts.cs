// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Edit.Components;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.Edit
{
    public partial class TestSceneEzSkinEditorDiscardLayouts : OsuGameTestScene
    {
        private EzSoloResultsScreenV2 resultsScreen = null!;
        private EzSkinEditorHudLayer hudLayer = null!;
        private EzLayoutLayer layoutLayer = null!;
        private EzConfigLayoutStore store = null!;

        [Test]
        public void TestDiscardPendingLayoutsDoesNotBlankEzV2Results()
        {
            AddStep("save ez v2 results layout", () =>
            {
                store = Game.Dependencies.Get<EzConfigLayoutStore>();
                var layout = new SkinLayoutInfo();
                var page = new EzResultsV2Page();
                page.Add(new ArgonScoreStatisticsGrid());
                layout.Update(null, new[] { new SerialisedDrawableInfo(page) });
                store.Save(EzLayoutFiles.RESULTS, layout, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
            });

            AddStep("push ez v2 results", () =>
            {
                var score = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
                Game.ScreenStack.Push(resultsScreen = new EzSoloResultsScreenV2(score));
            });
            AddUntilStep("results screen loaded", () => resultsScreen.IsLoaded);
            AddUntilStep("results layout loaded", () =>
            {
                var layer = Game.ChildrenOfType<EzLayoutLayer>().SingleOrDefault();
                if (layer == null)
                    return false;

                layoutLayer = layer;
                return layoutLayer.ResultsContainer?.ComponentsLoaded == true
                       && layoutLayer.ResultsContainer.Components.OfType<EzResultsV2Page>().Any();
            });

            AddStep("bind hud layer", () =>
            {
                Game.Add(hudLayer = new EzSkinEditorHudLayer());
            });
            AddUntilStep("hud loaded", () => hudLayer.IsLoaded);
            AddStep("apply results hud", () => hudLayer.Apply(EzEditorSceneType.ResultsHud, resultsScreen, layoutLayer, EzHUDLayer.EzHud));
            AddUntilStep("hud target ready", () => hudLayer.ActiveTarget?.ComponentsLoaded == true && hudLayer.ChangeHandler != null);

            AddStep("capture pending edit", () =>
            {
                var page = new EzResultsV2Page();
                page.Add(new ArgonTotalScorePanel());
                store.Capture(EzLayoutFiles.RESULTS, null, new[] { new SerialisedDrawableInfo(page) }, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
            });
            AddAssert("pending dirty", () => store.HasUnflushedChanges());

            AddStep("discard pending layouts", () => hudLayer.DiscardPendingLayouts());
            AddAssert("discard left store clean", () => !store.HasUnflushedChanges());
            AddAssert("discard did not write empty pending layout", () => resultsLayoutHasPages(store.Load(EzLayoutFiles.RESULTS)));

            AddUntilStep("results reloaded", () => layoutLayer.ResultsContainer?.ComponentsLoaded == true);
            AddAssert("store still clean after reload", () => !store.HasUnflushedChanges());
            AddAssert("loaded results still have pages", () => resultsLayoutHasPages(store.Load(EzLayoutFiles.RESULTS)));
            AddAssert("created container still has pages", () =>
            {
                var created = store.CreateComponentsContainer(EzLayoutFiles.RESULTS, null);
                return created.Children.OfType<EzResultsV2Page>().Any(page => page.Children.Count > 0);
            });
            AddAssert("live results still have pages", () =>
                layoutLayer.ResultsContainer!.Components.OfType<EzResultsV2Page>().Any(page => page.Children.Count > 0));

            AddStep("detach hud", () => hudLayer.DetachLiveTargets());
        }

        [Test]
        public void TestDiscardInterruptedByApplyStillPersistsLaterEdits()
        {
            prepareEzV2ResultsEditor();

            AddStep("capture pending edit", captureEditedPendingLayout);
            AddAssert("pending dirty", () => store.HasUnflushedChanges());

            AddStep("discard then reapply before reload finishes", () =>
            {
                hudLayer.DiscardPendingLayouts();
                hudLayer.Apply(EzEditorSceneType.ResultsHud, resultsScreen, layoutLayer, EzHUDLayer.EzHud);
            });
            AddAssert("discard left store clean", () => !store.HasUnflushedChanges());
            AddUntilStep("hud target ready after interrupted discard", hudTargetReady);
            AddAssert("store still clean after interrupted discard", () => !store.HasUnflushedChanges());

            AddStep("edit live page and persist", persistLiveEditedPage);
            AddAssert("later edit persisted after apply interrupt", () => store.HasUnflushedChanges());
            AddAssert("pending has later edit", pendingHasEditedPage);

            AddStep("detach hud", () => hudLayer.DetachLiveTargets());
        }

        [Test]
        public void TestDiscardInterruptedByLayoutTargetChangeStillPersistsLaterEdits()
        {
            prepareEzV2ResultsEditor();

            AddStep("capture pending edit", captureEditedPendingLayout);
            AddAssert("pending dirty", () => store.HasUnflushedChanges());

            AddStep("discard then leave results before reload finishes", () =>
            {
                hudLayer.DiscardPendingLayouts();
                resultsScreen.Exit();
            });
            AddUntilStep("left results", () => Game.ScreenStack.CurrentScreen is not EzSoloResultsScreenV2);
            AddAssert("discard left store clean", () => !store.HasUnflushedChanges());

            AddStep("push ez v2 results again", pushEzV2Results);
            AddUntilStep("results screen loaded", () => resultsScreen.IsLoaded);
            AddUntilStep("results layout loaded", resultsLayoutLoaded);
            AddStep("reapply results hud", () => hudLayer.Apply(EzEditorSceneType.ResultsHud, resultsScreen, layoutLayer, EzHUDLayer.EzHud));
            AddUntilStep("hud target ready after scene interrupt", hudTargetReady);

            AddStep("edit live page and persist", persistLiveEditedPage);
            AddAssert("later edit persisted after layout target interrupt", () => store.HasUnflushedChanges());
            AddAssert("pending has later edit", pendingHasEditedPage);

            AddStep("detach hud", () => hudLayer.DetachLiveTargets());
        }

        [Test]
        public void TestBackToBackDiscardsStillPersistLaterEdits()
        {
            prepareEzV2ResultsEditor();

            AddStep("capture pending edit", captureEditedPendingLayout);
            AddAssert("pending dirty", () => store.HasUnflushedChanges());

            AddStep("discard twice before reload finishes", () =>
            {
                hudLayer.DiscardPendingLayouts();
                hudLayer.DiscardPendingLayouts();
            });
            AddAssert("discard left store clean", () => !store.HasUnflushedChanges());
            AddUntilStep("hud target ready after back-to-back discard", hudTargetReady);
            AddAssert("store still clean after back-to-back discard", () => !store.HasUnflushedChanges());
            AddAssert("loaded results still have pages", () => resultsLayoutHasPages(store.Load(EzLayoutFiles.RESULTS)));

            AddStep("edit live page and persist", persistLiveEditedPage);
            AddAssert("later edit persisted after back-to-back discard", () => store.HasUnflushedChanges());
            AddAssert("pending has later edit", pendingHasEditedPage);

            AddStep("detach hud", () => hudLayer.DetachLiveTargets());
        }

        [Test]
        public void TestCaptureUnloadedResultsContainerIsNoOp()
        {
            AddStep("resolve store", () => store = Game.Dependencies.Get<EzConfigLayoutStore>());
            AddStep("save ez v2 results layout", () =>
            {
                var layout = new SkinLayoutInfo();
                var page = new EzResultsV2Page();
                page.Add(new ArgonScoreStatisticsGrid());
                layout.Update(null, new[] { new SerialisedDrawableInfo(page) });
                store.Save(EzLayoutFiles.RESULTS, layout, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
            });
            AddStep("capture unloaded container", () =>
            {
                var unloaded = new EzLayoutContainer(store, EzLayoutFiles.RESULTS, null);
                store.Capture(EzLayoutFiles.RESULTS, null, new[] { new SerialisedDrawableInfo(createEditedPage()) }, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
                Assert.That(unloaded.ComponentsLoaded, Is.False);
                store.Capture(unloaded);
            });
            AddAssert("pending edit kept", () =>
            {
                var loaded = store.Load(EzLayoutFiles.RESULTS);
                return loaded.TryGetDrawableInfo(null, out var infos)
                       && infos!.Any(info => info.Children.Any(child => child.Type == typeof(ArgonTotalScorePanel)));
            });
        }

        private void prepareEzV2ResultsEditor()
        {
            AddStep("save ez v2 results layout", () =>
            {
                store = Game.Dependencies.Get<EzConfigLayoutStore>();
                var layout = new SkinLayoutInfo();
                var page = new EzResultsV2Page();
                page.Add(new ArgonScoreStatisticsGrid());
                layout.Update(null, new[] { new SerialisedDrawableInfo(page) });
                store.Save(EzLayoutFiles.RESULTS, layout, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
            });

            AddStep("push ez v2 results", pushEzV2Results);
            AddUntilStep("results screen loaded", () => resultsScreen.IsLoaded);
            AddUntilStep("results layout loaded", resultsLayoutLoaded);

            AddStep("bind hud layer", () =>
            {
                foreach (var existing in Game.ChildrenOfType<EzSkinEditorHudLayer>().ToArray())
                    existing.Expire();

                Game.Add(hudLayer = new EzSkinEditorHudLayer());
            });
            AddUntilStep("hud loaded", () => hudLayer.IsLoaded);
            AddStep("apply results hud", () => hudLayer.Apply(EzEditorSceneType.ResultsHud, resultsScreen, layoutLayer, EzHUDLayer.EzHud));
            AddUntilStep("hud target ready", hudTargetReady);
        }

        private void pushEzV2Results()
        {
            var score = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
            Game.ScreenStack.Push(resultsScreen = new EzSoloResultsScreenV2(score));
        }

        private bool resultsLayoutLoaded()
        {
            var layer = Game.ChildrenOfType<EzLayoutLayer>().SingleOrDefault();
            if (layer == null)
                return false;

            layoutLayer = layer;
            return layoutLayer.ResultsContainer?.ComponentsLoaded == true
                   && layoutLayer.ResultsContainer.Components.OfType<EzResultsV2Page>().Any();
        }

        private bool hudTargetReady() => hudLayer.ActiveTarget?.ComponentsLoaded == true && hudLayer.ChangeHandler != null;

        private void captureEditedPendingLayout()
        {
            store.Capture(EzLayoutFiles.RESULTS, null, new[] { new SerialisedDrawableInfo(createEditedPage()) }, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
        }

        private void persistLiveEditedPage()
        {
            layoutLayer.ActiveResultsPage!.Add(new ArgonTotalScorePanel());
            hudLayer.PersistLayoutToCurrentSkin();
        }

        private bool pendingHasEditedPage()
        {
            var loaded = store.Load(EzLayoutFiles.RESULTS);
            return loaded.TryGetDrawableInfo(null, out var infos)
                   && infos!.Any(info => info.Children.Any(child => child.Type == typeof(ArgonTotalScorePanel)));
        }

        private static EzResultsV2Page createEditedPage()
        {
            var page = new EzResultsV2Page();
            page.Add(new ArgonTotalScorePanel());
            return page;
        }

        private static bool resultsLayoutHasPages(SkinLayoutInfo layout)
            => layout.TryGetDrawableInfo(null, out var infos) && infos!.Any(info => info.Type == typeof(EzResultsV2Page) && info.Children.Count > 0);
    }
}
