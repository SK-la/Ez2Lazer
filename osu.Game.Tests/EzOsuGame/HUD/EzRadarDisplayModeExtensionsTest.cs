// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.HUD;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;

namespace osu.Game.Tests.EzOsuGame.HUD
{
    [TestFixture]
    public class EzRadarDisplayModeExtensionsTest
    {
        [TestCase(EzRadarDisplayMode.SunnySRSkill, EzAnalysisSystem.SSR)]
        [TestCase(EzRadarDisplayMode.MSDSkillDual, EzAnalysisSystem.Mina)]
        [TestCase(EzRadarDisplayMode.MSDSkillChart, EzAnalysisSystem.Mina)]
        [TestCase(EzRadarDisplayMode.PPPSkillDual, EzAnalysisSystem.PPP)]
        [TestCase(EzRadarDisplayMode.PPPSkillChart, EzAnalysisSystem.PPP)]
        [TestCase(EzRadarDisplayMode.KeyPattern, EzAnalysisSystem.KeyPattern)]
        [TestCase(EzRadarDisplayMode.Metadate, EzAnalysisSystem.None)]
        public void Skill_axis_system_maps_radar_mode(EzRadarDisplayMode mode, EzAnalysisSystem expected)
            => Assert.That(mode.SkillAxisSystem(), Is.EqualTo(expected));

        [Test]
        public void Skill_axis_system_for_chart_modes_follows_chart_ruleset()
        {
            int maniaRulesetId = new ManiaRuleset().RulesetInfo.OnlineID;
            int osuRulesetId = new OsuRuleset().RulesetInfo.OnlineID;

            Assert.That(EzRadarDisplayMode.MSDSkillDual.SkillAxisSystemForChart(osuRulesetId), Is.EqualTo(EzAnalysisSystem.PPP));
            Assert.That(EzRadarDisplayMode.PPPSkillChart.SkillAxisSystemForChart(maniaRulesetId), Is.EqualTo(EzAnalysisSystem.Mina));
            Assert.That(EzRadarDisplayMode.MSDSkillDual.SkillAxisSystemForChart(-1), Is.EqualTo(EzAnalysisSystem.None));
            Assert.That(EzRadarDisplayMode.KeyPattern.SkillAxisSystemForChart(osuRulesetId), Is.EqualTo(EzAnalysisSystem.KeyPattern));
        }

        [Test]
        public void Skill_tag_axis_uses_readout_only_when_wedge_radar_has_no_axis()
        {
            Assert.That(((EzRadarDisplayMode?)EzRadarDisplayMode.Metadate).SkillAxisSystemForSkillTag(0, EzAnalysisSystem.PPP),
                Is.EqualTo(EzAnalysisSystem.PPP));
            Assert.That(((EzRadarDisplayMode?)EzRadarDisplayMode.SunnySRSkill).SkillAxisSystemForSkillTag(0, EzAnalysisSystem.PPP),
                Is.EqualTo(EzAnalysisSystem.SSR));
            Assert.That(((EzRadarDisplayMode?)null).SkillAxisSystemForSkillTag(0, EzAnalysisSystem.Mina),
                Is.EqualTo(EzAnalysisSystem.Mina));

            Assert.That(EzRadarDisplayMode.Metadate.SkillAxisSystem(), Is.EqualTo(EzAnalysisSystem.None));
        }
    }
}
