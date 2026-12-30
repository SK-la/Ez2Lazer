// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Containers;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Edit.Components;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.SongSelect;
using osu.Game.Screens.Menu;
using osu.Game.Skinning;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.BMS.Tests
{
    public partial class TestSceneBmsDedicatedSongSelectHudIsolationAndLibrary : OsuGameTestScene
    {
        private BmsDedicatedSongSelect dedicatedScreen = null!;
        private BmsSoloSongSelect soloScreen = null!;

        [Test]
        public void TestEzSkinEditorLibraryAndIsolationOnDedicatedSongSelect()
        {
            openDedicatedSongSelect();

            AddUntilStep("EzSkinEditorOverlay available", () => Game.ChildrenOfType<EzSkinEditorOverlay>().Any());
            AddStep("open EzSkinEditorOverlay", () =>
            {
                var overlay = Game.ChildrenOfType<EzSkinEditorOverlay>().Single();
                overlay.Toggle();
            });

            AddUntilStep("EzSkinEditorScreen loaded and bound to dedicated song select", () =>
            {
                var editor = Game.ChildrenOfType<EzSkinEditorScreen>().FirstOrDefault();
                var hudLayer = editor?.ChildrenOfType<EzSkinEditorHudLayer>().FirstOrDefault();
                return editor?.IsLoaded == true
                       && hudLayer != null
                       && ReferenceEquals(hudLayer.ActiveTarget, dedicatedScreen.SongSelectHudContainer);
            });

            AddUntilStep("all visible standard HUD previews are loaded and renderable under BMS ruleset", () =>
            {
                var editor = Game.ChildrenOfType<EzSkinEditorScreen>().Single();
                var buttons = editor.ChildrenOfType<EzSkinEditorComponentLibrarySection>()
                                    .Where(s => s.SectionVisible.Value)
                                    .SelectMany(s => s.ChildrenOfType<EzButton>())
                                    .ToArray();

                return buttons.Length > 0
                       && buttons.All(hasLoadedPreview)
                       && buttons.Any(hasLoadedNonZeroPreview);
            });
            verifyEzEditorRemoveReappearAndReAdd<BmsSongListHudComponent>("EzHud");

            AddStep("switch EzSkinEditor active layer to SkinHud", () =>
            {
                var sceneBar = Game.ChildrenOfType<EzSkinEditorScreen>().Single()
                                   .ChildrenOfType<EzSkinEditorSceneBar>().Single();
                sceneBar.ActiveLayer.Value = EzHUDLayer.SkinHud;
            });

            AddAssert("SkinHud layer still targets dedicated song select container", () =>
            {
                var hudLayer = Game.ChildrenOfType<EzSkinEditorScreen>().Single()
                                   .ChildrenOfType<EzSkinEditorHudLayer>().Single();
                return ReferenceEquals(hudLayer.ActiveTarget, dedicatedScreen.SongSelectHudContainer);
            });

            verifyEzEditorRemoveReappearAndReAdd<BmsSearchHudComponent>("SkinHud");

            AddStep("persist EzSkinEditor layouts", () =>
            {
                var hudLayer = Game.ChildrenOfType<EzSkinEditorScreen>().Single()
                                   .ChildrenOfType<EzSkinEditorHudLayer>().Single();
                hudLayer.PersistAllLayouts();
            });

            AddAssert("skin SongSelect layout has no BMS dedicated HUD components", () => !skinSongSelectContainsDedicatedComponents());

            AddStep("close EzSkinEditorOverlay", () =>
            {
                var overlay = Game.ChildrenOfType<EzSkinEditorOverlay>().Single();
                overlay.Hide();
            });
        }

        [Test]
        public void TestOfficialSkinEditorLibraryAndIsolationBetweenDedicatedAndSolo()
        {
            openDedicatedSongSelect();

            AddStep("open official SkinEditorOverlay", () =>
            {
                var overlay = Game.Dependencies.Get<SkinEditorOverlay>();
                overlay.ToggleVisibility();
            });

            AddUntilStep("official SkinEditor loaded with toolbox", () =>
            {
                var editor = Game.ChildrenOfType<SkinEditor>().FirstOrDefault();
                return editor?.IsLoaded == true && editor.ChildrenOfType<SkinComponentToolbox>().Any();
            });

            AddStep("remove BmsSongListHudComponent from dedicated container", () =>
            {
                var target = dedicatedScreen.SongSelectHudContainer!;
                var existing = target.Components.OfType<BmsSongListHudComponent>().Single();
                target.Remove(existing, true);
            });

            AddUntilStep("BmsSongListHudComponent reappears in official toolbox with centered non-blank preview", () =>
            {
                var editor = Game.ChildrenOfType<SkinEditor>().Single();
                var button = editor.ChildrenOfType<SkinComponentToolbox.ToolboxComponentButton>()
                                   .FirstOrDefault(b => b.ChildrenOfType<BmsSongListHudComponent>().Any());
                if (button == null)
                    return false;

                var preview = button.ChildrenOfType<BmsSongListHudComponent>().Single();
                return preview.Position == Vector2.Zero && preview.DrawWidth > 0 && preview.DrawHeight > 0;
            });

            AddStep("re-add BmsSongListHudComponent via official toolbox", () =>
            {
                var editor = Game.ChildrenOfType<SkinEditor>().Single();
                var button = editor.ChildrenOfType<SkinComponentToolbox.ToolboxComponentButton>()
                                   .First(b => b.ChildrenOfType<BmsSongListHudComponent>().Any());
                button.RequestPlacement?.Invoke(typeof(BmsSongListHudComponent));
            });

            AddUntilStep("BmsSongListHudComponent restored in dedicated container", () =>
                dedicatedScreen.SongSelectHudContainer!.Components.OfType<BmsSongListHudComponent>().Count() == 1);

            AddStep("save official SkinEditor layout and close overlay", () =>
            {
                var editor = Game.ChildrenOfType<SkinEditor>().Single();
                editor.Save(false);
                Game.Dependencies.Get<SkinEditorOverlay>().Hide();
            });

            AddAssert("skin SongSelect layout has no BMS dedicated HUD components after official save",
                () => !skinSongSelectContainsDedicatedComponents());

            AddStep("exit dedicated song select and open BmsSoloSongSelect", () =>
            {
                dedicatedScreen.Exit();
            });
            AddUntilStep("returned to main menu", () => Game.ScreenStack.CurrentScreen is MainMenu { IsLoaded: true });

            AddStep("push BmsSoloSongSelect", () =>
            {
                Game.ScreenStack.Push(soloScreen = new BmsSoloSongSelect());
            });
            AddUntilStep("BmsSoloSongSelect loaded", () => soloScreen.IsLoaded && soloScreen.IsCurrentScreen());

            AddAssert("BmsSoloSongSelect has no BMS dedicated HUD components", () =>
                !soloScreen.ChildrenOfType<BmsDedicatedHudRegionComponent>().Any());

            AddStep("simulate polluted skin container hosting BmsSongListHudComponent inside solo song select", () =>
            {
                var soloContainer = soloScreen.ChildrenOfType<SkinnableContainer>()
                                              .First(c => c is not EzLayoutContainer && c.Lookup.Lookup == GlobalSkinnableContainers.SongSelect);
                soloContainer.Add(new BmsSongListHudComponent());
            });
            AddWaitStep("wait for polluted component update", 3);
            AddAssert("polluted BmsDedicatedHudRegionComponent stays invisible inside solo song select", () =>
            {
                var stray = soloScreen.ChildrenOfType<BmsSongListHudComponent>().Single();
                return !stray.ChildrenOfType<OsuSpriteText>().Any();
            });

            AddStep("clean up stray component and return to dedicated song select", () =>
            {
                var soloContainer = soloScreen.ChildrenOfType<SkinnableContainer>()
                                              .First(c => c is not EzLayoutContainer && c.Lookup.Lookup == GlobalSkinnableContainers.SongSelect);
                var stray = soloContainer.Components.OfType<BmsSongListHudComponent>().Single();
                soloContainer.Remove(stray, true);
                soloScreen.Exit();
            });
            AddUntilStep("returned to main menu again", () => Game.ScreenStack.CurrentScreen is MainMenu { IsLoaded: true });

            AddStep("re-open BmsDedicatedSongSelect", () =>
            {
                Game.ScreenStack.Push(dedicatedScreen = new BmsDedicatedSongSelect());
            });
            AddUntilStep("dedicated song select still loads all 9 dedicated HUD components", () =>
                dedicatedScreen.IsLoaded
                && dedicatedScreen.SongSelectHudContainer?.ComponentsLoaded == true
                && dedicatedScreen.SongSelectHudContainer.Components.OfType<BmsDedicatedHudRegionComponent>().Count() == 9);
        }

        private void openDedicatedSongSelect()
        {
            AddUntilStep("wait for main menu", () => Game.ScreenStack.CurrentScreen is MainMenu { IsLoaded: true });
            AddStep("select BMS ruleset and push BmsDedicatedSongSelect", () =>
            {
                Game.Ruleset.Value = new BMSRuleset().RulesetInfo;
                Game.ScreenStack.Push(dedicatedScreen = new BmsDedicatedSongSelect());
            });
            AddUntilStep("wait for dedicated song select HUD loaded", () =>
                dedicatedScreen.IsLoaded
                && dedicatedScreen.IsCurrentScreen()
                && dedicatedScreen.SongSelectHudContainer?.ComponentsLoaded == true
                && dedicatedScreen.SongSelectHudContainer.Components.OfType<BmsDedicatedHudRegionComponent>().Count() == 9);
            AddWaitStep("wait for HUD regions", 3);
        }

        private void verifyEzEditorRemoveReappearAndReAdd<TComponent>(string layerLabel)
            where TComponent : BmsDedicatedHudRegionComponent
        {
            AddStep($"[{layerLabel}] remove {typeof(TComponent).Name} from dedicated container", () =>
            {
                var target = dedicatedScreen.SongSelectHudContainer!;
                var existing = target.Components.OfType<TComponent>().Single();
                target.Remove(existing, true);
            });

            AddUntilStep($"[{layerLabel}] {typeof(TComponent).Name} reappears in visible library section with centered non-blank preview", () =>
            {
                var editor = Game.ChildrenOfType<EzSkinEditorScreen>().Single();
                var preview = editor.ChildrenOfType<EzSkinEditorComponentLibrarySection>()
                                    .Where(s => s.SectionVisible.Value)
                                    .SelectMany(s => s.ChildrenOfType<TComponent>())
                                    .FirstOrDefault();
                return preview != null && preview.Position == Vector2.Zero && preview.DrawWidth > 0 && preview.DrawHeight > 0;
            });

            AddStep($"[{layerLabel}] re-add {typeof(TComponent).Name} via hudLayer", () =>
            {
                var hudLayer = Game.ChildrenOfType<EzSkinEditorScreen>().Single()
                                   .ChildrenOfType<EzSkinEditorHudLayer>().Single();
                Assert.That(hudLayer.TryPlaceComponent(typeof(TComponent)), Is.True);
            });

            AddUntilStep($"[{layerLabel}] {typeof(TComponent).Name} restored in dedicated container", () =>
                dedicatedScreen.SongSelectHudContainer!.Components.OfType<TComponent>().Count() == 1);
        }

        private bool skinSongSelectContainsDedicatedComponents()
        {
            var skins = Game.Dependencies.Get<SkinManager>();

            if (!skins.CurrentSkin.Value.LayoutInfos.TryGetValue(GlobalSkinnableContainers.SongSelect, out var layoutInfo))
                return false;

            var dedicatedTypes = dedicatedScreen.SongSelectHudComponentTypes;
            return layoutInfo.AllDrawables.Any(d => dedicatedTypes.Contains(d.Type));
        }

        private static bool hasLoadedPreview(EzButton button)
        {
            var previewContainer = button.ChildrenOfType<Container>()
                                         .FirstOrDefault(c => c.GetType().Name == "DependencyBorrowingContainer");
            return previewContainer != null && previewContainer.Children.Count > 0;
        }

        private static bool hasLoadedNonZeroPreview(EzButton button)
        {
            var previewContainer = button.ChildrenOfType<Container>()
                                         .FirstOrDefault(c => c.GetType().Name == "DependencyBorrowingContainer");
            return previewContainer != null
                   && previewContainer.Children.Count > 0
                   && previewContainer.Children[0].DrawWidth > 0
                   && previewContainer.Children[0].DrawHeight > 0;
        }
    }
}
