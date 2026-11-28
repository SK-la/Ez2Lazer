// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Skills;

namespace osu.Game.Tests.EzOsuGame.Skills
{
    [TestFixture]
    public class EzSkillTagUtilTest
    {
        [Test]
        public void Mina_tag_uses_the_top_positive_axis()
        {
            var tags = EzSkillTagUtil.FromAxes(EzAnalysisSystem.Mina, EzLocalProfileConstants.MANIA_RULESET_ID, new Dictionary<string, double>
            {
                ["overall"] = 100,
                ["stream"] = 2,
                ["jack"] = 3,
            }, maxTags: 1);

            Assert.That(tags.Single().Id, Is.EqualTo("jack"));
        }

        [Test]
        public void Key_pattern_readout_borrows_ssr_rating_but_keeps_its_own_tag_axes()
        {
            var readout = EzRulesetReadout.All(EzLocalProfileConstants.MANIA_RULESET_ID)
                                             .Single(static candidate => candidate.Id == EzRulesetReadout.KEY_PATTERN);

            Assert.That(readout.Rating, Is.EqualTo(EzAnalysisSystem.SSR));
            Assert.That(readout.SkillRating, Is.EqualTo(EzAnalysisSystem.SSR));
            Assert.That(readout.SkillAxisSystem, Is.EqualTo(EzAnalysisSystem.KeyPattern));
        }
    }
}
