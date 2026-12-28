// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.Mania.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests
{
    /// <summary>
    /// Regression tests for BMS timeline event consumption: #SCROLL, #STOP, BPM changes, and #RANDOM (#421 section 7).
    /// </summary>
    [TestFixture]
    public class BmsTimelineEventsTest
    {
        private static BMSBeatmap decode(string bms, int[]? selectedRandoms = null)
        {
            var decoder = new BMSBeatmapDecoder
            {
                SelectedRandoms = selectedRandoms,
            };
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(bms));
            using var reader = new LineBufferedReader(stream);
            return (BMSBeatmap)decoder.Decode(reader);
        }

        [Test]
        public void TestScrollEventsApplyToControlPointInfoAndConvertedBeatmap()
        {
            const string chart = @"
#BPM 120
#SCROLL01 2.0
#SCROLL02 0.5
#WAV01 hit.wav
#001SC:0102
#00111:0101
";
            BMSBeatmap decoded = decode(chart);
            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(decoded);

            // At 120 BPM, measure 1 starts at 2000ms, half-measure at 3000ms.
            Assert.That(decoded.ControlPointInfo.EffectPointAt(2000).ScrollSpeed, Is.EqualTo(2.0).Within(1e-4));
            Assert.That(decoded.ControlPointInfo.EffectPointAt(3000).ScrollSpeed, Is.EqualTo(0.5).Within(1e-4));

            Assert.That(converted.ControlPointInfo.EffectPointAt(2000).ScrollSpeed, Is.EqualTo(2.0).Within(1e-4));
            Assert.That(converted.ControlPointInfo.EffectPointAt(3000).ScrollSpeed, Is.EqualTo(0.5).Within(1e-4));
        }

        [Test]
        public void TestStopEventIsCarriedToConvertedBeatmapWithoutSlowingScrollSpeed()
        {
            // At 120 BPM: 1 measure = 2000ms, 1 beat = 500ms, STOP 48 = 1 beat = 500ms.
            const string chart = @"
#BPM 120
#SCROLL01 1.5
#STOP01 48
#WAV01 hit.wav
#001SC:0100
#00109:0001
#00111:0101
#00211:0100
";
            BMSBeatmap decoded = decode(chart);
            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(decoded);

            Assert.That(decoded.StopEvents, Has.Count.EqualTo(1));
            var stop = decoded.StopEvents[0];
            Assert.That(stop.DurationMs, Is.EqualTo(500.0).Within(0.5));

            // ScrollSpeed cannot represent a full stop (minimum 0.01), so #STOP stays out of effect points.
            Assert.That(converted.ControlPointInfo.EffectPointAt(stop.Time - 10).ScrollSpeed, Is.EqualTo(1.5).Within(1e-4));
            Assert.That(converted.ControlPointInfo.EffectPointAt(stop.Time + 10).ScrollSpeed, Is.EqualTo(1.5).Within(1e-4));
            Assert.That(converted.ControlPointInfo.EffectPointAt(stop.Time + stop.DurationMs + 10).ScrollSpeed, Is.EqualTo(1.5).Within(1e-4));

            var mania = (BmsManiaBeatmap)converted;
            Assert.That(mania.StopEvents, Has.Count.EqualTo(1));
            Assert.That(mania.StopEvents[0].Time, Is.EqualTo(stop.Time).Within(0.5));
            Assert.That(mania.StopEvents[0].DurationMs, Is.EqualTo(stop.DurationMs).Within(0.5));

            // Note in measure 2 includes the 500ms stop duration (2000 + 2000 + 500 = 4500ms).
            double lastNoteTime = decoded.HitObjects.Max(h => h.StartTime);
            Assert.That(lastNoteTime, Is.EqualTo(4500.0).Within(1.0));
        }

        [Test]
        public void TestBpmChangesStayConsistentAfterManiaConversion()
        {
            const string chart = @"
#BPM 120
#BPM01 240
#WAV01 hit.wav
#00108:0001
#00111:0101
#00211:0100
";
            BMSBeatmap decoded = decode(chart);
            ManiaBeatmap converted = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(decoded);

            Assert.That(decoded.ControlPointInfo.TimingPoints.Count, Is.EqualTo(2));
            Assert.That(converted.ControlPointInfo.TimingPoints.Count, Is.EqualTo(2));
            Assert.That(converted.ControlPointInfo.TimingPointAt(0).BPM, Is.EqualTo(120.0).Within(0.01));
            Assert.That(converted.ControlPointInfo.TimingPointAt(3500).BPM, Is.EqualTo(240.0).Within(0.01));
        }

        [Test]
        public void TestRandomBranchSelectionProducesDeterministicChart()
        {
            const string chart = @"
#BPM 120
#WAV01 hit.wav
#RANDOM 2
#IF 1
#00111:0100
#ENDIF
#IF 2
#00112:0101
#ENDIF
#ENDRANDOM
";
            BMSBeatmap branch1 = decode(chart, new[] { 1 });
            BMSBeatmap branch2 = decode(chart, new[] { 2 });

            Assert.That(branch1.HitObjects.Count, Is.EqualTo(1));
            Assert.That(branch2.HitObjects.Count, Is.EqualTo(2));
        }
    }
}
