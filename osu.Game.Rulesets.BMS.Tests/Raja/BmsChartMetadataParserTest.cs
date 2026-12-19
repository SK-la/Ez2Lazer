// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests.Raja
{
    [TestFixture]
    public class BmsChartMetadataParserTest
    {
        private const string sample = """
                                      #TITLE Sample Song
                                      #SUBTITLE Another
                                      #ARTIST Sample Artist
                                      #SUBARTIST Sub Artist
                                      #GENRE J-CORE
                                      #PLAYLEVEL 12
                                      #RANK 1
                                      #TOTAL 320
                                      #BPM 180
                                      #BPM01 90
                                      #STAGEFILE stage.png
                                      #BACKBMP back.png
                                      #BANNER banner.png
                                      #PREVIEW preview.wav
                                      #LNTYPE 1
                                      #WAV01 bgm.wav
                                      #WAV02 hit.wav
                                      #00101:00010000
                                      #00111:00010001
                                      #00112:01
                                      #00113:01
                                      #00114:01
                                      #00115:01
                                      #00118:01
                                      #00119:01
                                      #00116:00010000
                                      #00151:01
                                      #00152:01
                                      #00208:01
                                      #00309:01
                                      #00404:01
                                      """;

        [Test]
        public void TestParsesMetadataAndDerivedStats()
        {
            BmsChartMetadata metadata = BmsChartMetadataParser.TryParse(Encoding.UTF8.GetBytes(sample))!;

            Assert.Multiple(() =>
            {
                Assert.That(metadata.Title, Is.EqualTo("Sample Song"));
                Assert.That(metadata.SubTitle, Is.EqualTo("Another"));
                Assert.That(metadata.Artist, Is.EqualTo("Sample Artist"));
                Assert.That(metadata.SubArtist, Is.EqualTo("Sub Artist"));
                Assert.That(metadata.Genre, Is.EqualTo("J-CORE"));
                Assert.That(metadata.PlayLevel, Is.EqualTo(12));
                Assert.That(metadata.Rank, Is.EqualTo(1));
                Assert.That(metadata.Total, Is.EqualTo(320));
                Assert.That(metadata.Bpm, Is.EqualTo(180));
                Assert.That(metadata.MinBpm, Is.EqualTo(90));
                Assert.That(metadata.MaxBpm, Is.EqualTo(180));
                Assert.That(metadata.StageFile, Is.EqualTo("stage.png"));
                Assert.That(metadata.BackBmpFile, Is.EqualTo("back.png"));
                Assert.That(metadata.BannerFile, Is.EqualTo("banner.png"));
                Assert.That(metadata.PreviewFile, Is.EqualTo("preview.wav"));
                Assert.That(metadata.AudioFile, Is.EqualTo("bgm.wav"));
                Assert.That(metadata.PreviewTime, Is.GreaterThanOrEqualTo(0));
                Assert.That(metadata.Duration, Is.GreaterThan(0));
                Assert.That(metadata.KeyCount, Is.EqualTo(7), "local index convention counts the 7 key channels, not scratch lanes");
                Assert.That(metadata.TotalNotes, Is.GreaterThan(0));
                Assert.That(metadata.HasLongNotes, Is.True);
                Assert.That(metadata.HasScratch, Is.True);
                Assert.That(metadata.HasStopSequence, Is.True);
                Assert.That(metadata.HasBgaLayer, Is.True);
            });
        }

        [Test]
        public void TestAssetReferenceScoringDecodesLegacyTextLikeLocalFolder()
        {
            var bytes = new System.Collections.Generic.List<byte>();
            bytes.AddRange(Encoding.ASCII.GetBytes("#TITLE "));
            bytes.AddRange(new byte[] { 0x93, 0x8C, 0x95, 0xFB });
            bytes.AddRange(Encoding.ASCII.GetBytes("\n#WAV01 "));
            bytes.AddRange(new byte[] { 0x89, 0xB9 });
            bytes.AddRange(Encoding.ASCII.GetBytes(".wav\n#00101:01\n#00111:01\n"));

            BmsChartMetadata? metadata = BmsChartMetadataParser.TryParse(bytes.ToArray(), new[] { "音.wav" });

            Assert.That(metadata, Is.Not.Null);
            Assert.That(metadata!.Title, Is.EqualTo("東方"));
            Assert.That(metadata.AudioFile, Is.EqualTo("音.wav"));
            Assert.That(metadata.TotalNotes, Is.EqualTo(1));
        }

        [Test]
        public void TestLocalFolderAndBackbeatAssetPathsProduceIdenticalMetadata()
        {
            var bytes = new System.Collections.Generic.List<byte>();
            bytes.AddRange(Encoding.ASCII.GetBytes("#TITLE "));
            bytes.AddRange(new byte[] { 0x93, 0x8C, 0x95, 0xFB });
            bytes.AddRange(Encoding.ASCII.GetBytes("\n#ARTIST "));
            bytes.AddRange(new byte[] { 0x89, 0xB9 });
            bytes.AddRange(Encoding.ASCII.GetBytes("\n#PLAYLEVEL 8\n#BPM 160\n#STAGEFILE stage.png\n#WAV01 "));
            bytes.AddRange(new byte[] { 0x89, 0xB9 });
            bytes.AddRange(Encoding.ASCII.GetBytes(".wav\n#00101:01\n#00111:01\n#00112:01\n#00116:01\n"));
            byte[] chartBytes = bytes.ToArray();

            string folder = Path.Combine(Path.GetTempPath(), "bms-metadata-parity-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string chartPath = Path.Combine(folder, "chart.bms");
                File.WriteAllBytes(chartPath, chartBytes);
                File.WriteAllBytes(Path.Combine(folder, "stage.png"), new byte[] { 0 });
                File.WriteAllBytes(Path.Combine(folder, "音.wav"), new byte[] { 0 });

                string localDecoded = BmsChartTextEncoding.DecodeFile(chartPath);
                string[] folderFiles = Directory.EnumerateFiles(folder)
                                                  .Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/'))
                                                  .ToArray();
                string backbeatDecoded = BmsChartTextEncoding.DecodeBytesWithAssetReferences(chartBytes, folderFiles);

                BmsChartMetadata local = BmsChartMetadataParser.TryParseLines(BmsChartTextEncoding.SplitLines(localDecoded), folder);
                BmsChartMetadata backbeat = BmsChartMetadataParser.TryParse(chartBytes, folderFiles)!;

                Assert.Multiple(() =>
                {
                    Assert.That(backbeatDecoded, Is.EqualTo(localDecoded));
                    Assert.That(backbeat.Title, Is.EqualTo(local.Title));
                    Assert.That(backbeat.Artist, Is.EqualTo(local.Artist));
                    Assert.That(backbeat.PlayLevel, Is.EqualTo(local.PlayLevel));
                    Assert.That(backbeat.Bpm, Is.EqualTo(local.Bpm));
                    Assert.That(backbeat.MinBpm, Is.EqualTo(local.MinBpm));
                    Assert.That(backbeat.MaxBpm, Is.EqualTo(local.MaxBpm));
                    Assert.That(backbeat.TotalNotes, Is.EqualTo(local.TotalNotes));
                    Assert.That(backbeat.LongNoteCount, Is.EqualTo(local.LongNoteCount));
                    Assert.That(backbeat.KeyCount, Is.EqualTo(local.KeyCount));
                    Assert.That(backbeat.PreviewTime, Is.EqualTo(local.PreviewTime));
                    Assert.That(backbeat.Duration, Is.EqualTo(local.Duration));
                    Assert.That(backbeat.AudioFile, Is.EqualTo(local.AudioFile));
                    Assert.That(backbeat.StageFile, Is.EqualTo(local.StageFile));
                    Assert.That(backbeat.HasScratch, Is.EqualTo(local.HasScratch));
                    Assert.That(backbeat.KeysoundFiles, Is.EqualTo(local.KeysoundFiles));
                });
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch
                {
                    // Temp folder cleanup is best effort on Windows.
                }
            }
        }
    }
}
