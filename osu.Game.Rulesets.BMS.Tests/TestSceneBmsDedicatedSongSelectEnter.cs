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
using osu.Game.Rulesets.BMS.UI.SongSelect;
using osu.Game.Screens.Menu;
using osu.Game.Tests.Visual;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.Tests
{
    public partial class TestSceneBmsDedicatedSongSelectEnter : OsuGameTestScene
    {
        private BmsDedicatedSongSelect screen = null!;
        private string library = string.Empty;

        private BmsSongSelectNavigator navigator => getScreenField<BmsSongSelectNavigator>(nameof(navigator));
        private TextBox searchTextBox => getScreenField<TextBox>(nameof(searchTextBox));

        [TestCase(Key.Enter, false)]
        [TestCase(Key.KeypadEnter, false)]
        [TestCase(Key.Enter, true)]
        [TestCase(Key.KeypadEnter, true)]
        public void TestEnterOpensFolderAndStartsSelectedChart(Key key, bool multipleDifficulties)
        {
            openScreen();
            selectRootAndEnter(key);
            AddStep("select single or multiple chart", () => selectPack(multipleDifficulties));
            AddWaitStep("wait for selection", 3);
            press(key);
            expectLaunch();
        }

        [TestCase(Key.Enter, false)]
        [TestCase(Key.KeypadEnter, false)]
        [TestCase(Key.Enter, true)]
        [TestCase(Key.KeypadEnter, true)]
        public void TestEnterAfterSearch(Key key, bool fromRoot)
        {
            openScreen();

            if (!fromRoot)
                selectRootAndEnter(key);

            focusSearch();
            AddStep("enter search filter", () => searchTextBox.Current.Value = "Multiple");
            AddUntilStep("search focused", () => searchTextBox.HasFocus);
            AddStep("type shortcut characters", () =>
            {
                InputManager.Key(Key.Number1);
                InputManager.Key(Key.Number2);
                InputManager.Key(Key.Space);
            });
            AddWaitStep("wait after typing", 2);
            AddAssert("typing does not start gameplay", () => screen.IsCurrentScreen());
            press(key);

            AddUntilStep("search results shown", () => navigator.SourceKind == BmsSongSelectSourceKind.Search
                                                       && navigator.FocusPane == BmsSongSelectFocusPane.List
                                                       && navigator.GetSelectedListBar() is BmsSongBar);
            AddAssert("submitting search does not start gameplay", () => screen.IsCurrentScreen());
            AddAssert("search released focus", () => !searchTextBox.HasFocus);
            press(key);
            expectLaunch();
        }

        [TestCase(Key.Enter)]
        [TestCase(Key.KeypadEnter)]
        public void TestEmptyFocusedSearchStartsSelectedChart(Key key)
        {
            openScreen();
            selectRootAndEnter(key);
            AddStep("select chart", () => selectPack(false));
            focusSearch();
            AddUntilStep("search focused", () => searchTextBox.HasFocus);
            press(key);
            expectLaunch();
        }

        [Test]
        public void TestEnterOpensNestedFolder()
        {
            openScreen();
            selectRootAndEnter(Key.Enter);
            AddStep("select nested folder", () =>
            {
                int index = navigator.ListBars.ToList().FindIndex(b => b is BmsFolderBar);
                Assert.That(index, Is.GreaterThanOrEqualTo(0));
                navigator.SelectListIndex(index);
                navigator.FocusList();
            });
            press(Key.Enter);
            AddUntilStep("nested folder opened", () => navigator.Breadcrumb == "Group");
            AddAssert("folder does not start gameplay", () => Game.ScreenStack.CurrentScreen == screen);
        }

        [Test]
        public void TestBottomBarConfirmStartsMultipleDifficultyChart()
        {
            openScreen();
            selectRootAndEnter(Key.Enter);
            AddStep("select chart with multiple difficulties", () => selectPack(true));
            AddStep("confirm from bottom bar", () => screen.ChildrenOfType<BmsBottomControlBar>().Single().Confirm?.Invoke());
            expectLaunch();
        }

        [Test]
        public void TestGlobalSelectStartsSelectedChart()
        {
            openScreen();
            selectRootAndEnter(Key.Enter);
            AddStep("select chart", () => selectPack(false));
            press(Key.Space);
            expectLaunch();
        }

        private void openScreen()
        {
            AddUntilStep("wait for main menu", () => Game.ScreenStack.CurrentScreen is MainMenu { IsLoaded: true });
            AddStep("prepare library and open dedicated song select", () =>
            {
                Game.Ruleset.Value = new BMSRuleset().RulesetInfo;
                library = Game.Storage.GetFullPath($"enter-library-{Guid.NewGuid():N}");
                writeChart(Path.Combine(library, "Single"), "single.bms", "Single chart", 1);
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
            AddAssert("HUD hosts search box", () => screen.ChildrenOfType<BmsSearchHudComponent>().Any(c => c.ChildrenOfType<TextBox>().Contains(searchTextBox)));
        }

        private void selectRootAndEnter(Key key)
        {
            AddStep("select library folder", () =>
            {
                navigator.FocusSource();
                int index = navigator.SourceBars.ToList().FindIndex(b => b is BmsFolderBar folder && folder.FullPath == library);
                Assert.That(index, Is.GreaterThanOrEqualTo(0));
                navigator.SelectSourceIndex(index);
            });
            press(key);
            AddUntilStep("library folder opened", () => navigator.FocusPane == BmsSongSelectFocusPane.List && navigator.ListBars.Count > 0);
            AddAssert("opening folder does not start gameplay", () => Game.ScreenStack.CurrentScreen == screen);
        }

        private void selectPack(bool multiple)
        {
            string folder = Path.Combine(library, multiple ? "Multiple" : "Single");
            int index = navigator.ListBars.ToList().FindIndex(b => b is BmsSongPackBar pack && string.Equals(pack.FolderPath, folder, StringComparison.OrdinalIgnoreCase));
            Assert.That(index, Is.GreaterThanOrEqualTo(0), string.Join(", ", navigator.ListBars.Select(b => b.GetType().Name + ":" + b.Title)));
            navigator.SelectListIndex(index);
            navigator.FocusList();
        }

        private void focusSearch()
        {
            AddStep("move to search box", () => InputManager.MoveMouseTo(searchTextBox));
            AddStep("click search box", () => InputManager.Click(MouseButton.Left));
        }

        private void press(Key key)
        {
            AddStep($"press {key}", () => InputManager.Key(key));
        }

        private void expectLaunch()
        {
            AddUntilStep("gameplay loader pushed", () =>
                screen.GetChildScreen() is BMSPlayerLoader);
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
