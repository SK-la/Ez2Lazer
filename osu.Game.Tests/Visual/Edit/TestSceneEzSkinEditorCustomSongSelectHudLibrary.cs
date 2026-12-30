// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Edit.Components;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Screens;
using osu.Game.Screens.Edit;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Tests.Visual.Edit
{
    public partial class TestSceneEzSkinEditorCustomSongSelectHudLibrary : ScreenTestScene
    {
        [Resolved]
        private SkinManager skins { get; set; } = null!;

        private EzSkinEditorScreen? editorScreen;
        [Cached]
        private EditorClipboard clipboard = new EditorClipboard();

        private SkinEditor? officialEditor;
        private TestCustomSongSelectScreen customScreen = null!;

        [Test]
        public void TestCustomComponentReappearsAfterRemovalOnBothLayersAndStaysIsolatedFromSkin()
        {
            AddStep("load custom song select screen", () => LoadScreen(customScreen = new TestCustomSongSelectScreen()));
            AddUntilStep("custom screen loaded", () => customScreen.IsLoaded && customScreen.SongSelectHudContainer?.ComponentsLoaded == true);

            AddStep("load EzSkinEditorScreen", () =>
            {
                Add(editorScreen = new EzSkinEditorScreen
                {
                    RelativeSizeAxes = Axes.Both,
                    RequestClose = () => editorScreen?.Expire(),
                });
            });
            AddUntilStep("editor loaded", () => editorScreen!.IsLoaded);

            AddStep("bind to custom SongSelectHud", () =>
            {
                editorScreen!.Activate();
                editorScreen.CurrentScene.Value = EzEditorSceneType.SongSelectHud;
                editorScreen.BindHudToTarget(customScreen, null);
            });

            AddUntilStep("all visible library buttons have loaded previews", () =>
            {
                var buttons = editorScreen!.ChildrenOfType<EzSkinEditorComponentLibrarySection>()
                                           .SelectMany(s => s.ChildrenOfType<EzButton>())
                                           .ToArray();

                return buttons.Length > 0 && buttons.All(hasLoadedPreview);
            });

            AddAssert("placed single-instance custom component is initially absent from library",
                () => !visibleLibraryButtonNames().Contains(nameof(TestCustomSongSelectHudComponent)));

            // Verify on EzHud layer
            verifyRemoveReappearAndReAdd("EzHud");

            // Switch to Skin layer and verify custom container is still edited & isolated
            AddStep("switch active layer to Skin", () =>
            {
                var sceneBar = editorScreen!.ChildrenOfType<EzSkinEditorSceneBar>().Single();
                sceneBar.ActiveLayer.Value = EzHUDLayer.SkinHud;
            });

            AddAssert("Skin layer still targets custom song select container", () =>
            {
                var hudLayer = editorScreen!.ChildrenOfType<EzSkinEditorHudLayer>().Single();
                return ReferenceEquals(hudLayer.ActiveTarget, customScreen.SongSelectHudContainer);
            });

            verifyRemoveReappearAndReAdd("Skin");

            AddStep("persist layouts via hudLayer", () =>
            {
                var hudLayer = editorScreen!.ChildrenOfType<EzSkinEditorHudLayer>().Single();
                hudLayer.PersistAllLayouts();
            });

            AddAssert("skin SongSelect layout does not contain custom song select component", () => !skinSongSelectContainsCustomComponent());

            AddStep("cleanup EzSkinEditorScreen", () =>
            {
                editorScreen?.Expire();
                editorScreen = null;
            });
        }

        [Test]
        public void TestOfficialSkinEditorListsCustomComponentAndIsolatesFromSkin()
        {
            AddStep("load custom song select screen", () => LoadScreen(customScreen = new TestCustomSongSelectScreen()));
            AddUntilStep("custom screen loaded", () => customScreen.IsLoaded && customScreen.SongSelectHudContainer?.ComponentsLoaded == true);

            AddStep("open official SkinEditor on custom screen", () =>
            {
                Add(officialEditor = new SkinEditor(customScreen)
                {
                    RelativeSizeAxes = Axes.Both,
                });
            });
            AddUntilStep("official editor loaded with toolbox", () =>
                officialEditor!.IsLoaded && officialEditor.ChildrenOfType<SkinComponentToolbox>().Any());

            AddStep("remove custom component from target container", () =>
            {
                var target = customScreen.SongSelectHudContainer!;
                var existing = target.Components.OfType<TestCustomSongSelectHudComponent>().Single();
                target.Remove(existing, true);
            });

            AddUntilStep("custom component reappears in official toolbox with centered preview", () =>
            {
                var button = officialEditor!.ChildrenOfType<SkinComponentToolbox.ToolboxComponentButton>()
                                            .FirstOrDefault(b => b.ChildrenOfType<TestCustomSongSelectHudComponent>().Any());
                if (button == null)
                    return false;

                var preview = button.ChildrenOfType<TestCustomSongSelectHudComponent>().Single();
                return preview.Position == Vector2.Zero && preview.DrawWidth > 0 && preview.DrawHeight > 0;
            });

            AddStep("re-add custom component via toolbox button", () =>
            {
                var button = officialEditor!.ChildrenOfType<SkinComponentToolbox.ToolboxComponentButton>()
                                            .First(b => b.ChildrenOfType<TestCustomSongSelectHudComponent>().Any());
                button.RequestPlacement?.Invoke(typeof(TestCustomSongSelectHudComponent));
            });

            AddUntilStep("custom component is back in container", () =>
                customScreen.SongSelectHudContainer!.Components.OfType<TestCustomSongSelectHudComponent>().Count() == 1);

            AddStep("save official SkinEditor layout", () => officialEditor!.Save(false));

            AddAssert("skin SongSelect layout remains clean after official save", () => !skinSongSelectContainsCustomComponent());

            AddStep("reload custom container directly", () => customScreen.SongSelectHudContainer!.Reload());

            AddUntilStep("custom container reloads from its own store rather than skin", () =>
                customScreen.SongSelectHudContainer!.ComponentsLoaded
                && customScreen.SongSelectHudContainer.Components.OfType<TestCustomSongSelectHudComponent>().Count() == 1);

            AddStep("switch official SkinEditor to a plain SongSelect container with same lookup", () =>
            {
                var plainHost = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = new SkinnableContainer(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.SongSelect))
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                };
                Add(plainHost);
                officialEditor!.UpdateTargetScreen(plainHost);
            });

            AddUntilStep("official toolbox drops custom component on plain SongSelect target", () =>
                !officialEditor!.ChildrenOfType<SkinComponentToolbox.ToolboxComponentButton>()
                                .Any(b => b.ChildrenOfType<TestCustomSongSelectHudComponent>().Any()));

            AddStep("switch official SkinEditor back to custom song select screen (same SongSelect lookup)", () =>
                officialEditor!.UpdateTargetScreen(customScreen));

            AddStep("delete custom component via official SkinEditor.DeleteItems", () =>
            {
                var existing = customScreen.SongSelectHudContainer!.Components.OfType<TestCustomSongSelectHudComponent>().Single();
                officialEditor!.DeleteItems(new ISerialisableDrawable[] { existing });
            });

            AddUntilStep("official toolbox rebinds and shows deleted custom component after same-lookup screen switch", () =>
            {
                var button = officialEditor!.ChildrenOfType<SkinComponentToolbox.ToolboxComponentButton>()
                                            .FirstOrDefault(b => b.ChildrenOfType<TestCustomSongSelectHudComponent>().Any());
                if (button == null)
                    return false;

                var preview = button.ChildrenOfType<TestCustomSongSelectHudComponent>().Single();
                return preview.Position == Vector2.Zero && preview.DrawWidth > 0 && preview.DrawHeight > 0;
            });

            AddStep("re-add custom component via toolbox button after screen switch", () =>
            {
                var button = officialEditor!.ChildrenOfType<SkinComponentToolbox.ToolboxComponentButton>()
                                            .First(b => b.ChildrenOfType<TestCustomSongSelectHudComponent>().Any());
                button.RequestPlacement?.Invoke(typeof(TestCustomSongSelectHudComponent));
            });

            AddUntilStep("custom component restored after same-lookup screen switch", () =>
                customScreen.SongSelectHudContainer!.Components.OfType<TestCustomSongSelectHudComponent>().Count() == 1);

            AddStep("cleanup official SkinEditor", () =>
            {
                officialEditor?.Expire();
                officialEditor = null;
            });
        }

        private void verifyRemoveReappearAndReAdd(string layerLabel)
        {
            AddStep($"[{layerLabel}] remove custom component from target container", () =>
            {
                var target = customScreen.SongSelectHudContainer!;
                var existing = target.Components.OfType<TestCustomSongSelectHudComponent>().Single();
                target.Remove(existing, true);
            });

            AddUntilStep($"[{layerLabel}] removed custom component reappears in visible library section", () =>
                visibleLibraryButtonNames().Contains(nameof(TestCustomSongSelectHudComponent)));

            AddAssert($"[{layerLabel}] custom component preview has zero offset and positive size", () =>
            {
                var preview = editorScreen!.ChildrenOfType<EzSkinEditorComponentLibrarySection>()
                                           .Where(s => s.SectionVisible.Value)
                                           .SelectMany(s => s.ChildrenOfType<TestCustomSongSelectHudComponent>())
                                           .FirstOrDefault();
                return preview != null && preview.Position == Vector2.Zero && preview.DrawWidth > 0 && preview.DrawHeight > 0;
            });

            AddStep($"[{layerLabel}] re-add custom component through hudLayer", () =>
            {
                var hudLayer = editorScreen!.ChildrenOfType<EzSkinEditorHudLayer>().Single();
                Assert.That(hudLayer.TryPlaceComponent(typeof(TestCustomSongSelectHudComponent)), Is.True);
            });

            AddUntilStep($"[{layerLabel}] re-added custom component is in container and absent from library", () =>
                customScreen.SongSelectHudContainer!.Components.OfType<TestCustomSongSelectHudComponent>().Count() == 1
                && !visibleLibraryButtonNames().Contains(nameof(TestCustomSongSelectHudComponent)));
        }

        private bool skinSongSelectContainsCustomComponent()
        {
            if (!skins.CurrentSkin.Value.LayoutInfos.TryGetValue(GlobalSkinnableContainers.SongSelect, out var layoutInfo))
                return false;

            return layoutInfo.AllDrawables.Any(d => d.Type == typeof(TestCustomSongSelectHudComponent));
        }

        private string[] visibleLibraryButtonNames() =>
            editorScreen!.ChildrenOfType<EzSkinEditorComponentLibrarySection>()
                         .Where(s => s.SectionVisible.Value)
                         .SelectMany(s => s.ChildrenOfType<EzButton>())
                         .Select(b => b.ChildrenOfType<OsuSpriteText>().LastOrDefault()?.Text.ToString() ?? string.Empty)
                         .ToArray();

        private static bool hasLoadedPreview(EzButton button)
        {
            var previewContainer = button.ChildrenOfType<Container>()
                                         .FirstOrDefault(c => c.GetType().Name == "DependencyBorrowingContainer");
            return previewContainer != null && previewContainer.Children.Count > 0;
        }

        private partial class TestCustomSongSelectScreen : OsuScreen, IEzCustomSongSelectHudScreen
        {
            private const string layout_file = "SongSelect.TestCustomHudLibrary.json";

            [Resolved]
            private EzConfigLayoutStore layoutStore { get; set; } = null!;

            public string SongSelectHudLayoutFile => layout_file;

            public EzLayoutContainer? SongSelectHudContainer { get; private set; }

            public IReadOnlyList<Type> SongSelectHudComponentTypes { get; } = new[]
            {
                typeof(TestCustomSongSelectHudComponent),
            };

            [BackgroundDependencyLoader]
            private void load()
            {
                SongSelectHudContainer = new EzLayoutContainer(layoutStore, layout_file, null, GlobalSkinnableContainers.SongSelect)
                {
                    RelativeSizeAxes = Axes.Both,
                };
                SongSelectHudContainer.OnComponentsLoaded += _ =>
                {
                    if (!SongSelectHudContainer.Components.OfType<TestCustomSongSelectHudComponent>().Any())
                        SongSelectHudContainer.Add(new TestCustomSongSelectHudComponent());
                };
                InternalChild = SongSelectHudContainer;
            }
        }

        public partial class TestCustomSongSelectHudComponent : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
        {
            public bool UsesFixedAnchor { get; set; }

            public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

            public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents)
                => otherComponents.All(c => c.GetType() != GetType());

            public TestCustomSongSelectHudComponent()
            {
                Size = new Vector2(200, 80);
                Position = new Vector2(30, -80);
                InternalChild = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Colour4.CornflowerBlue,
                };
            }
        }
    }
}
