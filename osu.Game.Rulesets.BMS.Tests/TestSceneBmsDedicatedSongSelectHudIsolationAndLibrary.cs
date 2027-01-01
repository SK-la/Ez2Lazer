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
                var overlay = Game.Dependencies.Get<EzSkinEditorOverlay>();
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
                var overlay = Game.Dependencies.Get<EzSkinEditorOverlay>();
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
            AddUntilStep("polluted BmsDedicatedHudRegionComponent auto-removes from solo skin container", () =>
            {
                var soloContainer = soloScreen.ChildrenOfType<SkinnableContainer>()
                                              .First(c => c is not EzLayoutContainer && c.Lookup.Lookup == GlobalSkinnableContainers.SongSelect);
                return !soloContainer.Components.OfType<BmsDedicatedHudRegionComponent>().Any()
                       && !soloScreen.ChildrenOfType<BmsDedicatedHudRegionComponent>().Any();
            });

            AddStep("open EzSkinEditorOverlay on solo song select and activate SkinHud layer", () =>
            {
                Game.Dependencies.Get<EzSkinEditorOverlay>().Show();
            });
            AddUntilStep("EzSkinEditorScreen ready on solo song select", () =>
                Game.ChildrenOfType<EzSkinEditorScreen>().SingleOrDefault()?.IsLoaded == true);
            AddStep("select SkinHud layer on solo song select", () =>
            {
                var editor = Game.ChildrenOfType<EzSkinEditorScreen>().Single();
                editor.ChildrenOfType<EzSkinEditorSceneBar>().Single().ActiveLayer.Value = EzHUDLayer.SkinHud;
            });
            AddWaitStep("wait for solo SkinHud blueprints", 3);
            AddAssert("solo SkinHud layer has no BMS dedicated HUD blueprints", () =>
            {
                var editor = Game.ChildrenOfType<EzSkinEditorScreen>().Single();
                return !editor.ChildrenOfType<EzSkinEditorHudBlueprintContainer>()
                              .SelectMany(b => b.ChildrenOfType<SkinBlueprint>())
                              .Any(bp => bp.Item is BmsDedicatedHudRegionComponent);
            });

            AddStep("close EzSkinEditorOverlay on solo song select", () =>
            {
                Game.Dependencies.Get<EzSkinEditorOverlay>().Hide();
            });
            AddUntilStep("EzSkinEditorOverlay hidden", () =>
                Game.Dependencies.Get<EzSkinEditorOverlay>().State.Value == Visibility.Hidden);
            AddStep("return to main menu", () => Game.ChildrenOfType<MainMenu>().Single().MakeCurrent());
            AddUntilStep("returned to main menu again", () => Game.ScreenStack.CurrentScreen is MainMenu { IsLoaded: true });

            AddStep("re-open BmsDedicatedSongSelect", () =>
            {
                Game.ScreenStack.Push(dedicatedScreen = new BmsDedicatedSongSelect());
            });
            AddUntilStep("dedicated song select still loads all 8 default dedicated HUD components", () =>
                dedicatedScreen.IsLoaded
                && dedicatedScreen.SongSelectHudContainer?.ComponentsLoaded == true
                && dedicatedScreen.SongSelectHudContainer.Components.OfType<BmsDedicatedHudRegionComponent>().Count() == 8);
        }

        [Test]
        public void TestRemovedScoreLeaderboardHudDoesNotStayFixedInShellAndCanBeReAdded()
        {
            openDedicatedSongSelect();

            AddStep("add optional leaderboard to dedicated song select", () =>
            {
                dedicatedScreen.SongSelectHudContainer!.Add(new BmsScoreLeaderboardHudComponent());
            });
            AddUntilStep("optional leaderboard hosts its panel", () =>
                dedicatedScreen.SongSelectHudContainer!.Components.OfType<BmsScoreLeaderboardHudComponent>().SingleOrDefault()
                    ?.ChildrenOfType<BmsScoreLeaderboardPanel>().Any() == true);

            AddStep("remove BmsScoreLeaderboardHudComponent and persist dedicated layout", () =>
            {
                var target = dedicatedScreen.SongSelectHudContainer!;
                var leaderboardHud = target.Components.OfType<BmsScoreLeaderboardHudComponent>().Single();
                target.Remove(leaderboardHud, true);
                target.Store.Capture(target);
                target.Store.FlushPending(target.LayoutFile);
            });

            AddStep("exit and re-open BmsDedicatedSongSelect", () => dedicatedScreen.Exit());
            AddUntilStep("returned to main menu", () => Game.ScreenStack.CurrentScreen is MainMenu { IsLoaded: true });

            AddStep("push BmsDedicatedSongSelect with saved layout missing leaderboard", () =>
                Game.ScreenStack.Push(dedicatedScreen = new BmsDedicatedSongSelect()));
            // Wait only for the screen and its HUD to finish loading; the behaviour under test is
            // asserted below (the removed leaderboard must not stay, and it can be re-added).
            AddUntilStep("dedicated song select reloaded with saved layout", () =>
                dedicatedScreen.IsLoaded
                && dedicatedScreen.IsCurrentScreen()
                && dedicatedScreen.SongSelectHudContainer?.ComponentsLoaded == true);
            AddWaitStep("wait for HUD region attachment", 3);

            AddAssert("removed leaderboard panel does not stay fixed in shell", () =>
                !dedicatedScreen.ChildrenOfType<BmsScoreLeaderboardPanel>().Any());
            AddAssert("score data panel remains hosted inside BmsScoreDataHudComponent", () =>
                dedicatedScreen.SongSelectHudContainer!.Components.OfType<BmsScoreDataHudComponent>()
                               .Single().ChildrenOfType<BmsScoreDataPanel>().Any());

            AddStep("open EzSkinEditorOverlay to re-add BmsScoreLeaderboardHudComponent", () =>
                Game.Dependencies.Get<EzSkinEditorOverlay>().Show());
            AddUntilStep("EzSkinEditorScreen ready", () =>
                Game.ChildrenOfType<EzSkinEditorScreen>().SingleOrDefault()?.IsLoaded == true);

            AddStep("re-add BmsScoreLeaderboardHudComponent via hudLayer", () =>
            {
                var hudLayer = Game.ChildrenOfType<EzSkinEditorScreen>().Single()
                                   .ChildrenOfType<EzSkinEditorHudLayer>().Single();
                Assert.That(hudLayer.TryPlaceComponent(typeof(BmsScoreLeaderboardHudComponent)), Is.True);
            });

            AddUntilStep("leaderboard HUD component hosts panel and has editable blueprint", () =>
            {
                var editor = Game.ChildrenOfType<EzSkinEditorScreen>().Single();
                var hud = dedicatedScreen.SongSelectHudContainer!.Components.OfType<BmsScoreLeaderboardHudComponent>().SingleOrDefault();
                return hud != null
                       && hud.ChildrenOfType<BmsScoreLeaderboardPanel>().Any()
                       && editor.ChildrenOfType<EzSkinEditorHudBlueprintContainer>()
                                .SelectMany(b => b.ChildrenOfType<SkinBlueprint>())
                                .Any(bp => ReferenceEquals(bp.Item, hud));
            });

            AddStep("persist restored layout and close editor", () =>
            {
                var hudLayer = Game.ChildrenOfType<EzSkinEditorScreen>().Single()
                                   .ChildrenOfType<EzSkinEditorHudLayer>().Single();
                hudLayer.PersistAllLayouts();
                Game.Dependencies.Get<EzSkinEditorOverlay>().Hide();
            });
        }

        [Test]
        public void TestRealUiDeleteAndReAddInBothEditorsAfterSoloSwitch()
        {
            AddUntilStep("wait for main menu", () => Game.ScreenStack.CurrentScreen is MainMenu { IsLoaded: true });
            AddStep("select BMS ruleset and push BmsSoloSongSelect first", () =>
            {
                Game.Ruleset.Value = new BMSRuleset().RulesetInfo;
                Game.ScreenStack.Push(soloScreen = new BmsSoloSongSelect());
            });
            AddUntilStep("BmsSoloSongSelect loaded", () => soloScreen.IsLoaded && soloScreen.IsCurrentScreen());

            AddStep("open and close official SkinEditorOverlay on BmsSoloSongSelect", () =>
                Game.Dependencies.Get<SkinEditorOverlay>().ToggleVisibility());
            AddUntilStep("official SkinEditor loaded on solo song select", () =>
                Game.ChildrenOfType<SkinEditor>().FirstOrDefault()?.IsLoaded == true);
            AddStep("close official SkinEditorOverlay on solo song select", () =>
                Game.Dependencies.Get<SkinEditorOverlay>().Hide());

            AddStep("exit BmsSoloSongSelect and push BmsDedicatedSongSelect", () => soloScreen.Exit());
            AddUntilStep("returned to main menu", () => Game.ScreenStack.CurrentScreen is MainMenu { IsLoaded: true });
            AddStep("push BmsDedicatedSongSelect", () =>
                Game.ScreenStack.Push(dedicatedScreen = new BmsDedicatedSongSelect()));
            AddUntilStep("dedicated song select loaded with 8 default BMS HUD components", () =>
                dedicatedScreen.IsLoaded
                && dedicatedScreen.IsCurrentScreen()
                && dedicatedScreen.SongSelectHudContainer?.ComponentsLoaded == true
                && dedicatedScreen.SongSelectHudContainer.Components.OfType<BmsDedicatedHudRegionComponent>().Count() == 8);
            AddWaitStep("wait for HUD regions", 3);

            AddStep("add optional leaderboard to dedicated song select", () =>
            {
                dedicatedScreen.SongSelectHudContainer!.Add(new BmsScoreLeaderboardHudComponent());
            });
            AddUntilStep("optional leaderboard hosts its panel", () =>
                dedicatedScreen.SongSelectHudContainer!.Components.OfType<BmsScoreLeaderboardHudComponent>().SingleOrDefault()
                    ?.ChildrenOfType<BmsScoreLeaderboardPanel>().Any() == true);

            // Official SkinEditorOverlay after same-lookup solo -> dedicated switch
            AddStep("open official SkinEditorOverlay on BmsDedicatedSongSelect", () =>
                Game.Dependencies.Get<SkinEditorOverlay>().ToggleVisibility());
            AddUntilStep("official SkinEditor rebound to dedicated song select", () =>
            {
                var editor = Game.ChildrenOfType<SkinEditor>().FirstOrDefault();
                return editor?.IsLoaded == true
                       && editor.ChildrenOfType<SkinBlueprint>().Any(bp => bp.Item is BmsScoreLeaderboardHudComponent);
            });

            AddStep("delete BmsScoreLeaderboardHudComponent via official SkinEditor.DeleteItems", () =>
            {
                var editor = Game.ChildrenOfType<SkinEditor>().Single();
                var comp = dedicatedScreen.SongSelectHudContainer!.Components.OfType<BmsScoreLeaderboardHudComponent>().Single();
                editor.DeleteItems(new ISerialisableDrawable[] { comp });
            });

            AddUntilStep("BmsScoreLeaderboardHudComponent visibly appears in official SkinComponentToolbox", () =>
            {
                var editor = Game.ChildrenOfType<SkinEditor>().Single();
                var button = editor.ChildrenOfType<SkinComponentToolbox.ToolboxComponentButton>()
                                   .FirstOrDefault(b => b.ChildrenOfType<BmsScoreLeaderboardHudComponent>().Any());
                return button != null
                       && button.IsPresent
                       && button.Alpha > 0
                       && button.DrawWidth > 0
                       && button.DrawHeight > 0;
            });

            AddStep("re-add BmsScoreLeaderboardHudComponent via official toolbox button", () =>
            {
                var editor = Game.ChildrenOfType<SkinEditor>().Single();
                var button = editor.ChildrenOfType<SkinComponentToolbox.ToolboxComponentButton>()
                                   .First(b => b.ChildrenOfType<BmsScoreLeaderboardHudComponent>().Any());
                button.RequestPlacement?.Invoke(typeof(BmsScoreLeaderboardHudComponent));
            });

            AddUntilStep("BmsScoreLeaderboardHudComponent restored via official SkinEditor", () =>
                dedicatedScreen.SongSelectHudContainer!.Components.OfType<BmsScoreLeaderboardHudComponent>().Count() == 1);

            AddStep("close official SkinEditorOverlay", () =>
                Game.Dependencies.Get<SkinEditorOverlay>().Hide());

            // EzSkinEditorOverlay real delete handler + Ez library section visibility + button click re-add
            AddStep("open EzSkinEditorOverlay on BmsDedicatedSongSelect", () =>
                Game.Dependencies.Get<EzSkinEditorOverlay>().Show());
            AddUntilStep("EzSkinEditorScreen ready and bound to dedicated song select", () =>
            {
                var editor = Game.ChildrenOfType<EzSkinEditorScreen>().FirstOrDefault();
                var hudLayer = editor?.ChildrenOfType<EzSkinEditorHudLayer>().FirstOrDefault();
                return editor?.IsLoaded == true
                       && hudLayer != null
                       && ReferenceEquals(hudLayer.ActiveTarget, dedicatedScreen.SongSelectHudContainer)
                       && editor.ChildrenOfType<EzSkinEditorHudSelectionHandler>().Any();
            });

            AddStep("delete BmsScoreLeaderboardHudComponent via EzSkinEditorHudSelectionHandler.DeleteTarget", () =>
            {
                var editor = Game.ChildrenOfType<EzSkinEditorScreen>().Single();
                var handler = editor.ChildrenOfType<EzSkinEditorHudSelectionHandler>().Single();
                var comp = dedicatedScreen.SongSelectHudContainer!.Components.OfType<BmsScoreLeaderboardHudComponent>().Single();
                handler.DeleteTarget!.Invoke(comp);
            });

            AddUntilStep("deleted BMS component appears visibly in Ez library section with non-zero button and preview", () =>
            {
                var editor = Game.ChildrenOfType<EzSkinEditorScreen>().Single();
                var ezSection = editor.ChildrenOfType<EzSkinEditorComponentLibrarySection>()
                                      .FirstOrDefault(s => s.SectionVisible.Value
                                                           && s.IsPresent
                                                           && s.Alpha > 0
                                                           && s.DrawWidth > 0
                                                           && s.DrawHeight > 0
                                                           && s.ChildrenOfType<BmsScoreLeaderboardHudComponent>().Any());
                if (ezSection == null)
                    return false;

                var button = ezSection.ChildrenOfType<EzButton>()
                                      .FirstOrDefault(b => b.ChildrenOfType<BmsScoreLeaderboardHudComponent>().Any());
                var preview = button?.ChildrenOfType<BmsScoreLeaderboardHudComponent>().SingleOrDefault();
                return button != null
                       && button.IsPresent
                       && button.Alpha > 0
                       && button.DrawWidth > 0
                       && button.DrawHeight > 0
                       && preview != null
                       && preview.DrawWidth > 0
                       && preview.DrawHeight > 0;
            });

            AddStep("click library button to re-add BmsScoreLeaderboardHudComponent", () =>
            {
                var editor = Game.ChildrenOfType<EzSkinEditorScreen>().Single();
                var button = editor.ChildrenOfType<EzSkinEditorComponentLibrarySection>()
                                   .SelectMany(s => s.ChildrenOfType<EzButton>())
                                   .First(b => b.ChildrenOfType<BmsScoreLeaderboardHudComponent>().Any());
                button.TriggerClick();
            });

            AddUntilStep("BmsScoreLeaderboardHudComponent restored and hosts leaderboard panel", () =>
            {
                var hud = dedicatedScreen.SongSelectHudContainer!.Components.OfType<BmsScoreLeaderboardHudComponent>().SingleOrDefault();
                return hud != null && hud.ChildrenOfType<BmsScoreLeaderboardPanel>().Any();
            });

            AddStep("close EzSkinEditorOverlay", () =>
                Game.Dependencies.Get<EzSkinEditorOverlay>().Hide());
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
                && dedicatedScreen.SongSelectHudContainer.Components.OfType<BmsDedicatedHudRegionComponent>().Count() == 8);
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
