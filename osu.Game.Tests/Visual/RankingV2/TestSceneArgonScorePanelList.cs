// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Graphics.Containers;
using osu.Game.Overlays;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneArgonScorePanelList : OsuTestScene
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> currentScore = new Bindable<IScoreInfo>();

        [Cached(typeof(IBindableList<IScoreInfo>))]
        private readonly BindableList<IScoreInfo> displayedScores = new BindableList<IScoreInfo>();

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        private ArgonScorePanelList panel = null!;
        private ScoreInfo firstScore = null!;
        private ScoreInfo secondScore = null!;
        private ScoreInfo thirdScore = null!;

        [Test]
        public void TestMultipleScoresHighlightAndSwitch()
        {
            AddStep("reset state", resetPlayState);
            AddStep("seed scores", () =>
            {
                firstScore = createScore(ScoreRank.S, 980_000, 0.98, 800, DateTimeOffset.Now);
                secondScore = createScore(ScoreRank.A, 810_000, 0.94, 520, DateTimeOffset.Now.AddHours(-5));
                thirdScore = createScore(ScoreRank.B, 640_000, 0.88, 310, DateTimeOffset.Now.AddDays(-2));

                currentScore.Value = firstScore;
                displayedScores.Add(firstScore);
                displayedScores.Add(secondScore);
                displayedScores.Add(thirdScore);
            });
            AddStep("create panel", createPanel);
            AddUntilStep("three rows shown", () => panel.DisplayedScores.Count == 3 && panel.ChildrenOfType<ArgonScorePanelList.ScoreRow>().Count() == 3);
            AddAssert("current score highlighted", () => panel.GetRowForScore(firstScore)?.Selected == true);
            AddAssert("other rows not highlighted", () => panel.GetRowForScore(secondScore)?.Selected == false && panel.GetRowForScore(thirdScore)?.Selected == false);
            AddStep("click second score", () => panel.GetRowForScore(secondScore)!.ChildrenOfType<OsuClickableContainer>().Single().TriggerClick());
            AddUntilStep("second score selected", () => currentScore.Value == secondScore && panel.GetRowForScore(secondScore)?.Selected == true);
            AddAssert("first score no longer highlighted", () => panel.GetRowForScore(firstScore)?.Selected == false);
        }

        [Test]
        public void TestSkinEditorPreviewEntries()
        {
            AddStep("reset state", resetPlayState);
            AddStep("enable layout preview", () =>
            {
                previewState.IsLayoutEditorPreview = true;
                currentScore.Value = createScore(ScoreRank.S, 1_000_000, 0.95, 100, DateTimeOffset.Now);
            });
            AddStep("create panel", createPanel);
            AddUntilStep("preview rows shown", () => panel.PreviewEntriesAdded && panel.DisplayedScores.Count > 1);
            AddAssert("empty state hidden", () => !panel.EmptyStateVisible);
        }

        private void resetPlayState()
        {
            previewState.IsLayoutEditorPreview = false;
            displayedScores.Clear();
        }

        private void createPanel()
        {
            Child = new Container
            {
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Child = panel = new ArgonScorePanelList(),
            };
        }

        private ScoreInfo createScore(ScoreRank rank, long totalScore, double accuracy, int maxCombo, DateTimeOffset date)
        {
            var score = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
            score.Rank = rank;
            score.TotalScore = totalScore;
            score.Accuracy = accuracy;
            score.MaxCombo = maxCombo;
            score.Date = date;
            return score;
        }
    }
}
