// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Platform;
using osu.Game.EzOsuGame;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Rulesets;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Skinning;
using osu.Game.Skinning.Components;
using osuTK;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzLayoutStoreTest
    {
        [Test]
        public void TestUnknownTypesAreSkippedWithoutViolatingComponentTypeContract()
        {
            const string json = """{"Version":1,"DrawableInfo":{"global":[{"Type":"Missing.Component, Missing.Assembly"},{"Type":"osu.Game.Skinning.Components.BoxElement, osu.Game"}]}}""";
            var layout = SkinLayoutInfo.Deserialize(json);

            Assert.That(layout.TryGetDrawableInfo(null, out var components), Is.True);
            Assert.That(components, Has.Length.EqualTo(1));
            Assert.That(components![0].Type, Is.EqualTo(typeof(BoxElement)));
        }

        [Test]
        public void TestDeletedResultsHudTypesAreSkippedWithoutCrashing()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);

            try
            {
                var store = new EzConfigLayoutStore(storage);
                var resultsStorage = layoutStorage(storage);

                using (var writer = new StreamWriter(resultsStorage.CreateFileSafely(EzLayoutFiles.RESULTS)))
                {
                    writer.Write("""
                        {
                          "PageType": "EzV2",
                          "PageDirection": "Vertical",
                          "Layouts": {
                            "EzV2": {
                              "Version": 1,
                              "DrawableInfo": {
                                "global": [
                                  {
                                    "Type": "osu.Game.EzOsuGame.HUD.Results.EzResultsV2Page, osu.Game",
                                    "Children": [
                                      { "Type": "osu.Game.EzOsuGame.HUD.Results.EzResultsAccuracyHeatmap, osu.Game", "Width": 360, "Height": 180 },
                                      { "Type": "osu.Game.EzOsuGame.HUD.Results.EzResultsHealthGraph, osu.Game", "Width": 420, "Height": 120 },
                                      { "Type": "osu.Game.EzOsuGame.HUD.Results.EzResultsSimpleStatistics, osu.Game", "Width": 480, "Height": 120 }
                                    ]
                                  }
                                ]
                              }
                            }
                          }
                        }
                        """);
                }

                Assert.That(store.Load(EzLayoutFiles.RESULTS).TryGetDrawableInfo(null, out var infos), Is.True);
                Assert.That(infos, Has.Length.EqualTo(1));
                Assert.That(infos![0].Type, Is.EqualTo(typeof(EzResultsV2Page)));
                Assert.That(infos[0].Children.Select(child => child.Type), Is.EqualTo(new[] { typeof(EzResultsHealthGraph) }));

                Container? container = null;
                Assert.DoesNotThrow(() => container = store.CreateComponentsContainer(EzLayoutFiles.RESULTS, null));
                Assert.That(container, Is.Not.Null);

                var page = container!.Children.OfType<EzResultsV2Page>().Single();
                var restored = page.Children.Select(child => child.GetType()).ToArray();
                Assert.That(restored, Is.EqualTo(new[] { typeof(EzResultsHealthGraph) }));
                Assert.That(page.Children.OfType<EzResultsHealthGraph>().Single().Width, Is.EqualTo(420));
            }
            finally
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void TestSaveAndLoadRoundTrip()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);

            try
            {
                var store = new EzConfigLayoutStore(storage);

                var layout = new SkinLayoutInfo();
                layout.Update(null, new[]
                {
                    new SerialisedDrawableInfo(new BoxElement())
                });

                store.Save(EzLayoutFiles.SONG_SELECT, layout);

                var loaded = store.Load(EzLayoutFiles.SONG_SELECT);
                Assert.That(loaded.TryGetDrawableInfo(null, out var infos), Is.True);
                Assert.That(infos!.Length, Is.EqualTo(1));
                Assert.That(infos[0].Type, Is.EqualTo(typeof(BoxElement)));

                store.Reset(EzLayoutFiles.SONG_SELECT);
                var empty = store.Load(EzLayoutFiles.SONG_SELECT);
                Assert.That(empty.TryGetDrawableInfo(null, out _), Is.False);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void TestResultsDocumentDeclaresPageTypeAndDirectionAndPreservesBothLayouts()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);

            try
            {
                var store = new EzConfigLayoutStore(storage);
                var layout = new SkinLayoutInfo();
                var page = new EzResultsV2Page();
                page.Add(new ArgonScoreStatisticsGrid());
                layout.Update(null, new[] { new SerialisedDrawableInfo(page) });
                store.Save(EzLayoutFiles.RESULTS, layout, EzResultsPageType.EzV2, EzResultsPageDirection.Horizontal);

                var layoutStorage = storage.GetStorageForDirectory(EzModifyPath.LayoutSetPath(EzModifyPath.LAYOUT_SET_DEFAULT));
                string json;

                using (var reader = new StreamReader(layoutStorage.GetStream(EzLayoutFiles.RESULTS)!))
                    json = reader.ReadToEnd();

                var document = JObject.Parse(json);
                Assert.That(document.Properties().Select(p => p.Name).Take(2), Is.EqualTo(new[] { "PageType", "PageDirection" }));
                Assert.That(document["PageType"]!.Value<string>(), Is.EqualTo("EzV2"));
                Assert.That(document["PageDirection"]!.Value<string>(), Is.EqualTo("Horizontal"));
                Assert.That(store.GetResultsPageType(), Is.EqualTo(EzResultsPageType.EzV2));
                Assert.That(store.GetResultsPageDirection(), Is.EqualTo(EzResultsPageDirection.Horizontal));
                Assert.That(store.Load(EzLayoutFiles.RESULTS).TryGetDrawableInfo(null, out var infos), Is.True);
                Assert.That(infos![0].Type, Is.EqualTo(typeof(EzResultsV2Page)));
                Assert.That(infos[0].Children.Single().Type, Is.EqualTo(typeof(ArgonScoreStatisticsGrid)));

                var restoredPage = new EzResultsV2Page();
                restoredPage.Add(new ArgonScoreStatisticsGrid());
                var replacementPage = new EzResultsV2Page();
                replacementPage.Add(new ArgonTotalScorePanel());
                restoredPage.ApplySerialisedInfo(new SerialisedDrawableInfo(replacementPage));

                Assert.That(restoredPage.Components.Single(), Is.TypeOf<ArgonTotalScorePanel>());

                var v1Layout = new SkinLayoutInfo();
                v1Layout.Update(null, new[] { new SerialisedDrawableInfo(new BoxElement()) });
                store.Save(EzLayoutFiles.RESULTS, v1Layout, EzResultsPageType.EzV1, EzResultsPageDirection.Vertical);

                using (var reader = new StreamReader(layoutStorage.GetStream(EzLayoutFiles.RESULTS)!))
                    json = reader.ReadToEnd();

                document = JObject.Parse(json);
                Assert.That(document["PageType"]!.Value<string>(), Is.EqualTo("EzV1"));
                Assert.That(document["Layouts"]!["EzV1"]!["DrawableInfo"]!["global"]![0]!["Type"]!.Value<string>(), Does.Contain(nameof(BoxElement)));
                Assert.That(document["Layouts"]!["EzV2"]!["DrawableInfo"]!["global"]![0]!["Children"]![0]!["Type"]!.Value<string>(), Does.Contain(nameof(ArgonScoreStatisticsGrid)));
                Assert.That(store.Load(EzLayoutFiles.RESULTS).TryGetDrawableInfo(null, out var v1Infos), Is.True);
                Assert.That(v1Infos![0].Type, Is.EqualTo(typeof(BoxElement)));

                store.Save(EzLayoutFiles.RESULTS, layout, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
                Assert.That(store.Load(EzLayoutFiles.RESULTS).TryGetDrawableInfo(null, out var v2Infos), Is.True);
                Assert.That(v2Infos![0].Type, Is.EqualTo(typeof(EzResultsV2Page)));
                Assert.That(store.GetResultsPageDirection(), Is.EqualTo(EzResultsPageDirection.Vertical));
            }
            finally
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void TestEzV2DefaultLayoutContainsTwoPageRootsAndUsesJsonDirection()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);

            try
            {
                var store = new EzConfigLayoutStore(storage);
                var components = store.CreateComponentsContainer(EzLayoutFiles.RESULTS, null);

                var pages = components.Children.OfType<EzResultsV2Page>().ToArray();
                Assert.That(pages, Has.Length.EqualTo(2));
                Assert.That(store.GetResultsPageType(), Is.EqualTo(EzResultsPageType.EzV2));
                Assert.That(store.GetResultsPageDirection(), Is.EqualTo(EzResultsPageDirection.Vertical));
                Assert.That(components.RelativeSizeAxes, Is.EqualTo(Axes.X));
                Assert.That(components.AutoSizeAxes, Is.EqualTo(Axes.Y));
                Assert.That(pages[0].Children.Select(c => c.GetType()), Is.EqualTo(new[]
                {
                    typeof(EzResultsRankHud),
                    typeof(ArgonScoreStatisticsGrid),
                    typeof(ArgonTotalScorePanel),
                    typeof(ArgonPlayerInfoPanel),
                    typeof(ArgonBeatmapInfoPanel),
                    typeof(EzResultsScoreComparison),
                    typeof(EzResultsColumnTimingGraphs),
                    typeof(EzResultsHealthGraph),
                    typeof(EzResultsOffsetGraph),
                }));
                Assert.That(pages[0].Children.OfType<EzResultsJudgementDistribution>().ToArray(), Is.Empty);
                Assert.That(pages[0].Children.OfType<ArgonScorePanelList>().ToArray(), Is.Empty);
                Assert.That(pages[0].Children.OfType<EzResultsV2OffsetGraph>().ToArray(), Is.Empty);

                var rankHud = pages[0].Children.OfType<EzResultsRankHud>().Single();
                Assert.That(rankHud.Anchor, Is.EqualTo(Anchor.Centre));
                Assert.That(rankHud.Origin, Is.EqualTo(Anchor.Centre));
                Assert.That(rankHud.Position, Is.EqualTo(Vector2.Zero));
                Assert.That(rankHud.Scale, Is.EqualTo(new Vector2(2.25f)));
                Assert.That(rankHud.Size, Is.EqualTo(new Vector2(780)));
                Assert.That(rankHud.UsesFixedAnchor, Is.True);

                var statistics = pages[0].Children.OfType<ArgonScoreStatisticsGrid>().Single();
                Assert.That(statistics.Anchor, Is.EqualTo(Anchor.BottomRight));
                Assert.That(statistics.Origin, Is.EqualTo(Anchor.BottomRight));
                Assert.That(statistics.Position, Is.EqualTo(new Vector2(0, -86.70233f)));
                Assert.That(statistics.Scale, Is.EqualTo(new Vector2(0.7632561f)));
                Assert.That(statistics.Width, Is.EqualTo(600));
                Assert.That(statistics.GroupNumber.Value, Is.EqualTo(2));

                var totalScore = pages[0].Children.OfType<ArgonTotalScorePanel>().Single();
                Assert.That(totalScore.Anchor, Is.EqualTo(Anchor.BottomRight));
                Assert.That(totalScore.Origin, Is.EqualTo(Anchor.BottomRight));
                Assert.That(totalScore.Position, Is.EqualTo(new Vector2(26, 0)));
                Assert.That(totalScore.Scale, Is.EqualTo(new Vector2(0.7614376f)));
                Assert.That(totalScore.Size, Is.EqualTo(new Vector2(728, 115)));
                Assert.That(totalScore.AnimateOnHighScore.Value, Is.True);
                Assert.That(totalScore.GroupNumber.Value, Is.EqualTo(2));

                var playerInfo = pages[0].Children.OfType<ArgonPlayerInfoPanel>().Single();
                Assert.That(playerInfo.Anchor, Is.EqualTo(Anchor.BottomLeft));
                Assert.That(playerInfo.Origin, Is.EqualTo(Anchor.BottomLeft));
                Assert.That(playerInfo.Position, Is.EqualTo(Vector2.Zero));
                Assert.That(playerInfo.Size, Is.EqualTo(new Vector2(560, 60)));
                Assert.That(playerInfo.GroupNumber.Value, Is.EqualTo(1));

                var beatmapInfo = pages[0].Children.OfType<ArgonBeatmapInfoPanel>().Single();
                Assert.That(beatmapInfo.Anchor, Is.EqualTo(Anchor.TopLeft));
                Assert.That(beatmapInfo.Origin, Is.EqualTo(Anchor.TopLeft));
                Assert.That(beatmapInfo.Position, Is.EqualTo(new Vector2(-1.7480011f, -1.8167877f)));
                Assert.That(beatmapInfo.Size, Is.EqualTo(new Vector2(560, 150)));
                Assert.That(beatmapInfo.GroupNumber.Value, Is.EqualTo(0));

                var comparison = pages[0].Children.OfType<EzResultsScoreComparison>().Single();
                Assert.That(comparison.Anchor, Is.EqualTo(Anchor.CentreLeft));
                Assert.That(comparison.Origin, Is.EqualTo(Anchor.TopLeft));
                Assert.That(comparison.Position, Is.EqualTo(new Vector2(10, -203)));
                Assert.That(comparison.Scale, Is.EqualTo(new Vector2(1.3f)));
                Assert.That(comparison.Size, Is.EqualTo(new Vector2(173.51987f, 195.59337f)));
                Assert.That(comparison.UsesFixedAnchor, Is.True);

                var columnTiming = pages[0].Children.OfType<EzResultsColumnTimingGraphs>().Single();
                Assert.That(columnTiming.Anchor, Is.EqualTo(Anchor.BottomLeft));
                Assert.That(columnTiming.Origin, Is.EqualTo(Anchor.BottomLeft));
                Assert.That(columnTiming.Position, Is.EqualTo(new Vector2(0.66776276f, -58.711365f)));
                Assert.That(columnTiming.Size, Is.EqualTo(new Vector2(560.64374f, 257)));
                Assert.That(columnTiming.ShowBackground.Value, Is.True);

                var health = pages[0].Children.OfType<EzResultsHealthGraph>().Single();
                Assert.That(health.Anchor, Is.EqualTo(Anchor.TopRight));
                Assert.That(health.Origin, Is.EqualTo(Anchor.TopRight));
                Assert.That(health.Position, Is.EqualTo(new Vector2(-10, 8)));
                Assert.That(health.Size, Is.EqualTo(new Vector2(498.54346f, 137.7576f)));
                Assert.That(health.ShowHealth.Value, Is.True);
                Assert.That(health.ShowAccuracy.Value, Is.True);
                Assert.That(health.ShowBackground.Value, Is.True);

                var offset = pages[0].Children.OfType<EzResultsOffsetGraph>().Single();
                Assert.That(offset.Anchor, Is.EqualTo(Anchor.TopRight));
                Assert.That(offset.Origin, Is.EqualTo(Anchor.TopRight));
                Assert.That(offset.Position, Is.EqualTo(new Vector2(-10, 152)));
                Assert.That(offset.Size, Is.EqualTo(new Vector2(500, 220)));
                Assert.That(offset.ShowBackground.Value, Is.True);

                var next = pages[1].Children.OfType<EzResultsNextStatisticsView>().Single();
                Assert.That(pages[1].Children, Has.Count.EqualTo(1));
                Assert.That(next.Anchor, Is.EqualTo(Anchor.BottomCentre));
                Assert.That(next.Origin, Is.EqualTo(Anchor.TopCentre));
                Assert.That(next.Position, Is.EqualTo(new Vector2(-205, -718.27997f)));
                Assert.That(next.Scale, Is.EqualTo(new Vector2(0.76502216f)));
                Assert.That(next.Width, Is.EqualTo(1));
                Assert.That(next.Height, Is.EqualTo(952));

                using (var writer = new StreamWriter(layoutStorage(storage).CreateFileSafely(EzLayoutFiles.RESULTS)))
                    writer.Write("{\"PageType\":\"EzV2\",\"PageDirection\":\"Horizontal\",\"Layouts\":{}}");

                var horizontal = store.CreateComponentsContainer(EzLayoutFiles.RESULTS, null);
                Assert.That(store.GetResultsPageDirection(), Is.EqualTo(EzResultsPageDirection.Horizontal));
                Assert.That(horizontal.RelativeSizeAxes, Is.EqualTo(Axes.Y));
                Assert.That(horizontal.AutoSizeAxes, Is.EqualTo(Axes.X));
            }
            finally
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void TestLegacyResultsLayoutLoadsAsEzV1()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);

            try
            {
                var store = new EzConfigLayoutStore(storage);
                var layoutStorage = storage.GetStorageForDirectory(EzModifyPath.LayoutSetPath(EzModifyPath.LAYOUT_SET_DEFAULT));

                using (var writer = new StreamWriter(layoutStorage.CreateFileSafely(EzLayoutFiles.RESULTS)))
                    writer.Write("""{"Version":1,"DrawableInfo":{"global":[{"Type":"osu.Game.Skinning.Components.BoxElement, osu.Game"}]}}""");

                Assert.That(store.GetResultsPageType(), Is.EqualTo(EzResultsPageType.EzV1));
                Assert.That(store.GetResultsPageDirection(), Is.EqualTo(EzResultsPageDirection.Vertical));
                Assert.That(store.Load(EzLayoutFiles.RESULTS).TryGetDrawableInfo(null, out var infos), Is.True);
                Assert.That(infos![0].Type, Is.EqualTo(typeof(BoxElement)));
            }
            finally
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void TestResultsCaptureKeepsDirectionAndResetPreservesOtherPageLayout()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);

            try
            {
                var store = new EzConfigLayoutStore(storage);
                var v2Layout = new SkinLayoutInfo();
                var v2Page = new EzResultsV2Page();
                v2Page.Add(new ArgonScoreStatisticsGrid());
                v2Layout.Update(null, new[] { new SerialisedDrawableInfo(v2Page) });

                store.Save(EzLayoutFiles.RESULTS, v2Layout, EzResultsPageType.EzV2, EzResultsPageDirection.Horizontal);

                var v1Layout = new SkinLayoutInfo();
                v1Layout.Update(null, new[] { new SerialisedDrawableInfo(new BoxElement()) });
                store.Save(EzLayoutFiles.RESULTS, v1Layout, EzResultsPageType.EzV1, EzResultsPageDirection.Vertical);

                store.Capture(EzLayoutFiles.RESULTS, null, new[] { new SerialisedDrawableInfo(new BigBlackBox()) }, EzResultsPageType.EzV1, EzResultsPageDirection.Horizontal);
                Assert.That(store.GetResultsPageType(), Is.EqualTo(EzResultsPageType.EzV1));
                Assert.That(store.GetResultsPageDirection(), Is.EqualTo(EzResultsPageDirection.Horizontal));
                Assert.That(store.HasUnflushedChanges(), Is.True);
                Assert.That(store.FlushPending(), Is.True);

                store.Reset(EzLayoutFiles.RESULTS, null);
                Assert.That(store.GetResultsPageType(), Is.EqualTo(EzResultsPageType.EzV1));
                Assert.That(store.GetResultsPageDirection(), Is.EqualTo(EzResultsPageDirection.Horizontal));
                Assert.That(store.Load(EzLayoutFiles.RESULTS).TryGetDrawableInfo(null, out _), Is.False);

                using var reader = new StreamReader(layoutStorage(storage).GetStream(EzLayoutFiles.RESULTS)!);
                string json = reader.ReadToEnd();

                var document = JObject.Parse(json);
                Assert.That(document["Layouts"]!["EzV1"], Is.Null);
                Assert.That(document["Layouts"]!["EzV2"]!["DrawableInfo"]!["global"]![0]!["Children"]![0]!["Type"]!.Value<string>(), Does.Contain(nameof(ArgonScoreStatisticsGrid)));
            }
            finally
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void TestCaptureUsesRequestedResultsPageType()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);

            try
            {
                var store = new EzConfigLayoutStore(storage);

                var v2Layout = new SkinLayoutInfo();
                var v2Page = new EzResultsV2Page();
                v2Page.Add(new ArgonScoreStatisticsGrid());
                v2Layout.Update(null, new[] { new SerialisedDrawableInfo(v2Page) });
                store.Save(EzLayoutFiles.RESULTS, v2Layout, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);

                var v1Layout = new SkinLayoutInfo();
                v1Layout.Update(null, new[] { new SerialisedDrawableInfo(new BoxElement()) });
                store.Save(EzLayoutFiles.RESULTS, v1Layout, EzResultsPageType.EzV1, EzResultsPageDirection.Vertical);

                var mania = new RulesetInfo("mania", "osu!mania", string.Empty, 3);
                store.Capture(EzLayoutFiles.RESULTS, mania, new[] { new SerialisedDrawableInfo(new ArgonTotalScorePanel()) }, EzResultsPageType.EzV2);
                Assert.That(store.FlushPending(), Is.True);

                using var reader = new StreamReader(layoutStorage(storage).GetStream(EzLayoutFiles.RESULTS)!);
                var document = JObject.Parse(reader.ReadToEnd());

                Assert.That(document["PageType"]!.Value<string>(), Is.EqualTo("EzV2"));
                Assert.That(document["Layouts"]!["EzV1"]!["DrawableInfo"]!["global"]![0]!["Type"]!.Value<string>(), Does.Contain(nameof(BoxElement)));
                Assert.That(document["Layouts"]!["EzV2"]!["DrawableInfo"]!["global"]![0]!["Children"]![0]!["Type"]!.Value<string>(), Does.Contain(nameof(ArgonScoreStatisticsGrid)));
                Assert.That(document["Layouts"]!["EzV2"]!["DrawableInfo"]!["mania"]![0]!["Type"]!.Value<string>(), Does.Contain(nameof(ArgonTotalScorePanel)));
            }
            finally
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                catch
                {
                }
            }
        }

        private static Storage layoutStorage(Storage storage) =>
            storage.GetStorageForDirectory(EzModifyPath.LayoutSetPath(EzModifyPath.LAYOUT_SET_DEFAULT));

        [Test]
        public void TestSavePreservesOtherRulesetLayer()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);
            var mania = new RulesetInfo("mania", "osu!mania", string.Empty, 3);

            try
            {
                var store = new EzConfigLayoutStore(storage);

                var globalLayout = new SkinLayoutInfo();
                globalLayout.Update(null, new[] { new SerialisedDrawableInfo(new BoxElement()) });
                store.Save(EzLayoutFiles.MAIN_HUD, globalLayout);

                var merged = store.Load(EzLayoutFiles.MAIN_HUD);
                merged.Update(mania, new[] { new SerialisedDrawableInfo(new BigBlackBox()) });
                store.Save(EzLayoutFiles.MAIN_HUD, merged);

                var loaded = store.Load(EzLayoutFiles.MAIN_HUD);
                Assert.That(loaded.TryGetDrawableInfo(null, out var global), Is.True);
                Assert.That(global![0].Type, Is.EqualTo(typeof(BoxElement)));
                Assert.That(loaded.TryGetDrawableInfo(mania, out var ruleset), Is.True);
                Assert.That(ruleset![0].Type, Is.EqualTo(typeof(BigBlackBox)));

                store.Reset(EzLayoutFiles.MAIN_HUD, mania);
                var afterReset = store.Load(EzLayoutFiles.MAIN_HUD);
                Assert.That(afterReset.TryGetDrawableInfo(mania, out _), Is.False);
                Assert.That(afterReset.TryGetDrawableInfo(null, out var stillGlobal), Is.True);
                Assert.That(stillGlobal![0].Type, Is.EqualTo(typeof(BoxElement)));
            }
            finally
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void TestLayoutFileNameMatchesContainerName()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);

            try
            {
                var store = new EzConfigLayoutStore(storage);

                var layout = new SkinLayoutInfo();
                layout.Update(null, new[] { new SerialisedDrawableInfo(new BoxElement()) });
                store.Save(EzLayoutFiles.MAIN_HUD, layout);

                var layoutStorage = storage.GetStorageForDirectory(EzModifyPath.LayoutSetPath(EzModifyPath.LAYOUT_SET_DEFAULT));

                // Follows the official convention: the file is named after the container enum member.
                Assert.That(layoutStorage.Exists("MainHUDComponents.json"), Is.True);
                Assert.That(layoutStorage.Exists("Gameplay.json"), Is.False);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void TestToolboxBlacklistExcludesSpecifiedTypesOnly()
        {
            var filter = EzLayoutToolboxBlacklist.INSTANCE;

            Assert.That(filter.IsExcluded(typeof(BigBlackBox)), Is.True);
            Assert.That(filter.IsExcluded(typeof(BoxElement)), Is.False);
        }

        [Test]
        public void TestCaptureStaysInMemoryUntilFlush()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);

            try
            {
                var store = new EzConfigLayoutStore(storage);
                var layoutStorage = storage.GetStorageForDirectory(EzModifyPath.LayoutSetPath(EzModifyPath.LAYOUT_SET_DEFAULT));

                store.Capture(EzLayoutFiles.SONG_SELECT, null, new[] { new SerialisedDrawableInfo(new BoxElement()) });

                Assert.That(layoutStorage.Exists(EzLayoutFiles.SONG_SELECT), Is.False);
                Assert.That(store.HasUnflushedChanges(), Is.True);

                var loaded = store.Load(EzLayoutFiles.SONG_SELECT);
                Assert.That(loaded.TryGetDrawableInfo(null, out var pending), Is.True);
                Assert.That(pending![0].Type, Is.EqualTo(typeof(BoxElement)));

                Assert.That(store.FlushPending(), Is.True);
                Assert.That(layoutStorage.Exists(EzLayoutFiles.SONG_SELECT), Is.True);
                Assert.That(store.HasUnflushedChanges(), Is.False);
                Assert.That(store.FlushPending(), Is.False);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void TestDiscardPendingRestoresDisk()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);

            try
            {
                var store = new EzConfigLayoutStore(storage);

                var onDisk = new SkinLayoutInfo();
                onDisk.Update(null, new[] { new SerialisedDrawableInfo(new BoxElement()) });
                store.Save(EzLayoutFiles.SONG_SELECT, onDisk);

                store.Capture(EzLayoutFiles.SONG_SELECT, null, new[] { new SerialisedDrawableInfo(new BigBlackBox()) });
                Assert.That(store.Load(EzLayoutFiles.SONG_SELECT).TryGetDrawableInfo(null, out var pending), Is.True);
                Assert.That(pending![0].Type, Is.EqualTo(typeof(BigBlackBox)));

                store.DiscardPending();
                Assert.That(store.HasUnflushedChanges(), Is.False);
                Assert.That(store.Load(EzLayoutFiles.SONG_SELECT).TryGetDrawableInfo(null, out var restored), Is.True);
                Assert.That(restored![0].Type, Is.EqualTo(typeof(BoxElement)));
            }
            finally
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void TestClientRootFlushWritesConfigNotThemeSet()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);

            try
            {
                var store = EzConfigLayoutStore.CreateClientRoot(storage);
                store.Capture(EzLayoutFiles.MUSIC_PLAYER, null, new[] { new SerialisedDrawableInfo(new BoxElement()) });

                Assert.That(store.IsClientRoot, Is.True);
                Assert.That(store.FlushPending(), Is.True);

                var configStorage = storage.GetStorageForDirectory(EzModifyPath.CONFIG_ROOT_PATH);
                var themeStorage = storage.GetStorageForDirectory(EzModifyPath.LayoutSetPath(EzModifyPath.LAYOUT_SET_DEFAULT));

                Assert.That(configStorage.Exists(EzLayoutFiles.MUSIC_PLAYER), Is.True);
                Assert.That(themeStorage.Exists(EzLayoutFiles.MUSIC_PLAYER), Is.False);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                catch
                {
                }
            }
        }
    }
}
