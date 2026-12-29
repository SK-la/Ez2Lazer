// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.Scoring;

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

        private static BmsLr2HitWindows[] convertedWindows(string headers, EzEnumJudgeMode judgeMode = EzEnumJudgeMode.LR2_HD)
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

            var windows = objects.SelectMany(o => new[] { o }.Concat(o.NestedHitObjects.OfType<BMSHitObject>()))
                                 .Select(o => o.HitWindows)
                                 .OfType<BmsLr2HitWindows>()
                                 .ToArray();

            foreach (var window in windows)
                window.SetJudgeMode(judgeMode);

            return windows;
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

        [TestCase("#RANK 0", 25, 8.0)]
        [TestCase("#RANK 1", 50, 15.0)]
        [TestCase("#RANK 3", 100, 21.0)]
        [TestCase("#RANK 4", 75, 18.0)]
        [TestCase("#DEFEXRANK 50", 37, 11.36)]
        public void TestDefaultOverrideKeepsChartRank(string headers, int chartPercent, double perfectWindow)
        {
            var windows = convertedWindows(headers);
            Assert.That(windows, Is.Not.Empty);
            Assert.That(windows.Any(w => w.IsLongNoteEnd), Is.True);

            foreach (var window in windows)
            {
                Assert.That(window.JudgePercent, Is.EqualTo(chartPercent));
                Assert.That(window.EffectiveJudgePercent, Is.EqualTo(chartPercent));

                if (!window.IsLongNoteEnd)
                    Assert.That(window.WindowFor(HitResult.Perfect), Is.EqualTo(perfectWindow).Within(0.01));
            }
        }

        [TestCase(BmsJudgementOverride.ExHard, 25, 8.0, 24.0, 40.0)]
        [TestCase(BmsJudgementOverride.Hard, 50, 15.0, 30.0, 60.0)]
        [TestCase(BmsJudgementOverride.Normal, 75, 18.0, 40.0, 100.0)]
        [TestCase(BmsJudgementOverride.Easy, 100, 21.0, 60.0, 120.0)]
        public void TestFixedLr2OverrideReplacesChartRank(BmsJudgementOverride selection, int expectedPercent, double perfect, double great, double good)
        {
            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, selection);

            foreach (string headers in new[] { "#RANK 0", "#RANK 3", "#DEFEXRANK 50" })
            {
                var windows = convertedWindows(headers);
                Assert.That(windows, Is.Not.Empty);

                foreach (var window in windows)
                {
                    Assert.That(window.EffectiveJudgePercent, Is.EqualTo(expectedPercent), headers);

                    if (window.IsLongNoteEnd)
                    {
                        double endWindow = expectedPercent switch
                        {
                            25 => 40.0,
                            50 => 60.0,
                            75 => 100.0,
                            _ => 120.0,
                        };
                        Assert.That(window.WindowFor(HitResult.Perfect), Is.EqualTo(endWindow).Within(0.01), headers);
                    }
                    else
                    {
                        Assert.That(window.WindowFor(HitResult.Perfect), Is.EqualTo(perfect).Within(0.01), headers);
                        Assert.That(window.WindowFor(HitResult.Great), Is.EqualTo(great).Within(0.01), headers);
                        Assert.That(window.WindowFor(HitResult.Good), Is.EqualTo(good).Within(0.01), headers);
                    }
                }
            }
        }

        [Test]
        public void TestReturningToChartRankRestoresChartWindows()
        {
            var windows = convertedWindows("#RANK 0");

            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, BmsJudgementOverride.Easy);
            Assert.That(windows.Where(w => !w.IsLongNoteEnd).All(w => System.Math.Abs(w.WindowFor(HitResult.Perfect) - 21.0) < 0.01), Is.True);

            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, BmsJudgementOverride.ChartRank);
            Assert.That(windows.Where(w => !w.IsLongNoteEnd).All(w => System.Math.Abs(w.WindowFor(HitResult.Perfect) - 8.0) < 0.01), Is.True);
        }

        [TestCase(BmsJudgementOverride.ChartRank)]
        [TestCase(BmsJudgementOverride.Easy)]
        [TestCase(BmsJudgementOverride.Normal)]
        [TestCase(BmsJudgementOverride.Hard)]
        [TestCase(BmsJudgementOverride.ExHard)]
        public void TestIidxWindowsAreUnaffectedByLr2Override(BmsJudgementOverride selection)
        {
            config.SetValue(BMSRulesetSetting.BmsPlayMode, BmsPlayMode.IIDX);
            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, selection);

            foreach (string headers in new[] { "#RANK 0", "#RANK 3", "#DEFEXRANK 50" })
            {
                var windows = convertedWindows(headers, EzEnumJudgeMode.IIDX_HD);
                Assert.That(windows, Is.Not.Empty);

                foreach (var window in windows)
                {
                    Assert.That(window.WindowFor(HitResult.Perfect), Is.EqualTo(16.9166666667).Within(0.001), headers);
                    Assert.That(window.WindowFor(HitResult.Great), Is.EqualTo(33.5833333333).Within(0.001), headers);
                    Assert.That(window.WindowFor(HitResult.Good), Is.EqualTo(116.9166666667).Within(0.001), headers);
                    Assert.That(window.WindowFor(HitResult.Meh), Is.EqualTo(250).Within(0.001), headers);
                    Assert.That(window.WindowFor(HitResult.Poor, true), Is.EqualTo(350).Within(0.001), headers);
                    Assert.That(window.WindowFor(HitResult.Poor, false), Is.EqualTo(250).Within(0.001), headers);
                }
            }
        }
    }
}
