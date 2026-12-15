// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using osu.Framework.Platform;
using osu.Game.EzOsuGame;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Rulesets;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Skinning;
using osu.Game.Skinning.Components;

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
        public void TestResultsV2LayoutHasExplicitPageVersion()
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
                store.Save(EzLayoutFiles.RESULTS_V2, layout);

                var layoutStorage = storage.GetStorageForDirectory(EzModifyPath.LayoutSetPath(EzModifyPath.LAYOUT_SET_DEFAULT));
                string json;

                using (var reader = new StreamReader(layoutStorage.GetStream(EzLayoutFiles.RESULTS_V2)!))
                    json = reader.ReadToEnd();

                var document = JObject.Parse(json);
                Assert.That(document.Properties().First().Name, Is.EqualTo("PageVersion"));
                Assert.That(document["PageVersion"]!.Value<string>(), Is.EqualTo(EzResultsV2LayoutDocument.PAGE_VERSION));
                Assert.That(store.Load(EzLayoutFiles.RESULTS_V2).TryGetDrawableInfo(null, out var infos), Is.True);
                Assert.That(infos![0].Type, Is.EqualTo(typeof(EzResultsV2Page)));
                Assert.That(infos[0].Children.Single().Type, Is.EqualTo(typeof(ArgonScoreStatisticsGrid)));

                var restoredPage = new EzResultsV2Page();
                restoredPage.Add(new ArgonScoreStatisticsGrid());
                var replacementPage = new EzResultsV2Page();
                replacementPage.Add(new ArgonTotalScorePanel());
                restoredPage.ApplySerialisedInfo(new SerialisedDrawableInfo(replacementPage));

                Assert.That(restoredPage.Components.Single(), Is.TypeOf<ArgonTotalScorePanel>());

                using (var writer = new StreamWriter(layoutStorage.CreateFileSafely(EzLayoutFiles.RESULTS_V2)))
                    writer.Write("{\"Layout\":{\"Version\":1,\"DrawableInfo\":{\"global\":[]}}}");

                Assert.That(store.Load(EzLayoutFiles.RESULTS_V2).TryGetDrawableInfo(null, out _), Is.False);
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
        public void TestResultsV2DefaultLayoutContainsTwoPageRoots()
        {
            string path = Path.Combine(Path.GetTempPath(), "ez-layout-test-" + Guid.NewGuid().ToString("N"));
            var storage = new NativeStorage(path);

            try
            {
                var store = new EzConfigLayoutStore(storage);
                var components = store.CreateComponentsContainer(EzLayoutFiles.RESULTS_V2, null);

                var pages = components.Children.OfType<EzResultsV2Page>().ToArray();
                Assert.That(pages, Has.Length.EqualTo(2));
                Assert.That(pages[0].Children.OfType<ArgonScoreStatisticsGrid>().ToArray(), Has.Length.EqualTo(1));
                Assert.That(pages[0].Children.OfType<EzResultsV2OffsetGraph>().Single().Width, Is.EqualTo(0.35f));
                Assert.That(pages[0].Children.OfType<ArgonTotalScorePanel>().ToArray(), Has.Length.EqualTo(1));
                Assert.That(pages[1].Children.OfType<EzResultsV2MoreStatisticsView>().ToArray(), Has.Length.EqualTo(1));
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
