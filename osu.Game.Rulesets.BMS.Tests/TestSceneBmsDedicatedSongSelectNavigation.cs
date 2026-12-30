// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Screens.Menu;
using osu.Game.Tests.Visual;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.Tests
{
    public partial class TestSceneBmsDedicatedSongSelectNavigation : OsuGameTestScene
    {
        private BmsDedicatedSongSelect screen = null!;
        private string library = string.Empty;

        private BmsSongSelectNavigator navigator => getScreenField<BmsSongSelectNavigator>(nameof(navigator));
        private TextBox searchTextBox => getScreenField<TextBox>(nameof(searchTextBox));

        [Test]
        public void TestLeftAndRightNavigateParentAndChildLevels()
        {
            openScreen();

            AddStep("select library root in source pane", () =>
            {
                navigator.FocusSource();
                int index = navigator.SourceBars.ToList().FindIndex(b => b is BmsFolderBar folder && folder.FullPath == library);
                Assert.That(index, Is.GreaterThanOrEqualTo(0));
                navigator.SelectSourceIndex(index);
            });

            AddStep("press Right to enter root library", () => InputManager.Key(Key.Right));
            AddUntilStep("entered root list", () => navigator.FocusPane == BmsSongSelectFocusPane.List && navigator.ListBars.Count > 0);

            AddStep("select Group subfolder", () =>
            {
                string groupPath = Path.Combine(library, "Group");
                int index = navigator.ListBars.ToList().FindIndex(b => b is BmsFolderBar folder && string.Equals(folder.FullPath, groupPath, StringComparison.OrdinalIgnoreCase));
                Assert.That(index, Is.GreaterThanOrEqualTo(0));
                navigator.SelectListIndex(index);
            });

            AddStep("press Right to enter Group subfolder", () => InputManager.Key(Key.Right));
            AddUntilStep("entered Group subfolder showing Nested pack", () =>
                navigator.FocusPane == BmsSongSelectFocusPane.List
                && navigator.ListBars.Any(b => b is BmsSongPackBar pack && pack.Title.Contains("Nested", StringComparison.OrdinalIgnoreCase)));

            AddStep("press Left to return to parent library list", () => InputManager.Key(Key.Left));
            AddUntilStep("returned to parent library list", () =>
                navigator.FocusPane == BmsSongSelectFocusPane.List
                && navigator.ListBars.Any(b => b is BmsFolderBar folder && folder.Title.Contains("Group", StringComparison.OrdinalIgnoreCase)));

            AddStep("select multi-difficulty pack", () =>
            {
                string multiPath = Path.Combine(library, "Multiple");
                int index = navigator.ListBars.ToList().FindIndex(b => b is BmsSongPackBar pack && string.Equals(pack.FolderPath, multiPath, StringComparison.OrdinalIgnoreCase));
                Assert.That(index, Is.GreaterThanOrEqualTo(0));
                navigator.SelectListIndex(index);
            });
            AddAssert("multi-difficulty pack has >1 difficulties", () => navigator.DifficultyBars.Count > 1);

            AddStep("press Left from multi-difficulty pack goes back to source pane", () => InputManager.Key(Key.Left));
            AddUntilStep("returned to source pane", () => navigator.FocusPane == BmsSongSelectFocusPane.Source);
        }

        [Test]
        public void TestSearchTextBoxDoesNotTriggerLeftRightNavigation()
        {
            openScreen();

            AddStep("open library root", () =>
            {
                navigator.FocusSource();
                int index = navigator.SourceBars.ToList().FindIndex(b => b is BmsFolderBar folder && folder.FullPath == library);
                Assert.That(index, Is.GreaterThanOrEqualTo(0));
                navigator.SelectSourceIndex(index);
                navigator.ActivateSource();
            });
            AddUntilStep("in list pane", () => navigator.FocusPane == BmsSongSelectFocusPane.List);

            AddStep("focus search box and type text", () =>
            {
                InputManager.MoveMouseTo(searchTextBox);
                InputManager.Click(MouseButton.Left);
                searchTextBox.Current.Value = "abc";
            });
            AddUntilStep("search focused", () => searchTextBox.HasFocus);

            AddStep("press Left and Right inside search box", () =>
            {
                InputManager.Key(Key.Left);
                InputManager.Key(Key.Right);
            });
            AddAssert("navigation stayed in list pane", () => navigator.FocusPane == BmsSongSelectFocusPane.List);
            AddAssert("search box kept text", () => searchTextBox.Current.Value == "abc");
        }

        private void openScreen()
        {
            AddUntilStep("wait for main menu", () => Game.ScreenStack.CurrentScreen is MainMenu { IsLoaded: true });
            AddStep("prepare library and open dedicated song select", () =>
            {
                Game.Ruleset.Value = new BMSRuleset().RulesetInfo;
                library = Game.Storage.GetFullPath($"nav-library-{Guid.NewGuid():N}");
                writeChart(Path.Combine(library, "Multiple"), "easy.bms", "Multiple chart", 1);
                writeChart(Path.Combine(library, "Multiple"), "hard.bms", "Multiple chart", 5);
                writeChart(Path.Combine(library, "Group", "Nested"), "nested.bms", "Nested chart", 2);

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
                && screen.ChildrenOfType<BmsSongListHudComponent>().Any(c => c.IsLoaded)
                && searchTextBox.IsLoaded);
            AddWaitStep("wait for HUD regions", 5);
        }

        private static void writeChart(string folder, string name, string title, int level)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, name), $"#TITLE {title}\n#ARTIST Test\n#BPM 120\n#PLAYLEVEL {level}\n#WAV01 kick.wav\n#00111:0100\n");
        }

        private T getScreenField<T>(string name)
            => (T)typeof(BmsBmsSongSelect).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(screen)!;
    }
}
