// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.EzMania.Mods.KrrConversion;
using osu.Game.Rulesets.Mania.EzMania.Mods.LAsMods;
using osu.Game.Rulesets.Mania.Objects;

namespace osu.Game.Rulesets.Mania.Tests.EzMania.Mods
{
    /// <summary>
    /// 把 <see cref="KrrN2NcConverter"/> 的输出钉死。
    /// </summary>
    /// <remarks>
    /// 这是一个带随机数的稠密矩阵算法，且此前没有任何测试覆盖；分配与复杂度的重构只有「同种子同输入给出同输出」
    /// 才安全。断言的是整份产物的稳定序列化，任何让落键位置、长条长度或对象顺序漂移的改动都会在这里失败。
    /// </remarks>
    [TestFixture]
    public class KrrN2NcConverterTest
    {
        [Test]
        public void TestFixedSeedOutputMatchesGolden()
        {
            var scenarios = new[]
            {
                // 目标键数 > 原键数：走 convertMtx / convert 的扩展分支。
                new Scenario(8, 6, 2, 4, 114514),
                // 目标键数 < 原键数：走 smartReduceColumns。
                new Scenario(5, 4, 2, 4, 114514),
                new Scenario(4, 10, 0, 6, 42),
                new Scenario(9, 3, 1, 4, 7),
            };

            var actual = new StringBuilder();

            foreach (var scenario in scenarios)
            {
                ManiaBeatmap beatmap = createChart();

                KrrN2NcConverter.Transform(beatmap, new KrrOptions
                {
                    TargetKeys = scenario.TargetKeys,
                    MaxKeys = scenario.MaxKeys,
                    MinKeys = scenario.MinKeys,
                    BeatSpeed = scenario.BeatSpeed,
                    Seed = scenario.Seed,
                });

                actual.Append(scenario.TargetKeys).Append('/').Append(scenario.Seed).Append(": ");
                actual.Append(serialise(beatmap));
                actual.Append('\n');
            }

            Assert.That(actual.ToString(), Is.EqualTo(golden));
        }

        /// <summary>
        /// 满键长条、尾巴后隔 1/8 拍再接下一根。加键的过近窗口也是 1/8 拍，这段头要留下来。
        /// </summary>
        [Test]
        public void TestExpandKeepsEighthBeatLnGaps()
        {
            const double beat_length = 480;
            const double eighth = beat_length / 8;
            const double start = 1000;
            const double next = start + beat_length + eighth;

            var beatmap = new ManiaBeatmap(new StageDefinition(7))
            {
                Difficulty =
                {
                    CircleSize = 7,
                },
            };
            beatmap.BeatmapInfo.Difficulty.CircleSize = 7;
            beatmap.BeatmapInfo.BPM = 60000 / beat_length;
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = beat_length });

            for (int column = 0; column < 7; column++)
            {
                beatmap.HitObjects.Add(new HoldNote { StartTime = start, Duration = beat_length, Column = column });
                beatmap.HitObjects.Add(new HoldNote { StartTime = next, Duration = beat_length, Column = column });
            }

            KrrN2NcConverter.Transform(beatmap, new KrrOptions
            {
                TargetKeys = 8,
                MaxKeys = 8,
                MinKeys = 0,
                BeatSpeed = 4,
                Seed = 114514,
            });

            int kept = 0;

            foreach (var hitObject in beatmap.HitObjects)
            {
                if (hitObject is HoldNote hold && hold.StartTime == next)
                    kept++;
            }

            Assert.That(kept, Is.GreaterThanOrEqualTo(7));
        }

        /// <summary>
        /// 单点间隔仍按 1/4 拍删。落在 1/8 和 1/4 之间的单点不能因为长条宽容被留下来。
        /// </summary>
        [Test]
        public void TestExpandStillDropsTapsInsideQuarterBeat()
        {
            const double beat_length = 480;
            const double first = 1000;
            const double middle = first + 400;
            const double close = middle + 80;

            var beatmap = new ManiaBeatmap(new StageDefinition(7))
            {
                Difficulty =
                {
                    CircleSize = 7,
                },
            };
            beatmap.BeatmapInfo.Difficulty.CircleSize = 7;
            beatmap.BeatmapInfo.BPM = 60000 / beat_length;
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = beat_length });

            for (int column = 0; column < 7; column++)
            {
                beatmap.HitObjects.Add(new Note { StartTime = first, Column = column });
                beatmap.HitObjects.Add(new Note { StartTime = middle, Column = column });
                beatmap.HitObjects.Add(new Note { StartTime = close, Column = column });
            }

            KrrN2NcConverter.Transform(beatmap, new KrrOptions
            {
                TargetKeys = 8,
                MaxKeys = 8,
                MinKeys = 0,
                BeatSpeed = 4,
                Seed = 114514,
            });

            int keptMiddle = 0;
            int keptClose = 0;

            foreach (var hitObject in beatmap.HitObjects)
            {
                if (hitObject.StartTime == middle)
                    keptMiddle++;

                if (hitObject.StartTime == close)
                    keptClose++;
            }

            Assert.That(keptMiddle, Is.GreaterThanOrEqualTo(7));
            Assert.That(keptClose, Is.Zero);
        }

        /// <summary>
        /// 空谱面（无 note）+ 改键数：矩阵为 0 行，下游所有 span 访问都必须退化成空操作而不是越界。
        /// </summary>
        [Test]
        public void TestEmptyChartWithKeyChangeDoesNotThrow()
        {
            foreach (int targetKeys in new[] { 5, 9 })
            {
                var beatmap = new ManiaBeatmap(new StageDefinition(7))
                {
                    Difficulty =
                    {
                        CircleSize = 7,
                    },
                };
                beatmap.BeatmapInfo.Difficulty.CircleSize = 7;
                beatmap.BeatmapInfo.BPM = 120;
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

                Assert.DoesNotThrow(() => KrrN2NcConverter.Transform(beatmap, new KrrOptions { TargetKeys = targetKeys, Seed = 1 }));
                Assert.That(beatmap.HitObjects, Is.Empty, $"目标键数 {targetKeys}：空谱面不应被补出 note");
            }
        }

        /// <summary>
        /// 参考 PS：改键 mod 只写实例上的 Difficulty / stages，不会写回转换开始时克隆的 BeatmapInfo.Difficulty。
        /// 这里按元数据里的旧键数建矩阵就会被错误压缩，targetKeys 恰等于旧键数时还会整段跳过；转换必须以当前键数为准。
        /// </summary>
        [Test]
        public void TestUsesLiveCircleSizeNotBeatmapInfoSnapshot()
        {
            var beatmap = new ManiaBeatmap(new StageDefinition(6));

            // 转换流程在 BeatmapInfo 赋值时会把 Difficulty 克隆一份出去，元数据与实例从此各自独立；
            // 这里复现那一层分离，再模拟「元数据是源谱键数 4、PS 已把实例改成 6」。
            beatmap.BeatmapInfo = beatmap.BeatmapInfo.Clone();
            beatmap.BeatmapInfo.Difficulty.CircleSize = 4;
            beatmap.Difficulty.CircleSize = 6;

            beatmap.BeatmapInfo.BPM = 120;
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            for (int column = 0; column < 6; column++)
                beatmap.HitObjects.Add(new Note { StartTime = 1000 + column * 100, Column = column });

            KrrN2NcConverter.Transform(beatmap, new KrrOptions
            {
                TargetKeys = 6,
                MaxKeys = 6,
                MinKeys = 0,
                BeatSpeed = 4,
                Seed = 114514,
            });

            Assert.That(beatmap.HitObjects, Has.Count.EqualTo(6), "目标键数等于当前键数时应直接跳过，不应按元数据里的旧键数重建");
            Assert.That(beatmap.HitObjects.Select(h => h.Column), Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5 }));
        }

        /// <summary>
        /// CircleSize 是每 stage 的键数，双 stage 谱面的总列数是两段之和；按 CS 建矩阵会把高列全部压到低列。
        /// </summary>
        [Test]
        public void TestDualStageUsesTotalColumns()
        {
            var beatmap = new ManiaBeatmap(new StageDefinition(4));
            beatmap.Stages.Add(new StageDefinition(4));
            beatmap.BeatmapInfo = beatmap.BeatmapInfo.Clone();
            beatmap.BeatmapInfo.Difficulty.CircleSize = 4;
            beatmap.Difficulty.CircleSize = 4;
            beatmap.BeatmapInfo.BPM = 120;
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            for (int column = 0; column < 8; column++)
                beatmap.HitObjects.Add(new Note { StartTime = 1000 + column * 100, Column = column });

            KrrN2NcConverter.Transform(beatmap, new KrrOptions
            {
                TargetKeys = 8,
                MaxKeys = 8,
                MinKeys = 0,
                BeatSpeed = 4,
                Seed = 114514,
            });

            Assert.That(beatmap.HitObjects.Select(h => h.Column), Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }));
        }

        private static string serialise(ManiaBeatmap beatmap)
        {
            var builder = new StringBuilder();

            foreach (var hitObject in beatmap.HitObjects)
            {
                if (builder.Length > 0)
                    builder.Append(' ');

                builder.Append(hitObject is HoldNote hold ? 'H' : 'N');
                builder.Append(hitObject.Column.ToString(CultureInfo.InvariantCulture));
                builder.Append('@');
                builder.Append(hitObject.StartTime.ToString("0.###", CultureInfo.InvariantCulture));

                if (hitObject is HoldNote timed)
                {
                    builder.Append('+');
                    builder.Append(timed.Duration.ToString("0.###", CultureInfo.InvariantCulture));
                }
            }

            return builder.ToString();
        }

        private readonly record struct Scenario(int TargetKeys, int MaxKeys, int MinKeys, int BeatSpeed, int Seed);

        /// <summary>
        /// 7K、120 BPM 的固定谱面：单键 / chord / 长条 / 长条重叠 / 空档都有，扩展与裁剪两条分支都能吃到输入。
        /// </summary>
        private static ManiaBeatmap createChart()
        {
            var beatmap = new ManiaBeatmap(new StageDefinition(7))
            {
                Difficulty =
                {
                    CircleSize = 7,
                },
            };
            beatmap.BeatmapInfo.Difficulty.CircleSize = 7;
            beatmap.BeatmapInfo.BPM = 120;
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            List<ManiaHitObject> objects = beatmap.HitObjects;

            objects.Add(new Note { StartTime = 1000, Column = 0 });
            objects.Add(new Note { StartTime = 1000, Column = 3 });
            objects.Add(new Note { StartTime = 1250, Column = 1 });
            objects.Add(new Note { StartTime = 1500, Column = 2 });
            objects.Add(new Note { StartTime = 1500, Column = 5 });
            objects.Add(new HoldNote { StartTime = 1750, Duration = 750, Column = 0 });
            objects.Add(new Note { StartTime = 2000, Column = 4 });
            objects.Add(new Note { StartTime = 2100, Column = 6 });
            objects.Add(new HoldNote { StartTime = 2250, Duration = 1250, Column = 2 });
            objects.Add(new Note { StartTime = 2400, Column = 1 });
            objects.Add(new Note { StartTime = 2500, Column = 3 });
            objects.Add(new Note { StartTime = 2500, Column = 6 });
            objects.Add(new Note { StartTime = 2650, Column = 0 });
            objects.Add(new Note { StartTime = 2800, Column = 5 });
            objects.Add(new HoldNote { StartTime = 3000, Duration = 500, Column = 4 });
            objects.Add(new Note { StartTime = 3250, Column = 2 });
            objects.Add(new Note { StartTime = 3500, Column = 1 });
            objects.Add(new Note { StartTime = 3500, Column = 3 });
            objects.Add(new Note { StartTime = 3750, Column = 6 });
            objects.Add(new Note { StartTime = 4000, Column = 0 });
            objects.Add(new Note { StartTime = 4000, Column = 2 });
            objects.Add(new Note { StartTime = 4000, Column = 5 });
            objects.Add(new HoldNote { StartTime = 4250, Duration = 1000, Column = 3 });
            objects.Add(new Note { StartTime = 4500, Column = 4 });
            objects.Add(new Note { StartTime = 4750, Column = 1 });
            objects.Add(new Note { StartTime = 5000, Column = 0 });
            objects.Add(new Note { StartTime = 5100, Column = 6 });
            objects.Add(new Note { StartTime = 5250, Column = 5 });

            return beatmap;
        }

        /// <remarks>
        /// 降键后的重叠和过密由 NCL 收尾，长条不再因为尾部过近被整段丢掉。
        /// 加键单点仍按 1/4 拍删，长条头可以近到 1/8 拍。
        /// </remarks>
        private const string golden =
            "8/114514: N0@1000 N3@1000 N1@1250 N2@1500 N6@1500 H0@1750+750 N4@2000 N5@2000 H2@2250+1250 N1@2400 N7@2500 N0@2650 N6@2800 H4@3000+500 H5@3000+500 N1@3500 N3@3500 N7@3750 N2@4000 N5@4000 H3@4250+1000 H6@4250+1000 N4@4500 N1@4750 N0@5000 N5@5250\n"
            + "5/114514: N0@1000 N1@1250 N3@1500 H0@1750+750 N2@2000 N4@2100 H3@2250+534 N1@2400 N4@2500 N1@2650 H3@2800+684 H2@3000+500 H4@3000+500 N1@3250 N1@3500 N3@3500 N1@3750 N0@4000 N2@4000 H3@4250+1000 N4@4500 N1@4750 N0@5000 N4@5100 N1@5250\n"
            + "4/42: N1@1000 N0@1250 N2@1500 H1@1750+234 H1@2000+484 N3@2100 H2@2250+534 N0@2400 N1@2500 N3@2500 N0@2650 H2@2800+700 H0@3000+484 N1@3250 N0@3500 N1@3500 N3@3750 N2@4000 H1@4250+1000 N0@4500 N0@4750 N2@5000 N3@5100 N2@5250\n"
            + "9/7: N4@1000 N6@1250 N3@1500 H0@1750+750 N5@2000 H1@2250+1250 N2@2400 N8@2500 N0@2650 N7@2800 H5@3000+500 N2@3500 N8@3750 N3@4000 H4@4250+1000 N6@4500 N1@4750 N0@5000 N8@5100 N7@5250\n";
    }
}
