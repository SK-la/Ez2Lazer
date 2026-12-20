// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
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
