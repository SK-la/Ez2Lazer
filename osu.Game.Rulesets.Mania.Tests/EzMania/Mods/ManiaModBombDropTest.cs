// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Game.Audio;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.EzMania.Mods.LAsMods;
using osu.Game.Rulesets.Mania.Objects;

namespace osu.Game.Rulesets.Mania.Tests.EzMania.Mods
{
    [TestFixture]
    public class ManiaModBombDropTest
    {
        [Test]
        public void TestGenerateKeepsNotesAndRespectsPerRowMaximum()
        {
            ManiaBeatmap beatmap = createChart();
            int originalNoteCount = beatmap.HitObjects.Count(hitObject => hitObject is Note and not ManiaModBombDrop.BombNote);

            createMod(ManiaModBombDrop.ProcessingAlgorithm.Generate).ApplyToBeatmap(beatmap);

            var bombs = beatmap.HitObjects.OfType<ManiaModBombDrop.BombNote>().ToList();

            Assert.Multiple(() =>
            {
                Assert.That(bombs, Is.Not.Empty);
                Assert.That(bombs.All(bomb => !bomb.ShouldMissOnPress), Is.True);
                Assert.That(beatmap.HitObjects.Count(hitObject => hitObject is Note and not ManiaModBombDrop.BombNote), Is.EqualTo(originalNoteCount));
                Assert.That(bombs.GroupBy(bomb => bomb.StartTime).All(row => row.Count() <= 1), Is.True);
                Assert.That(beatmap.HitObjects.OfType<HoldNote>().Count(), Is.EqualTo(20));
            });
        }

        [Test]
        public void TestReplacePreservesTapDataAndRespectsPerRowMaximum()
        {
            ManiaBeatmap beatmap = createChart();

            createMod(ManiaModBombDrop.ProcessingAlgorithm.Replace).ApplyToBeatmap(beatmap);

            var bombs = beatmap.HitObjects.OfType<ManiaModBombDrop.BombNote>().ToList();

            Assert.Multiple(() =>
            {
                Assert.That(bombs, Is.Not.Empty);
                Assert.That(bombs.All(bomb => bomb.ShouldMissOnPress), Is.True);
                Assert.That(bombs.GroupBy(bomb => bomb.StartTime).All(row => row.Count() <= 1), Is.True);
                Assert.That(bombs.All(bomb => bomb.Column == 0 || bomb.Column == 2), Is.True);
                Assert.That(bombs.All(bomb => bomb.Samples.Any(sample => sample.Name == "keysound" && sample.Volume == 70)), Is.True);
                Assert.That(beatmap.HitObjects.OfType<HoldNote>().Count(), Is.EqualTo(20));
            });
        }

        [Test]
        public void TestSeedProducesSameBombRows()
        {
            ManiaBeatmap first = createChart();
            ManiaBeatmap second = createChart();

            createMod(ManiaModBombDrop.ProcessingAlgorithm.Mixed).ApplyToBeatmap(first);
            createMod(ManiaModBombDrop.ProcessingAlgorithm.Mixed).ApplyToBeatmap(second);

            var firstBombs = first.HitObjects.OfType<ManiaModBombDrop.BombNote>()
                                  .Select(bomb => (bomb.StartTime, bomb.Column))
                                  .ToArray();
            var secondBombs = second.HitObjects.OfType<ManiaModBombDrop.BombNote>()
                                    .Select(bomb => (bomb.StartTime, bomb.Column))
                                    .ToArray();

            Assert.That(secondBombs, Is.EqualTo(firstBombs));
            Assert.That(first.HitObjects.OfType<ManiaModBombDrop.BombNote>().Any(bomb => bomb.ShouldMissOnPress), Is.True);
            Assert.That(first.HitObjects.OfType<ManiaModBombDrop.BombNote>().Any(bomb => !bomb.ShouldMissOnPress), Is.True);
        }

        [Test]
        public void TestZeroMaximumDisablesBombPlacement()
        {
            ManiaBeatmap beatmap = createChart();

            createMod(ManiaModBombDrop.ProcessingAlgorithm.Generate, maximumPerRow: 0).ApplyToBeatmap(beatmap);

            Assert.That(beatmap.HitObjects.OfType<ManiaModBombDrop.BombNote>(), Is.Empty);
        }

        [Test]
        public void TestGenerateDoesNotPlaceBombsInAnActiveHoldColumn()
        {
            ManiaBeatmap availableLaneBeatmap = createChart();
            createMod(ManiaModBombDrop.ProcessingAlgorithm.Generate).ApplyToBeatmap(availableLaneBeatmap);
            Assert.That(availableLaneBeatmap.HitObjects.OfType<ManiaModBombDrop.BombNote>()
                                            .Any(bomb => bomb.StartTime.Equals(500) && bomb.Column == 1), Is.True);

            ManiaBeatmap beatmap = createChart(includeOverlappingHold: true);

            createMod(ManiaModBombDrop.ProcessingAlgorithm.Generate).ApplyToBeatmap(beatmap);

            Assert.That(beatmap.HitObjects.OfType<ManiaModBombDrop.BombNote>()
                               .Any(bomb => bomb.StartTime.Equals(500) && bomb.Column == 1), Is.False);
        }

        private static ManiaModBombDrop createMod(ManiaModBombDrop.ProcessingAlgorithm algorithm, int maximumPerRow = 1)
            => new ManiaModBombDrop
            {
                Algorithm = { Value = algorithm },
                MaxBombsPerRow = { Value = maximumPerRow },
                RandomIntensity = { Value = 10 },
                Curve = { Value = osu.Game.Rulesets.Mania.EzMania.Mods.ModHelp.EzOscillator.EzWaveform.Square },
                Seed = { Value = 42 },
            };

        private static ManiaBeatmap createChart(bool includeOverlappingHold = false)
        {
            var beatmap = new ManiaBeatmap(new StageDefinition(4));

            for (int row = 0; row < 20; row++)
            {
                double time = row * 500;

                beatmap.HitObjects.Add(new Note
                {
                    StartTime = time,
                    Column = 0,
                    Samples = { new HitSampleInfo("keysound", volume: 70) }
                });

                beatmap.HitObjects.Add(new Note
                {
                    StartTime = time,
                    Column = 2,
                    Samples = { new HitSampleInfo("keysound", volume: 70) }
                });

                beatmap.HitObjects.Add(new HoldNote
                {
                    StartTime = time,
                    Duration = 250,
                    Column = 3
                });
            }

            if (includeOverlappingHold)
            {
                beatmap.HitObjects.Add(new HoldNote
                {
                    StartTime = 0,
                    Duration = 1000,
                    Column = 1
                });
            }

            return beatmap;
        }
    }
}
