// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Game.Beatmaps;
using osu.Game.Graphics.UserInterface;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Overlays;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Online;
using osu.Game.Rulesets.Mania;
using osu.Game.Scoring;
using osu.Game.Screens.RankingV2.Extended;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osuTK;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneEzResultsNextStatisticsHeight : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached(typeof(IBindable<StarDifficulty>))]
        private readonly Bindable<StarDifficulty> starDifficulty = new Bindable<StarDifficulty>();

        [Cached(typeof(IBindable<PerformanceBreakdown?>))]
        private readonly Bindable<PerformanceBreakdown?> breakdown = new Bindable<PerformanceBreakdown?>();

        [Cached(typeof(IBindable<ScoreBasedUserStatisticsUpdate?>))]
        private readonly Bindable<ScoreBasedUserStatisticsUpdate?> statisticsUpdate = new Bindable<ScoreBasedUserStatisticsUpdate?>();

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        // 与用户保存的 Results.json 一致：底部居中锚点与原点，缩放约 0.765，保存高度 952.0036。
        private static readonly Vector2 saved_position = new Vector2(-204.82938f, 13.105545f);
        private static readonly Vector2 saved_scale = new Vector2(0.76502216f);
        private const float saved_height = 952.0036f;

        private Container stage = null!;
        private EzResultsNextStatisticsView view = null!;
        private EzResultsNextStatisticsView reloaded = null!;
        private float shownHeight;
        private float shownTop;
        private float shownBottom;
        private SerialisedDrawableInfo serialised = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("set mania score", () => score.Value = TestResources.CreateTestScoreInfo(new ManiaRuleset().RulesetInfo));
            AddStep("create stage", () => Child = stage = new Container { RelativeSizeAxes = Axes.Both });
        }

        [Test]
        public void TestHiddenGlobalStatisticsShrinksDownwardFromFixedTop()
        {
            AddStep("create bottom-origin view", () => stage.Child = view = createSavedView());

            AddUntilStep("statistics loaded", () => loaded(view));

            AddStep("show global statistics", () => scorePanel(view).ShowGlobalStatistics.Value = true);
            AddWaitStep("wait layout", 5);
            AddStep("record shown layout", () =>
            {
                shownHeight = view.DrawHeight;
                shownTop = topEdge(view);
                shownBottom = bottomEdge(view);
            });
            AddAssert("shown panel present", () => globalPanel(view).IsPresent);
            AddAssert("shown placement matches saved bottom origin", () => Precision.AlmostEquals(shownTop, expectedSavedTop(), 0.5f));
            AddAssert("vertical origin is top", () => view.Origin == Anchor.TopCentre);
            AddAssert("no compensating margin", () => view.Margin.Top == 0 && view.Margin.Bottom == 0 && view.Margin.Left == 0 && view.Margin.Right == 0);

            AddStep("hide global statistics", () => scorePanel(view).ShowGlobalStatistics.Value = false);
            AddWaitStep("wait layout", 5);

            AddAssert("global statistics hidden", () => globalPanel(view).Alpha == 0);
            AddAssert("hidden panel leaves layout", () => !globalPanel(view).IsPresent && !globalPanel(view).AlwaysPresent);
            AddAssert("height reduced", () => view.DrawHeight < shownHeight - 1);
            AddAssert("top edge stays fixed", () => Precision.AlmostEquals(topEdge(view), shownTop, 0.5f));
            AddAssert("bottom edge moved up", () => bottomEdge(view) < shownBottom - 1);
            AddAssert("no compensating margin", () => view.Margin.Top == 0 && view.Margin.Bottom == 0 && view.Margin.Left == 0 && view.Margin.Right == 0);

            AddStep("serialise while hidden", () => serialised = new SerialisedDrawableInfo(view));
            AddAssert("serialised origin is top", () => serialised.Origin == Anchor.TopCentre && serialised.Anchor == Anchor.BottomCentre);

            AddStep("reload saved placement", () =>
            {
                reloaded = new EzResultsNextStatisticsView();
                reloaded.ApplySerialisedInfo(serialised);
                stage.Child = reloaded;
            });
            AddUntilStep("reloaded statistics loaded", () => loaded(reloaded));
            AddStep("hide global statistics on reload", () => scorePanel(reloaded).ShowGlobalStatistics.Value = false);
            AddWaitStep("wait layout", 5);
            AddAssert("reloaded hidden panel leaves layout", () => !globalPanel(reloaded).IsPresent);
            AddAssert("reloaded top matches saved placement", () => Precision.AlmostEquals(topEdge(reloaded), shownTop, 0.5f));
            AddAssert("reloaded origin stays top", () => reloaded.Origin == Anchor.TopCentre);

            AddStep("show global statistics again", () => scorePanel(view).ShowGlobalStatistics.Value = true);
        }

        [Test]
        public void TestReloadOfOriginalBottomOriginKeepsSavedTop()
        {
            AddStep("create bottom-origin view", () => stage.Child = view = createSavedView());
            AddUntilStep("statistics loaded", () => loaded(view));
            AddStep("show global statistics", () => scorePanel(view).ShowGlobalStatistics.Value = true);
            AddWaitStep("wait layout", 5);
            AddStep("record shown top", () => shownTop = topEdge(view));

            AddStep("load original bottom-origin layout while hidden", () =>
            {
                reloaded = new EzResultsNextStatisticsView();
                reloaded.ApplySerialisedInfo(new SerialisedDrawableInfo
                {
                    Position = saved_position,
                    Scale = saved_scale,
                    Width = 1f,
                    Height = saved_height,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                });
                stage.Child = reloaded;
            });
            AddUntilStep("reloaded statistics loaded", () => loaded(reloaded));
            AddStep("hide global statistics on reload", () => scorePanel(reloaded).ShowGlobalStatistics.Value = false);
            AddWaitStep("wait layout", 5);

            AddAssert("hidden panel leaves layout", () => !globalPanel(reloaded).IsPresent && !globalPanel(reloaded).AlwaysPresent);
            AddAssert("top matches saved placement", () => Precision.AlmostEquals(topEdge(reloaded), shownTop, 0.5f));
            AddAssert("vertical origin is top", () => reloaded.Origin == Anchor.TopCentre);
            AddAssert("no compensating margin", () => reloaded.Margin.Top == 0 && reloaded.Margin.Bottom == 0 && reloaded.Margin.Left == 0 && reloaded.Margin.Right == 0);
        }

        [Test]
        public void TestTopOriginKeepsTopEdgeFixed()
        {
            AddStep("create top-anchored view", () => stage.Child = view = new EzResultsNextStatisticsView
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Position = new Vector2(40, 30),
                Width = 0.6f,
            });

            AddUntilStep("statistics loaded", () => loaded(view));

            AddStep("show global statistics", () => scorePanel(view).ShowGlobalStatistics.Value = true);
            AddWaitStep("wait layout", 5);
            AddStep("record shown layout", () =>
            {
                shownHeight = view.DrawHeight;
                shownTop = topEdge(view);
            });

            AddStep("hide global statistics", () => scorePanel(view).ShowGlobalStatistics.Value = false);
            AddWaitStep("wait layout", 5);

            AddAssert("hidden panel leaves layout", () => !globalPanel(view).IsPresent);
            AddAssert("height reduced", () => view.DrawHeight < shownHeight - 1);
            AddAssert("top edge stays fixed", () => Precision.AlmostEquals(topEdge(view), shownTop, 0.5f));
            AddAssert("origin unchanged", () => view.Origin == Anchor.TopLeft && view.Position == new Vector2(40, 30));
        }

        private EzResultsNextStatisticsView createSavedView() => new EzResultsNextStatisticsView
        {
            Anchor = Anchor.BottomCentre,
            Origin = Anchor.BottomCentre,
            Position = saved_position,
            Scale = saved_scale,
            Width = 1f,
            Height = saved_height,
        };

        /// <summary>
        /// 保存时原点在底部，顶边 = 底边 - 保存高度 × 缩放。底边由锚点和保存的 Position 决定。
        /// </summary>
        private float expectedSavedTop()
        {
            float bottom = stage.ToScreenSpace(new Vector2(0, stage.DrawHeight + saved_position.Y)).Y;
            return bottom - saved_height * saved_scale.Y;
        }

        private static bool loaded(EzResultsNextStatisticsView target) => target.ChildrenOfType<GlobalStatisticsUpdatePanel>().Any()
                                                                          && target.ChildrenOfType<TimingStatisticsPanel>().Any();

        private static float topEdge(EzResultsNextStatisticsView target) => target.ScreenSpaceDrawQuad.AABBFloat.Top;

        private static float bottomEdge(EzResultsNextStatisticsView target) => target.ScreenSpaceDrawQuad.AABBFloat.Bottom;

        private static ScoreInfoPanel scorePanel(EzResultsNextStatisticsView target) => target.ChildrenOfType<ScoreInfoPanel>().Single();

        private static GlobalStatisticsUpdatePanel globalPanel(EzResultsNextStatisticsView target) => target.ChildrenOfType<GlobalStatisticsUpdatePanel>().Single();
    }
}
