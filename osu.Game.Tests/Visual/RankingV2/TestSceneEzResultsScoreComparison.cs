// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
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
using osu.Game.Rulesets.Mania.Mods;
using osu.Game.Rulesets.Mods;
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
        public void TestMultiplierModKeepsNowAndV1OnSameScoreBasis()
        {
            EzResultsScoreComparison comparison = null!;
            ScoreInfo withEasy = null!;
            ScoreInfo withoutMods = null!;

            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
            AddStep("set easy and nomod scores", () =>
            {
                withoutMods = createManiaScore();
                withEasy = createManiaScore();
                withEasy.Mods = new Mod[] { new ManiaModEasy() };
            });
            AddStep("show nomod comparison", () =>
            {
                score.Value = withoutMods;
                Child = comparison = new EzResultsScoreComparison
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                };
            });
            AddUntilStep("nomod comparison loaded", () => comparison.ChildrenOfType<SimpleStatisticTable>().Any() && comparison.DisplayedNowScore > 0 && comparison.DisplayedV1Score > 0);
            long nomodNow = 0;
            long nomodV1 = 0;
            AddStep("capture nomod scores", () =>
            {
                nomodNow = comparison.DisplayedNowScore;
                nomodV1 = comparison.DisplayedV1Score;
            });
            AddStep("show easy comparison", () => score.Value = withEasy);
            AddUntilStep("easy comparison loaded", () => comparison.ChildrenOfType<SimpleStatisticTable>().Any()
                                                        && comparison.DisplayedNowScore > 0
                                                        && comparison.DisplayedV1Score > 0
                                                        && comparison.DisplayedNowScore != nomodNow
                                                        && comparison.DisplayedV1Score != nomodV1);
            AddAssert("easy reduces both now and v1 scores", () => comparison.DisplayedNowScore < nomodNow && comparison.DisplayedV1Score < nomodV1);
            AddAssert("displayed scores match invariant formatting", () =>
            {
                string nowText = comparison.ChildrenOfType<SimpleStatisticItem<string>>().Single(item => item.Name == "Score Now Setting").Value;
                string v1Text = comparison.ChildrenOfType<SimpleStatisticItem<string>>().Single(item => item.Name == "Score v1 Algorithm").Value;
                string accText = comparison.ChildrenOfType<SimpleStatisticItem<string>>().Single(item => item.Name == "Acc Now Setting").Value;
                return nowText == formatScore(comparison.DisplayedNowScore)
                       && v1Text == formatScore(comparison.DisplayedV1Score)
                       && accText.Contains('.')
                       && !accText.Contains(',');
            });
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

        private static string formatScore(long score) => (score / 1000.0).ToString("F0", CultureInfo.InvariantCulture) + "k";
    }
}
