// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Skills.SkillTag.KeyPattern;
using osu.Game.EzOsuGame.Skills.SSR;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Tests.EzOsuGame.Analysis
{
    [TestFixture]
    public class EzRulesetAnalysisSupportTest
    {
        [Test]
        public void Mania_is_supported_by_default()
        {
            Assert.That(EzRulesetAnalysisSupport.Supports(EzLocalProfileConstants.MANIA_RULESET_ID, EzAnalysisSystem.SSR), Is.True);
            Assert.That(EzRulesetAnalysisSupport.Supports(EzLocalProfileConstants.MANIA_RULESET_ID, EzAnalysisSystem.KeyPattern), Is.True);
            Assert.That(EzRulesetAnalysisSupport.Supports(EzLocalProfileConstants.MANIA_RULESET_ID, EzAnalysisSystem.Mina), Is.True);
            Assert.That(EzSSRUnit.SupportsRuleset(EzLocalProfileConstants.MANIA_RULESET_ID), Is.True);
            Assert.That(EzKeyPatternUnit.SupportsRuleset(EzLocalProfileConstants.MANIA_RULESET_ID), Is.True);
            Assert.That(EzSSRUnit.SupportsRuleset(new ManiaRuleset().RulesetInfo), Is.True);
        }

        [Test]
        public void Unregistered_custom_online_id_does_not_support_ssr_or_key_pattern()
        {
            Assert.That(EzRulesetAnalysisSupport.Supports(-1, EzAnalysisSystem.SSR), Is.False);
            Assert.That(EzRulesetAnalysisSupport.Supports(-1, EzAnalysisSystem.KeyPattern), Is.False);
            Assert.That(EzRulesetAnalysisSupport.Supports(99, EzAnalysisSystem.SSR), Is.False);
        }

        [Test]
        public void Chart_metric_filter_matches_star_and_performance_ranges()
        {
            var filter = new EzChartMetricFilter
            {
                MinStar = 5,
                MaxStar = 10,
                MinPerformance = 100,
                MaxPerformance = 500,
            };

            Assert.That(filter.IsActive, Is.True);
            Assert.That(filter.Matches(7, 200), Is.True);
            Assert.That(filter.Matches(4.9, 200), Is.False);
            Assert.That(filter.Matches(7, 50), Is.False);
            Assert.That(filter.Matches(null, 200), Is.False);

            filter.Clear();
            Assert.That(filter.IsActive, Is.False);
            Assert.That(filter.Matches(null, null), Is.True);
        }

        [Test]
        public void Registered_short_name_ruleset_resolves_readouts_without_mina_and_computes_ssr()
        {
            var mania = EzRulesetReadout.All(EzLocalProfileConstants.MANIA_RULESET_ID);
            Assert.That(mania.Any(r => r.Id == EzRulesetReadout.OFFICIAL && r.SkillAxisSystem == EzAnalysisSystem.Mina), Is.True);

            var registeredInfo = new RulesetInfo("test-column-analysis", "Test Column Analysis", string.Empty, -1);

            EzRulesetAnalysisSupport.Register(
                registeredInfo,
                EzAnalysisSystem.Official | EzAnalysisSystem.SSR | EzAnalysisSystem.PPP | EzAnalysisSystem.KeyPattern);

            Assert.That(EzSSRUnit.SupportsRuleset(registeredInfo), Is.True);
            Assert.That(EzKeyPatternUnit.SupportsRuleset(registeredInfo), Is.True);

            var columnReadouts = EzRulesetReadout.All(registeredInfo);
            Assert.That(columnReadouts.Select(r => r.Id), Is.EqualTo(new[]
            {
                EzRulesetReadout.OFFICIAL,
                EzRulesetReadout.SUNNY,
                EzRulesetReadout.PPP,
                EzRulesetReadout.KEY_PATTERN,
            }));
            Assert.That(columnReadouts.Any(r => r.SkillAxisSystem == EzAnalysisSystem.Mina), Is.False);

            var ssr = EzAnalysisComputation.ComputeSsr(new Beatmap(), registeredInfo, 1);
            Assert.That(ssr.SunnySR, Is.EqualTo(0));

            var unregisteredInfo = new RulesetInfo("test-unregistered-ruleset", "Unregistered", string.Empty, -1);
            Assert.That(EzSSRUnit.SupportsRuleset(unregisteredInfo), Is.False);
            Assert.That(EzAnalysisComputation.ComputeSsr(new Beatmap(), unregisteredInfo, 1).SunnySR, Is.Null);
        }

        [Test]
        public void Registered_custom_subset_produces_matching_readouts()
        {
            var subsetInfo = new RulesetInfo("test-ssr-only-subset", "Test SSR Subset", string.Empty, -1);

            EzRulesetAnalysisSupport.Register(subsetInfo, EzAnalysisSystem.Official | EzAnalysisSystem.SSR);

            var readouts = EzRulesetReadout.All(subsetInfo);
            Assert.That(readouts.Select(r => r.Id), Is.EqualTo(new[]
            {
                EzRulesetReadout.OFFICIAL,
                EzRulesetReadout.SUNNY,
            }));
            Assert.That(readouts[0].Rating, Is.EqualTo(EzAnalysisSystem.Official));
            Assert.That(readouts[0].SkillRating, Is.EqualTo(EzAnalysisSystem.None));
            Assert.That(readouts[0].SkillAxisSystem, Is.EqualTo(EzAnalysisSystem.None));
            Assert.That(readouts.Any(r => r.Rating == EzAnalysisSystem.PPP || r.SkillRating == EzAnalysisSystem.PPP || r.SkillAxisSystem == EzAnalysisSystem.PPP), Is.False);
            Assert.That(EzKeyPatternUnit.SupportsRuleset(subsetInfo), Is.False);
        }

        [Test]
        public void Partial_subset_without_official_or_ppp_excludes_undeclared_systems()
        {
            var subsetInfo = new RulesetInfo("test-ssr-keypattern-only", "Test SSR+KeyPattern", string.Empty, -1);

            EzRulesetAnalysisSupport.Register(subsetInfo, EzAnalysisSystem.SSR | EzAnalysisSystem.KeyPattern);

            var readouts = EzRulesetReadout.All(subsetInfo);
            Assert.That(readouts.Select(r => r.Id), Is.EqualTo(new[]
            {
                EzRulesetReadout.SUNNY,
                EzRulesetReadout.KEY_PATTERN,
            }));
            Assert.That(readouts.Any(r => r.Id == EzRulesetReadout.OFFICIAL || r.Id == EzRulesetReadout.PPP), Is.False);
            Assert.That(readouts.Any(r => r.Rating == EzAnalysisSystem.PPP || r.SkillRating == EzAnalysisSystem.PPP || r.SkillAxisSystem == EzAnalysisSystem.PPP), Is.False);
            Assert.That(EzRulesetReadout.Selected(subsetInfo)?.Id, Is.EqualTo(EzRulesetReadout.SUNNY));
        }

        [Test]
        public void Empty_capabilities_return_no_readouts()
        {
            var noneInfo = new RulesetInfo("test-no-analysis", "Test None", string.Empty, -1);

            EzRulesetAnalysisSupport.Register(noneInfo, EzAnalysisSystem.None);

            Assert.That(EzRulesetReadout.All(noneInfo), Is.Empty);
            Assert.That(EzRulesetReadout.Selected(noneInfo), Is.Null);
            Assert.That(EzRulesetReadout.Find(noneInfo, EzRulesetReadout.OFFICIAL), Is.Null);
            Assert.That(EzRulesetReadout.Cycle(noneInfo), Is.Null);
        }

        [Test]
        public void Ppp_only_subset_excludes_official_readout()
        {
            var pppOnlyInfo = new RulesetInfo("test-ppp-only", "Test PPP Only", string.Empty, -1);

            EzRulesetAnalysisSupport.Register(pppOnlyInfo, EzAnalysisSystem.PPP);

            var readouts = EzRulesetReadout.All(pppOnlyInfo);
            Assert.That(readouts.Select(r => r.Id), Is.EqualTo(new[]
            {
                EzRulesetReadout.PPP,
            }));
        }

        [Test]
        public void Chart_metric_filter_matches_bpm_note_count_length_and_clones()
        {
            var filter = new EzChartMetricFilter
            {
                MinStar = 5,
                MaxStar = 10,
                MinBpm = 140,
                MaxBpm = 200,
                MinNoteCount = 500,
                MaxNoteCount = 2000,
                MinLengthMs = 60_000,
                MaxLengthMs = 180_000,
            };

            Assert.That(filter.IsActive, Is.True);
            Assert.That(filter.Matches(7.5, null, bpm: 170, noteCount: 1000, lengthMs: 120_000), Is.True);
            Assert.That(filter.Matches(7.5, null, bpm: 120, noteCount: 1000, lengthMs: 120_000), Is.False);
            Assert.That(filter.Matches(7.5, null, bpm: 170, noteCount: 300, lengthMs: 120_000), Is.False);
            Assert.That(filter.Matches(7.5, null, bpm: 170, noteCount: 1000, lengthMs: 30_000), Is.False);
            Assert.That(filter.Matches(7.5, null, bpm: double.NaN, noteCount: 1000, lengthMs: 120_000), Is.False);

            var copy = filter.Clone();
            filter.Clear();

            Assert.That(filter.IsActive, Is.False);
            Assert.That(copy.IsActive, Is.True);
            Assert.That(copy.Matches(7.5, null, bpm: 170, noteCount: 1000, lengthMs: 120_000), Is.True);
        }

        [Test]
        public void Radar_panel_computes_standalone_analysis_from_working_beatmap()
        {
            var mania = new ManiaRuleset();
            var beatmap = new Beatmap
            {
                BeatmapInfo = new BeatmapInfo
                {
                    Ruleset = mania.RulesetInfo,
                    Difficulty = new BeatmapDifficulty { CircleSize = 4, OverallDifficulty = 8 },
                }
            };

            for (int i = 0; i < 64; i++)
            {
                beatmap.HitObjects.Add(new Note
                {
                    StartTime = 1000 + i * 120,
                    Column = i % 4,
                });
            }

            var working = new TestWorkingBeatmap(beatmap);
            var result = EzHUDRadarPanel.ComputeStandaloneAnalysis(working, beatmap.BeatmapInfo, mania.RulesetInfo, null);

            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Value.SsrPatternRadar, Is.Not.Null);
            Assert.That(result.Value.SsrPatternRadar!.Value.Count, Is.EqualTo(6));
            Assert.That(result.Value.KeyPatternRadar, Is.Not.Null);
        }

        [Test]
        public void Two_argument_matches_ignores_bpm_note_count_and_length_bounds()
        {
            var filter = new EzChartMetricFilter
            {
                MinStar = 5,
                MaxStar = 10,
                MinPerformance = 100,
                MaxPerformance = 500,
                MinBpm = 120,
                MaxBpm = 200,
                MinNoteCount = 500,
                MaxNoteCount = 2000,
                MinLengthMs = 60_000,
                MaxLengthMs = 180_000,
            };

            Assert.That(filter.Matches(7, 200), Is.True);
            Assert.That(filter.Matches(4.9, 200), Is.False);
            Assert.That(filter.Matches(7, 50), Is.False);
            Assert.That(filter.Matches(7, 200, bpm: null, noteCount: null, lengthMs: null), Is.False);
        }
    }
}
