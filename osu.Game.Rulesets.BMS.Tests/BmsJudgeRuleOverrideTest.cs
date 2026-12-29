// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsJudgeRuleOverrideTest
    {
        [Test]
        public void TestDefaultBmsConversionUsesLr2AndChartRank()
        {
            var source = new BMSBeatmap { Rank = 0, JudgementRank = 0, JudgeRankSource = BmsJudgeRankSource.Rank };
            source.HitObjects.Add(new BMSNote { StartTime = 1000, Column = 0 });

            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(source);
            var note = converted.HitObjects.OfType<BmsManiaNote>().Single();

            Assert.That(note.Lr2JudgePercent, Is.EqualTo(25));
            Assert.That(note.HitWindows, Is.InstanceOf<BmsLr2HitWindows>());
            Assert.That(note.HitWindows.WindowFor(HitResult.Perfect), Is.EqualTo(8));

        }

        [Test]
        public void TestCallerCanApplyProfileOverrideWithoutSettingsUi()
        {
            var source = new BMSBeatmap { Rank = 0, JudgementRank = 0, JudgeRankSource = BmsJudgeRankSource.Rank };
            source.HitObjects.Add(new BMSNote { StartTime = 1000, Column = 0 });

            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(source);
            var ruleOverride = new BmsJudgeRuleOverride(BmsJudgeProfile.Lr2, lr2JudgePercent: 100);
            ruleOverride.ApplyTo(converted);

            var note = converted.HitObjects.OfType<BmsManiaNote>().Single();
            var windows = (BmsLr2HitWindows)note.HitWindows;

            Assert.That(windows.EffectiveJudgePercent, Is.EqualTo(100));
            Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo(21));
            Assert.That(windows.ActiveJudgeMode, Is.EqualTo(osu.Game.EzOsuGame.Configuration.EzEnumJudgeMode.LR2_HD));
        }

        [Test]
        public void TestCallerCanSelectIidxThroughOverrideApi()
        {
            var source = new BMSBeatmap { Rank = 0, JudgementRank = 0, JudgeRankSource = BmsJudgeRankSource.Rank };
            source.HitObjects.Add(new BMSNote { StartTime = 1000, Column = 0 });

            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(source);
            new BmsJudgeRuleOverride(BmsJudgeProfile.Iidx).ApplyTo(converted);

            var note = converted.HitObjects.OfType<BmsManiaNote>().Single();
            var windows = (BmsLr2HitWindows)note.HitWindows;

            Assert.That(windows.ActiveJudgeMode, Is.EqualTo(osu.Game.EzOsuGame.Configuration.EzEnumJudgeMode.IIDX_HD));
            Assert.That(windows.ResultFor(0), Is.EqualTo(HitResult.Perfect));

            windows.SetJudgeRuleOverride(null);

            Assert.That(windows.ActiveJudgeMode, Is.EqualTo(osu.Game.EzOsuGame.Configuration.EzEnumJudgeMode.LR2_HD));
            Assert.That(windows.WindowFor(HitResult.Perfect), Is.EqualTo(8));
        }
    }
}
