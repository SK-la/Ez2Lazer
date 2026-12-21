// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Overlays;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osuTK;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneEzResultsV2DefaultLayout : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        private EzResultsV2Page page = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("set score", () =>
            {
                previewState.IsLayoutEditorPreview = true;
                var testScore = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
                testScore.Rank = ScoreRank.S;
                testScore.Accuracy = 0.98;
                testScore.TotalScore = 980_000;
                score.Value = testScore;
            });
        }

        [Test]
        public void TestHomePageFitsSixteenByNine()
        {
            AddStep("layout 1280x720", () => showHomePage(new Vector2(1280, 720)));
            AddUntilStep("home page loaded", homePageReady);
            AddAssert("five home components", homePageHasFiveComponents);
            AddAssert("rank hud is square", rankHudIsSquare);
            AddAssert("components stay inside page", componentsStayInsidePage);
            AddAssert("corners clear centre hud", cornersClearCentreHud);

            AddStep("layout 1920x1080", () => showHomePage(new Vector2(1920, 1080)));
            AddUntilStep("home page loaded", homePageReady);
            AddAssert("five home components", homePageHasFiveComponents);
            AddAssert("rank hud is square", rankHudIsSquare);
            AddAssert("components stay inside page", componentsStayInsidePage);
            AddAssert("corners clear centre hud", cornersClearCentreHud);
        }

        [Test]
        public void TestPageHeightMatchesScrollHost()
        {
            AddStep("host dummy results pages", () =>
            {
                string path = Path.Combine(Path.GetTempPath(), "ez-results-gap-" + Guid.NewGuid().ToString("N"));
                var store = new EzConfigLayoutStore(new NativeStorage(path));
                var saved = new SkinLayoutInfo();
                saved.Update(null, new[]
                {
                    new SerialisedDrawableInfo(new EzResultsV2Page()),
                    new SerialisedDrawableInfo(new EzResultsV2Page()),
                });
                store.Save(EzLayoutFiles.RESULTS, saved, EzResultsPageType.EzV2, EzResultsPageDirection.Vertical);

                var layout = new EzLayoutContainer(store, EzLayoutFiles.RESULTS, null);
                Child = new EzResultsV2ScrollContainer(layout, new Bindable<int>(), new Bindable<bool>(true), EzResultsPageDirection.Vertical)
                {
                    RelativeSizeAxes = Axes.Both,
                };
            });
            AddUntilStep("page height matches host", () =>
            {
                var scroll = this.ChildrenOfType<EzResultsV2ScrollContainer>().SingleOrDefault();
                var page = this.ChildrenOfType<EzResultsV2Page>().FirstOrDefault();
                return scroll != null
                       && page != null
                       && page.DrawHeight > 0
                       && Precision.AlmostEquals(page.DrawHeight, scroll.DrawHeight);
            });
        }

        private void showHomePage(Vector2 size)
        {
            var defaults = EzResultsV2LayoutDefaults.CreateComponentsContainer();
            page = defaults.Children.OfType<EzResultsV2Page>().First();
            defaults.Remove(page, false);

            Child = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Size = size,
                Child = page,
            };

            page.RelativeSizeAxes = Axes.Both;
        }

        private bool homePageReady()
            => page.IsLoaded
               && page.ChildrenOfType<ArgonScoreStatisticsGrid>().Single().DrawHeight > 0
               && page.ChildrenOfType<EzResultsRankHud>().Single().IsLoaded
               && page.ChildrenOfType<EzResultsJudgementDistribution>().Single().IsLoaded
               && page.ChildrenOfType<ArgonScorePanelList>().Single().IsLoaded
               && page.ChildrenOfType<ArgonTotalScorePanel>().Single().IsLoaded;

        private bool homePageHasFiveComponents()
            => page.Children.Count == 5
               && page.ChildrenOfType<EzResultsRankHud>().Count() == 1
               && page.ChildrenOfType<ArgonScoreStatisticsGrid>().Count() == 1
               && page.ChildrenOfType<EzResultsJudgementDistribution>().Count() == 1
               && page.ChildrenOfType<ArgonScorePanelList>().Count() == 1
               && page.ChildrenOfType<ArgonTotalScorePanel>().Count() == 1;

        private bool rankHudIsSquare()
        {
            var hud = page.ChildrenOfType<EzResultsRankHud>().Single();
            return Precision.AlmostEquals(hud.DrawWidth, hud.DrawHeight)
                   && Precision.AlmostEquals(hud.DrawWidth, EzResultsV2LayoutDefaults.RANK_HUD_SIZE);
        }

        private bool componentsStayInsidePage()
        {
            var pageBounds = inflate(page.ScreenSpaceDrawQuad.AABBFloat, 1f);
            return page.Children.All(child => pageBounds.Contains(child.ScreenSpaceDrawQuad.AABBFloat));
        }

        private bool cornersClearCentreHud()
        {
            var hud = page.ChildrenOfType<EzResultsRankHud>().Single().ScreenSpaceDrawQuad.AABBFloat;
            Drawable[] corners =
            [
                page.ChildrenOfType<ArgonScoreStatisticsGrid>().Single(),
                page.ChildrenOfType<EzResultsJudgementDistribution>().Single(),
                page.ChildrenOfType<ArgonScorePanelList>().Single(),
                page.ChildrenOfType<ArgonTotalScorePanel>().Single(),
            ];

            return corners.All(corner => !hud.IntersectsWith(corner.ScreenSpaceDrawQuad.AABBFloat));
        }

        private static RectangleF inflate(RectangleF rect, float amount)
            => new RectangleF(rect.X - amount, rect.Y - amount, rect.Width + amount * 2, rect.Height + amount * 2);
    }
}
