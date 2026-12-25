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
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Beatmaps;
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

        [Cached(typeof(IBindable<StarDifficulty>))]
        private readonly Bindable<StarDifficulty> starDifficulty = new Bindable<StarDifficulty>();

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
        public void TestHomePageLoadsConfiguredDefault()
        {
            AddStep("layout 1280x720", () => showHomePage(new Vector2(1280, 720)));
            AddUntilStep("home page loaded", homePageReady);
            AddAssert("configured home components in order", homePageHasConfiguredComponents);

            AddStep("layout 1920x1080", () => showHomePage(new Vector2(1920, 1080)));
            AddUntilStep("home page loaded", homePageReady);
            AddAssert("configured home components in order", homePageHasConfiguredComponents);
            AddAssert("health graph shows accuracy", () => page.ChildrenOfType<EzResultsHealthGraph>().Single().ShowAccuracy.Value);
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
                var v2Page = this.ChildrenOfType<EzResultsV2Page>().FirstOrDefault();
                return scroll != null
                       && v2Page != null
                       && v2Page.DrawHeight > 0
                       && Precision.AlmostEquals(v2Page.DrawHeight, scroll.DrawHeight);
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
               && page.ChildrenOfType<EzResultsRankHud>().Single().IsLoaded
               && page.ChildrenOfType<ArgonScoreStatisticsGrid>().Single().DrawHeight > 0
               && page.ChildrenOfType<ArgonTotalScorePanel>().Single().IsLoaded
               && page.ChildrenOfType<ArgonPlayerInfoPanel>().Single().IsLoaded
               && page.ChildrenOfType<ArgonBeatmapInfoPanel>().Single().IsLoaded
               && page.ChildrenOfType<EzResultsScoreComparison>().Single().IsLoaded
               && page.ChildrenOfType<EzResultsColumnTimingGraphs>().Single().IsLoaded
               && page.ChildrenOfType<EzResultsHealthGraph>().Single().IsLoaded
               && page.ChildrenOfType<EzResultsOffsetGraph>().Single().IsLoaded;

        private bool homePageHasConfiguredComponents()
        {
            Type[] expected =
            [
                typeof(EzResultsRankHud),
                typeof(ArgonScoreStatisticsGrid),
                typeof(ArgonTotalScorePanel),
                typeof(ArgonPlayerInfoPanel),
                typeof(ArgonBeatmapInfoPanel),
                typeof(EzResultsScoreComparison),
                typeof(EzResultsColumnTimingGraphs),
                typeof(EzResultsHealthGraph),
                typeof(EzResultsOffsetGraph),
            ];

            return page.Children.Select(child => child.GetType()).SequenceEqual(expected);
        }
    }
}
