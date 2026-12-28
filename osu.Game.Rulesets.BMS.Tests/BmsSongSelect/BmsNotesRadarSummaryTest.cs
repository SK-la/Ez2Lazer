// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using NUnit.Framework;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsNotesRadarSummaryTest
    {
        [Test]
        public void TestAXIS_LABELSFollowReferenceOrder()
        {
            Assert.That(BmsNotesRadarSummary.AXIS_LABELS, Is.EqualTo(new[] { "NOTES", "PEAK", "SCRATCH", "SOFLAN", "CHARGE", "CHORD" }));
        }

        [Test]
        public void TestNoChartAndUnavailableShowDashes()
        {
            var noChart = BmsNotesRadarSummary.NoChart();
            var unavailable = BmsNotesRadarSummary.Unavailable();

            Assert.Multiple(() =>
            {
                Assert.That(noChart.HasChart, Is.False);
                Assert.That(noChart.HasRadarData, Is.False);
                Assert.That(noChart.AxisValues, Is.All.EqualTo(BmsNotesRadarSummary.DASH));
                Assert.That(noChart.VisualRatios, Is.All.EqualTo(0f));

                Assert.That(unavailable.HasChart, Is.True);
                Assert.That(unavailable.HasRadarData, Is.False);
                Assert.That(unavailable.AxisValues, Is.All.EqualTo(BmsNotesRadarSummary.DASH));
                Assert.That(unavailable.VisualRatios, Is.All.EqualTo(0f));
            });
        }

        [Test]
        public void TestEmptyChartProducesZeroAxes()
        {
            var beatmap = new BMSBeatmap { TotalColumns = 8 };
            var summary = BmsNotesRadarSummary.FromBeatmap(beatmap);

            Assert.Multiple(() =>
            {
                Assert.That(summary.HasChart, Is.True);
                Assert.That(summary.HasRadarData, Is.True);
                Assert.That(summary.DisplayValues, Is.All.EqualTo(0.0));
                Assert.That(summary.VisualRatios, Is.All.EqualTo(0f));
                Assert.That(summary.AxisValues, Is.All.EqualTo("0.00"));
            });
        }

        [Test]
        public void TestPiecewiseNormalizationMatchesIidx33Curve()
        {
            const double p0 = 10.2;
            const double p1 = 15.3;
            const double p2 = 17.7;
            const double p3 = 20.5;

            Assert.Multiple(() =>
            {
                Assert.That(BmsNotesRadarSummary.NormalizeDisplay(double.NaN, p0, p1, p2, p3), Is.EqualTo(0.0));
                Assert.That(BmsNotesRadarSummary.NormalizeDisplay(-5, p0, p1, p2, p3), Is.EqualTo(0.0));
                Assert.That(BmsNotesRadarSummary.NormalizeDisplay(0, p0, p1, p2, p3), Is.EqualTo(0.0));
                Assert.That(BmsNotesRadarSummary.NormalizeDisplay(p0 * 0.5, p0, p1, p2, p3), Is.EqualTo(50.0).Within(1e-6));
                Assert.That(BmsNotesRadarSummary.NormalizeDisplay(p0, p0, p1, p2, p3), Is.EqualTo(100.0).Within(1e-6));
                Assert.That(BmsNotesRadarSummary.NormalizeDisplay((p0 + p1) * 0.5, p0, p1, p2, p3), Is.EqualTo(125.0).Within(1e-6));
                Assert.That(BmsNotesRadarSummary.NormalizeDisplay(p1, p0, p1, p2, p3), Is.EqualTo(150.0).Within(1e-6));
                Assert.That(BmsNotesRadarSummary.NormalizeDisplay((p1 + p2) * 0.5, p0, p1, p2, p3), Is.EqualTo(162.5).Within(1e-6));
                Assert.That(BmsNotesRadarSummary.NormalizeDisplay(p2, p0, p1, p2, p3), Is.EqualTo(175.0).Within(1e-6));
                Assert.That(BmsNotesRadarSummary.NormalizeDisplay(p3, p0, p1, p2, p3), Is.EqualTo(200.0).Within(1e-6));
                Assert.That(BmsNotesRadarSummary.NormalizeDisplay(p3 * 2.0, p0, p1, p2, p3), Is.EqualTo(200.0).Within(1e-6));
            });
        }

        [Test]
        public void TestChartWithNoScratchComputesNotesPeakAndChord()
        {
            var beatmap = new BMSBeatmap { TotalColumns = 8 };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 }); // constant 120 BPM

            // 10 playable notes over 10 seconds (t = 0..10000 ms), with a 3-note chord at t = 0 and a 2-note chord at t = 1000 ms.
            beatmap.HitObjects.Add(new BMSNote { Column = 1, StartTime = 0, IsScratch = false });
            beatmap.HitObjects.Add(new BMSNote { Column = 2, StartTime = 0, IsScratch = false });
            beatmap.HitObjects.Add(new BMSNote { Column = 3, StartTime = 0.5, IsScratch = false }); // within 1 ms chord tolerance
            beatmap.HitObjects.Add(new BMSNote { Column = 1, StartTime = 1000, IsScratch = false });
            beatmap.HitObjects.Add(new BMSNote { Column = 4, StartTime = 1000, IsScratch = false });
            beatmap.HitObjects.Add(new BMSNote { Column = 2, StartTime = 2000, IsScratch = false });
            beatmap.HitObjects.Add(new BMSNote { Column = 3, StartTime = 3000, IsScratch = false });
            beatmap.HitObjects.Add(new BMSNote { Column = 5, StartTime = 6000, IsScratch = false });
            beatmap.HitObjects.Add(new BMSNote { Column = 6, StartTime = 8000, IsScratch = false });
            beatmap.HitObjects.Add(new BMSNote { Column = 7, StartTime = 10000, IsScratch = false });

            var summary = BmsNotesRadarSummary.FromBeatmap(beatmap);

            Assert.Multiple(() =>
            {
                Assert.That(summary.HasRadarData, Is.True);
                Assert.That(summary.IsDoublePlay, Is.False);
                // NOTES: 10 notes / 10s = 1.0 nps
                Assert.That(summary.RawMetrics[0], Is.EqualTo(1.0).Within(1e-6));
                // PEAK: [0, 3000] contains 7 note starts inside 4000 ms window
                Assert.That(summary.RawMetrics[1], Is.EqualTo(7.0).Within(1e-6));
                // SCRATCH: 0
                Assert.That(summary.RawMetrics[2], Is.EqualTo(0.0));
                Assert.That(summary.AxisValues[2], Is.EqualTo("0.00"));
                // SOFLAN: constant BPM, no scroll/stop => 0
                Assert.That(summary.RawMetrics[3], Is.EqualTo(0.0));
                // CHARGE: no holds => 0
                Assert.That(summary.RawMetrics[4], Is.EqualTo(0.0));
                // CHORD: (3-1) + (2-1) = 3 extra simultaneous keys / 10s * 100 = 30
                Assert.That(summary.RawMetrics[5], Is.EqualTo(30.0).Within(1e-6));
            });
        }

        [Test]
        public void TestChartWithHoldsDoesNotDoubleCountAndIncludesScratchHolds()
        {
            var beatmap = new BMSBeatmap { TotalColumns = 8 };

            // 2 holds: one normal hold (t=0..2000ms), one scratch hold (t=1000..4000ms), plus 1 normal scratch note at t=500ms.
            // Duration is 0..4000 ms = 4.0 s.
            var normalHold = new BMSHoldNote { Column = 1, StartTime = 0, Duration = 2000, IsScratch = false };
            var scratchHold = new BMSHoldNote { Column = 0, StartTime = 1000, Duration = 3000, IsScratch = true };
            beatmap.HitObjects.Add(normalHold);
            beatmap.HitObjects.Add(scratchHold);
            beatmap.HitObjects.Add(new BMSNote { Column = 0, StartTime = 500, IsScratch = true });

            // Even if nested head/body/tail objects are somehow present, they must not be double-counted.
            beatmap.HitObjects.Add(new BMSHoldNoteHead { Column = 1, StartTime = 0 });
            beatmap.HitObjects.Add(new BMSHoldNoteBody { Column = 1, StartTime = 0, Duration = 2000 });
            beatmap.HitObjects.Add(new BMSHoldNoteTail { Column = 1, StartTime = 2000 });

            var summary = BmsNotesRadarSummary.FromBeatmap(beatmap);

            Assert.Multiple(() =>
            {
                // Playable count = 3 over 4.0 s => 0.75 nps
                Assert.That(summary.RawMetrics[0], Is.EqualTo(0.75).Within(1e-6));
                // Peak = 3 note starts in [0, 1000]
                Assert.That(summary.RawMetrics[1], Is.EqualTo(3.0).Within(1e-6));
                // Scratch count = 2 (scratchHold + normal scratch) over 4.0 s => 0.5 / s
                Assert.That(summary.RawMetrics[2], Is.EqualTo(0.5).Within(1e-6));
                // CHARGE: holdCount = 2, totalHoldSeconds = 2.0 + 3.0 = 5.0 => 100 * (2 + 5) / 4 = 175
                Assert.That(summary.RawMetrics[4], Is.EqualTo(175.0).Within(1e-6));
                // 175 > SP p0 (160), so visual ratio extends past the 100.00 outer hexagon (> 1.0)
                Assert.That(summary.DisplayValues[4], Is.GreaterThan(100.0));
                Assert.That(summary.VisualRatios[4], Is.GreaterThan(1.0f));
            });
        }

        [Test]
        public void TestSoflanUsesBpmScrollAndStopEvents()
        {
            var beatmap = new BMSBeatmap { TotalColumns = 8 };
            beatmap.HitObjects.Add(new BMSNote { Column = 1, StartTime = 0 });
            beatmap.HitObjects.Add(new BMSNote { Column = 2, StartTime = 5000 });

            // BPM 120 -> 240 (|log2(2)| = 1.0)
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            beatmap.ControlPointInfo.Add(2000, new TimingControlPoint { BeatLength = 250 });

            // Scroll 1.0 -> 0.5 (|log2(0.5)| = 1.0)
            beatmap.ScrollEvents.Add(new BmsScrollEvent(3000, 0.5));

            // Stop 500ms (1.0 + 0.5 = 1.5)
            beatmap.StopEvents.Add(new BmsStopEvent(4000, 500));

            var summary = BmsNotesRadarSummary.FromBeatmap(beatmap);

            // Total severity = 1.0 + 1.0 + 1.5 = 3.5 => raw = 700
            Assert.That(summary.RawMetrics[3], Is.EqualTo(700.0).Within(1e-6));
            Assert.That(summary.DisplayValues[3], Is.GreaterThan(100.0));
        }

        [Test]
        public void TestSpAndDpUseDifferentBreakpoints()
        {
            BMSBeatmap createChart(int totalColumns)
            {
                var bm = new BMSBeatmap { TotalColumns = totalColumns };

                // 102 notes over 10 seconds => NOTES raw = 10.2 (SP p0 = 10.2 -> 100.00; DP p0 = 10.4 -> < 100.00)
                // Also include 1 hold of 0.45s every second => CHARGE raw = 145 (DP p0 = 145 -> 100.00; SP p0 = 160 -> < 100.00)
                for (int i = 0; i < 10; i++)
                {
                    double baseTime = i * 1000.0;
                    bm.HitObjects.Add(new BMSHoldNote { Column = 1, StartTime = baseTime, Duration = 450 });

                    for (int j = 1; j < 10; j++)
                        bm.HitObjects.Add(new BMSNote { Column = 2, StartTime = baseTime + j * 100.0 });
                }

                bm.HitObjects.Add(new BMSNote { Column = 3, StartTime = 9950 });
                bm.HitObjects.Add(new BMSNote { Column = 4, StartTime = 10000 });
                return bm;
            }

            var sp = BmsNotesRadarSummary.FromBeatmap(createChart(8));
            var dp = BmsNotesRadarSummary.FromBeatmap(createChart(16));

            Assert.Multiple(() =>
            {
                Assert.That(sp.IsDoublePlay, Is.False);
                Assert.That(dp.IsDoublePlay, Is.True);

                // Same raw metrics, different normalized values because SP and DP breakpoints differ.
                Assert.That(sp.RawMetrics[0], Is.EqualTo(dp.RawMetrics[0]).Within(1e-6));
                Assert.That(sp.DisplayValues[0], Is.EqualTo(100.0).Within(1e-3));
                Assert.That(dp.DisplayValues[0], Is.LessThan(100.0));

                Assert.That(sp.RawMetrics[4], Is.EqualTo(dp.RawMetrics[4]).Within(1e-6));
                Assert.That(dp.DisplayValues[4], Is.EqualTo(100.0).Within(1e-3));
                Assert.That(sp.DisplayValues[4], Is.LessThan(100.0));
            });
        }

        [Test]
        public void TestFromChartPathParsesLocalFileAndHandlesMissingFile()
        {
            string missingPath = Path.Combine(Path.GetTempPath(), $"missing-bms-radar-{Guid.NewGuid():N}.bms");
            var missing = BmsNotesRadarSummary.FromChartPath(missingPath);

            Assert.That(missing.HasRadarData, Is.False);
            Assert.That(missing.AxisValues, Is.All.EqualTo(BmsNotesRadarSummary.DASH));

            string tempFile = Path.Combine(Path.GetTempPath(), $"bms-radar-test-{Guid.NewGuid():N}.bms");

            try
            {
                File.WriteAllText(tempFile, string.Join(Environment.NewLine, new[]
                {
                    "#TITLE Radar Test",
                    "#BPM 120",
                    "#WAV01 a.wav",
                    "#00111:0101",
                    "#00116:0100",
                    "#00211:0101",
                }));

                var parsed = BmsNotesRadarSummary.FromChartPath(tempFile);

                Assert.Multiple(() =>
                {
                    Assert.That(parsed.HasChart, Is.True);
                    Assert.That(parsed.HasRadarData, Is.True);
                    Assert.That(parsed.DisplayValues[0], Is.GreaterThan(0.0));
                    Assert.That(parsed.DisplayValues[1], Is.GreaterThan(0.0));
                    Assert.That(parsed.DisplayValues[2], Is.GreaterThan(0.0));
                    Assert.That(parsed.AxisValues, Has.None.EqualTo(BmsNotesRadarSummary.DASH));
                });
            }
            finally
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }
        }
    }
}
