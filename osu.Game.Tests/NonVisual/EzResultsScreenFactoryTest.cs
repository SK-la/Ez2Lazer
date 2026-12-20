// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.RankingV2;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzResultsScreenFactoryTest
    {
        [Test]
        public void TestNewResultsScreenSettingTakesPriorityOverEzPageType()
        {
            ScoreInfo score = TestResources.CreateTestScoreInfo();

            Assert.That(EzResultsScreenFactory.Create(score, useUpstreamResultsV2: true, pageType: EzResultsPageType.EzV1), Is.TypeOf<SoloResultsScreenV2>());
            Assert.That(EzResultsScreenFactory.Create(score, useUpstreamResultsV2: false, pageType: EzResultsPageType.EzV1), Is.TypeOf<SoloResultsScreen>());
            Assert.That(EzResultsScreenFactory.Create(score, useUpstreamResultsV2: false, pageType: EzResultsPageType.EzV2), Is.TypeOf<EzSoloResultsScreenV2>());
        }

        [Test]
        public void TestEzV2UsesUpstreamV2ContractAndEzV1KeepsV1Screen()
        {
            ScoreInfo score = TestResources.CreateTestScoreInfo();
            var ezResults = EzResultsScreenFactory.Create(score, useUpstreamResultsV2: false, pageType: EzResultsPageType.EzV2);

            Assert.That(ezResults, Is.InstanceOf<SoloResultsScreenV2>());
            Assert.That(ezResults, Is.Not.InstanceOf<SoloResultsScreen>());

            var ezV1Results = EzResultsScreenFactory.Create(score, useUpstreamResultsV2: false, pageType: EzResultsPageType.EzV1);
            Assert.That(ezV1Results, Is.InstanceOf<SoloResultsScreen>());
        }
    }
}
