// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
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
        public void Analysis_ratio_normalization_guards_non_finite_values()
        {
            Assert.That(BmsChartAnalysisPanel.NormalizeRatio(double.NaN, 10), Is.EqualTo(0f));
            Assert.That(BmsChartAnalysisPanel.NormalizeRatio(double.PositiveInfinity, 10), Is.EqualTo(0f));
            Assert.That(BmsChartAnalysisPanel.NormalizeRatio(double.NegativeInfinity, 10), Is.EqualTo(0f));
            Assert.That(BmsChartAnalysisPanel.NormalizeRatio(5, 10), Is.EqualTo(0.5f));
            Assert.That(BmsChartAnalysisPanel.NormalizeRatio(20, 10), Is.EqualTo(1f));
        }

        [TestCase(6)]  // 5K + 1 turntable
        [TestCase(8)]  // 7K + 1 turntable
        [TestCase(16)] // 14K + 2 turntables
        public void Column_analysis_supports_bms_turntable_key_modes(int totalColumns)
        {
            var beatmap = createSyntheticBmsBeatmap(totalColumns, includeScratch: true, includeLongNotes: false);
            var summary = BmsChartAnalysisSummary.FromBeatmap(beatmap);

            Assert.Multiple(() =>
            {
                Assert.That(summary.HasChart, Is.True);
                Assert.That(summary.SunnySR, Is.Not.Null);
                Assert.That(double.IsFinite(summary.SunnySR!.Value) && summary.SunnySR.Value > 0, Is.True);
                Assert.That(summary.SkillAxes.Count, Is.EqualTo(6));
                Assert.That(summary.SkillAxes.All(a => double.IsFinite(a.Value)), Is.True);
                Assert.That(summary.AverageKps, Is.GreaterThan(0));
                Assert.That(summary.KpsTimeline.Count, Is.GreaterThan(0));
            });
        }

        [TestCase(1)] // LN
        [TestCase(2)] // CN
        [TestCase(3)] // HCN
        public void Column_analysis_handles_long_note_variants_and_zero_duration_guard(int explicitLnMode)
        {
            var beatmap = createSyntheticBmsBeatmap(8, includeScratch: true, includeLongNotes: true, explicitLnMode: explicitLnMode);

            // Also add a zero-duration hold note edge case to confirm no NaN/exception.
            beatmap.HitObjects.Add(new BMSHoldNote
            {
                StartTime = 8000,
                Duration = 0,
                Column = 1,
                ExplicitLnMode = explicitLnMode,
            });

            var summary = BmsChartAnalysisSummary.FromBeatmap(beatmap);

            Assert.Multiple(() =>
            {
                Assert.That(summary.SunnySR, Is.Not.Null);
                Assert.That(double.IsFinite(summary.SunnySR!.Value) && summary.SunnySR.Value > 0, Is.True);
                Assert.That(summary.SkillAxes.Count, Is.EqualTo(6));
                Assert.That(summary.SkillAxes.All(a => double.IsFinite(a.Value)), Is.True);
            });
        }

        [Test]
        public void Column_analysis_handles_bpm_changes_and_stop_events_and_shared_radar_panel()
        {
            const string bms_content = @"
#TITLE Analysis Compat Test
#ARTIST Tester
#BPM 150
#PLAYLEVEL 9
#BPM01 220
#STOP01 48
#WAV01 a.wav
#00111:01010101
#00112:00010001
#00116:01000100
#00208:0100
#00209:0001
#00211:01010101
#00213:01000100
#00311:01010101
#00314:01010101
#00315:01000100
#00451:01000001
#00412:01010101
#00511:01010101
#00516:01000100
";
            using var reader = new LineBufferedReader(new MemoryStream(Encoding.UTF8.GetBytes(bms_content)));
            var decoded = new BMSBeatmapDecoder().Decode(reader);
            var bmsBeatmap = (BMSBeatmap)decoded;

            Assert.That(bmsBeatmap.StopEvents.Count, Is.GreaterThan(0));

            var summary = BmsChartAnalysisSummary.FromBeatmap(bmsBeatmap);
            Assert.Multiple(() =>
            {
                Assert.That(summary.SunnySR, Is.Not.Null);
                Assert.That(double.IsFinite(summary.SunnySR!.Value) && summary.SunnySR.Value > 0, Is.True);
                Assert.That(summary.SkillAxes.Count, Is.EqualTo(6));
            });

            // Verify the shared osu.Game EzHUDRadarPanel standalone path computes radar data directly from a BMSWorkingBeatmap.
            string tempDir = Path.Combine(Path.GetTempPath(), $"bms-radar-compat-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                string chartPath = Path.Combine(tempDir, "compat.bms");
                File.WriteAllText(chartPath, bms_content, Encoding.UTF8);

                var working = new BMSWorkingBeatmap(chartPath, null!, null);
                var bmsRuleset = new BMSRuleset().RulesetInfo;
                var playable = working.GetPlayableBeatmap(bmsRuleset);
                var skillRadar = EzColumnSkillRadar.TryFromPlayable(playable);

                Assert.Multiple(() =>
                {
                    Assert.That(skillRadar, Is.Not.Null);
                    Assert.That(skillRadar!.Value.Radar.Count, Is.EqualTo(6));
                    Assert.That(double.IsFinite(skillRadar.Value.SunnySR) && skillRadar.Value.SunnySR > 0, Is.True);
                });
            }
            finally
            {
                try
                {
                    Directory.Delete(tempDir, true);
                }
                catch
                {
                }
            }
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

        private static BMSBeatmap createSyntheticBmsBeatmap(int totalColumns, bool includeScratch, bool includeLongNotes, int explicitLnMode = 1)
        {
            var beatmap = new BMSBeatmap
            {
                Difficulty =
                {
                    CircleSize = totalColumns,
                    OverallDifficulty = 8,
                },
                BeatmapInfo =
                {
                    BPM = 150,
                },
            };

            for (int i = 0; i < 96; i++)
            {
                double startTime = 1000 + i * 90;
                int col = i % totalColumns;

                if (includeLongNotes && i % 6 == 0)
                {
                    beatmap.HitObjects.Add(new BMSHoldNote
                    {
                        StartTime = startTime,
                        Duration = 360,
                        Column = col,
                        IsScratch = includeScratch && col == 0,
                        ExplicitLnMode = explicitLnMode,
                    });
                }
                else
                {
                    beatmap.HitObjects.Add(new BMSNote
                    {
                        StartTime = startTime,
                        Column = col,
                        IsScratch = includeScratch && col == 0,
                    });
                }
            }

            return beatmap;
        }
    }
}
