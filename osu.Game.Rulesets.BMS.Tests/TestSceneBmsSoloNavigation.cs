// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;
using osu.Game.Rulesets.BMS.UI.CarouselSongSelect;
using osu.Game.Screens.Select;
using osu.Game.Tests.Visual;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.Tests
{
    public partial class TestSceneBmsSoloNavigation : OsuGameTestScene
    {
        [Test]
        public void TestBarsAndBeatmapCarouselAreMutuallyExclusive()
        {
            BmsCarouselSongSelectScreen screen = null!;
            BmsNavigationCarousel bars() => screen.ChildrenOfType<BmsNavigationCarousel>().Single();
            BeatmapCarousel charts() => screen.ChildrenOfType<BeatmapCarousel>().Single();
            BmsNavigationCarousel.Bar bar(string label) => bars().GetCarouselItems()!.Select(i => i.Model).OfType<BmsNavigationCarousel.Bar>().Single(b => b.Label == label);
            void open(string label) => bars().Activate(bars().GetCarouselItems()!.Single(i => ReferenceEquals(i.Model, bar(label))));

            AddStep("Add a BMS chart and collection to isolated test storage", () =>
            {
                string library = LocalStorage.GetFullPath("solo-navigation-library", true);
                string song = Path.Combine(library, "song");
                Directory.CreateDirectory(song);
                string path = Path.Combine(song, "test.bms");
                File.WriteAllText(path, "#TITLE Navigation fixture\n#ARTIST Test\n#BPM 120\n#00111:01\n#00112:01\n#00113:01\n#00114:01\n#00115:01\n#00118:01\n#00119:01\n");
                var tableStore = new BmsDifficultyTableStore(Game.Storage);
                string md5 = BmsContentHash.ComputeFile(path).Md5;
                File.WriteAllText(Path.Combine(tableStore.TablesDirectory, "fixture.json"), $$"""
                    {"name":"Test table","folder":[{"name":"1","song":[{"md5":"{{md5}}","title":"Navigation fixture"}]},{"name":"2","song":[{"md5":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","title":"Not in the library"}]}]}
                    """);
                File.WriteAllText(Path.Combine(tableStore.TablesDirectory, "fixture-2.json"), """
                    {"name":"Test table 2","folder":[{"name":"1","song":[{"md5":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb","title":"Different table, same level"}]}]}
                    """);
                var index = BMSBeatmapManager.GetShared(Game.Storage);
                index.ScanLibraryAsync(library).GetAwaiter().GetResult();
                Assert.That(index.ChartCount, Is.EqualTo(1));
                Game.Realm.Write(r =>
                {
                    if (!r.All<RulesetInfo>().Any(info => info.ShortName == "bms"))
                        r.Add(new BMSRuleset().RulesetInfo);
                    r.Add(new BeatmapCollection("Test collection"));
                });
                BMSOsuLibrarySynchronizer.Synchronize(index, Game.Storage, Game.Realm, new BMSRuleset().RulesetInfo);
                Assert.That(Game.Realm.Run(r => r.All<BeatmapInfo>().AsEnumerable().Count(b => b.Ruleset.ShortName == "bms")), Is.EqualTo(1));
                const string bundle = "b-0000000000000000000000000000000000000000000000000000000000000001";
                Game.Realm.Write(r =>
                {
                    var ruleset = r.All<RulesetInfo>().First(info => info.ShortName == "bms");
                    r.Add(new BeatmapInfo(ruleset, new BeatmapDifficulty { CircleSize = 16 }, new BeatmapMetadata
                    {
                        Title = "Backbeat fixture",
                        Source = "Backbeat",
                        Tags = BackbeatVirtualLibrary.CreateTag(bundle, 16, null),
                    }) { ID = BackbeatVirtualLibrary.CreateBeatmapId(bundle), Hash = bundle });
                });
            });
            PushAndConfirm(() => screen = new BmsCarouselSongSelectScreen());
            AddUntilStep("Four original-style navigation cards appear", () => bars().VisibleItems == 4 && charts().Alpha == 0);
            AddStep("Click the collections panel", () =>
            {
                var item = bars().GetCarouselItems()!.Single(i => ReferenceEquals(i.Model, bar("收藏夹")));
                var panel = bars().ChildrenOfType<PanelGroup>().Single(p => ReferenceEquals(p.Item, item));
                InputManager.MoveMouseTo(panel);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("Collection sub-bar appears without charts", () => bars().DisplayableItems == 5 && charts().Alpha == 0);
            AddStep("Open the empty collection", () => open("Test collection"));
            AddUntilStep("Empty collection stays in chart mode", () => bars().Alpha == 0 && screen.ChildrenOfType<NoResultsPlaceholder>().Single().State.Value == Visibility.Visible);
            AddStep("Back to expanded collection", () => Assert.That(screen.OnBackButton(), Is.True));
            AddUntilStep("Expanded navigation is restored", () => bars().Alpha == 1 && bars().DisplayableItems == 5 && charts().Alpha == 0);
            AddStep("Enter the local library", () => open("曲库"));
            AddUntilStep("The real BeatmapCarousel displays the test chart", () => charts().Alpha == 1 && charts().MatchedBeatmapsCount == 1 && charts().VisibleItems >= 1);
            AddStep("Back to root", () => Assert.That(screen.OnBackButton(), Is.True));
            AddUntilStep("Root hides the BeatmapCarousel again", () => bars().Alpha == 1 && bars().DisplayableItems == 4 && charts().Alpha == 0);
            AddStep("Expand tables", () => open("难度表"));
            AddUntilStep("Table sub-bars appear without songs", () => bars().DisplayableItems == 6 && charts().Alpha == 0);
            AddStep("Open the first test table", () => open("Test table"));
            AddUntilStep("The selected table has two level bars and no chart carousel", () => bars().DisplayableItems == 7 && charts().Alpha == 0
                && bars().GetCarouselItems()!.Select(i => i.Model).OfType<BmsNavigationCarousel.Bar>().Count(b => b.Label is "1" or "2") == 2);
            AddStep("Open level 1 of the first table", () => open("1"));
            AddUntilStep("Only the first table's level 1 chart appears", () => charts().Alpha == 1 && charts().MatchedBeatmapsCount == 1);
            AddStep("Back to the selected table's two levels", () => Assert.That(screen.OnBackButton(), Is.True));
            AddUntilStep("Only the selected table and its levels remain", () => bars().Alpha == 1 && bars().DisplayableItems == 7 && charts().Alpha == 0);
            AddStep("Reopen level 1 for filtering tests", () => open("1"));
            AddUntilStep("The level-specific list is active", () => charts().Alpha == 1 && charts().MatchedBeatmapsCount == 1);
            AddStep("Enable DP", () => screen.ChildrenOfType<BmsSoloFilterControl>().Single().ChildrenOfType<ShearedToggleButton>().Single(b => b.Text.ToString() == "DP").TriggerClick());
            AddUntilStep("DP excludes the SP chart", () => charts().MatchedBeatmapsCount == 0 && charts().Alpha == 0);
            AddStep("Enable SP", () => screen.ChildrenOfType<BmsSoloFilterControl>().Single().ChildrenOfType<ShearedToggleButton>().Single(b => b.Text.ToString() == "SP").TriggerClick());
            AddUntilStep("SP restores the chart", () => charts().Alpha == 1 && charts().MatchedBeatmapsCount == 1);
            AddStep("Return to this table's level bars", () => Assert.That(screen.OnBackButton(), Is.True));
            AddUntilStep("Only the table and its level rows remain visible", () => bars().Alpha == 1 && bars().DisplayableItems == 7 && charts().Alpha == 0);
            AddStep("Open level 2 of the first table", () => open("2"));
            AddUntilStep("An absent hash is not borrowed from level 1", () => charts().MatchedBeatmapsCount == 0);
            AddStep("Return to the selected table's levels", () => Assert.That(screen.OnBackButton(), Is.True));
            AddUntilStep("The selected table remains isolated", () => bars().Alpha == 1 && bars().DisplayableItems == 7 && charts().Alpha == 0);
            AddStep("Clear SP and enter Backbeat", () =>
            {
                screen.ChildrenOfType<BmsSoloFilterControl>().Single().ChildrenOfType<ShearedToggleButton>().Single(b => b.Text.ToString() == "SP").TriggerClick();
                open("Backbeat 曲库");
            });
            AddUntilStep("Backbeat includes the standalone chart and excludes local charts", () => charts().Alpha == 1 && charts().MatchedBeatmapsCount == 1
                && charts().GetFilteredBeatmaps().Single().Metadata.Title == "Backbeat fixture" && screen.Beatmap.Value.BeatmapInfo.Metadata.Title == "Backbeat fixture");
        }
    }
}
