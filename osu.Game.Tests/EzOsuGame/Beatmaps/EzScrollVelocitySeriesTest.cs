// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Legacy;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Tests.EzOsuGame.Beatmaps
{
    [TestFixture]
    public class EzScrollVelocitySeriesTest
    {
        [Test]
        public void TestSliderVelocitySteps()
        {
            var beatmap = createBeatmap(4000, (0, 500));

            beatmap.ControlPointInfo.Add(1000, new DifficultyControlPoint { SliderVelocity = 2 });
            beatmap.ControlPointInfo.Add(2000, new DifficultyControlPoint { SliderVelocity = 0.5 });

            var segments = EzScrollVelocitySeries.Build(beatmap, 4000);

            Assert.That(segments.Count, Is.EqualTo(3));
            assertSegment(segments[0], 0, 1000, 1);
            assertSegment(segments[1], 1000, 2000, 2);
            assertSegment(segments[2], 2000, 4000, 0.5);
        }

        [Test]
        public void TestBpmChangeChangesScrollSpeed()
        {
            var beatmap = createBeatmap(4000, (0, 500), (3000, 250));
            var segments = EzScrollVelocitySeries.Build(beatmap, 4000);

            Assert.That(segments.Count, Is.EqualTo(2));
            assertSegment(segments[0], 0, 3000, 1);
            assertSegment(segments[1], 3000, 4000, 2);
        }

        [Test]
        public void TestBpmAndSliderVelocityChangesCanCancel()
        {
            var beatmap = createBeatmap(4000, (0, 500), (3000, 250));
            beatmap.ControlPointInfo.Add(3000, new DifficultyControlPoint { SliderVelocity = 0.5 });

            var segments = EzScrollVelocitySeries.Build(beatmap, 4000);

            Assert.That(segments.Count, Is.EqualTo(1));
            assertSegment(segments[0], 0, 4000, 1);
        }

        [Test]
        public void TestPlaybackRateScalesTimesOnly()
        {
            var beatmap = createBeatmap(4000, (0, 500));

            beatmap.ControlPointInfo.Add(1000, new DifficultyControlPoint { SliderVelocity = 2 });
            beatmap.ControlPointInfo.Add(2000, new DifficultyControlPoint { SliderVelocity = 0.5 });

            var segments = EzScrollVelocitySeries.Build(beatmap, 4000, 2);

            Assert.That(segments.Count, Is.EqualTo(3));
            assertSegment(segments[0], 0, 500, 1);
            assertSegment(segments[1], 500, 1000, 2);
            assertSegment(segments[2], 1000, 4000, 0.5);
        }

        [TestCase(0, 0)]
        [TestCase(0.5, 1d / 3)]
        [TestCase(1, 0.5)]
        [TestCase(2, 2d / 3)]
        [TestCase(double.PositiveInfinity, 1)]
        [TestCase(double.NaN, 0)]
        [TestCase(-1, 0)]
        public void TestNormalizedYMapping(double ratio, double expected)
        {
            Assert.That(EzScrollVelocitySeries.MapToNormalizedY(ratio), Is.EqualTo(expected).Within(1e-9));
        }

        private static Beatmap createBeatmap(double endTimeMs, params (double Time, double BeatLength)[] timingPoints)
        {
            var beatmap = new Beatmap { ControlPointInfo = new LegacyControlPointInfo() };
            beatmap.HitObjects.Add(new HitObject { StartTime = endTimeMs });

            foreach (var (time, beatLength) in timingPoints)
                beatmap.ControlPointInfo.Add(time, new TimingControlPoint { BeatLength = beatLength });

            return beatmap;
        }

        private static void assertSegment(EzScrollVelocitySegment segment, double start, double end, double ratio)
        {
            Assert.That(segment.StartTimeMs, Is.EqualTo(start).Within(1e-6));
            Assert.That(segment.EndTimeMs, Is.EqualTo(end).Within(1e-6));
            Assert.That(segment.Ratio, Is.EqualTo(ratio).Within(1e-6));
        }
    }
}
