// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.Skills.SkillTag;

namespace osu.Game.Tests.EzOsuGame.Skills
{
    [TestFixture]
    public class EzSkillTagUtilTest
    {
        [Test]
        public void SelectProminentStops_when_the_candidate_is_closer_to_the_lower_neighbour()
        {
            EzSkillTag[] axes =
            [
                tag("1", 0.91),
                tag("2", 0.83),
                tag("3", 0.76),
                tag("4", 0.76),
                tag("5", 0.10),
                tag("6", 0.04),
            ];

            var prominent = EzSkillTagUtil.SelectProminent(axes, 3);

            Assert.That(prominent.Select(static axis => axis.Id), Is.EqualTo(new[] { "1" }));
        }

        [Test]
        public void SelectProminentKeeps_the_upper_cluster_on_equal_neighbour_gaps()
        {
            EzSkillTag[] axes =
            [
                tag("1", 0.90),
                tag("2", 0.80),
                tag("3", 0.70),
                tag("4", 0.30),
                tag("5", 0.20),
                tag("6", 0.10),
            ];

            var prominent = EzSkillTagUtil.SelectProminent(axes, 3);

            Assert.That(prominent.Select(static axis => axis.Id), Is.EqualTo(new[] { "1", "2", "3" }));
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

        [Test]
        public void Long_note_tags_follow_radar_spokes_and_keymode_subtype_rules()
        {
            var axes = new Dictionary<string, double>
            {
                [EzManiaLNAxis.Density.ToId()] = 0.5,
                [EzManiaLNAxis.Overlap.ToId()] = 2,
                [EzManiaLNAxis.Release.ToId()] = 20,
                [EzManiaLNAxis.Chord.ToId()] = 0.5,
                [EzManiaLNAxis.HoldP90.ToId()] = 400,
                [EzManiaLNAxis.General.ToId()] = 0.25,
                [EzManiaLNAxis.Inverse.ToId()] = 0.6,
                [EzManiaLNAxis.ReleaseSubtype.ToId()] = 0.8,
                [EzManiaLNAxis.Tech.ToId()] = 0.3,
                ["rc_ln"] = 100,
            };

            var sevenKeyTags = EzSkillTagUtil.FromLnAxes(axes, holdRatio: 0.5, keyCount: 7);
            var fourKeyTags = EzSkillTagUtil.FromLnAxes(axes, holdRatio: 0.5, keyCount: 4);

            Assert.That(sevenKeyTags.Select(static tag => tag.Id), Is.EquivalentTo(new[]
            {
                EzManiaLNAxis.General.ToId(),
                EzManiaLNAxis.Density.ToId(),
                EzManiaLNAxis.Inverse.ToId(),
                EzManiaLNAxis.ReleaseSubtype.ToId(),
                EzManiaLNAxis.Tech.ToId(),
                EzManiaLNAxis.HoldP90.ToId(),
            }));
            Assert.That(sevenKeyTags[0].Id, Is.EqualTo(EzManiaLNAxis.ReleaseSubtype.ToId()));
            Assert.That(fourKeyTags.Select(static tag => tag.Id), Does.Contain(EzManiaLNAxis.Release.ToId()));
            Assert.That(fourKeyTags.Select(static tag => tag.Id), Does.Not.Contain(EzManiaLNAxis.ReleaseSubtype.ToId()));
        }

        private static EzSkillTag tag(string id, double relativeStrength)
            => new EzSkillTag(id, new EzSkillChip(id, "#8f6bd8"), relativeStrength, relativeStrength);
    }
}
