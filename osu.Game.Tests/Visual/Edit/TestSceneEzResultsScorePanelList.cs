// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Scoring;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.Edit
{
    public partial class TestSceneEzResultsScorePanelList : OsuTestScene
    {
        [Cached(typeof(IBindableList<IScoreInfo>))]
        private readonly BindableList<IScoreInfo> displayedScores = new BindableList<IScoreInfo>();

        private EzResultsScorePanelList scorePanelList = null!;

        [Test]
        public void TestListTracksInitialAndPagedScores()
        {
            ScoreInfo firstScore = TestResources.CreateTestScoreInfo();
            ScoreInfo secondScore = TestResources.CreateTestScoreInfo();

            AddStep("seed results scores", () => displayedScores.Add(firstScore));
            AddStep("add score panel list", () => Child = scorePanelList = new EzResultsScorePanelList());
            AddUntilStep("initial score panel appears", () => scorePanelList.GetScorePanels().Count() == 1);
            AddStep("append next score", () => displayedScores.Add(secondScore));
            AddUntilStep("next score panel appears", () => scorePanelList.GetScorePanels().Count() == 2);
        }
    }
}
