// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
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

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneEzResultsScoreComparison : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        [Test]
        public void TestRealScoreShowsComparisonTextOnly()
        {
            EzResultsScoreComparison comparison = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set mania score", () => score.Value = createManiaScore());
            AddStep("create comparison", () => Child = comparison = new EzResultsScoreComparison
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("comparison table loaded", () => comparison.ChildrenOfType<SimpleStatisticTable>().Any());
            AddAssert("shows original now and v1 labels", () => comparison.ChildrenOfType<SpriteText>().Any(text => text.Text.ToString() == "Acc Original")
                                                                && comparison.ChildrenOfType<SpriteText>().Any(text => text.Text.ToString() == "Acc Now Setting")
                                                                && comparison.ChildrenOfType<SpriteText>().Any(text => text.Text.ToString() == "Acc v1 Algorithm"));
            AddAssert("no scatter graph", () => !comparison.ChildrenOfType<EzScoreGraphBase>().Any());
            AddAssert("no health curve", () => !comparison.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
        }

        [Test]
        public void TestLayoutPreviewShowsComparisonTextOnly()
        {
            EzResultsScoreComparison comparison = null!;

            AddStep("enable preview", () => previewState.IsLayoutEditorPreview = true);
            AddStep("set empty mania score", () =>
            {
                var empty = TestResources.CreateTestScoreInfo(new ManiaRuleset().RulesetInfo);
                empty.Statistics.Clear();
                empty.MaximumStatistics.Clear();
                empty.HitEvents.Clear();
                score.Value = empty;
            });
            AddStep("create comparison", () => Child = comparison = new EzResultsScoreComparison
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            });
            AddUntilStep("preview table loaded", () => comparison.ChildrenOfType<SimpleStatisticTable>().Any());
            AddAssert("no scatter graph", () => !comparison.ChildrenOfType<EzScoreGraphBase>().Any());
            AddAssert("no health curve", () => !comparison.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
        }

        private ScoreInfo createManiaScore()
        {
            var created = TestResources.CreateTestScoreInfo(new ManiaRuleset().RulesetInfo);
            created.BeatmapInfo = Beatmap.Value.BeatmapInfo;
            created.Ruleset = created.BeatmapInfo.Ruleset.OnlineID == 3 ? created.BeatmapInfo.Ruleset : new ManiaRuleset().RulesetInfo;
            created.HitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();
            return created;
        }
    }
}
