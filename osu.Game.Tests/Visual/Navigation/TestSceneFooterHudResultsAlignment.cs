// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Footer;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Screens.Select;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osuTK.Input;
using osuTK;

namespace osu.Game.Tests.Visual.Navigation
{
    public partial class TestSceneFooterHudResultsAlignment : OsuGameTestScene
    {
        private const float tolerance = 1f;

        private float unscaledSongSelectHeight;

        [Test]
        public void TestSongSelectHudSitsFlushWithFooter()
        {
            AddStep("push song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("song select hud ready", songSelectHudReady);
            AddAssert("song select screen flush with footer top", () => drawableBottomFlushWithFooterTop(songSelectScreen()!));
            AddAssert("song select hud container flush with footer top", () => drawableBottomFlushWithFooterTop(songSelectHud()!));
            AddAssert("song select skin hud flush with footer top", () =>
            {
                var skinHud = songSelectScreen()?.ChildrenOfType<EzHudSkinnableContainer>()
                                                .FirstOrDefault(container => container.Lookup.Lookup == GlobalSkinnableContainers.SongSelect);
                return skinHud?.IsLoaded == true && drawableBottomFlushWithFooterTop(skinHud);
            });
        }

        [Test]
        public void TestSongSelectHudSitsFlushWithFooterInSkinEditor()
        {
            AddStep("push song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("song select hud ready", songSelectHudReady);
            AddUntilStep("ez editor overlay available", () => Game.ChildrenOfType<EzSkinEditorOverlay>().Any());
            AddStep("open ez editor", () => Game.ChildrenOfType<EzSkinEditorOverlay>().Single().Toggle());
            AddUntilStep("editor workspace ready", () => Game.ChildrenOfType<EzSkinEditorOverlay>().Single().Workspace?.IsLoaded == true);
            AddUntilStep("song select hud ready in editor", songSelectHudReady);
            AddAssert("editor hud container has no extra bottom inset", () =>
            {
                var hud = songSelectHud();
                var layoutLayer = Game.ChildrenOfType<EzLayoutLayer>().SingleOrDefault();
                return hud?.IsLoaded == true
                       && layoutLayer?.IsLoaded == true
                       && System.Math.Abs(hud.ScreenSpaceDrawQuad.AABBFloat.Bottom - layoutLayer.ScreenSpaceDrawQuad.AABBFloat.Bottom) <= tolerance;
            });
        }

        [Test]
        public void TestSongSelectRestoresLayoutAfterSkinEditor()
        {
            AddStep("push song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("song select hud ready", songSelectHudReady);
            AddStep("capture unscaled song select height", () => unscaledSongSelectHeight = songSelectScreen()!.ScreenSpaceDrawQuad.AABBFloat.Height);
            AddUntilStep("ez editor overlay available", () => Game.ChildrenOfType<EzSkinEditorOverlay>().Any());
            AddStep("open ez editor", () => Game.ChildrenOfType<EzSkinEditorOverlay>().Single().Toggle());
            AddUntilStep("editor workspace ready", () => Game.ChildrenOfType<EzSkinEditorOverlay>().Single().Workspace?.IsLoaded == true);
            AddUntilStep("song select scaled into editor", songSelectScaledBelowUnscaledHeight);
            AddUntilStep("song select stays attached to footer while editing", () => songSelectAttachedToScaledFooter());
            AddStep("close ez editor", () => Game.ChildrenOfType<EzSkinEditorOverlay>().Single().Toggle());
            AddUntilStep("editor closed", () => Game.ChildrenOfType<EzSkinEditorOverlay>().Single().State.Value == Visibility.Hidden);
            AddUntilStep("song select hud ready after editor", songSelectHudReady);
            AddUntilStep("song select restores full unscaled layout", songSelectLayoutRestored);
            AddAssert("song select hud flush with footer after editor", () => drawableBottomFlushWithFooterTop(songSelectHud()!));
        }

        [Test]
        public void TestSongSelectRestoresLayoutAfterOfficialSkinEditor()
        {
            AddStep("push song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("song select hud ready", songSelectHudReady);
            AddStep("capture unscaled song select height", () => unscaledSongSelectHeight = songSelectScreen()!.ScreenSpaceDrawQuad.AABBFloat.Height);
            AddUntilStep("official editor overlay available", () => Game.ChildrenOfType<SkinEditorOverlay>().Any());
            AddStep("open official editor", () => Game.ChildrenOfType<SkinEditorOverlay>().Single().Show());
            AddUntilStep("official editor visible", () => Game.ChildrenOfType<SkinEditorOverlay>().Single().State.Value == Visibility.Visible);
            AddUntilStep("song select scaled into editor", songSelectScaledBelowUnscaledHeight);
            AddUntilStep("song select stays attached to footer while editing", () => songSelectAttachedToScaledFooter());
            AddStep("close official editor", () => Game.ChildrenOfType<SkinEditorOverlay>().Single().Hide());
            AddUntilStep("official editor closed", () => Game.ChildrenOfType<SkinEditorOverlay>().Single().State.Value == Visibility.Hidden);
            AddUntilStep("song select hud ready after editor", songSelectHudReady);
            AddUntilStep("song select restores full unscaled layout", songSelectLayoutRestored);
            AddAssert("song select hud flush with footer after editor", () => drawableBottomFlushWithFooterTop(songSelectHud()!));
        }

        [Test]
        public void TestEzResultsV2PagesClearFooterWithoutBleed()
        {
            EzSoloResultsScreenV2 resultsScreen = null!;
            Box pageOneMarker = null!;
            Box pageTwoMarker = null!;

            AddStep("push ez results", () =>
            {
                var score = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
                score.BeatmapInfo = Game.Beatmap.Value.BeatmapInfo;
                score.Ruleset = score.BeatmapInfo.Ruleset;
                Game.ScreenStack.Push(resultsScreen = new EzSoloResultsScreenV2(score));
            });
            AddUntilStep("results pages ready", resultsPagesReady);
            AddStep("place page markers", () =>
            {
                var pages = resultsPages();
                pageOneMarker = createBottomMarker();
                pageTwoMarker = createBottomMarker();
                pages[0].Add(pageOneMarker);
                pages[1].Add(pageTwoMarker);
            });
            AddUntilStep("page 1 bottom flush with footer top", () =>
                pageOneMarker.IsLoaded && drawableBottomFlushWithFooterTop(pageOneMarker)
                && drawableBottomFlushWithFooterTop(resultsPages()[0]));
            AddAssert("results footer buttons flush with footer bar", () =>
            {
                var footer = Game.ChildrenOfType<ScreenFooter>().First();
                var back = footer.BackButton;
                var left = footer.ChildrenOfType<ScreenFooterButton>().FirstOrDefault(button => button is not ScreenBackButton);
                var argon = resultsScreen.ChildrenOfType<ArgonResultsFooter>().FirstOrDefault(item => item.Parent == resultsScreen);

                if (left?.IsLoaded != true || !back.IsLoaded || argon?.IsLoaded != true)
                    return false;

                var footerQuad = footer.ScreenSpaceDrawQuad.AABBFloat;
                return edgesFlush(left, footerQuad) && edgesFlush(back, footerQuad)
                       && System.Math.Abs(argon.DrawHeight - ScreenFooter.HEIGHT) <= tolerance;
            });
            AddUntilStep("background dim covers footer", () =>
            {
                var dim = resultsScreen.ChildrenOfType<Box>().SingleOrDefault(box => box.Name == "EzResultsV2BackgroundDim");
                var footer = Game.ChildrenOfType<ScreenFooter>().First();
                return dim != null
                       && dim.Alpha >= 0.4f
                       && dim.ScreenSpaceDrawQuad.AABBFloat.Bottom + tolerance >= footer.ScreenSpaceDrawQuad.AABBFloat.Bottom;
            });

            AddStep("open page 2", () => ((IResultsScreenV2)resultsScreen).SetExtendedView(ExtendedResultsView.MoreStatistics));
            AddUntilStep("page 2 selected", () => resultsScreen.SelectedEzPage.Value == 1);
            AddUntilStep("page 2 scrolled into view", () =>
            {
                var scroll = resultsScroll();
                var pages = resultsPages();
                return scroll != null
                       && pages.Length >= 2
                       && System.Math.Abs(scroll.Current - pages[0].DrawHeight) <= 2;
            });
            AddAssert("page 1 does not bleed into page 2", () =>
            {
                var scroll = resultsScroll()!;
                var pageOne = resultsPages()[0];
                return pageOne.ScreenSpaceDrawQuad.AABBFloat.Bottom <= scroll.ScreenSpaceDrawQuad.AABBFloat.Top + tolerance;
            });
            AddAssert("page 2 bottom content clears footer", () =>
            {
                var pageTwo = resultsPages()[1];
                return pageTwoMarker.IsLoaded
                       && drawableBottomFlushWithFooterTop(pageTwo)
                       && drawableBottomFlushWithFooterTop(pageTwoMarker);
            });
            AddAssert("page 2 can scroll to its bottom", () =>
            {
                var scroll = resultsScroll()!;
                return scroll.Current > 0
                       && scroll.ScrollContent.DrawHeight > scroll.DrawHeight + tolerance
                       && (scroll.IsScrolledToEnd()
                           || System.Math.Abs(scroll.Current + scroll.DrawHeight - scroll.ScrollContent.DrawHeight) <= 2);
            });
        }

        [Test]
        public void TestSoloResultsV2ExtendedViewClearsFooterWithoutBleed()
        {
            SoloResultsScreenV2 resultsScreen = null!;

            AddStep("push solo results v2", () =>
            {
                var score = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
                score.BeatmapInfo = Game.Beatmap.Value.BeatmapInfo;
                score.Ruleset = score.BeatmapInfo.Ruleset;
                Game.ScreenStack.Push(resultsScreen = new SoloResultsScreenV2(score)
                {
                    AllowWatchingReplay = true,
                    CanRetry = true,
                });
            });
            AddUntilStep("results loaded", () => resultsScreen.IsLoaded);
            AddUntilStep("page 1 fills area above footer", () =>
            {
                var main = resultsScreen.ChildrenOfType<EzHudSkinnableContainer>()
                                        .FirstOrDefault(container => container.Lookup.Lookup == GlobalSkinnableContainers.Results);
                return main?.IsLoaded == true && drawableBottomFlushWithFooterTop(main);
            });

            AddStep("open more statistics", () => resultsScreen.SetExtendedView(ExtendedResultsView.MoreStatistics));
            AddUntilStep("extended view selected", () => resultsScreen.ActiveExtendedView.Value == ExtendedResultsView.MoreStatistics);
            AddUntilStep("extended view scrolled into view", () =>
            {
                var scroll = resultsScreen.ChildrenOfType<UserTrackingScrollContainer>().FirstOrDefault();
                var main = resultsScreen.ChildrenOfType<EzHudSkinnableContainer>()
                                        .FirstOrDefault(container => container.Lookup.Lookup == GlobalSkinnableContainers.Results);
                return scroll != null && main != null && scroll.Current + tolerance >= main.DrawHeight - 2;
            });
            AddAssert("page 1 does not bleed into extended view", () =>
            {
                var scroll = resultsScreen.ChildrenOfType<UserTrackingScrollContainer>().First();
                var main = resultsScreen.ChildrenOfType<EzHudSkinnableContainer>()
                                        .First(container => container.Lookup.Lookup == GlobalSkinnableContainers.Results);
                return main.ScreenSpaceDrawQuad.AABBFloat.Bottom <= scroll.ScreenSpaceDrawQuad.AABBFloat.Top + tolerance;
            });
            AddUntilStep("watch replay flush with footer bar", () =>
            {
                var footer = Game.ChildrenOfType<ScreenFooter>().First();
                var watch = footer.ChildrenOfType<ShearedButtonWithIcon>()
                                  .FirstOrDefault(button => button.Text == ResultsScreenStrings.WatchReplayFooterButtonText);
                return watch?.IsLoaded == true && edgesFlush(watch, footer.ScreenSpaceDrawQuad.AABBFloat);
            });
        }

        [Test]
        public void TestEzResultsV2DirectPagingAndHiddenScrollbar()
        {
            EzSoloResultsScreenV2 resultsScreen = null!;

            AddStep("push ez results", () =>
            {
                var score = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
                score.BeatmapInfo = Game.Beatmap.Value.BeatmapInfo;
                score.Ruleset = score.BeatmapInfo.Ruleset;
                Game.ScreenStack.Push(resultsScreen = new EzSoloResultsScreenV2(score));
            });
            AddUntilStep("results pages ready", resultsPagesReady);
            AddAssert("upstream results scrollbar hidden", () =>
            {
                var upstream = resultsScreen.ChildrenOfType<UserTrackingScrollContainer>().ToArray();
                return upstream.Length > 0 && upstream.All(scroll => !scroll.ScrollbarVisible);
            });

            AddStep("move mouse to results centre", () => InputManager.MoveMouseTo(resultsScroll()!.ScreenSpaceDrawQuad.Centre));
            AddStep("wheel down burst", () =>
            {
                InputManager.ScrollBy(new Vector2(0, -1));
                InputManager.ScrollBy(new Vector2(0, -1));
                InputManager.ScrollBy(new Vector2(0, -1));
            });
            AddUntilStep("wheel down turns to page 2 only", () => resultsScreen.SelectedEzPage.Value == 1 && pageLanded(1));
            AddWaitStep("end wheel gesture", 5);
            AddAssert("still on page 2", () => resultsScreen.SelectedEzPage.Value == 1 && pageLanded(1));

            AddStep("wheel up", () => InputManager.ScrollBy(new Vector2(0, 1)));
            AddUntilStep("wheel up turns to page 1", () => resultsScreen.SelectedEzPage.Value == 0 && pageLanded(0));

            AddWaitStep("end wheel gesture", 5);
            AddStep("drag up beyond threshold", () =>
            {
                var centre = resultsScroll()!.ScreenSpaceDrawQuad.Centre;
                InputManager.MoveMouseTo(centre + new Vector2(300, 100));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(centre + new Vector2(300, 20));
                InputManager.MoveMouseTo(centre + new Vector2(300, -80));
            });
            AddAssert("page stays put while dragging", () => pageLanded(0));
            AddStep("release drag", () => InputManager.ReleaseButton(MouseButton.Left));
            AddUntilStep("drag up turns to page 2", () => resultsScreen.SelectedEzPage.Value == 1 && pageLanded(1));

            AddStep("drag down beyond threshold", () =>
            {
                var centre = resultsScroll()!.ScreenSpaceDrawQuad.Centre;
                InputManager.MoveMouseTo(centre + new Vector2(300, -100));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(centre + new Vector2(300, -20));
                InputManager.MoveMouseTo(centre + new Vector2(300, 80));
                InputManager.ReleaseButton(MouseButton.Left);
            });
            AddUntilStep("drag down turns to page 1", () => resultsScreen.SelectedEzPage.Value == 0 && pageLanded(0));
        }

        private bool pageLanded(int index)
        {
            var scroll = resultsScroll();
            var pages = resultsPages();
            return scroll != null
                   && index < pages.Length
                   && System.Math.Abs(scroll.Current - pages[index].Y) <= tolerance
                   && System.Math.Abs(scroll.Target - pages[index].Y) <= tolerance;
        }

        private bool songSelectHudReady()
            => songSelectScreen()?.IsLoaded == true
               && songSelectHud()?.IsLoaded == true
               && Game.ChildrenOfType<ScreenFooter>().FirstOrDefault()?.State.Value == Visibility.Visible;

        private SoloSongSelect? songSelectScreen()
            => Game.ScreenStack.CurrentScreen as SoloSongSelect;

        private EzLayoutContainer? songSelectHud()
            => Game.ChildrenOfType<EzLayoutLayer>().SingleOrDefault()?.SongSelectContainer;

        private bool resultsPagesReady()
        {
            var pages = resultsPages();
            return Game.ScreenStack.CurrentScreen is EzSoloResultsScreenV2 { IsLoaded: true }
                   && pages.Length >= 2
                   && pages.All(page => page.IsLoaded && page.DrawHeight > 0)
                   && resultsScroll()?.IsLoaded == true;
        }

        private EzResultsV2Page[] resultsPages()
            => Game.ChildrenOfType<EzLayoutLayer>().SingleOrDefault()?.ResultsContainer?.Components.OfType<EzResultsV2Page>().ToArray()
               ?? [];

        private EzResultsV2ScrollContainer? resultsScroll()
            => Game.ChildrenOfType<EzResultsV2ScrollContainer>().FirstOrDefault();

        private bool songSelectScaledBelowUnscaledHeight()
        {
            var songSelect = songSelectScreen();
            return songSelect?.IsLoaded == true
                   && unscaledSongSelectHeight > 0
                   && songSelect.ScreenSpaceDrawQuad.AABBFloat.Height + tolerance < unscaledSongSelectHeight;
        }

        private bool songSelectAttachedToScaledFooter()
        {
            var songSelect = songSelectScreen();
            var footer = Game.ChildrenOfType<ScreenFooter>().FirstOrDefault();
            if (songSelect?.IsLoaded != true || footer?.IsLoaded != true)
                return false;

            var window = Game.ScreenSpaceDrawQuad.AABBFloat;
            var footerQuad = footer.ScreenSpaceDrawQuad.AABBFloat;
            return System.Math.Abs(songSelect.ScreenSpaceDrawQuad.AABBFloat.Bottom - footerQuad.Top) <= 2f
                   && footerQuad.Bottom + tolerance < window.Bottom;
        }

        private bool songSelectLayoutRestored()
        {
            var songSelect = songSelectScreen();
            var footer = Game.ChildrenOfType<ScreenFooter>().FirstOrDefault();
            if (songSelect?.IsLoaded != true || footer?.IsLoaded != true || Game.Toolbar?.IsLoaded != true)
                return false;

            var window = Game.ScreenSpaceDrawQuad.AABBFloat;
            var songQuad = songSelect.ScreenSpaceDrawQuad.AABBFloat;
            var footerQuad = footer.ScreenSpaceDrawQuad.AABBFloat;
            var toolbarQuad = Game.Toolbar.ScreenSpaceDrawQuad.AABBFloat;
            var scaling = Game.ChildrenOfType<ScalingContainer>().First(container => container.Parent == Game.ScreenOffsetContainer);
            var scalingQuad = scaling.ScreenSpaceDrawQuad.AABBFloat;

            return System.Math.Abs(songQuad.Top - scalingQuad.Top) <= tolerance
                   && System.Math.Abs(songQuad.Top - toolbarQuad.Bottom) <= tolerance
                   && System.Math.Abs(songQuad.Bottom - footerQuad.Top) <= tolerance
                   && System.Math.Abs(songQuad.Left - window.Left) <= tolerance
                   && System.Math.Abs(songQuad.Right - window.Right) <= tolerance
                   && System.Math.Abs(songQuad.Height - scalingQuad.Height) <= tolerance
                   && System.Math.Abs(footerQuad.Top - songQuad.Bottom) <= tolerance
                   && System.Math.Abs(footerQuad.Bottom - window.Bottom) <= tolerance
                   && System.Math.Abs(footerQuad.Left - window.Left) <= tolerance
                   && System.Math.Abs(footerQuad.Right - window.Right) <= tolerance
                   && System.Math.Abs(footerQuad.Height - ScreenFooter.HEIGHT) <= tolerance
                   && System.Math.Abs(songQuad.Height + footerQuad.Height + toolbarQuad.Height - window.Height) <= tolerance * 2;
        }

        private bool drawableBottomFlushWithFooterTop(Drawable drawable)
        {
            var footer = Game.ChildrenOfType<ScreenFooter>().FirstOrDefault();
            return footer?.IsLoaded == true
                   && drawable.IsLoaded
                   && System.Math.Abs(drawable.ScreenSpaceDrawQuad.AABBFloat.Bottom - footer.ScreenSpaceDrawQuad.AABBFloat.Top) <= tolerance;
        }

        private static bool edgesFlush(Drawable drawable, Framework.Graphics.Primitives.RectangleF footerQuad)
        {
            var quad = drawable.ScreenSpaceDrawQuad.AABBFloat;
            return System.Math.Abs(quad.Top - footerQuad.Top) <= tolerance
                   && System.Math.Abs(quad.Bottom - footerQuad.Bottom) <= tolerance
                   && System.Math.Abs(quad.Height - ScreenFooter.HEIGHT) <= tolerance;
        }

        private static Box createBottomMarker() => new Box
        {
            Anchor = Anchor.BottomCentre,
            Origin = Anchor.BottomCentre,
            Size = new Vector2(24, 8),
            Y = 0,
        };
    }
}
