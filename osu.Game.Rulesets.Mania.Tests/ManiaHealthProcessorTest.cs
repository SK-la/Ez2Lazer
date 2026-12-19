// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Mania.Tests.EzMania.ReplayJudge;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Play;

namespace osu.Game.Rulesets.Mania.Tests
{
    [TestFixture]
    public class ManiaHealthProcessorTest
    {
        [Test]
        public void TestNoDrain()
        {
            var processor = new ManiaHealthProcessor(0);
            processor.ApplyBeatmap(new ManiaBeatmap(new StageDefinition(4))
            {
                HitObjects =
                {
                    new Note { StartTime = 0 },
                    new Note { StartTime = 1000 },
                }
            });

            // No matter what, mania doesn't have passive HP drain.
            Assert.That(processor.DrainRate, Is.Zero);
        }

        [Test]
        public void TestHealthModeFrozenPerInstanceNotShared()
        {
            try
            {
                ReplayJudgeTestConfig.ApplyToGlobalConfig(ReplayJudgeTestConfig.Create(EzEnumJudgeMode.Lazer, EzEnumHealthMode.IIDX_HD));
                var first = new ManiaHealthProcessor(0);
                first.ApplyEzGameplayEnvironment();

                // 第一局进行中时改设置：已开局的处理器必须保持开局冻结值。
                ReplayJudgeTestConfig.ResetGlobalConfig();

                var second = new ManiaHealthProcessor(0);
                second.ApplyEzGameplayEnvironment();

                Assert.Multiple(() =>
                {
                    Assert.That(first.ActiveHealthMode, Is.EqualTo(EzEnumHealthMode.IIDX_HD));
                    Assert.That(second.ActiveHealthMode, Is.EqualTo(EzEnumHealthMode.Lazer));
                });
            }
            finally
            {
                ReplayJudgeTestConfig.ResetGlobalConfig();
            }
        }

        private static readonly object[][] test_cases =
        [
            // hitobject, starting HP, fail expected after miss
            [new Note(), 0.01, true],
            [new HeadNote(), 0.01, true],
            [new TailNote(), 0.01, true],
            [new HoldNoteBody(), 0, true], // hold note break
            [new HoldNote(), 0, true],
        ];

        [TestCaseSource(nameof(test_cases))]
        public void TestFailAfterMinResult(ManiaHitObject hitObject, double startingHealth, bool failExpected)
        {
            var healthProcessor = new ManiaHealthProcessor(0);
            healthProcessor.ApplyBeatmap(new ManiaBeatmap(new StageDefinition(4))
            {
                HitObjects = { hitObject }
            });
            healthProcessor.Health.Value = startingHealth;

            var result = new JudgementResult(hitObject, hitObject.CreateJudgement());
            result.Type = result.Judgement.MinResult;
            healthProcessor.ApplyResult(result);

            Assert.That(healthProcessor.HasFailed, Is.EqualTo(failExpected));
        }

        [TestCaseSource(nameof(test_cases))]
        public void TestNoFailAfterMaxResult(ManiaHitObject hitObject, double startingHealth, bool _)
        {
            var healthProcessor = new ManiaHealthProcessor(0);
            healthProcessor.ApplyBeatmap(new ManiaBeatmap(new StageDefinition(4))
            {
                HitObjects = { hitObject }
            });
            healthProcessor.Health.Value = startingHealth;

            var result = new JudgementResult(hitObject, hitObject.CreateJudgement());
            result.Type = result.Judgement.MaxResult;
            healthProcessor.ApplyResult(result);

            Assert.That(healthProcessor.HasFailed, Is.False);
        }

        [Test]
        public void TestIIDXDanHealthChangesPerResult()
        {
            var processor = createIIDXDanProcessor();
            // IIDX Dan 表：Perfect/Great +0.16%、Good +0.04%、Ok 0、Meh(Bad) -1.5%、Miss -2.5%、Poor(KPoor) -1.5%。
            Assert.That(applyResult(processor, HitResult.Perfect, 0.5), Is.EqualTo(0.5016).Within(1e-6));
            Assert.That(applyResult(processor, HitResult.Great, 0.5), Is.EqualTo(0.5016).Within(1e-6));
            Assert.That(applyResult(processor, HitResult.Good, 0.5), Is.EqualTo(0.5004).Within(1e-6));
            Assert.That(applyResult(processor, HitResult.Ok, 0.5), Is.EqualTo(0.5).Within(1e-6));
            Assert.That(applyResult(processor, HitResult.Meh, 1.0), Is.EqualTo(0.985).Within(1e-6));
            Assert.That(applyResult(processor, HitResult.Miss, 1.0), Is.EqualTo(0.975).Within(1e-6));
            Assert.That(applyResult(processor, HitResult.Poor, 1.0), Is.EqualTo(0.985).Within(1e-6));
        }

        [Test]
        public void TestIIDXDanLowHealthHalving()
        {
            var processor = createIIDXDanProcessor();
            Assert.That(applyResult(processor, HitResult.Miss, 0.3), Is.EqualTo(0.2875).Within(1e-6));
            Assert.That(applyResult(processor, HitResult.Miss, 0.301), Is.EqualTo(0.276).Within(1e-6));
        }

        [Test]
        public void TestIIDXDanRevertResultRestoresHealth()
        {
            var processor = createIIDXDanProcessor();
            var note = new Note();
            var result = new JudgementResult(note, note.CreateJudgement()) { Type = HitResult.Miss };
            processor.Health.Value = 1;
            processor.ApplyResult(result);
            processor.RevertResult(result);
            Assert.That(processor.Health.Value, Is.EqualTo(1).Within(1e-6));
        }

        [Test]
        public void TestIIDXDanSnapshotInjection()
        {
            var environment = new GameplayEnvironment
            {
                JudgeMode = EzEnumJudgeMode.Lazer, HealthMode = EzEnumHealthMode.IIDX_HD, DanHealthMode = true,
            };
            var processor = new ManiaHealthProcessor(0);
            processor.ApplyBeatmap(new ManiaBeatmap(new StageDefinition(4)) { HitObjects = { new Note() } });
            ((Player.IEzGameplaySnapshotConsumer)processor).ApplyEzGameplayEnvironmentSnapshot(environment);

            Assert.That(processor.ActiveHealthMode, Is.EqualTo(EzEnumHealthMode.IIDX_HD));
            Assert.That(processor.ActiveDanHealthMode, Is.True);
            Assert.That(applyResult(processor, HitResult.Miss, 1.0), Is.EqualTo(0.975).Within(1e-6));
        }

        [Test]
        public void TestDanModeFallsBackToRegularRowForOtherModes()
        {
            var processor = new ManiaHealthProcessor(0);
            processor.ApplyBeatmap(new ManiaBeatmap(new StageDefinition(4)) { HitObjects = { new Note() } });
            // 未配 Dan 表的模式：开关打开仍回退常规行（LR2 Hard Miss -10%）。
            processor.SetActiveHealthMode(EzEnumHealthMode.LR2_HD, true);
            Assert.That(applyResult(processor, HitResult.Miss, 1.0), Is.EqualTo(0.9).Within(1e-6));
            processor.SetActiveHealthMode(EzEnumHealthMode.IIDX_HD);
            Assert.That(processor.ActiveDanHealthMode, Is.False);
            Assert.That(applyResult(processor, HitResult.Miss, 1.0), Is.EqualTo(0.91).Within(1e-6));
        }

        private static ManiaHealthProcessor createIIDXDanProcessor()
        {
            var processor = new ManiaHealthProcessor(0);
            processor.ApplyBeatmap(new ManiaBeatmap(new StageDefinition(4)) { HitObjects = { new Note() } });
            processor.SetActiveHealthMode(EzEnumHealthMode.IIDX_HD, true);
            return processor;
        }

        private static double applyResult(ManiaHealthProcessor processor, HitResult type, double startingHealth)
        {
            var note = new Note();
            var result = new JudgementResult(note, note.CreateJudgement());
            result.Type = type;
            processor.Health.Value = startingHealth;
            processor.ApplyResult(result);
            return processor.Health.Value;
        }
    }
}
