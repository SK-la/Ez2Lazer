// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Objects.Legacy;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BMSBeatmapDecoderParityTest
    {
        private static BMSBeatmap decode(string chart, BMSBeatmapDecoder? decoder = null)
        {
            decoder ??= new BMSBeatmapDecoder();
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(chart));
            using var reader = new LineBufferedReader(stream);
            return (BMSBeatmap)decoder.Decode(reader);
        }

        [TestCase("1")]
        [TestCase("2")]
        [TestCase("3")]
        public void TestPlayerHeaderDoesNotOverrideModeInferredFromChannels(string player)
        {
            string chart = $"""
                            #PLAYER {player}
                            #WAV01 hit.wav
                            #00111:01
                            """;

            BMSBeatmap beatmap = decode(chart);

            Assert.That(beatmap.TotalColumns, Is.EqualTo(6), "mode is inferred from populated channels, not the #PLAYER hint");
            Assert.That(beatmap.HitObjects.OfType<BMSHitObject>().Count(), Is.EqualTo(1));
        }

        [Test]
        public void TestRandomIfEndifEndrandomHonoursSelectedRandoms()
        {
            const string chart = """
                                 #TITLE Random
                                 #BPM 120
                                 #WAV01 one.wav
                                 #WAV02 two.wav
                                 #RANDOM 2
                                 #IF 1
                                 #00011:01
                                 #ENDIF
                                 #IF 2
                                 #00011:02
                                 #ENDIF
                                 #ENDRANDOM
                                 """;

            var pickOne = decode(chart, new BMSBeatmapDecoder { SelectedRandoms = new[] { 1 } });
            var pickTwo = decode(chart, new BMSBeatmapDecoder { SelectedRandoms = new[] { 2 } });

            Assert.That(hitSample(pickOne), Is.EqualTo("one.wav"));
            Assert.That(hitSample(pickTwo), Is.EqualTo("two.wav"));
        }

        private static string hitSample(Beatmap beatmap)
            => ((ConvertHitObjectParser.FileHitSampleInfo)beatmap.HitObjects.OfType<BMSHitObject>().Single().Samples.Single()).Filename;

        [Test]
        public void TestNestedIfInsideSkippedBranchRemainsSkipped()
        {
            const string chart = """
                                 #TITLE Nested Random
                                 #BPM 120
                                 #WAV01 nested.wav
                                 #WAV03 selected.wav
                                 #RANDOM 2
                                 #IF 1
                                 #RANDOM 2
                                 #IF 1
                                 #00111:01
                                 #ENDIF
                                 #ENDRANDOM
                                 #ENDIF
                                 #IF 2
                                 #00211:03
                                 #ENDIF
                                 #ENDRANDOM
                                 """;

            var beatmap = decode(chart, new BMSBeatmapDecoder { SelectedRandoms = new[] { 2, 1 } });
            var notes = beatmap.HitObjects.OfType<BMSHitObject>().ToArray();

            Assert.That(notes, Has.Length.EqualTo(1));
            Assert.That(notes[0].StartTime, Is.EqualTo(4000).Within(0.01));
            Assert.That(hitSample(beatmap), Is.EqualTo("selected.wav"));
        }

        [Test]
        public void TestBase62ResolvesIndicesAndExtendedBpm()
        {
            const string chart = """
                                 #BASE 62
                                 #TITLE Base62
                                 #BPM 120
                                 #BPM0A 240
                                 #WAV0A key.wav
                                 #WAVzz high-index.wav
                                 #00111:0A
                                 #00208:0A
                                 #00311:zz
                                 """;

            BMSBeatmap beatmap = decode(chart);

            BMSHitObject[] notes = beatmap.HitObjects.OfType<BMSHitObject>().OrderBy(note => note.StartTime).ToArray();
            Assert.That(notes, Has.Length.EqualTo(2));
            Assert.That(((ConvertHitObjectParser.FileHitSampleInfo)notes[0].Samples.Single()).Filename, Is.EqualTo("key.wav"));
            Assert.That(notes[0].StartTime, Is.EqualTo(2000).Within(0.01));
            Assert.That(((ConvertHitObjectParser.FileHitSampleInfo)notes[1].Samples.Single()).Filename, Is.EqualTo("high-index.wav"));
            Assert.That(notes[1].StartTime, Is.EqualTo(5000).Within(0.01));

            TimingControlPoint[] points = beatmap.ControlPointInfo.TimingPoints.ToArray();
            Assert.That(points, Has.Length.EqualTo(2));
            Assert.That(points[0].Time, Is.EqualTo(0).Within(0.01));
            Assert.That(60000.0 / (points[0].ParsedBeatLength ?? points[0].BeatLength), Is.EqualTo(120).Within(0.01));
            Assert.That(points[1].Time, Is.EqualTo(4000).Within(0.01));
            Assert.That(60000.0 / (points[1].ParsedBeatLength ?? points[1].BeatLength), Is.EqualTo(240).Within(0.01));
        }

        [Test]
        public void TestRepeatedBpmChangeDoesNotAddRedundantTimingPoint()
        {
            const string chart = """
                                 #BPM 120
                                 #BPM01 120
                                 #WAV01 hit.wav
                                 #00108:01
                                 #00111:01
                                 """;

            BMSBeatmap beatmap = decode(chart);

            Assert.That(beatmap.ControlPointInfo.TimingPoints.Count, Is.EqualTo(1));
        }

        [Test]
        public void TestConfiguredPmsPathUsesNineKeyMode()
        {
            const string chart = "#PLAYER 3\n#WAV01 a.wav\n#00111:01";
            string directory = Path.Combine(Path.GetTempPath(), $"bms-pms-path-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            string chartPath = Path.Combine(directory, "chart.pms");

            try
            {
                File.WriteAllText(chartPath, chart);
                BMSBeatmap beatmap = BmsChartFileParser.TryParse(chartPath)!;

                Assert.That(beatmap.TotalColumns, Is.EqualTo(9));
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Test]
        public void TestDefaultDecoderUsesOrdinaryBmsMode()
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes("#PLAYER 3\n#WAV01 a.wav\n#00111:01"));
            using var reader = new LineBufferedReader(stream);

            BMSBeatmap beatmap = (BMSBeatmap)new BMSBeatmapDecoder().Decode(reader);

            Assert.That(beatmap.TotalColumns, Is.EqualTo(6), "stream-only decoder cannot infer a .pms extension");
            Assert.That(beatmap.Mode, Is.EqualTo(BmsMode.Beat5K));
        }

        [Test]
        public void TestLnModeDoesNotOverrideLongNoteEncoding()
        {
            const string chart = "#LNTYPE 2\n#LNMODE 3";

            Assert.That(decode(chart).LnType, Is.EqualTo(2));
            Assert.That(decode(chart).LnMode, Is.Zero);
        }

        [Test]
        public void TestModeInferenceFromChannels()
        {
            var beat5 = decode("#WAV01 a.wav\n#00111:01");
            Assert.That(beat5.TotalColumns, Is.EqualTo(6), "default is 5K");
            Assert.That(beat5.Mode, Is.EqualTo(BmsMode.Beat5K));

            var sevenKey = decode("#WAV01 a.wav\n#00111:01\n#00118:01");
            Assert.That(sevenKey.TotalColumns, Is.EqualTo(8), "7th key channel switches 5K to 7K");
            Assert.That(sevenKey.Mode, Is.EqualTo(BmsMode.SP));

            var beat10 = decode("#WAV01 a.wav\n#00111:01\n#00121:01");
            Assert.That(beat10.TotalColumns, Is.EqualTo(12), "2P channel switches 5K to 10K");
            Assert.That(beat10.Mode, Is.EqualTo(BmsMode.Beat10K));

            var doublePlay = decode("#WAV01 a.wav\n#00111:01\n#00118:01\n#00121:01");
            Assert.That(doublePlay.TotalColumns, Is.EqualTo(16), "7K plus 2P switches to 14K");
            Assert.That(doublePlay.Mode, Is.EqualTo(BmsMode.DP));

            var pms = decode("#WAV01 a.wav\n#00111:01\n#00121:01", new BMSBeatmapDecoder(isPms: true));
            Assert.That(pms.TotalColumns, Is.EqualTo(9), "PMS defaults to POPN 9K");
            Assert.That(pms.Mode, Is.EqualTo(BmsMode.PMS));
            Assert.That(pms.HitObjects.OfType<BMSHitObject>().Count(), Is.EqualTo(1), "2P note channels are unmapped in PMS");
        }

        [Test]
        public void TestScrollStopAndMeasureRateTimeline()
        {
            const string chart = """
                                 #BPM 120
                                 #WAV01 hit.wav
                                 #STOP01 192
                                 #SCROLL01 0.25
                                 #00102:2.0
                                 #001SC:01
                                 #00109:0100
                                 #00111:01
                                 #00211:01
                                 """;

            BMSBeatmap beatmap = decode(chart);

            double[] noteTimes = beatmap.HitObjects.OfType<BMSHitObject>().Select(h => h.StartTime).OrderBy(t => t).ToArray();
            Assert.That(noteTimes, Is.EqualTo(new[] { 2000.0, 8000.0 }).Within(0.01), "stop and #02 measure rate shift later measures");

            Assert.That(beatmap.StopEvents, Has.Count.EqualTo(1));
            Assert.That(beatmap.StopEvents[0].Time, Is.EqualTo(2000).Within(0.01));
            Assert.That(beatmap.StopEvents[0].DurationMs, Is.EqualTo(2000).Within(0.01));

            Assert.That(beatmap.ScrollEvents, Has.Count.EqualTo(1));
            Assert.That(beatmap.ScrollEvents[0].Time, Is.EqualTo(2000).Within(0.01));
            Assert.That(beatmap.ScrollEvents[0].Value, Is.EqualTo(0.25).Within(0.001));
        }

        [Test]
        public void TestRepeatedScrollValueIsCollapsed()
        {
            const string chart = """
                                 #BPM 120
                                 #WAV01 hit.wav
                                 #SCROLL01 0.5
                                 #000SC:01
                                 #001SC:01
                                 #00111:01
                                 """;

            BMSBeatmap beatmap = decode(chart);

            Assert.That(beatmap.ScrollEvents, Has.Count.EqualTo(1));
            Assert.That(beatmap.ScrollEvents[0].Time, Is.EqualTo(0).Within(0.01));
            Assert.That(beatmap.ScrollEvents[0].Value, Is.EqualTo(0.5).Within(0.001));
        }

        [Test]
        public void TestBgaChannelsBaseLayerAndPoorFrames()
        {
            const string chart = """
                                 #BPM 120
                                 #BMP01 base.bmp
                                 #BMP02 layer.bmp
                                 #BMP03 poor1.bmp
                                 #BMP04 poor2.bmp
                                 #00004:01
                                 #00007:0002
                                 #00006:0304
                                 """;

            BMSBeatmap beatmap = decode(chart);

            Assert.That(beatmap.BgaEvents, Has.Count.EqualTo(4));

            BmsBgaEvent[] baseEvents = beatmap.BgaEvents.Where(e => e.Layer == BmsBgaLayer.Base).ToArray();
            Assert.That(baseEvents, Has.Length.EqualTo(1));
            Assert.That(baseEvents[0].Time, Is.EqualTo(0).Within(0.01));
            Assert.That(baseEvents[0].Filename, Is.EqualTo("base.bmp"));
            Assert.That(baseEvents[0].BmpId, Is.EqualTo(1));

            BmsBgaEvent[] layerEvents = beatmap.BgaEvents.Where(e => e.Layer == BmsBgaLayer.Layer).ToArray();
            Assert.That(layerEvents, Has.Length.EqualTo(1));
            Assert.That(layerEvents[0].Time, Is.EqualTo(1000).Within(0.01));
            Assert.That(layerEvents[0].Filename, Is.EqualTo("layer.bmp"));

            BmsBgaEvent[] poorEvents = beatmap.BgaEvents.Where(e => e.Layer == BmsBgaLayer.Poor).ToArray();
            Assert.That(poorEvents, Has.Length.EqualTo(2));
            Assert.That(poorEvents[0].Time, Is.EqualTo(0).Within(0.01));
            Assert.That(poorEvents[0].Filename, Is.EqualTo("poor1.bmp"));
            Assert.That(poorEvents[1].Time, Is.EqualTo(250).Within(0.01));
            Assert.That(poorEvents[1].Filename, Is.EqualTo("poor2.bmp"));
        }

        [Test]
        public void TestDuplicateBgaChannelsUseLastObjectAtSameTime()
        {
            const string chart = "#TITLE duplicate BGA\n#ARTIST test\n#GENRE test\n#BPM 120\n#BMP01 old.bmp\n#BMP02 new.bmp\n#00104:01\n#00104:02";

            BMSBeatmap beatmap = decode(chart);

            Assert.That(beatmap.BgaEvents, Has.Count.EqualTo(1));
            Assert.That(beatmap.BgaEvents[0].BmpId, Is.EqualTo(2));
            Assert.That(beatmap.BgaEvents[0].Filename, Is.EqualTo("new.bmp"));
        }

        [Test]
        public void TestPoorSingleImageCollapsesToOneFrame()
        {
            const string chart = """
                                 #BPM 120
                                 #BMP03 poor1.bmp
                                 #00006:0300
                                 """;

            BMSBeatmap beatmap = decode(chart);

            Assert.That(beatmap.BgaEvents, Has.Count.EqualTo(1));
            Assert.That(beatmap.BgaEvents[0].Layer, Is.EqualTo(BmsBgaLayer.Poor));
            Assert.That(beatmap.BgaEvents[0].Time, Is.EqualTo(0).Within(0.01));
            Assert.That(beatmap.BgaEvents[0].Filename, Is.EqualTo("poor1.bmp"));
        }

        [Test]
        public void TestInvisibleAndMineChannelsAreDecodedWithoutHitObjects()
        {
            const string chart = """
                                 #BPM 120
                                 #WAV01 hit.wav
                                 #00031:01
                                 #00036:01
                                 #000D1:0A
                                 #000D6:05
                                 """;

            BMSBeatmap beatmap = decode(chart);

            Assert.That(beatmap.HitObjects, Is.Empty, "invisible notes and mines are not playable hit objects");

            var hidden = beatmap.HiddenNotes.OrderBy(n => n.Column).ToArray();
            Assert.That(hidden, Has.Length.EqualTo(2));
            Assert.That(hidden[0].Column, Is.EqualTo(0));
            Assert.That(hidden[0].IsScratch, Is.True);
            Assert.That(hidden[0].Filename, Is.EqualTo("hit.wav"));
            Assert.That(hidden[1].Column, Is.EqualTo(1));
            Assert.That(hidden[1].IsScratch, Is.False);

            var mines = beatmap.MineNotes.OrderBy(n => n.Column).ToArray();
            Assert.That(mines, Has.Length.EqualTo(2));
            Assert.That(mines[0].Column, Is.EqualTo(0));
            Assert.That(mines[0].IsScratch, Is.True);
            Assert.That(mines[0].Damage, Is.EqualTo(5).Within(0.01));
            Assert.That(mines[1].Column, Is.EqualTo(1));
            Assert.That(mines[1].IsScratch, Is.False);
            Assert.That(mines[1].Damage, Is.EqualTo(10).Within(0.01));
        }

        [Test]
        public void TestParseLinesSupportsPmsConstructorAndSelectedRandoms()
        {
            var beatmap = new BMSBeatmap();
            var decoder = new BMSBeatmapDecoder(isPms: true, selectedRandoms: new[] { 1 });
            decoder.ParseLines(new[] { "#BPM 120", "#WAV01 a.wav", "#RANDOM 1", "#IF 1", "#00011:01", "#ENDIF", "#ENDRANDOM" }, beatmap);

            Assert.That(beatmap.TotalColumns, Is.EqualTo(9));
            Assert.That(beatmap.HitObjects.OfType<BMSHitObject>().Count(), Is.EqualTo(1));
            Assert.That(beatmap.ResolvedRandoms, Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void TestResolvedRandomsReproduceIdenticalBranchAcrossDecodes()
        {
            const string chart = """
                                 #BPM 120
                                 #WAV01 a.wav
                                 #WAV02 b.wav
                                 #RANDOM 4
                                 #IF 1
                                 #00111:01
                                 #ENDIF
                                 #IF 2
                                 #00112:02
                                 #ENDIF
                                 #IF 3
                                 #00113:0102
                                 #ENDIF
                                 #IF 4
                                 #00114:010101
                                 #ENDIF
                                 #ENDRANDOM
                                 """;

            BMSBeatmap first = decode(chart);
            Assert.That(first.ResolvedRandoms, Has.Count.EqualTo(1));
            Assert.That(first.ResolvedRandoms[0], Is.InRange(1, 4));

            var replayDecoder = new BMSBeatmapDecoder(isPms: false, selectedRandoms: first.ResolvedRandoms);
            var second = new BMSBeatmap();
            replayDecoder.ParseLines(chart.Split('\n'), second);

            Assert.That(second.ResolvedRandoms, Is.EqualTo(first.ResolvedRandoms));
            Assert.That(
                second.HitObjects.OfType<BMSHitObject>().Select(h => (h.StartTime, h.Column)).ToArray(),
                Is.EqualTo(first.HitObjects.OfType<BMSHitObject>().Select(h => (h.StartTime, h.Column)).ToArray()));
        }
    }
}
