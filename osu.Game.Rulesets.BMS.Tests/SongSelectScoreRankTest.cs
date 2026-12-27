// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Screens.Select;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class SongSelectScoreRankTest
    {
        [TestCase(0.72, ScoreRank.C, "A")] // EX rate 72%: osu cutoff gives C, BMS A starts at 6/9.
        [TestCase(6d / 9, ScoreRank.C, "A")]
        [TestCase(0.80, ScoreRank.B, "AA")]
        [TestCase(0.90, ScoreRank.A, "AAA")]
        [TestCase(0.30, ScoreRank.D, "E")]
        [TestCase(0.10, ScoreRank.D, "F")]
        public void TestBmsSongSelectRankUsesBmsGrade(double accuracy, ScoreRank storedRank, string expected)
        {
            var score = new ScoreInfo
            {
                Ruleset = new BMSRuleset().RulesetInfo,
                Accuracy = accuracy,
                Rank = storedRank,
            };

            (string text, _) = SongSelectScoreRank.ForScore(score);

            Assert.That(text, Is.EqualTo(expected));
        }

        [TestCase(0.72, ScoreRank.C)]
        [TestCase(0.95, ScoreRank.S)]
        [TestCase(1.0, ScoreRank.X)]
        [TestCase(1.0, ScoreRank.XH)]
        [TestCase(0.96, ScoreRank.SH)]
        public void TestNonBmsSongSelectRankKeepsStoredRank(double accuracy, ScoreRank storedRank)
        {
            var score = new ScoreInfo
            {
                Ruleset = new OsuRuleset().RulesetInfo,
                Accuracy = accuracy,
                Rank = storedRank,
            };

            (string text, ScoreRank colourRank) = SongSelectScoreRank.ForScore(score);

            Assert.Multiple(() =>
            {
                Assert.That(text, Is.EqualTo(DrawableRank.GetRankLetter(storedRank)));
                Assert.That(colourRank, Is.EqualTo(storedRank));
            });
        }
    }
}
