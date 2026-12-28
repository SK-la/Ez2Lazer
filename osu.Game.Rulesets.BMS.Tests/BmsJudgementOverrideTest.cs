// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    /// <summary>
    /// Judgement override dropdown: the default keeps the chart #RANK / #DEFEXRANK, a fixed LR2 rank replaces it
    /// for LR2 judgement, and IIDX keeps its fixed windows whatever the override is.
    /// </summary>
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
        }

        [TearDown]
        public void TearDown()
        {
            config.SetValue(BMSRulesetSetting.BmsPlayMode, BmsPlayMode.LR2);
            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, BmsJudgementOverride.ChartRank);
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

        private static BmsLr2HitWindows[] convertedWindows(string headers, EzEnumJudgeMode judgeMode)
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

            foreach (var w in windows)
                w.SetJudgeMode(judgeMode);

            return windows;
        }

        private static string description(BmsJudgementOverride value)
            => typeof(BmsJudgementOverride).GetField(value.ToString())!.GetCustomAttribute<System.ComponentModel.DescriptionAttribute>()!.Description;

        [Test]
        public void TestOverrideDefaultsToChartRank()
        {
            using var fresh = new BMSRulesetConfigManager(null, new BMSRuleset().RulesetInfo);
            Assert.That(fresh.Get<BmsJudgementOverride>(BMSRulesetSetting.BmsJudgementOverride), Is.EqualTo(BmsJudgementOverride.ChartRank));
        }

        [Test]
        public void TestOverrideOptionsAreChartRankAndFourLr2Ranks()
        {
            Assert.That(Enum.GetValues<BmsJudgementOverride>(), Is.EqualTo(new[]
            {
                BmsJudgementOverride.ChartRank,
                BmsJudgementOverride.Lr2VeryHard,
                BmsJudgementOverride.Lr2Hard,
                BmsJudgementOverride.Lr2Normal,
                BmsJudgementOverride.Lr2Easy,
            }));

            Assert.That(description(BmsJudgementOverride.ChartRank), Is.EqualTo("Chart rank"));
            Assert.That(description(BmsJudgementOverride.Lr2VeryHard), Is.EqualTo("LR2 Very Hard"));
            Assert.That(description(BmsJudgementOverride.Lr2Hard), Is.EqualTo("LR2 Hard"));
            Assert.That(description(BmsJudgementOverride.Lr2Normal), Is.EqualTo("LR2 Normal"));
            Assert.That(description(BmsJudgementOverride.Lr2Easy), Is.EqualTo("LR2 Easy"));
            Assert.That(Enum.GetNames<BmsJudgementOverride>().Any(n => n.Contains("VeryEasy")), Is.False);
        }

        [TestCase("#RANK 0", 25, 8.0)]
        [TestCase("#RANK 1", 50, 15.0)]
        [TestCase("#RANK 3", 100, 21.0)]
        [TestCase("#RANK 4", 75, 18.0)]
        [TestCase("#DEFEXRANK 50", 37, 11.36)]
        public void TestDefaultOverrideKeepsChartRank(string headers, int chartPercent, double pg)
        {
            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, BmsJudgementOverride.ChartRank);

            var windows = convertedWindows(headers, EzEnumJudgeMode.LR2_HD);
            Assert.That(windows, Is.Not.Empty);
            Assert.That(windows.Any(w => w.IsLongNoteEnd), Is.True);

            foreach (var w in windows)
            {
                Assert.That(w.JudgePercent, Is.EqualTo(chartPercent));
                Assert.That(w.EffectiveJudgePercent, Is.EqualTo(chartPercent));

                if (!w.IsLongNoteEnd)
                {
                    Assert.That(w.WindowFor(HitResult.Perfect), Is.EqualTo(BmsLr2JudgeWindows.ForNote(chartPercent).Perfect).Within(0.0005));
                    Assert.That(w.WindowFor(HitResult.Perfect), Is.EqualTo(pg).Within(0.01));
                }
            }
        }

        [TestCase(BmsJudgementOverride.Lr2VeryHard, 25, 8.0, 24.0, 40.0)]
        [TestCase(BmsJudgementOverride.Lr2Hard, 50, 15.0, 30.0, 60.0)]
        [TestCase(BmsJudgementOverride.Lr2Normal, 75, 18.0, 40.0, 100.0)]
        [TestCase(BmsJudgementOverride.Lr2Easy, 100, 21.0, 60.0, 120.0)]
        public void TestFixedLr2OverrideReplacesChartRank(BmsJudgementOverride judgementOverride, int fixedPercent, double pg, double gr, double gd)
        {
            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, judgementOverride);

            // Chart ranks that differ from the fixed rank, including a #DEFEXRANK chart.
            foreach (string headers in new[] { "#RANK 0", "#RANK 3", "#DEFEXRANK 50" })
            {
                var windows = convertedWindows(headers, EzEnumJudgeMode.LR2_HD);
                Assert.That(windows, Is.Not.Empty);

                foreach (var w in windows)
                {
                    Assert.That(w.EffectiveJudgePercent, Is.EqualTo(fixedPercent), headers);

                    if (w.IsLongNoteEnd)
                    {
                        double endGood = fixedPercent == 25 ? 40.0 : fixedPercent == 50 ? 60.0 : fixedPercent == 75 ? 100.0 : 120.0;
                        Assert.That(w.WindowFor(HitResult.Perfect), Is.EqualTo(endGood).Within(0.01), headers);
                    }
                    else
                    {
                        Assert.That(w.WindowFor(HitResult.Perfect), Is.EqualTo(pg).Within(0.01), headers);
                        Assert.That(w.WindowFor(HitResult.Great), Is.EqualTo(gr).Within(0.01), headers);
                        Assert.That(w.WindowFor(HitResult.Good), Is.EqualTo(gd).Within(0.01), headers);
                    }
                }
            }
        }

        [Test]
        public void TestReturningToChartRankRestoresChartWindows()
        {
            var windows = convertedWindows("#RANK 0", EzEnumJudgeMode.LR2_HD);

            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, BmsJudgementOverride.Lr2Easy);
            Assert.That(windows.Where(w => !w.IsLongNoteEnd).All(w => Math.Abs(w.WindowFor(HitResult.Perfect) - 21.0) < 0.01), Is.True);

            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, BmsJudgementOverride.ChartRank);
            Assert.That(windows.Where(w => !w.IsLongNoteEnd).All(w => Math.Abs(w.WindowFor(HitResult.Perfect) - 8.0) < 0.01), Is.True);
        }

        [TestCase(BmsJudgementOverride.ChartRank)]
        [TestCase(BmsJudgementOverride.Lr2VeryHard)]
        [TestCase(BmsJudgementOverride.Lr2Hard)]
        [TestCase(BmsJudgementOverride.Lr2Normal)]
        [TestCase(BmsJudgementOverride.Lr2Easy)]
        public void TestIidxIsNotChangedByLr2Override(BmsJudgementOverride judgementOverride)
        {
            config.SetValue(BMSRulesetSetting.BmsPlayMode, BmsPlayMode.IIDX);
            config.SetValue(BMSRulesetSetting.BmsJudgementOverride, judgementOverride);

            foreach (string headers in new[] { "#RANK 0", "#RANK 3", "#DEFEXRANK 50" })
            {
                var windows = convertedWindows(headers, EzEnumJudgeMode.IIDX_HD);
                Assert.That(windows, Is.Not.Empty);

                foreach (var w in windows)
                {
                    Assert.That(w.WindowFor(HitResult.Perfect), Is.EqualTo(16.9166666667).Within(0.001), headers);
                    Assert.That(w.WindowFor(HitResult.Great), Is.EqualTo(33.5833333333).Within(0.001), headers);
                    Assert.That(w.WindowFor(HitResult.Good), Is.EqualTo(116.9166666667).Within(0.001), headers);
                    Assert.That(w.WindowFor(HitResult.Meh), Is.EqualTo(250).Within(0.001), headers);
                    Assert.That(w.WindowFor(HitResult.Poor, true), Is.EqualTo(350).Within(0.001), headers);
                    Assert.That(w.WindowFor(HitResult.Poor, false), Is.EqualTo(250).Within(0.001), headers);
                }
            }
        }
    }
}
