// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual.Ranking;
using osuTK;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneEzResultsHealthGraph : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        [Cached]
        private readonly EzResultsScoreDataCache scoreDataCache = new EzResultsScoreDataCache();

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private ScoreManager scoreManager { get; set; } = null!;

        [Resolved]
        private IEzReplaySession replaySession { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            scoreDataCache.Attach(beatmaps, scoreManager, replaySession);
        }

        [Test]
        public void TestRealScoreCurveStaysInsideGraph()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set fluctuating score", () => score.Value = createScore(fullHealth: false));
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("health curve loaded", () => graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("curve visible inside graph", () => curveVisibleInside(graph));
        }

        [Test]
        public void TestFullHealthCurveStaysInsideGraph()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set full health score", () => score.Value = createScore(fullHealth: true));
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("health curve loaded", () => graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("full health curve visible inside graph", () => curveVisibleInside(graph));
        }

        [Test]
        public void TestManiaScoreCurveStaysInsideGraph()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set mania score", () => score.Value = createScore(fullHealth: false, mania: true));
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("mania health curve loaded", () => graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("mania curve visible inside graph", () => curveVisibleInside(graph));
        }

        [Test]
        public void TestHitEventsWithoutStoredHealthStillDrawCurve()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set score with hit events only", () =>
            {
                var created = createScore(fullHealth: false);
                created.HealthGraph.Clear();
                score.Value = created;
            });
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("simulated curve loaded", () => graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("simulated curve visible inside graph", () => curveVisibleInside(graph));
        }

        [Test]
        public void TestStoredHealthGraphShowsWhenHitEventsAreMissing()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set score with health graph only", () =>
            {
                var created = createScore(fullHealth: false);
                created.HitEvents.Clear();
                score.Value = created;
            });
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("stored health curve loaded", () => graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("stored health curve visible inside graph", () => curveVisibleInside(graph));
        }

        [Test]
        public void TestDenseAndDegenerateHealthSeriesStayVisible()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set dense health score", () =>
            {
                var created = createScore(fullHealth: false);
                created.HealthGraph.Clear();

                for (int i = 0; i < 4000; ++i)
                    created.HealthGraph.Add(new HealthValue(i * 8, 0.35 + (i % 7) * 0.08));

                score.Value = created;
            });
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("dense curve loaded", () => graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("dense curve visible inside graph", () => curveVisibleInside(graph));
            AddAssert("health graph has no judgement partition", () => !graph.ChildrenOfType<EzResultsOffsetGraph>().Any()
                                                                      && !graph.ChildrenOfType<EzResultsJudgementDistribution>().Any());
        }

        [Test]
        public void TestHealthGraphShowsPercentagePanelStyle()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set fluctuating score", () => score.Value = createScore(fullHealth: false));
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("health curve loaded", () => graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("default graph size is non-zero", () => graph.DrawWidth > 1 && graph.DrawHeight > 1);
            AddAssert("percentage panel style visible", () => panelStyleVisible(graph));
            AddAssert("curve visible inside graph", () => curveVisibleInside(graph));
        }

        [Test]
        public void TestPreviewHealthGraphShowsPercentagePanelStyle()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("enable preview", () => previewState.IsLayoutEditorPreview = true);
            AddStep("set empty score", () =>
            {
                var empty = createScore(fullHealth: false);
                empty.HitEvents.Clear();
                empty.HealthGraph.Clear();
                score.Value = empty;
            });
            AddStep("create health graph", () => Child = graph = new EzResultsHealthGraph
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("preview curve loaded", () => graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("preview graph keeps default size", () => graph.DrawWidth == EzResultsGraphComponent.DEFAULT_WIDTH && graph.DrawHeight == EzResultsGraphComponent.DEFAULT_HEIGHT);
            AddAssert("preview uses percentage panel style", () => panelStyleVisible(graph));
            AddAssert("preview curve visible inside graph", () => curveVisibleInside(graph));
            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
        }

        [Test]
        public void TestBackgroundToggleHidesPanel()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set fluctuating score", () => score.Value = createScore(fullHealth: false));
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("health curve loaded", () => graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("background visible by default", () => backgroundVisible(graph));
            AddStep("hide background", () => graph.ShowBackground.Value = false);
            AddAssert("background hidden", () => !backgroundVisible(graph));
            AddAssert("curve remains visible", () => curveVisibleInside(graph));
            AddStep("show background", () => graph.ShowBackground.Value = true);
            AddAssert("background visible again", () => backgroundVisible(graph));
        }

        [Test]
        public void TestUnavailableThenValidScoreKeepsPanelAndBackgroundToggle()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set empty score", () =>
            {
                var empty = createScore(fullHealth: false);
                empty.HitEvents.Clear();
                empty.HealthGraph.Clear();
                score.Value = empty;
            });
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("empty score leaves graph unavailable", () => graph.IsLoaded
                                                                      && !graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any()
                                                                      && graph.ChildrenOfType<EzResultsGraphPanel>().Any());
            AddStep("load valid score", () => score.Value = createScore(fullHealth: false));
            AddUntilStep("curve reloads after unavailable", () => graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("reloaded curve visible inside graph", () => curveVisibleInside(graph));
            AddAssert("panel remains after reload", () => graph.ChildrenOfType<EzResultsGraphPanel>().Any());
            AddAssert("background visible after reload", () => backgroundVisible(graph));
            AddStep("hide background after reload", () => graph.ShowBackground.Value = false);
            AddAssert("background toggle still hides panel", () => !backgroundVisible(graph));
            AddAssert("curve remains visible with background hidden", () => curveVisibleInside(graph));
            AddStep("show background after reload", () => graph.ShowBackground.Value = true);
            AddAssert("background toggle still shows panel", () => backgroundVisible(graph));
        }

        [Test]
        public void TestInPlaceBackfillReloadsCurveAfterTriggerChange()
        {
            EzResultsHealthGraph graph = null!;
            ScoreInfo liveScore = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set empty score", () =>
            {
                liveScore = createScore(fullHealth: false);
                liveScore.HitEvents.Clear();
                liveScore.HealthGraph.Clear();
                score.Value = liveScore;
            });
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("empty score leaves curve unloaded", () => graph.IsLoaded && !graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddStep("backfill live score in place", () =>
            {
                liveScore.HitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();

                for (int i = 0; i < 80; ++i)
                    liveScore.HealthGraph.Add(new HealthValue(250 * i, 1 - i / 160.0));

                scoreDataCache.NotifyBackfilled();
            });
            AddUntilStep("backfilled curve loaded", () => graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("backfilled curve visible inside graph", () => curveVisibleInside(graph));
        }

        [Test]
        public void TestDisposingOneGraphKeepsAnotherGraphBound()
        {
            EzResultsHealthGraph first = null!;
            EzResultsHealthGraph second = null!;
            ScoreInfo liveScore = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set empty score", () =>
            {
                liveScore = createScore(fullHealth: false);
                liveScore.HitEvents.Clear();
                liveScore.HealthGraph.Clear();
                score.Value = liveScore;
            });
            AddStep("create two health graphs", () =>
            {
                first = createGraph();
                second = createGraph();
                Child = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Children = new Drawable[] { first, second },
                };
            });
            AddUntilStep("both graphs loaded empty", () => first.IsLoaded && second.IsLoaded
                && !first.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any()
                && !second.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddStep("dispose first graph", () => first.Expire());
            AddStep("backfill live score in place", () =>
            {
                liveScore.HitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();

                for (int i = 0; i < 80; ++i)
                    liveScore.HealthGraph.Add(new HealthValue(250 * i, 1 - i / 160.0));

                scoreDataCache.NotifyBackfilled();
            });
            AddUntilStep("remaining graph reloads", () => second.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("remaining curve visible inside graph", () => curveVisibleInside(second));
        }

        [Test]
        public void TestSerialisedGraphKeepsVisibleCurve()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set fluctuating score", () => score.Value = createScore(fullHealth: false));
            AddStep("round trip serialised graph", () =>
            {
                var original = createGraph();
                var restored = (EzResultsHealthGraph)new SerialisedDrawableInfo(original).CreateInstance();
                restored.Anchor = Anchor.Centre;
                restored.Origin = Anchor.Centre;
                Child = graph = restored;
            });
            AddUntilStep("serialised curve loaded", () => graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddAssert("serialised graph keeps size", () => graph.DrawWidth > 1 && graph.DrawHeight > 1);
            AddAssert("serialised curve visible inside graph", () => curveVisibleInside(graph));
        }

        [Test]
        public void TestRecordedHealthGraphInJudgementOrderDoesNotDrawBackwards()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set score whose recorded health graph follows judgement order", () =>
            {
                var created = createScore(fullHealth: false, mania: true);
                created.HealthGraph.Clear();

                // Gameplay records judgements in application order. A passive miss is applied after later
                // notes were already hit, but is stamped with the missed note's own (earlier) time.
                created.HealthGraph.Add(new HealthValue(0, 1));
                created.HealthGraph.Add(new HealthValue(3000, 0.9));
                created.HealthGraph.Add(new HealthValue(2000, 0.6));
                created.HealthGraph.Add(new HealthValue(5000, 0.7));
                created.HealthGraph.Add(new HealthValue(4000, 0.4));
                created.HealthGraph.Add(new HealthValue(7000, 0.5));
                score.Value = created;
            });
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("health curve loaded", () => graph.DisplayedSeries.Count > 0);
            AddAssert("displayed health times never go backwards", () => isNonDecreasing(graph.DisplayedSeries.Select(v => v.Time)));
            AddUntilStep("path vertices applied", () => healthPathVertices(graph).Count > 1);
            AddAssert("drawn path never goes backwards", () => isNonDecreasing(healthPathVertices(graph).Select(v => (double)v.X)));
        }

        [Test]
        public void TestStoredHealthGraphWithoutHitEventsIsDrawnInTimeOrder()
        {
            EzResultsHealthGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set health-only score with out-of-order points", () =>
            {
                var created = createScore(fullHealth: false, mania: true);
                created.HitEvents.Clear();
                created.HealthGraph.Clear();
                created.HealthGraph.Add(new HealthValue(0, 1));
                created.HealthGraph.Add(new HealthValue(3000, 0.9));
                created.HealthGraph.Add(new HealthValue(2000, 0.6));
                created.HealthGraph.Add(new HealthValue(5000, 0.7));
                score.Value = created;
            });
            AddStep("create health graph", () => Child = graph = createGraph());
            AddUntilStep("health curve loaded", () => graph.DisplayedSeries.Count > 0);
            AddAssert("displayed health times never go backwards", () => isNonDecreasing(graph.DisplayedSeries.Select(v => v.Time)));
        }

        private static IReadOnlyList<Vector2> healthPathVertices(EzResultsHealthGraph graph)
            => graph.ChildrenOfType<SmoothPath>().FirstOrDefault(p => p.Name == EzResultsHealthGraph.HealthCurve.HEALTH_PATH_NAME)?.Vertices ?? Array.Empty<Vector2>();

        private static bool isNonDecreasing(IEnumerable<double> values)
        {
            double? previous = null;

            foreach (double value in values)
            {
                if (previous != null && value < previous.Value - 0.001)
                    return false;

                previous = value;
            }

            return true;
        }

        private static EzResultsHealthGraph createGraph() => new EzResultsHealthGraph
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            Size = new Vector2(420, 120),
        };

        private ScoreInfo createScore(bool fullHealth, bool mania = false)
        {
            var ruleset = mania ? new ManiaRuleset().RulesetInfo : new OsuRuleset().RulesetInfo;
            var created = TestResources.CreateTestScoreInfo(ruleset);
            created.BeatmapInfo = Beatmap.Value.BeatmapInfo;
            created.Ruleset = ruleset;
            created.HitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();

            for (int i = 0; i < 80; ++i)
                created.HealthGraph.Add(new HealthValue(250 * i, fullHealth ? 1 : 1 - i / 160.0));

            return created;
        }

        internal static bool curveVisibleInside(EzResultsHealthGraph graph)
        {
            var curve = graph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().FirstOrDefault();
            var path = curve?.ChildrenOfType<SmoothPath>().FirstOrDefault();

            if (curve == null || path == null || path.Vertices.Count == 0)
                return false;

            if (graph.ChildrenOfType<EzResultsOffsetGraph>().Any() || graph.ChildrenOfType<EzResultsJudgementDistribution>().Any())
                return false;

            if (graph.Alpha <= 0 || curve.Alpha <= 0 || path.Alpha <= 0)
                return false;

            if (graph.DrawWidth <= 1 || graph.DrawHeight <= 1)
                return false;

            return drawableInside(graph, path) && labelsInside(graph);
        }

        internal static bool backgroundVisible(EzResultsGraphComponent graph)
        {
            var panel = graph.ChildrenOfType<EzResultsGraphPanel>().SingleOrDefault();
            var background = panel?.ChildrenOfType<Box>().SingleOrDefault();
            return background != null && background.Alpha > 0;
        }

        internal static bool panelStyleVisible(EzResultsHealthGraph graph)
        {
            var labels = graph.ChildrenOfType<SpriteText>().Select(text => text.Text.ToString()).ToArray();
            var grid = graph.ChildrenOfType<Circle>().ToArray();

            return labels.Any(text => text.Trim() == 1.ToLocalisableString(@"P0").ToString())
                   && labels.Any(text => text.Trim() == 0.5.ToLocalisableString(@"P0").ToString())
                   && labels.Any(text => text.Trim() == 0.ToLocalisableString(@"P0").ToString())
                   && grid.Length >= 5
                   && graph.ChildrenOfType<Box>().Any()
                   && curveVisibleInside(graph);
        }

        private static bool labelsInside(EzResultsHealthGraph graph)
        {
            var labels = graph.ChildrenOfType<SpriteText>().ToArray();

            return labels.Length >= 3 && labels.All(label => drawableInside(graph, label));
        }

        private static bool drawableInside(Drawable hostDrawable, Drawable drawnDrawable)
        {
            var host = hostDrawable.ScreenSpaceDrawQuad.AABBFloat;
            var drawn = drawnDrawable.ScreenSpaceDrawQuad.AABBFloat;

            return drawn.Width > 0
                   && drawn.Height > 0
                   && drawn.Left >= host.Left - 2
                   && drawn.Right <= host.Right + 2
                   && drawn.Top >= host.Top - 2
                   && drawn.Bottom <= host.Bottom + 2;
        }
    }
}
