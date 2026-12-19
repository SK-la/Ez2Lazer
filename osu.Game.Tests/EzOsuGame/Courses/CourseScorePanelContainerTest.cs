// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Screens;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseScorePanelContainerTest
    {
        [Test]
        public void DisplaysRealScoresInTrackOrder()
        {
            var first = createScore(Guid.Parse("11111111-1111-1111-1111-111111111111"), "first-hash", 111);
            var second = createScore(Guid.Parse("22222222-2222-2222-2222-222222222222"), "second-hash", 222);
            var tracks = new[]
            {
                new CourseTrackResult { Order = 2, ScoreId = second.ID, ScoreHash = second.Hash, State = CourseTrackState.Passed },
                new CourseTrackResult { Order = 1, ScoreId = first.ID, ScoreHash = first.Hash, State = CourseTrackState.Passed },
            };
            var scores = new Dictionary<Guid, ScoreInfo>
            {
                [first.ID] = first,
                [second.ID] = second,
            };

            var container = new CourseScorePanelContainer(tracks, verifiedScores: scores);

            Assert.That(container.VerifiedScoresInTrackOrder, Is.EqualTo(new[] { first, second }));
            Assert.That(container.VerifiedScoresInTrackOrder[0]!.ID, Is.EqualTo(first.ID));
            Assert.That(container.VerifiedScoresInTrackOrder[0]!.Hash, Is.EqualTo("first-hash"));
            Assert.That(container.VerifiedScoresInTrackOrder[0]!.Ruleset.OnlineID, Is.EqualTo(3));
            Assert.That(container.VerifiedScoresInTrackOrder[0]!.Statistics[HitResult.Perfect], Is.EqualTo(111));
        }

        private static ScoreInfo createScore(Guid id, string hash, int perfectCount)
        {
            var ruleset = new ManiaRuleset().RulesetInfo;
            return new ScoreInfo
            {
                ID = id,
                Hash = hash,
                Ruleset = ruleset,
                StatisticsJson = $$"""{"Perfect":{{perfectCount}}}""",
                MaximumStatisticsJson = $$"""{"Perfect":{{perfectCount}}}""",
            };
        }
    }
}
