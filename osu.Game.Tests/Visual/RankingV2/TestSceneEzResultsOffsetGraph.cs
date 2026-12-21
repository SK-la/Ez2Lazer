// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual.Ranking;
using osuTK;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneEzResultsOffsetGraph : OsuTestScene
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
        public void TestRealScoreShowsOffsetGraphOnly()
        {
            EzResultsOffsetGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set mania score", () => score.Value = createManiaScore());
            AddStep("create offset graph", () => Child = graph = createGraph());
            AddUntilStep("offset graph loaded", () => graph.ChildrenOfType<EzScoreGraphBase>().Any());
            AddUntilStep("mania scatter ready", () => graph.ChildrenOfType<GirdPoints>().Any());
            AddAssert("graph keeps labels without mixed table or health", () => graph.ChildrenOfType<EzScoreGraphBase>().All(g => !g.ShowText && !g.ShowHealthGraph && g.ShowBoundaryLabels));
            AddAssert("no mixed statistics table", () => !graph.ChildrenOfType<SimpleStatisticTable>().Any());
            AddAssert("no health line", () => !graph.ChildrenOfType<EzScoreGraphBase.HealthLine>().Any());
            AddAssert("inner graph fills host", () => innerGraphFillsHost(graph));
            AddAssert("mania judgement lines stay inside host", () => judgementLinesInside(graph));
            AddAssert("mania boundary labels stay inside host", () => boundaryLabelsInside(graph));
            AddAssert("mania scatter stays inside host", () => scatterVisibleInside(graph));
            AddAssert("mania plot starts near host left", () => plotStartsNearLeft(graph));
        }

        [Test]
        public void TestOsuScoreShowsFallbackScatterInsideHost()
        {
            EzResultsOffsetGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set osu score", () => score.Value = createOsuScore());
            AddStep("create offset graph", () => Child = graph = createGraph());
            AddUntilStep("osu fallback drawn", () => graph.ChildrenOfType<EzScoreGraphBase>().Any() && graph.ChildrenOfType<GirdPoints>().Any());
            AddAssert("osu inner graph fills host", () => innerGraphFillsHost(graph));
            AddAssert("osu judgement lines stay inside host", () => judgementLinesInside(graph));
            AddAssert("osu boundary labels stay inside host", () => boundaryLabelsInside(graph));
            AddAssert("osu scatter stays inside host", () => scatterVisibleInside(graph));
        }

        [Test]
        public void TestUnsizedOffsetGraphKeepsDefaultHostSize()
        {
            EzResultsOffsetGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set osu score", () => score.Value = createOsuScore());
            AddStep("create unsized offset graph", () => Child = graph = new EzResultsOffsetGraph
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("unsized graph loaded", () => graph.IsLoaded && graph.ChildrenOfType<EzScoreGraphBase>().Any() && graph.ChildrenOfType<GirdPoints>().Any());
            AddAssert("default host size matches health graph", () => graph.DrawSize.X == EzResultsGraphComponent.DEFAULT_WIDTH && graph.DrawSize.Y == EzResultsGraphComponent.DEFAULT_HEIGHT);
            AddAssert("unsized inner graph fills host", () => innerGraphFillsHost(graph));
            AddAssert("unsized judgement lines stay inside host", () => judgementLinesInside(graph));
            AddAssert("unsized boundary labels stay inside host", () => boundaryLabelsInside(graph));
            AddAssert("unsized scatter stays inside host", () => scatterVisibleInside(graph));
            AddAssert("unsized plot starts near host left", () => plotStartsNearLeft(graph));
        }

        [Test]
        public void TestHealthAndOffsetPlotAreasAlignWhenStacked()
        {
            EzResultsHealthGraph health = null!;
            EzResultsOffsetGraph offset = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set osu score", () => score.Value = createOsuScore());
            AddStep("stack health and offset graphs", () =>
            {
                health = new EzResultsHealthGraph
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                };
                offset = new EzResultsOffsetGraph
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                };
                Child = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[] { health, offset },
                };
            });
            AddUntilStep("both graphs loaded", () => health.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any()
                                                    && offset.ChildrenOfType<GirdPoints>().Any());
            AddAssert("default sizes match", () => health.DrawSize == offset.DrawSize
                                                   && health.DrawWidth == EzResultsGraphComponent.DEFAULT_WIDTH
                                                   && health.DrawHeight == EzResultsGraphComponent.DEFAULT_HEIGHT);
            AddAssert("plot rectangles align", () => plotRectsAlign(health, offset));
        }

        [Test]
        public void TestHealthAndOffsetPreviewPlotAreasAlignWhenStacked()
        {
            EzResultsHealthGraph health = null!;
            EzResultsOffsetGraph offset = null!;

            AddStep("enable preview", () => previewState.IsLayoutEditorPreview = true);
            AddStep("set empty osu score", () =>
            {
                var empty = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
                empty.Statistics.Clear();
                empty.MaximumStatistics.Clear();
                empty.HitEvents.Clear();
                score.Value = empty;
            });
            AddStep("stack preview graphs", () =>
            {
                health = new EzResultsHealthGraph
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                };
                offset = new EzResultsOffsetGraph
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                };
                Child = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[] { health, offset },
                };
            });
            AddUntilStep("preview graphs loaded", () => health.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any()
                                                       && offset.ChildrenOfType<Framework.Graphics.Shapes.Box>().Count() >= 5
                                                       && !offset.ChildrenOfType<EzScoreGraphBase>().Any());
            AddAssert("preview default sizes match", () => health.DrawSize == offset.DrawSize
                                                           && health.DrawWidth == EzResultsGraphComponent.DEFAULT_WIDTH
                                                           && health.DrawHeight == EzResultsGraphComponent.DEFAULT_HEIGHT);
            AddAssert("preview plot rectangles align", () => previewPlotRectsAlign(health, offset));
            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
        }

        [Test]
        public void TestBackgroundToggleHidesPanel()
        {
            EzResultsOffsetGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set osu score", () => score.Value = createOsuScore());
            AddStep("create offset graph", () => Child = graph = createGraph());
            AddUntilStep("osu fallback drawn", () => graph.ChildrenOfType<EzScoreGraphBase>().Any() && graph.ChildrenOfType<GirdPoints>().Any());
            AddAssert("background visible by default", () => TestSceneEzResultsHealthGraph.backgroundVisible(graph));
            AddStep("hide background", () => graph.ShowBackground.Value = false);
            AddAssert("background hidden", () => !TestSceneEzResultsHealthGraph.backgroundVisible(graph));
            AddAssert("scatter remains inside host", () => scatterVisibleInside(graph));
            AddStep("show background", () => graph.ShowBackground.Value = true);
            AddAssert("background visible again", () => TestSceneEzResultsHealthGraph.backgroundVisible(graph));
        }

        [Test]
        public void TestUnavailableThenValidScoreKeepsPanelAndBackgroundToggle()
        {
            EzResultsOffsetGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set empty mania score", () =>
            {
                var empty = createManiaScore();
                empty.HitEvents.Clear();
                score.Value = empty;
            });
            AddStep("create offset graph", () => Child = graph = createGraph());
            AddUntilStep("empty score leaves offset graph unavailable", () => graph.IsLoaded
                                                                              && !graph.ChildrenOfType<EzScoreGraphBase>().Any()
                                                                              && graph.ChildrenOfType<EzResultsGraphPanel>().Any());
            AddStep("load valid osu score", () => score.Value = createOsuScore());
            AddUntilStep("scatter reloads after unavailable", () => graph.ChildrenOfType<GirdPoints>().Any());
            AddAssert("reloaded scatter stays inside host", () => scatterVisibleInside(graph));
            AddAssert("panel remains after reload", () => graph.ChildrenOfType<EzResultsGraphPanel>().Any());
            AddAssert("background visible after reload", () => TestSceneEzResultsHealthGraph.backgroundVisible(graph));
            AddStep("hide background after reload", () => graph.ShowBackground.Value = false);
            AddAssert("background toggle still hides panel", () => !TestSceneEzResultsHealthGraph.backgroundVisible(graph));
            AddAssert("scatter remains visible with background hidden", () => scatterVisibleInside(graph));
            AddStep("show background after reload", () => graph.ShowBackground.Value = true);
            AddAssert("background toggle still shows panel", () => TestSceneEzResultsHealthGraph.backgroundVisible(graph));
        }

        [Test]
        public void TestBackfilledHitEventsShowOffsetGraph()
        {
            EzResultsOffsetGraph graph = null!;
            ScoreInfo liveScore = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set empty mania score", () =>
            {
                liveScore = createManiaScore();
                liveScore.HitEvents.Clear();
                score.Value = liveScore;
            });
            AddStep("create offset graph", () => Child = graph = createGraph());
            AddUntilStep("empty score leaves offset graph unloaded", () => graph.IsLoaded && !graph.ChildrenOfType<EzScoreGraphBase>().Any());
            AddStep("backfill live score in place", () =>
            {
                liveScore.HitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();
                scoreDataCache.NotifyBackfilled();
            });
            AddUntilStep("backfilled scatter ready", () => graph.ChildrenOfType<GirdPoints>().Any());
            AddAssert("backfilled judgement lines stay inside host", () => judgementLinesInside(graph));
            AddAssert("backfilled boundary labels stay inside host", () => boundaryLabelsInside(graph));
            AddAssert("backfilled scatter stays inside host", () => scatterVisibleInside(graph));
        }

        [Test]
        public void TestLayoutPreviewShowsOffsetGraphOnly()
        {
            EzResultsOffsetGraph graph = null!;

            AddStep("enable preview", () => previewState.IsLayoutEditorPreview = true);
            AddStep("set empty mania score", () =>
            {
                var empty = TestResources.CreateTestScoreInfo(new ManiaRuleset().RulesetInfo);
                empty.Statistics.Clear();
                empty.MaximumStatistics.Clear();
                empty.HitEvents.Clear();
                score.Value = empty;
            });
            AddStep("create offset graph", () => Child = graph = createGraph());
            AddUntilStep("preview scatter loaded", () => graph.ChildrenOfType<Framework.Graphics.Shapes.Box>().Count() >= 5);
            AddAssert("no mixed statistics table", () => !graph.ChildrenOfType<SimpleStatisticTable>().Any());
            AddAssert("no health line", () => !graph.ChildrenOfType<EzScoreGraphBase.HealthLine>().Any());
            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
        }

        [Test]
        public void TestV1SpaceGraphKeepsTextAndHealthDefaults()
        {
            EzScoreGraphBase spaceGraph = null!;

            AddStep("create v1 space graph", () =>
            {
                var mania = new ManiaRuleset();
                var scoreInfo = createManiaScore();
                var playable = mania.CreateBeatmapConverter(Beatmap.Value.Beatmap).Convert();
                var item = mania.CreateStatisticsForScore(scoreInfo, playable).Single(statistic => statistic.Name.ToString() == "Space Graph");
                spaceGraph = (EzScoreGraphBase)item.CreateContent();
                Child = spaceGraph;
                spaceGraph.Size = new Vector2(640, 280);
            });
            AddUntilStep("v1 graph drawn", () => spaceGraph.ChildrenOfType<Path>().Any());
            AddAssert("v1 keeps mixed defaults", () => spaceGraph.ShowText && spaceGraph.ShowHealthGraph && spaceGraph.ShowBoundaryLabels && !spaceGraph.AllowStoredHitEventsFallback);
            AddUntilStep("v1 still shows text", () => spaceGraph.ChildrenOfType<SpriteText>().Any() || spaceGraph.ChildrenOfType<SimpleStatisticTable>().Any());
        }

        private static EzResultsOffsetGraph createGraph() => new EzResultsOffsetGraph
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            Size = new Vector2(480, 220),
        };

        private ScoreInfo createManiaScore()
        {
            var ruleset = new ManiaRuleset();
            var created = TestResources.CreateTestScoreInfo(ruleset.RulesetInfo);
            created.BeatmapInfo = Beatmap.Value.BeatmapInfo;
            created.Ruleset = ruleset.RulesetInfo;
            created.HitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();
            return created;
        }

        private ScoreInfo createOsuScore()
        {
            var created = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
            created.BeatmapInfo = Beatmap.Value.BeatmapInfo;
            created.Ruleset = created.BeatmapInfo.Ruleset;
            created.HitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();
            return created;
        }

        internal static bool plotRectsAlign(EzResultsHealthGraph health, EzResultsOffsetGraph offset)
        {
            var curve = health.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().SingleOrDefault();
            var inner = offset.ChildrenOfType<EzScoreGraphBase>().SingleOrDefault();

            if (curve == null || inner == null)
                return false;

            return rectsAlign(curve.PlotScreenRect, inner.PlotScreenRect);
        }

        internal static bool previewPlotRectsAlign(EzResultsHealthGraph health, EzResultsOffsetGraph offset)
        {
            var curve = health.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().SingleOrDefault();
            var preview = offset.ChildrenOfType<Container>().SingleOrDefault(container => container.Padding.Left == EzResultsGraphPanel.LABEL_GUTTER);

            if (curve == null || preview == null)
                return false;

            return rectsAlign(curve.PlotScreenRect, contentScreenRect(preview));
        }

        private static RectangleF contentScreenRect(Container container)
        {
            Vector2 topLeft = container.ToScreenSpace(new Vector2(container.Padding.Left, container.Padding.Top));
            Vector2 bottomRight = container.ToScreenSpace(container.DrawSize - new Vector2(container.Padding.Right, container.Padding.Bottom));
            return new RectangleF(topLeft.X, topLeft.Y, bottomRight.X - topLeft.X, bottomRight.Y - topLeft.Y);
        }

        private static bool rectsAlign(RectangleF first, RectangleF second)
            => first.Width > 0
               && first.Height > 0
               && Math.Abs(first.Left - second.Left) <= 1
               && Math.Abs(first.Right - second.Right) <= 1
               && Math.Abs(first.Top - second.Top) <= 1
               && Math.Abs(first.Bottom - second.Bottom) <= 1;

        internal static bool plotStartsNearLeft(EzResultsOffsetGraph graph)
        {
            var inner = graph.ChildrenOfType<EzScoreGraphBase>().SingleOrDefault();
            var path = graph.ChildrenOfType<Path>().FirstOrDefault(candidate => candidate.Vertices.Count > 0);

            if (inner == null || path == null)
                return false;

            var host = graph.ScreenSpaceDrawQuad.AABBFloat;
            float innerLeft = inner.ScreenSpaceDrawQuad.AABBFloat.Left - host.Left;
            float pathLeft = path.ScreenSpaceDrawQuad.AABBFloat.Left - host.Left;

            return innerLeft >= -2
                   && innerLeft <= 20
                   && pathLeft >= 0
                   && pathLeft <= 70;
        }

        internal static bool innerGraphFillsHost(EzResultsOffsetGraph graph)
        {
            var inner = graph.ChildrenOfType<EzScoreGraphBase>().SingleOrDefault();
            return inner != null
                   && inner.DrawWidth > 0
                   && inner.DrawHeight > 0
                   && inner.DrawHeight <= graph.DrawHeight + 1
                   && inner.DrawWidth <= graph.DrawWidth + 1;
        }

        internal static bool judgementLinesInside(EzResultsOffsetGraph graph)
        {
            var host = graph.ScreenSpaceDrawQuad.AABBFloat;
            var paths = graph.ChildrenOfType<Path>().Where(path => path.Vertices.Count > 0).ToArray();

            if (paths.Length == 0)
                return false;

            return paths.All(path => quadInside(host, path.ScreenSpaceDrawQuad.AABBFloat) && pathVerticesInside(host, path));
        }

        internal static bool boundaryLabelsInside(EzResultsOffsetGraph graph)
        {
            var host = graph.ScreenSpaceDrawQuad.AABBFloat;
            var labels = graph.ChildrenOfType<SpriteText>()
                              .Where(text => text.Text.ToString().Contains('+', System.StringComparison.Ordinal)
                                             || text.Text.ToString().Contains('-', System.StringComparison.Ordinal))
                              .ToArray();

            if (labels.Length == 0)
                return false;

            return labels.All(label => label.Alpha > 0 && quadInside(host, label.ScreenSpaceDrawQuad.AABBFloat));
        }

        internal static bool scatterVisibleInside(EzResultsOffsetGraph graph)
        {
            var host = graph.ScreenSpaceDrawQuad.AABBFloat;
            var points = graph.ChildrenOfType<GirdPoints>().ToArray();

            if (points.Length == 0)
                return false;

            return points.All(point => scatterVerticesInside(host, point));
        }

        private static bool pathVerticesInside(Framework.Graphics.Primitives.RectangleF host, Path path)
        {
            foreach (var vertex in path.Vertices)
            {
                var screen = path.ToScreenSpace(vertex);

                if (screen.X < host.Left - 2 || screen.X > host.Right + 2 || screen.Y < host.Top - 2 || screen.Y > host.Bottom + 2)
                    return false;
            }

            return path.Vertices.Count > 0;
        }

        private static bool scatterVerticesInside(Framework.Graphics.Primitives.RectangleF host, GirdPoints gird)
        {
            var field = typeof(GirdPoints).GetField("points", BindingFlags.Instance | BindingFlags.NonPublic);

            if (field?.GetValue(gird) is not System.Collections.IList list || list.Count == 0)
                return false;

            foreach (object? item in list)
            {
                if (item == null)
                    return false;

                var pos = (Vector2)item.GetType().GetField("Item1")!.GetValue(item)!;
                var screen = gird.ToScreenSpace(pos);

                if (screen.X < host.Left - 2 || screen.X > host.Right + 2 || screen.Y < host.Top - 2 || screen.Y > host.Bottom + 2)
                    return false;
            }

            return true;
        }

        private static bool quadInside(Framework.Graphics.Primitives.RectangleF host, Framework.Graphics.Primitives.RectangleF drawn)
            => drawn.Width > 0
               && drawn.Height > 0
               && drawn.Left >= host.Left - 2
               && drawn.Right <= host.Right + 2
               && drawn.Top >= host.Top - 2
               && drawn.Bottom <= host.Bottom + 2;
    }
}
