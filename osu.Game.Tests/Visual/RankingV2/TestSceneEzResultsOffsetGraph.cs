// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual.Ranking;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneEzResultsOffsetGraph : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        [Test]
        public void TestRealScoreShowsOffsetGraphOnly()
        {
            EzResultsOffsetGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set mania score", () => score.Value = createManiaScore());
            AddStep("create offset graph", () => Child = graph = new EzResultsOffsetGraph
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Size = new Vector2(480, 220),
            });
            AddUntilStep("offset graph loaded", () => graph.ChildrenOfType<EzScoreGraphBase>().Any());
            AddUntilStep("offset graph drawn", () => graph.ChildrenOfType<Path>().Any());
            AddAssert("graph only flags", () => graph.ChildrenOfType<EzScoreGraphBase>().All(g => !g.ShowText && !g.ShowHealthGraph && !g.ShowBoundaryLabels));
            AddAssert("no mixed text", () => !hasMixedText(graph));
            AddAssert("no health line", () => !graph.ChildrenOfType<EzScoreGraphBase.HealthLine>().Any());
            AddAssert("no red path", () => !graph.ChildrenOfType<Path>().Any(isRedPath));
            AddAssert("inner graph fills host", () => innerGraphFillsHost(graph));
            AddAssert("mania judgement lines stay inside host", () => judgementLinesInside(graph));
            AddUntilStep("mania scatter ready or session unavailable", () => graph.ChildrenOfType<GirdPoints>().Any() || graph.ChildrenOfType<Path>().Any());
            AddAssert("mania scatter stays inside host", () => scatterVisibleInside(graph, requirePoints: false));
        }

        [Test]
        public void TestOsuScoreShowsFallbackScatterInsideHost()
        {
            EzResultsOffsetGraph graph = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set osu score", () => score.Value = createOsuScore());
            AddStep("create offset graph", () => Child = graph = new EzResultsOffsetGraph
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Size = new Vector2(480, 220),
            });
            AddUntilStep("osu fallback drawn", () => graph.ChildrenOfType<EzScoreGraphBase>().Any() && (graph.ChildrenOfType<Path>().Any() || graph.ChildrenOfType<GirdPoints>().Any()));
            AddAssert("osu inner graph fills host", () => innerGraphFillsHost(graph));
            AddAssert("osu judgement lines stay inside host", () => judgementLinesInside(graph));
            AddAssert("osu scatter stays inside host", () => scatterVisibleInside(graph, requirePoints: true));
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
            AddStep("create offset graph", () => Child = graph = new EzResultsOffsetGraph
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Size = new Vector2(480, 220),
            });
            AddUntilStep("preview scatter loaded", () => graph.ChildrenOfType<Box>().Count() >= 5);
            AddAssert("no mixed text", () => !hasMixedText(graph));
            AddAssert("no health line", () => !graph.ChildrenOfType<EzScoreGraphBase.HealthLine>().Any());
            AddAssert("no red preview line", () => !graph.ChildrenOfType<Box>().Any(isRedBox) && !graph.ChildrenOfType<Path>().Any(isRedPath));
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
            AddAssert("v1 keeps mixed defaults", () => spaceGraph.ShowText && spaceGraph.ShowHealthGraph && spaceGraph.ShowBoundaryLabels);
            AddUntilStep("v1 still shows text", () => hasMixedText(spaceGraph));
        }

        private ScoreInfo createManiaScore()
        {
            var created = TestResources.CreateTestScoreInfo(new ManiaRuleset().RulesetInfo);
            created.BeatmapInfo = Beatmap.Value.BeatmapInfo;
            created.Ruleset = created.BeatmapInfo.Ruleset.OnlineID == 3 ? created.BeatmapInfo.Ruleset : new ManiaRuleset().RulesetInfo;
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

        private static bool innerGraphFillsHost(EzResultsOffsetGraph graph)
        {
            var inner = graph.ChildrenOfType<EzScoreGraphBase>().SingleOrDefault();
            return inner != null
                   && inner.DrawWidth > 0
                   && inner.DrawHeight > 0
                   && inner.DrawHeight <= graph.DrawHeight + 1
                   && inner.DrawWidth <= graph.DrawWidth + 1;
        }

        private static bool judgementLinesInside(EzResultsOffsetGraph graph)
        {
            var host = graph.ScreenSpaceDrawQuad.AABBFloat;
            var paths = graph.ChildrenOfType<Path>().Where(path => path.Vertices.Count > 0).ToArray();

            if (paths.Length == 0)
                return false;

            return paths.All(path => quadInside(host, path.ScreenSpaceDrawQuad.AABBFloat) && pathVerticesInside(host, path));
        }

        private static bool scatterVisibleInside(EzResultsOffsetGraph graph, bool requirePoints)
        {
            var host = graph.ScreenSpaceDrawQuad.AABBFloat;
            var points = graph.ChildrenOfType<GirdPoints>().ToArray();

            if (points.Length == 0)
                return !requirePoints && judgementLinesInside(graph);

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

        private static bool hasMixedText(Drawable drawable)
            => drawable.ChildrenOfType<SpriteText>().Any() || drawable.ChildrenOfType<SimpleStatisticTable>().Any();

        private static bool isRedPath(Path path)
            => isRedDominant(path.Colour.AverageColour);

        private static bool isRedBox(Box box)
            => isRedDominant(box.Colour.AverageColour);

        private static bool isRedDominant(Color4 colour)
            => colour.R > 0.6f && colour.G < 0.4f && colour.B < 0.4f;
    }
}
