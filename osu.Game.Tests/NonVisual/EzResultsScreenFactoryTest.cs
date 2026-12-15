// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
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
        public void TestNewResultsScreenSettingSelectsUpstreamOrEzV2()
        {
            ScoreInfo score = TestResources.CreateTestScoreInfo();

            Assert.That(EzResultsScreenFactory.Create(score, useUpstreamResultsV2: true), Is.TypeOf<SoloResultsScreenV2>());
            Assert.That(EzResultsScreenFactory.Create(score, useUpstreamResultsV2: false), Is.TypeOf<EzSoloResultsScreenV2>());
        }

        [Test]
        public void TestEzV2UsesUpstreamV2ContractWithoutReplacingV1Screen()
        {
            ScoreInfo score = TestResources.CreateTestScoreInfo();
            var ezResults = EzResultsScreenFactory.Create(score, useUpstreamResultsV2: false);

            Assert.That(ezResults, Is.InstanceOf<SoloResultsScreenV2>());
            Assert.That(ezResults, Is.Not.InstanceOf<SoloResultsScreen>());
        }
    }
}
