// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.EzOsuGame.HUD;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Screens.Menu;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.BMS.Tests
{
    public partial class TestSceneBmsDedicatedSongSelectNpsProgress : OsuGameTestScene
    {
        private BmsDedicatedSongSelect screen = null!;
        private string library = string.Empty;

        private BmsSongSelectNavigator navigator => getScreenField<BmsSongSelectNavigator>(nameof(navigator));

        [Test]
        public void TestDedicatedSongSelectFeedsNpsAndScrollVelocityToHud()
        {
            EzHUDNpsProgress? npsHud = null;

            openScreen();
            AddStep("open library folder", () =>
            {
                navigator.FocusSource();
                int index = navigator.SourceBars.ToList().FindIndex(b => b is BmsFolderBar folder && folder.FullPath == library);
                Assert.That(index, Is.GreaterThanOrEqualTo(0));
                navigator.SelectSourceIndex(index);
                navigator.ActivateSource();
            });
            AddStep("select song pack", () =>
            {
                int packIndex = navigator.ListBars.ToList().FindIndex(b => b is BmsSongPackBar);
                Assert.That(packIndex, Is.GreaterThanOrEqualTo(0));
                navigator.SelectListIndex(packIndex);
            });
            AddUntilStep("song selected", () => navigator.GetSelectedSong() != null);
            AddUntilStep("working beatmap published", () => Game.Beatmap.Value is BMSWorkingBeatmap);
            AddStep("attach nps hud", () =>
            {
                npsHud = new EzHUDNpsProgress();
                screen.SongSelectHudContainer?.Add(npsHud);
            });
            AddUntilStep("nps hud computed chart coverage", () => npsHud != null && getKpsCoverageLength(npsHud) > 0);
            AddAssert("nps hud has sv segments", () =>
            {
                var working = (BMSWorkingBeatmap)Game.Beatmap.Value;
                IBeatmap playable = working.GetPlayableBeatmap(new BMSRuleset().RulesetInfo);
                var svSegments = EzScrollVelocitySeries.Build(playable, getKpsCoverageLength(npsHud!));
                return svSegments.Count >= 2 && svSegments.Any(s => Math.Abs(s.Ratio - 1.0) > 0.1);
            });
            AddStep("select non-song folder bar", () =>
            {
                int folderIndex = navigator.ListBars.ToList().FindIndex(b => b is BmsFolderBar);
                Assert.That(folderIndex, Is.GreaterThanOrEqualTo(0));
                navigator.SelectListIndex(folderIndex);
            });
            AddUntilStep("working beatmap reset when folder selected", () => Game.Beatmap.Value is not BMSWorkingBeatmap);
        }

        [Test]
        public void TestEffectControlPointScrollSpeedProducesSvSegments()
        {
            const string chart = """
                                 #PLAYER 1
                                 #TITLE Scroll Test
                                 #ARTIST Tester
                                 #BPM 120
                                 #PLAYLEVEL 8
                                 #SCROLL01 1.0
                                 #SCROLL02 2.0
                                 #001SC:0102
                                 #00111:01010101
                                 #00211:01010101
                                 """;

            var decoder = new BMSBeatmapDecoder();
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(chart));
            using var reader = new LineBufferedReader(stream);
            Beatmap decoded = decoder.Decode(reader);

            var segments = EzScrollVelocitySeries.Build(decoded, 4000);
            Assert.That(segments.Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(segments.Any(s => Math.Abs(s.Ratio - 2.0) < 1e-6), Is.True);
        }

        private void openScreen()
        {
            AddUntilStep("wait for main menu", () => Game.ScreenStack.CurrentScreen is MainMenu { IsLoaded: true });
            AddStep("prepare library and open dedicated song select", () =>
            {
                Game.Ruleset.Value = new BMSRuleset().RulesetInfo;
                library = Game.Storage.GetFullPath($"nps-library-{Guid.NewGuid():N}");
                string packDir = Path.Combine(library, "PackScroll");
                Directory.CreateDirectory(packDir);

                string nestedDir = Path.Combine(library, "SubFolder", "Nested");
                Directory.CreateDirectory(nestedDir);
                File.WriteAllText(Path.Combine(nestedDir, "nested.bms"), "#PLAYER 1\n#TITLE Nested\n#ARTIST Tester\n#BPM 120\n#PLAYLEVEL 3\n#00111:0100\n");

                File.WriteAllText(Path.Combine(packDir, "scroll_test.bms"),
                    "#PLAYER 1\n#TITLE Scroll Test\n#ARTIST Tester\n#BPM 120\n#PLAYLEVEL 8\n#SCROLL01 1.0\n#SCROLL02 2.0\n#001SC:0102\n#00111:01010101\n#00211:01010101\n#00312:01010101\n");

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
                && screen.ChildrenOfType<BmsSongListHudComponent>().Any(c => c.IsLoaded));
            AddWaitStep("wait for HUD regions", 5);
        }

        private static double getKpsCoverageLength(EzHUDNpsProgress hud)
            => (double)typeof(EzHUDNpsProgress).GetProperty("KpsCoverageLengthMs", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(hud)!;

        private T getScreenField<T>(string name)
            => (T)typeof(BmsBmsSongSelect).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(screen)!;
    }
}
