// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Edit.Components;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics.Sprites;
using osu.Game.Screens.Menu;
using osu.Game.Tests.Beatmaps.IO;
using osuTK.Input;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneEzResultsOffsetGraphEditorPath : OsuGameTestScene
    {
        private EzSkinEditorOverlay ezSkinEditor => Game.ChildrenOfType<EzSkinEditorOverlay>().Single();

        [Test]
        public void TestLibraryPlacesOffsetGraphWithUsableSizeAndContent()
        {
            AddStep("import editor beatmap", () => BeatmapImportHelper.LoadQuickOszIntoOsu(Game).WaitSafely());
            AddUntilStep("editor beatmap ready", () => !Game.Beatmap.IsDefault);
            AddUntilStep("main menu current", () => Game.ScreenStack.CurrentScreen is MainMenu);
            AddUntilStep("Ez editor overlay available", () => Game.ChildrenOfType<EzSkinEditorOverlay>().Any());
            AddStep("open Ez editor", () => ezSkinEditor.Toggle());
            AddUntilStep("editor workspace ready", () => ezSkinEditor.Workspace?.IsLoaded == true);
            AddStep("switch to results scene", () => ezSkinEditor.Workspace!.CurrentScene.Value = EzEditorSceneType.ResultsHud);
            AddUntilStep("results preview current", () => Game.ScreenStack.CurrentScreen is EzSoloResultsScreenV2 { IsLoaded: true });
            AddUntilStep("editor preview score has hit events", () => ((EzSoloResultsScreenV2)Game.ScreenStack.CurrentScreen).Score?.HitEvents.Count > 0);
            AddUntilStep("results layout loaded", resultsLayoutReady);
            AddUntilStep("library lists offset graph", () => offsetGraphLibraryButton() != null);
            AddAssert("library type is EzResultsOffsetGraph", () =>
                EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.ResultsHud, typeof(EzResultsOffsetGraph))
                && !EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.ResultsHud, typeof(EzResultsV2OffsetGraph))
                && offsetGraphLibraryButton()!.ChildrenOfType<OsuSpriteText>().Any(text => text.Text.ToString() == nameof(EzResultsOffsetGraph)));
            AddStep("select offset graph library group", selectOffsetGraphLibraryGroup);
            AddStep("click offset graph library button", clickOffsetGraphLibraryButton);
            AddUntilStep("offset graph placed on layout", () => hudOffsetGraph() != null);
            AddAssert("placed type is EzResultsOffsetGraph", () => hudOffsetGraph()!.GetType() == typeof(EzResultsOffsetGraph));
            AddUntilStep("placed graph loaded", () => hudOffsetGraph()!.IsLoaded);
            AddAssert("placed graph has usable size", () => offsetGraphHasUsableSize(hudOffsetGraph()!));
            AddUntilStep("editor offset scatter loaded", () => hudOffsetGraph()?.ChildrenOfType<GirdPoints>().Any() == true);
            AddAssert("editor offset graph complete inside host", () => offsetGraphComplete(hudOffsetGraph()!));
            AddStep("close Ez editor", () => ezSkinEditor.Toggle());
            AddUntilStep("editor closed", () => ezSkinEditor.State.Value == Visibility.Hidden);
        }

        private bool resultsLayoutReady()
        {
            var layoutLayer = Game.ChildrenOfType<EzLayoutLayer>().SingleOrDefault();
            return layoutLayer?.ResultsContainer?.ComponentsLoaded == true
                   && layoutLayer.ResultsContainer.Components.OfType<EzResultsV2Page>().Any();
        }

        private EzButton? offsetGraphLibraryButton()
            => ezSkinEditor.Workspace?.ChildrenOfType<EzButton>()
                           .FirstOrDefault(button => button.ChildrenOfType<OsuSpriteText>()
                                                           .Any(text => text.Text.ToString() == nameof(EzResultsOffsetGraph)));

        private void selectOffsetGraphLibraryGroup()
        {
            var workspace = ezSkinEditor.Workspace!;
            var library = workspace.ChildrenOfType<EzSkinEditorComponentLibrarySection>()
                                   .First(section => section.ChildrenOfType<OsuSpriteText>()
                                                            .Any(text => text.Text.ToString() == nameof(EzResultsOffsetGraph)));
            workspace.ChildrenOfType<EzSkinEditorSidebar>().Single().SelectSidebarGroup(library);
        }

        private void clickOffsetGraphLibraryButton()
        {
            var button = offsetGraphLibraryButton()!;
            InputManager.MoveMouseTo(button);
            InputManager.Click(MouseButton.Left);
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
