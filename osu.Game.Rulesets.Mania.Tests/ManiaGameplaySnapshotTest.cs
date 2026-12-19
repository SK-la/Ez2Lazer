// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Mania.Tests.EzMania.ReplayJudge;
using osu.Game.Screens.Play;

namespace osu.Game.Rulesets.Mania.Tests
{
    [TestFixture]
    public class ManiaGameplaySnapshotTest
    {
        [TearDown]
        public void TearDown() => ReplayJudgeTestConfig.ResetGlobalConfig();

        [Test]
        public void TestScoreProcessorPrefersInjectedSnapshotOverGlobalConfig()
        {
            // 全局配置故意与快照不同：Player 转发发生在 ApplyEzGameplayEnvironment 之前，快照必须胜出。
            ReplayJudgeTestConfig.ApplyToGlobalConfig(ReplayJudgeTestConfig.Create(EzEnumJudgeMode.O2Jam, EzEnumHealthMode.Lazer));

            var processor = (ManiaScoreProcessor)new ManiaRuleset().CreateScoreProcessor();
            ((Player.IEzGameplaySnapshotConsumer)processor).ApplyEzGameplayEnvironmentSnapshot(
                ReplayJudgeTestConfig.Create(EzEnumJudgeMode.StableClassic, EzEnumHealthMode.IIDX_HD));

            // `??=` 语义：快照已钉入时不得被全局配置覆盖。
            processor.ApplyEzGameplayEnvironment(false);

            Assert.That(processor.JudgeModeOverride, Is.EqualTo(EzEnumJudgeMode.StableClassic));
        }

        [Test]
        public void TestScoreProcessorFollowsGlobalConfigWithoutSnapshot()
        {
            ReplayJudgeTestConfig.ApplyToGlobalConfig(ReplayJudgeTestConfig.Create(EzEnumJudgeMode.O2Jam, EzEnumHealthMode.Lazer));

            var processor = (ManiaScoreProcessor)new ManiaRuleset().CreateScoreProcessor();
            processor.ApplyEzGameplayEnvironment(false);

            Assert.That(processor.JudgeModeOverride, Is.EqualTo(EzEnumJudgeMode.O2Jam));
        }

        [Test]
        public void TestHealthProcessorSnapshotOverridesGlobalHealthMode()
        {
            ReplayJudgeTestConfig.ApplyToGlobalConfig(ReplayJudgeTestConfig.Create(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer));

            var processor = new ManiaHealthProcessor(0);
            processor.ApplyEzGameplayEnvironment();
            ((Player.IEzGameplaySnapshotConsumer)processor).ApplyEzGameplayEnvironmentSnapshot(
                ReplayJudgeTestConfig.Create(EzEnumJudgeMode.StableClassic, EzEnumHealthMode.IIDX_HD));

            Assert.That(processor.ActiveHealthMode, Is.EqualTo(EzEnumHealthMode.IIDX_HD));
        }
    }
}
