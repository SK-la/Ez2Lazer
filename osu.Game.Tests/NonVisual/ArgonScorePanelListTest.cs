// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Scoring;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class ArgonScorePanelListTest
    {
        [Test]
        public void TestUnsubmittedScoresDoNotMatchByOnlineId()
        {
            var first = new ScoreInfo { OnlineID = -1 };
            var second = new ScoreInfo { OnlineID = -1 };
            var zeroFirst = new ScoreInfo { OnlineID = 0 };
            var zeroSecond = new ScoreInfo { OnlineID = 0 };

            Assert.That(ArgonScorePanelList.ScoresMatch(first, second), Is.False);
            Assert.That(ArgonScorePanelList.ScoresMatch(zeroFirst, zeroSecond), Is.False);
        }

        [Test]
        public void TestSubmittedScoresMatchByOnlineId()
        {
            var first = new ScoreInfo { OnlineID = 42 };
            var second = new ScoreInfo { OnlineID = 42 };
            var other = new ScoreInfo { OnlineID = 43 };

            Assert.That(ArgonScorePanelList.ScoresMatch(first, second), Is.True);
            Assert.That(ArgonScorePanelList.ScoresMatch(first, other), Is.False);
        }

        [Test]
        public void TestSameScoreInstanceMatches()
        {
            var score = new ScoreInfo { OnlineID = -1 };

            Assert.That(ArgonScorePanelList.ScoresMatch(score, score), Is.True);
        }
    }
}
