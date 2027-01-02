// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Screens.Menu;
using osu.Game.Tests.Visual;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.Tests
{
    public partial class TestSceneBmsDedicatedSongSelectFilterPopup : OsuGameTestScene
    {
        private BmsDedicatedSongSelect screen = null!;
        private string library = string.Empty;

        [Test]
        public void TestFilterPopupDrawsAboveSongSelectHud()
        {
            openScreen();

            moveMouseToAndClick("filter button", () => (Drawable)screen.ChildrenOfType<Drawable>()
                                                                       .OfType<IHasTooltip>()
                                                                       .First(d => d.TooltipText == BmsStrings.SONG_SELECT_FILTER_POPUP_TOOLTIP));

            AddUntilStep("filter popup visible", () =>
            {
                var popup = screen.ChildrenOfType<BmsClassificationFilterPopup>().SingleOrDefault();
                return popup?.State.Value == Visibility.Visible && popup.Alpha > 0.9f;
            });

            AddAssert("popup is hosted above the HUD layer", () =>
            {
                var popup = screen.ChildrenOfType<BmsClassificationFilterPopup>().Single();
                var hud = screen.SongSelectHudContainer!;
                var shell = screen.ChildrenOfType<BmsSongSelectShell>().Single();

                if (popup.Parent is not Container<Drawable> root || !ReferenceEquals(hud.Parent, root))
                    return false;

                bool sawHud = false;

                foreach (var child in root.Children)
                {
                    if (ReferenceEquals(child, hud))
                        sawHud = true;

                    if (ReferenceEquals(child, popup))
                        return sawHud && !isUnder(popup, shell);
                }

                return false;
            });

            AddStep("move mouse to popup centre", () =>
                InputManager.MoveMouseTo(screen.ChildrenOfType<BmsClassificationFilterPopup>().Single().ScreenSpaceDrawQuad.Centre));

            AddUntilStep("popup receives input at screen centre", () =>
            {
                var popup = screen.ChildrenOfType<BmsClassificationFilterPopup>().Single();
                return InputManager.HoveredDrawables.Any(d => isUnder(d, popup));
            });
        }

        [Test]
        public void TestEscapeClosesDifficultyTablePopupBeforeExitingSongSelect()
        {
            openScreen();

            moveMouseToAndClick("difficulty table button", () => (Drawable)screen.ChildrenOfType<Drawable>()
                                                                                 .OfType<IHasTooltip>()
                                                                                 .First(d => d.TooltipText == BmsStrings.SONG_SELECT_TABLE_POPUP_TOOLTIP));

            AddUntilStep("difficulty table popup visible", () =>
                screen.ChildrenOfType<BmsDifficultyTableSettingsPopup>().Single().State.Value == Visibility.Visible);

            moveMouseToAndClick("add URL button", () => (Drawable)screen.ChildrenOfType<BmsDifficultyTableSettingsPopup>().Single()
                                                                        .ChildrenOfType<Drawable>()
                                                                        .OfType<IHasTooltip>()
                                                                        .First(d => d.TooltipText == BmsStrings.SONG_SELECT_TABLE_ADD_URL_TOOLTIP));

            moveMouseToAndClick("URL text box", () => screen.ChildrenOfType<BmsDifficultyTableSettingsPopup>().Single()
                                                            .ChildrenOfType<TextBox>()
                                                            .Single());

            AddUntilStep("URL prompt visible", () =>
            {
                var popup = screen.ChildrenOfType<BmsDifficultyTableSettingsPopup>().Single();
                return popup.ChildrenOfType<VisibilityContainer>()
                            .Any(container => !ReferenceEquals(container, popup) && container.State.Value == Visibility.Visible);
            });

            AddStep("press escape", () => InputManager.Key(Key.Escape));
            AddUntilStep("URL prompt closes first", () =>
            {
                var popup = screen.ChildrenOfType<BmsDifficultyTableSettingsPopup>().Single();
                return popup.State.Value == Visibility.Visible
                       && popup.ChildrenOfType<VisibilityContainer>()
                               .All(container => ReferenceEquals(container, popup) || container.State.Value == Visibility.Hidden);
            });
            AddAssert("song select remains open with table popup", () => screen.IsCurrentScreen());

            AddStep("press escape to close table popup", () => InputManager.Key(Key.Escape));
            AddUntilStep("difficulty table popup closes", () =>
                screen.ChildrenOfType<BmsDifficultyTableSettingsPopup>().Single().State.Value == Visibility.Hidden);
            AddAssert("song select still remains open", () => screen.IsCurrentScreen());

            AddStep("press escape to exit song select", () => InputManager.Key(Key.Escape));
            AddUntilStep("return to main menu", () => Game.ScreenStack.CurrentScreen is MainMenu);
        }

        private void openScreen()
        {
            AddUntilStep("wait for main menu", () => Game.ScreenStack.CurrentScreen is MainMenu { IsLoaded: true });
            AddStep("prepare library and open dedicated song select", () =>
            {
                Game.Ruleset.Value = new BMSRuleset().RulesetInfo;
                library = Game.Storage.GetFullPath($"filter-popup-library-{Guid.NewGuid():N}");
                Directory.CreateDirectory(library);
                File.WriteAllText(Path.Combine(library, "chart.bms"), "#TITLE Filter chart\n#ARTIST Test\n#BPM 120\n#PLAYLEVEL 1\n#WAV01 kick.wav\n#00111:0100\n");

                var manager = BMSBeatmapManager.GetShared(Game.Storage);
                manager.SetRootPaths(new[] { library });
                manager.ScanLibraryAsync(library).GetAwaiter().GetResult();

                var cache = (IRulesetConfigCache)Game.Dependencies.Get(typeof(IRulesetConfigCache));

                if (cache.GetConfigFor(new BMSRuleset()) is BMSRulesetConfigManager config)
                    config.PersistLibraryPaths(new[] { library });
                else
                    Assert.Fail("BMS configuration is unavailable.");

                Game.ScreenStack.Push(screen = new BmsDedicatedSongSelect());
            });
            AddUntilStep("wait for dedicated song select", () =>
                screen.IsLoaded && screen.IsCurrentScreen()
                                && screen.SongSelectHudContainer?.ComponentsLoaded == true
                                && screen.ChildrenOfType<BmsSongHeaderHudComponent>().Any(c => c.IsLoaded));
            AddWaitStep("wait for HUD regions", 5);
        }

        private void moveMouseToAndClick(string targetDescription, Func<Drawable> getTarget)
        {
            Drawable? target = null;

            AddStep($"move mouse to {targetDescription}", () =>
            {
                Drawable drawable = getTarget();
                target = drawable;
                InputManager.MoveMouseTo(drawable);
            });

            AddUntilStep($"wait for {targetDescription} hover", () =>
                target != null && InputManager.HoveredDrawables.Any(drawable => isUnder(drawable, target)));

            AddStep($"click {targetDescription}", () => InputManager.Click(MouseButton.Left));
        }

        private static bool isUnder(Drawable drawable, Drawable ancestor)
        {
            for (Drawable? current = drawable; current != null; current = current.Parent)
            {
                if (ReferenceEquals(current, ancestor))
                    return true;
            }

            return false;
        }
    }
}
