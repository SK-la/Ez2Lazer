// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Objects.Legacy;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BMSBeatmapDecoderLoadTest
    {
        [Test]
        public void TestDecodeMinimalChartProducesPlayableBmsBeatmap()
        {
            const string bms = """
                               #TITLE Unit Test Song
                               #ARTIST Unit Test Artist
                               #GENRE TEST
                               #BPM 150
                               #WAV01 kick.wav
                               #STOP01 192
                               #SCROLL 1.0
                               #00111:0100
                               #00109:0100
                               """;

            var decoder = new BMSBeatmapDecoder();
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(bms));
            using var reader = new LineBufferedReader(stream);

            BMSBeatmap beatmap = (BMSBeatmap)decoder.Decode(reader);

            Assert.That(beatmap, Is.TypeOf<BMSBeatmap>());
            Assert.That(beatmap.HitObjects.OfType<BMSHitObject>().Any(), Is.True, "decoded beatmap should contain at least one BMS hit object");
            Assert.That(beatmap.BeatmapInfo.Metadata.Title, Is.EqualTo("Unit Test Song"));
            Assert.That(beatmap.BeatmapInfo.Metadata.Artist, Is.EqualTo("Unit Test Artist"));
            Assert.That(beatmap.BeatmapInfo.Metadata.Tags, Does.Contain("bms"));
            Assert.That(beatmap.BeatmapInfo.Metadata.Tags, Does.Contain("stop"));
            Assert.That(beatmap.BeatmapInfo.Metadata.Tags, Does.Contain("scroll"));
            Assert.That(beatmap.HasStopSequence, Is.True);
            Assert.That(beatmap.HasScrollChanges, Is.True);
        }

        [TestCase(0, 9f)]
        [TestCase(1, 8f)]
        [TestCase(2, 7f)]
        [TestCase(3, 5f)]
        [TestCase(4, 3f)]
        public void TestRankMapsToExpectedOverallDifficulty(int rank, float expectedOd)
        {
            string chart = $"#RANK {rank}\n#WAV01 hit.wav\n#00111:01";

            Assert.That(decode(chart).Difficulty.OverallDifficulty, Is.EqualTo(expectedOd));
        }

        [Test]
        public void TestTruncatedIndexedHeadersAreIgnored()
        {
            const string chart = """
                                 #BPM01
                                 #WAV01
                                 #BMP01
                                 #STOP01
                                 #SCROLL01
                                 #BPM 120
                                 #WAV02 hit.wav
                                 #00111:02
                                 """;

            Beatmap beatmap = decode(chart);

            Assert.That(beatmap.BeatmapInfo.BPM, Is.EqualTo(120));
            Assert.That(beatmap.HitObjects.OfType<BMSHitObject>().Count(), Is.EqualTo(1));
        }

        [Test]
        public void TestDecodeStageFileAndBackBmpBecomeBackgroundFile()
        {
            const string with_stage = """
                                      #TITLE Stage
                                      #STAGEFILE title.png
                                      #BACKBMP ignored.bmp
                                      #WAV01 kick.wav
                                      #00111:01
                                      """;

            const string back_only = """
                                     #TITLE Back
                                     #BACKBMP bg.bmp
                                     #WAV01 kick.wav
                                     #00111:01
                                     """;

            Assert.That(decode(with_stage).BeatmapInfo.Metadata.BackgroundFile, Is.EqualTo("title.png"));
            Assert.That(decode(back_only).BeatmapInfo.Metadata.BackgroundFile, Is.EqualTo("bg.bmp"));
        }

        private static Beatmap decode(string bms)
        {
            var decoder = new BMSBeatmapDecoder();
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(bms));
            using var reader = new LineBufferedReader(stream);
            return decoder.Decode(reader);
        }

        [Test]
        public void TestDecodeTenPlusTwoChartCompactsToTwelveColumns()
        {
            const string bms = """
                               #TITLE 10+2
                               #WAV01 hit.wav
                               #00111:01
                               #00112:01
                               #00113:01
                               #00114:01
                               #00115:01
                               #00116:01
                               #00121:01
                               #00122:01
                               #00123:01
                               #00124:01
                               #00125:01
                               #00126:01
                               """;

            var decoder = new BMSBeatmapDecoder();
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(bms));
            using var reader = new LineBufferedReader(stream);

            var beatmap = decoder.Decode(reader);
            int columns = beatmap.HitObjects.OfType<BMSHitObject>().Select(h => h.Column).DefaultIfEmpty(-1).Max() + 1;

            Assert.That(columns, Is.EqualTo(12));
        }

        [Test]
        public void TestChannel01BgmBeforeWaveDefinitionIsResolvedAndMarkedPrimary()
        {
            const string chart = """
                                 #TITLE Channel 01 BGM
                                 #00101:01
                                 #WAV01 long-floor.ogg
                                 #00101:0001
                                 #00111:01
                                 """;

            BMSBeatmap beatmap = (BMSBeatmap)decode(chart);

            Assert.That(beatmap.BackgroundSoundEvents, Has.Count.EqualTo(2));
            Assert.That(beatmap.BackgroundSoundEvents.Select(evt => evt.Filename), Is.All.EqualTo("long-floor.ogg"));
            Assert.That(beatmap.BackgroundSoundEvents.All(evt => evt.IsPrimaryBgm), Is.True);
        }

        [Test]
        public void TestChannel01IsBackgroundButNoteChannelsAreNot()
        {
            const string chart = """
                                 #TITLE Channel filter
                                 #WAV01 long-floor.ogg
                                 #00101:01
                                 #00111:01
                                 """;

            BMSBeatmap beatmap = (BMSBeatmap)decode(chart);

            Assert.That(beatmap.BackgroundSoundEvents, Has.Count.EqualTo(1));
            Assert.That(beatmap.BackgroundSoundEvents[0].Filename, Is.EqualTo("long-floor.ogg"));
            Assert.That(beatmap.BackgroundSoundEvents[0].IsPrimaryBgm, Is.True);
            Assert.That(beatmap.HitObjects, Has.Count.EqualTo(1));
        }

        [Test]
        public void TestDecodeDp14K2SChartProducesSixteenLanes()
        {
            const string bms = """
                               #TITLE DP 14K2S
                               #PLAYER 2
                               #WAV01 hit.wav
                               #00111:01
                               #00112:01
                               #00113:01
                               #00114:01
                               #00115:01
                               #00118:01
                               #00119:01
                               #00116:01
                               #00121:01
                               #00122:01
                               #00123:01
                               #00124:01
                               #00125:01
                               #00128:01
                               #00129:01
                               #00126:01
                               """;

            var decoder = new BMSBeatmapDecoder();
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(bms));
            using var reader = new LineBufferedReader(stream);

            BMSBeatmap beatmap = (BMSBeatmap)decoder.Decode(reader);
            BMSHitObject[] notes = beatmap.HitObjects.OfType<BMSHitObject>().ToArray();

            Assert.That(beatmap.Difficulty.CircleSize, Is.EqualTo(16), "decoder totalKeys must include both decks' lanes");
            Assert.That(beatmap.TotalColumns, Is.EqualTo(16));
            Assert.That(notes.Select(h => h.Column).Distinct().OrderBy(c => c), Is.EqualTo(Enumerable.Range(0, 16)));
            Assert.That(notes.Where(h => h.IsScratch).Select(h => h.Column).Distinct().OrderBy(c => c), Is.EqualTo(new[] { 0, 15 }),
                "1P scratch is leftmost and 2P scratch is the far-right DP lane");

            var layout = BMSStageLayout.FromBeatmap(beatmap);
            Assert.That(layout.TotalColumns, Is.EqualTo(16));
            Assert.That(layout.ScratchColumnIndices, Is.EqualTo(new[] { 0, 15 }));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void TestLnModeDoesNotOverrideLegacyLnTypeEncoding(int lnMode)
        {
            string chart = $"#LNMODE {lnMode}\n#LNTYPE 2\n#WAV01 start.wav\n#WAVZZ end.wav\n#LNOBJ ZZ\n#00011:01\n#00111:ZZ";
            BMSBeatmap beatmap = (BMSBeatmap)decode(chart);
            BMSHoldNote hold = beatmap.HitObjects.OfType<BMSHoldNote>().Single();

            Assert.That(beatmap.LnType, Is.EqualTo(2), "LNMODE must not replace the #LNTYPE encoding type");
            Assert.That(beatmap.LnMode, Is.EqualTo(lnMode), "LNMODE is preserved independently from LNTYPE");
            Assert.That(((BMSBeatmap)decode($"#LNMODE {lnMode}\n#WAV01 start.wav\n#WAV02 end.wav\n#00051:01\n#00151:02")).LnMode, Is.EqualTo(lnMode), "LN channel pairs must retain the chart LN mode");
            Assert.That(hold.Duration, Is.GreaterThan(0), "the chart must still decode a long note using its LNOBJ marker");
        }

        [Test]
        public void TestLnObjWorksWithoutLnTypeTwoAndUsesStartSample()
        {
            // #LNOBJ is independent of #LNTYPE (no #LNTYPE header here, which is the common case).
            const string chart = """
                                 #TITLE LNOBJ
                                 #BPM 120
                                 #LNOBJ ZZ
                                 #WAV01 start.wav
                                 #WAVZZ end.wav
                                 #00011:01
                                 #00111:ZZ
                                 """;

            BMSBeatmap beatmap = (BMSBeatmap)decode(chart);
            BMSHoldNote hold = beatmap.HitObjects.OfType<BMSHoldNote>().Single();

            Assert.That(beatmap.HitObjects.OfType<BMSHitObject>().Count(), Is.EqualTo(1), "LNOBJ marker must not become a playable note of its own");
            Assert.That(hold.StartTime, Is.EqualTo(0).Within(0.01));
            Assert.That(hold.Duration, Is.EqualTo(2000).Within(0.01));
            Assert.That(((ConvertHitObjectParser.FileHitSampleInfo)hold.Samples.Single()).Filename, Is.EqualTo("start.wav"));
        }

        [Test]
        public void TestLnChannelHoldUsesStartEventSample()
        {
            const string chart = """
                                 #TITLE LN channel
                                 #BPM 120
                                 #WAV01 start.wav
                                 #WAV02 end.wav
                                 #00051:01
                                 #00151:02
                                 """;

            BMSBeatmap beatmap = (BMSBeatmap)decode(chart);
            BMSHoldNote hold = beatmap.HitObjects.OfType<BMSHoldNote>().Single();

            Assert.That(hold.Duration, Is.EqualTo(2000).Within(0.01));
            Assert.That(((ConvertHitObjectParser.FileHitSampleInfo)hold.Samples.Single()).Filename, Is.EqualTo("start.wav"));
        }
    }
}
