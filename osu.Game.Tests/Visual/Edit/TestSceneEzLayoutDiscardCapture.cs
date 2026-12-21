// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Overlays;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.Edit
{
    public partial class TestSceneEzLayoutDiscardCapture : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        private string storagePath = null!;
        private EzConfigLayoutStore store = null!;
        private EzLayoutContainer container = null!;
        private SkinEditorChangeHandler? changeHandler;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("create store", () =>
            {
                previewState.IsLayoutEditorPreview = true;
                var testScore = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
                score.Value = testScore;

                storagePath = Path.Combine(Path.GetTempPath(), "ez-layout-discard-" + Guid.NewGuid().ToString("N"));
                store = new EzConfigLayoutStore(new NativeStorage(storagePath));
                saveEzV2Layout(store);
            });
        }

        [TearDownSteps]
        public void TearDownSteps()
        {
            AddStep("dispose handler", () =>
            {
                changeHandler?.Dispose();
                changeHandler = null;
            });
            AddStep("delete storage", () =>
            {
                try
                {
                    if (!string.IsNullOrEmpty(storagePath) && Directory.Exists(storagePath))
                        Directory.Delete(storagePath, true);
                }
                catch
                {
                }
            });
        }

        [Test]
        public void TestCaptureUnloadedContainerDoesNotOverwritePending()
        {
            AddStep("capture unloaded container", () =>
            {
                container = new EzLayoutContainer(store, EzLayoutFiles.RESULTS, null);
                store.Capture(EzLayoutFiles.RESULTS, null, new[] { new SerialisedDrawableInfo(createEditedPage()) }, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
                store.Capture(container);
            });
            AddAssert("container still unloaded", () => !container.ComponentsLoaded);
            AddAssert("pending edit kept", pendingHasEditedPage);
            AddAssert("pending still dirty", () => store.HasUnflushedChanges());
        }

        [Test]
        public void TestCaptureDuringReloadDoesNotWriteEmptyLayout()
        {
            loadResultsContainer();
            AddUntilStep("results loaded", resultsLoaded);

            AddStep("capture pending edit", () =>
            {
                store.Capture(EzLayoutFiles.RESULTS, null, new[] { new SerialisedDrawableInfo(createEditedPage()) }, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
            });
            AddAssert("pending dirty", () => store.HasUnflushedChanges());

            AddStep("reload then capture unloaded", () =>
            {
                container.LoadFromStore();
                store.Capture(container);
            });
            AddAssert("reload left container unloaded", () => !container.ComponentsLoaded);
            AddAssert("pending edit not replaced by empty layout", pendingHasEditedPage);

            AddUntilStep("results reloaded", resultsLoaded);
            AddAssert("reloaded pages stay non-empty", resultsHavePages);
        }

        [Test]
        public void TestChangeHandlerReloadDoesNotPoisonResultsLayout()
        {
            loadResultsContainer();
            AddUntilStep("results loaded", resultsLoaded);

            AddStep("bind change handler", () =>
            {
                changeHandler = SkinEditorChangeHandler.ForContainer(container);
                changeHandler.OnStateChange += () => store.Capture(container);
            });
            AddStep("capture pending edit", () =>
            {
                store.Capture(EzLayoutFiles.RESULTS, null, new[] { new SerialisedDrawableInfo(createEditedPage()) }, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
            });
            AddAssert("pending dirty", () => store.HasUnflushedChanges());

            AddStep("discard pending and reload", () =>
            {
                store.DiscardPending();
                container.LoadFromStore();
            });
            AddAssert("discard cleared pending", () => !store.HasUnflushedChanges());
            AddAssert("reload did not write empty pending layout", () => resultsLayoutHasPages(store.Load(EzLayoutFiles.RESULTS)));

            AddUntilStep("results reloaded", resultsLoaded);
            AddAssert("pending still clean after reload", () => !store.HasUnflushedChanges());
            AddAssert("loaded results still have pages", () => resultsLayoutHasPages(store.Load(EzLayoutFiles.RESULTS)));
            AddAssert("created container still has pages", createdResultsHavePages);
        }

        private void loadResultsContainer()
        {
            AddStep("load results container", () =>
            {
                Clear();
                container = new EzLayoutContainer(store, EzLayoutFiles.RESULTS, null);
                container.SetDependencyDonor(this);
                Child = container;
            });
        }

        private bool resultsLoaded() => container.ComponentsLoaded && container.Components.OfType<EzResultsV2Page>().Any();

        private bool resultsHavePages() => container.Components.OfType<EzResultsV2Page>().Any(page => page.Children.Count > 0);

        private bool pendingHasSavedPage() => layoutHasChild(store.Load(EzLayoutFiles.RESULTS), typeof(ArgonScoreStatisticsGrid));

        private bool pendingHasEditedPage() => layoutHasChild(store.Load(EzLayoutFiles.RESULTS), typeof(ArgonTotalScorePanel));

        private bool createdResultsHavePages()
        {
            var created = store.CreateComponentsContainer(EzLayoutFiles.RESULTS, null);
            return created.Children.OfType<EzResultsV2Page>().Any(page => page.Children.Count > 0);
        }

        private static void saveEzV2Layout(EzConfigLayoutStore target)
        {
            var layout = new SkinLayoutInfo();
            layout.Update(null, new[] { new SerialisedDrawableInfo(createSavedPage()) });
            target.Save(EzLayoutFiles.RESULTS, layout, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);
        }

        private static EzResultsV2Page createSavedPage()
        {
            var page = new EzResultsV2Page();
            page.Add(new ArgonScoreStatisticsGrid());
            return page;
        }

        private static EzResultsV2Page createEditedPage()
        {
            var page = new EzResultsV2Page();
            page.Add(new ArgonTotalScorePanel());
            return page;
        }

        private static bool resultsLayoutHasPages(SkinLayoutInfo layout)
            => layout.TryGetDrawableInfo(null, out var infos) && infos!.Any(info => info.Type == typeof(EzResultsV2Page) && info.Children.Count > 0);

        private static bool layoutHasChild(SkinLayoutInfo layout, Type childType)
            => layout.TryGetDrawableInfo(null, out var infos)
               && infos!.Any(info => info.Type == typeof(EzResultsV2Page) && info.Children.Any(child => child.Type == childType));
    }
}
