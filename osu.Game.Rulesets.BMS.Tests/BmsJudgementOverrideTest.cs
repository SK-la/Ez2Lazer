// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring.Lamp;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsJudgementOverrideTest
    {
        private BMSRulesetConfigManager config = null!;

        [SetUp]
        public void SetUp()
        {
            config = new BMSRulesetConfigManager(null, new BMSRuleset().RulesetInfo);
            config.SetValue(BMSRulesetSetting.BmsPlayMode, BmsPlayMode.LR2);
            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, BmsJudgementOverride.ChartRank);
            config.SetValue(BMSRulesetSetting.BmsGaugeSelection, BmsGaugeSelection.Normal);
        }

        [TearDown]
        public void TearDown()
        {
            config.SetValue(BMSRulesetSetting.BmsPlayMode, BmsPlayMode.LR2);
            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, BmsJudgementOverride.ChartRank);
            config.SetValue(BMSRulesetSetting.BmsGaugeSelection, BmsGaugeSelection.Normal);
            config.Dispose();
        }

        private static BMSBeatmap decode(string headers)
        {
            string chart = headers + "\n#WAV01 hit.wav\n#WAV02 hold.wav\n#00111:0100\n#00051:0200\n#00251:0200\n";
            var decoder = new BMSBeatmapDecoder();
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(chart));
            using var reader = new LineBufferedReader(stream);
            return (BMSBeatmap)decoder.Decode(reader);
        }

        private static BmsLr2HitWindows[] convertedWindows(string headers)
        {
            var source = decode(headers);
            var converted = new BMSBeatmapConverter(source, new BMSRuleset()).Convert();
            var objects = converted.HitObjects.OfType<BMSHitObject>().ToList();

            foreach (var hitObject in objects)
            {
                hitObject.ApplyDefaults(converted.ControlPointInfo, converted.Difficulty);
                foreach (var nested in hitObject.NestedHitObjects.OfType<BMSHitObject>())
                    nested.ApplyDefaults(converted.ControlPointInfo, converted.Difficulty);
            }

            return objects.SelectMany(o => new[] { o }.Concat(o.NestedHitObjects.OfType<BMSHitObject>()))
                          .Select(o => o.HitWindows)
                          .OfType<BmsLr2HitWindows>()
                          .ToArray();
        }

        [Test]
        public void TestGaugeSelectionDoesNotOverrideChartJudgement()
        {
            var windows = convertedWindows("#RANK 0");
            config.SetValue(BMSRulesetSetting.BmsGaugeSelection, BmsGaugeSelection.Hard);
            Assert.That(windows, Is.Not.Empty);
            Assert.That(windows.All(w => w.EffectiveJudgePercent == 25), Is.True);
        }

        [TestCase(BmsJudgementOverride.Easy, 100)]
        [TestCase(BmsJudgementOverride.Normal, 75)]
        [TestCase(BmsJudgementOverride.Hard, 50)]
        [TestCase(BmsJudgementOverride.ExHard, 25)]
        public void TestJudgementOverrideDoesNotChangeGauge(BmsJudgementOverride selection, int expectedPercent)
        {
            var windows = convertedWindows("#RANK 0");
            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, selection);
            config.SetValue(BMSRulesetSetting.BmsGaugeSelection, BmsGaugeSelection.Normal);

            Assert.That(windows.All(w => w.EffectiveJudgePercent == expectedPercent), Is.True);
            Assert.That(BmsGaugeSelectionState.Current.ToGaugeType(), Is.EqualTo(BmsGaugeType.Normal));
        }

        [TestCase("#RANK 0", 25)]
        [TestCase("#RANK 1", 50)]
        [TestCase("#RANK 3", 100)]
        [TestCase("#RANK 4", 75)]
        [TestCase("#DEFEXRANK 50", 37)]
        public void TestChartRankIsUsedByDefault(string headers, int expectedPercent)
        {
            var windows = convertedWindows(headers);
            Assert.That(windows, Is.Not.Empty);
            Assert.That(windows.All(w => w.EffectiveJudgePercent == expectedPercent), Is.True);
        }
    }
}
