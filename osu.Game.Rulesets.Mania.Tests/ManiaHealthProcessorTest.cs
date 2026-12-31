// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.EzMania.Mods.LAsMods;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Mania.Tests.EzMania.ReplayJudge;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Mania.Tests
{
    [TestFixture]
    public partial class ManiaHealthProcessorTest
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

        [TestCase(0.8, 0.15, 0.05, -0.15)]
        [TestCase(0.3, 0.15, 0.05, -0.05)]
        [TestCase(0.2, 0.15, 0.05, -0.05)]
        public void TestBombDamageUsesConfiguredHealthZone(double startingHealth, double highDamage, double lowDamage, double expectedChange)
        {
            var processor = new TestBombDropHealthProcessor(0);
            processor.Health.Value = startingHealth;
            var bomb = new ManiaModBombDrop.BombNote
            {
                HighZoneDamage = highDamage,
                LowZoneDamage = lowDamage
            };
            bomb.WasTriggered = true;

            Assert.That(processor.GetHealthChange(bomb, HitResult.Perfect), Is.EqualTo(expectedChange).Within(1e-9));
        }

        [Test]
        public void TestBombMissDoesNotApplyBombDamage()
        {
            var processor = new TestBombDropHealthProcessor(0);
            processor.Health.Value = 0.8;

            Assert.That(processor.GetHealthChange(new ManiaModBombDrop.BombNote(), HitResult.Miss), Is.Zero);
        }

        [Test]
        public void TestTriggeredBombMissAppliesBombDamage()
        {
            var processor = new TestBombDropHealthProcessor(0);
            processor.Health.Value = 0.8;
            var bomb = new ManiaModBombDrop.BombNote
            {
                HighZoneDamage = 0.15,
                LowZoneDamage = 0.05,
                ShouldMissOnPress = true
            };
            bomb.WasTriggered = true;

            Assert.That(processor.GetHealthChange(bomb, HitResult.Miss), Is.EqualTo(-0.15).Within(1e-9));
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

        private sealed partial class TestManiaHealthProcessor : ManiaHealthProcessor
        {
            public TestManiaHealthProcessor(double drainStartTime)
                : base(drainStartTime)
            {
            }

            public double GetHealthChange(ManiaHitObject hitObject, HitResult result) => GetHealthIncreaseFor(hitObject, result);
        }

        private sealed partial class TestBombDropHealthProcessor : ManiaModBombDrop.BombDropHealthProcessor
        {
            public TestBombDropHealthProcessor(double drainStartTime)
                : base(drainStartTime)
            {
            }

            public double GetHealthChange(ManiaHitObject hitObject, HitResult result) => GetHealthIncreaseFor(hitObject, result);
        }

        [Test]
        public void TestApplyInitialHealthCarriesOverAcrossApplyBeatmap()
        {
            var beatmap = new ManiaBeatmap(new StageDefinition(4))
            {
                HitObjects = { new Note { StartTime = 1000 } }
            };

            var carryover = new ManiaHealthProcessor(0);
            carryover.ApplyInitialHealth(0.62);
            carryover.ApplyBeatmap(beatmap);
            Assert.That(carryover.Health.Value, Is.EqualTo(0.62).Within(1e-6));

            var normal = new ManiaHealthProcessor(0);
            normal.ApplyBeatmap(beatmap);
            Assert.That(normal.Health.Value, Is.EqualTo(1.0).Within(1e-6));
        }
    }
}
