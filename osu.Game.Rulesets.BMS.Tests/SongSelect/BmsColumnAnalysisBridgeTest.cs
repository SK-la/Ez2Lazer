// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.Tests.SongSelect
{
    [TestFixture]
    public class BmsColumnAnalysisBridgeTest
    {
        [Test]
        public void Bms_ruleset_registers_supported_analysis_systems()
        {
            var ruleset = new BMSRuleset();

            Assert.That(ruleset, Is.InstanceOf<IEzAnalysisRuleset>());
            Assert.That(EzRulesetAnalysisSupport.Supports(ruleset, EzAnalysisSystem.SSR), Is.True);
            Assert.That(EzRulesetAnalysisSupport.Supports(ruleset, EzAnalysisSystem.KeyPattern), Is.True);
            Assert.That(EzRulesetAnalysisSupport.Supports(ruleset, EzAnalysisSystem.PPP), Is.True);
            Assert.That(EzRulesetAnalysisSupport.Supports(ruleset, EzAnalysisSystem.Mina), Is.False);
            Assert.That(EzRulesetAnalysisSupport.Supports(ruleset.RulesetInfo, EzAnalysisSystem.SSR), Is.True);
            Assert.That(EzRulesetAnalysisSupport.Supports(ruleset.RulesetInfo, EzAnalysisSystem.KeyPattern), Is.True);

            var readouts = EzRulesetReadout.All(ruleset.RulesetInfo);
            Assert.That(readouts.Any(r => r.Id == EzRulesetReadout.SUNNY), Is.True);
            Assert.That(readouts.Any(r => r.Id == EzRulesetReadout.KEY_PATTERN), Is.True);
            Assert.That(readouts.Any(r => r.SkillAxisSystem == EzAnalysisSystem.Mina), Is.False);
        }

        [Test]
        public void Skill_radar_normalization_guards_non_finite_values()
        {
            Assert.That(BmsNotesRadarPanel.NormalizeAxisValue(double.NaN, 10), Is.EqualTo(0f));
            Assert.That(BmsNotesRadarPanel.NormalizeAxisValue(double.PositiveInfinity, 10), Is.EqualTo(0f));
            Assert.That(BmsNotesRadarPanel.NormalizeAxisValue(double.NegativeInfinity, 10), Is.EqualTo(0f));
            Assert.That(BmsNotesRadarPanel.NormalizeAxisValue(5, 10), Is.EqualTo(0.5f));
            Assert.That(BmsNotesRadarPanel.NormalizeAxisValue(20, 10), Is.EqualTo(1f));
        }

        [Test]
        public void Metric_filter_evaluates_song_pack_difficulties()
        {
            var diffLow = new BmsChartSummary(
                Guid.NewGuid(), Guid.NewGuid(), "/pack/low.bms", "/pack/low.bms", "/pack", "low.bms",
                "Song", "Artist", 3, 7, 150, 300, 0);
            var diffHigh = new BmsChartSummary(
                Guid.NewGuid(), Guid.NewGuid(), "/pack/high.bms", "/pack/high.bms", "/pack", "high.bms",
                "Song", "Artist", 10, 7, 150, 1200, 0);
            var pack = new BmsSongPackBar("/pack", "pack", new[] { diffLow, diffHigh });

            var filter = new EzChartMetricFilter { MinStar = 8, MaxStar = 12 };

            Assert.That(BmsSongSelectNavigator.MatchesMetricFilter(
                pack,
                path => path == "/pack/high.bms" ? (9.5, 300) : (3.0, 50),
                filter), Is.True);

            Assert.That(BmsSongSelectNavigator.MatchesMetricFilter(
                pack,
                _ => (3.0, 50),
                filter), Is.False);

            Assert.That(BmsSongSelectNavigator.MatchesMetricFilter(
                pack,
                _ => null,
                filter), Is.False);
        }
    }
}
