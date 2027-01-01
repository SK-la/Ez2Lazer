// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.HUD;
using osu.Game.Rulesets.Mania.Objects;

namespace osu.Game.Tests.EzOsuGame.HUD
{
    [TestFixture]
    public class EzHUDNpsProgressSeriesTest
    {
        [TestCase(40, 160)]
        [TestCase(80, 160)]
        [TestCase(100, 200)]
        [TestCase(120, 120)]
        [TestCase(160, 160)]
        [TestCase(200, 200)]
        [TestCase(220, 220)]
        [TestCase(250, 125)]
        [TestCase(320, 160)]
        [TestCase(1000, 125)]
        public void TestBpmNormalization(double bpm, double expected)
        {
            Assert.That(EzHUDNpsProgress.NormalizeBpm(bpm), Is.EqualTo(expected).Within(1e-9));
        }

        [Test]
        public void TestLowBpmUsesNormalizedBucketWidth()
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    BPM = 40,
                },
            };
            beatmap.HitObjects.Add(new Note { StartTime = 1000, Column = 0 });
            beatmap.HitObjects.Add(new Note { StartTime = 2200, Column = 1 });

            var series = EzHUDNpsProgress.BuildKpsSeries(beatmap, 3000);

            Assert.That(series.Press, Is.EqualTo(new[] { 2d / 3, 2d / 3 }).Within(1e-9));
            Assert.That(series.Release, Is.EqualTo(new[] { 0d, 0d }).Within(1e-9));
            Assert.That(series.BucketWidthMs, Is.EqualTo(1500).Within(1e-9));
        }

        [Test]
        public void TestBarLayoutSpansFullWidth()
        {
            foreach (float width in new[] { 50f, 100f, 334f, 336f, 800f })
            {
                var layout = EzHUDNpsProgress.CalculateBarLayout(width);
                int totalPixels = (int)MathF.Floor(width);
                int used = layout.Count * layout.BaseWidth + layout.ExtraCount + (layout.Count - 1);
                Assert.That(used, Is.EqualTo(totalPixels));
                Assert.That(layout.BaseWidth, Is.GreaterThanOrEqualTo(1));
                Assert.That(layout.ExtraCount, Is.InRange(0, layout.Count));
            }
        }

        [Test]
        public void TestPressAndReleaseBarsOverlayFromSharedBaseline()
        {
            var heights = EzHUDNpsProgress.CalculateOverlayBarHeights(4, 2, 4, 60);

            Assert.That(heights.PressHeight, Is.EqualTo(60));
            Assert.That(heights.ReleaseHeight, Is.EqualTo(30));
            Assert.That(heights.PressHeight + heights.ReleaseHeight, Is.GreaterThan(60));
        }

        [Test]
        public void TestTapAndReleaseBuckets()
        {
            var beatmap = createKpsBeatmap();

            var series = EzHUDNpsProgress.BuildKpsSeries(beatmap, 6000);

            Assert.That(series.Press, Is.EqualTo(new[] { 1.5d, 0.5d, 0.5d }).Within(1e-9));
            Assert.That(series.Release, Is.EqualTo(new[] { 0d, 1d, 0.5d }).Within(1e-9));
            Assert.That(series.BucketWidthMs, Is.EqualTo(2000).Within(1e-9));
            Assert.That(series.DurationMs, Is.EqualTo(6000).Within(1e-9));
        }

        [Test]
        public void TestReleasePastLastHeadIsCounted()
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    BPM = 120,
                },
            };
            beatmap.HitObjects.Add(new Note { StartTime = 0, Column = 0 });
            beatmap.HitObjects.Add(new HoldNote { StartTime = 4000, Duration = 2000, Column = 0 });

            var series = EzHUDNpsProgress.BuildKpsSeries(beatmap, 6000);

            Assert.That(series.Press, Is.EqualTo(new[] { 0.5d, 0.5d, 0d }).Within(1e-9));
            Assert.That(series.Release, Is.EqualTo(new[] { 0d, 0d, 0.5d }).Within(1e-9));
        }

        [Test]
        public void TestDownsamplingPreservesSpikes()
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    BPM = 160,
                },
            };
            beatmap.HitObjects.Add(new Note { StartTime = 6500, Column = 0 });
            beatmap.HitObjects.Add(new Note { StartTime = 7000, Column = 1 });

            var series = EzHUDNpsProgress.BuildKpsSeries(beatmap, 500000);

            Assert.That(series.Press.Count, Is.EqualTo(256));
            Assert.That(series.Press.Max(), Is.EqualTo(2d / 1.5).Within(1e-9));
            Assert.That(series.BucketWidthMs, Is.EqualTo(500000d / 256).Within(1e-9));
            Assert.That(series.DurationMs, Is.EqualTo(500000).Within(1e-9));
        }

        [Test]
        public void TestBucketClampCoversTail()
        {
            const double end_time = 250_000_000;
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    BPM = 120,
                },
            };
            beatmap.HitObjects.Add(new Note { StartTime = end_time, Column = 0 });

            var series = EzHUDNpsProgress.BuildKpsSeries(beatmap, end_time);

            Assert.That(series.Press.Count, Is.EqualTo(256));
            Assert.That(series.Press[^1], Is.GreaterThan(0));
            Assert.That(series.DurationMs, Is.EqualTo(end_time).Within(1e-9));
            Assert.That(series.BucketWidthMs, Is.EqualTo(end_time / 256).Within(1e-6));
        }

        [Test]
        public void TestEmptyBeatmapHasNoSeries()
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    BPM = 120,
                },
            };

            var series = EzHUDNpsProgress.BuildKpsSeries(beatmap, 0);

            Assert.That(series.Press, Is.Empty);
            Assert.That(series.Release, Is.Empty);
            Assert.That(series.BucketWidthMs, Is.EqualTo(0));
        }

        private static Beatmap createKpsBeatmap()
        {
            var beatmap = new Beatmap
            {
                BeatmapInfo =
                {
                    BPM = 120,
                },
            };
            beatmap.HitObjects.Add(new Note { StartTime = 0, Column = 0 });
            beatmap.HitObjects.Add(new HoldNote { StartTime = 500, Duration = 2500, Column = 0 });
            beatmap.HitObjects.Add(new HoldNote { StartTime = 1000, Duration = 2500, Column = 1 });
            beatmap.HitObjects.Add(new HoldNote { StartTime = 4000, Duration = 1000, Column = 2 });
            beatmap.HitObjects.Add(new Note { StartTime = 6000, Column = 3 });
            return beatmap;
        }
    }
}
