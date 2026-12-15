// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests
{
    /// <summary>
    /// Guards the lr2oraja (jbms-parser) mode semantics used to project Backbeat key counts:
    /// the chart mode comes from the note channels in use and its fixed lane count includes scratch.
    /// </summary>
    [TestFixture]
    public class BmsChartKeyCounterTest
    {
        private static int count(string chart, string extension = "bms")
            => BmsChartKeyCounter.CountLanes(Encoding.UTF8.GetBytes(chart), extension);

        private const string five_keys = """
                                         #WAV01 hit.wav
                                         #00116:01
                                         #00111:01
                                         #00112:01
                                         #00113:01
                                         #00114:01
                                         #00115:01
                                         """;

        private const string seven_keys = """
                                          #WAV01 hit.wav
                                          #00116:01
                                          #00111:01
                                          #00112:01
                                          #00113:01
                                          #00114:01
                                          #00115:01
                                          #00118:01
                                          #00119:01
                                          """;

        private const string dp_full = """
                                       #WAV01 hit.wav
                                       #00116:01
                                       #00111:01
                                       #00112:01
                                       #00113:01
                                       #00114:01
                                       #00115:01
                                       #00118:01
                                       #00119:01
                                       #00126:01
                                       #00121:01
                                       #00122:01
                                       #00123:01
                                       #00124:01
                                       #00125:01
                                       #00128:01
                                       #00129:01
                                       """;

        [Test]
        public void TestFiveKeyChartReportsSixLanes()
        {
            Assert.That(count(five_keys), Is.EqualTo(6));
        }

        [Test]
        public void TestSevenKeyChartReportsEightLanes()
        {
            Assert.That(count(seven_keys), Is.EqualTo(8));
        }

        [Test]
        public void TestSevenKeyChartWithoutScratchStillReportsEightLanes()
        {
            const string chart = """
                                 #WAV01 hit.wav
                                 #00111:01
                                 #00112:01
                                 #00113:01
                                 #00114:01
                                 #00115:01
                                 #00118:01
                                 #00119:01
                                 """;

            Assert.That(count(chart), Is.EqualTo(8), "the mode's lane count includes scratch even when no scratch note is present");
        }

        [Test]
        public void TestDpFourteenKeyTwoScratchReportsSixteenLanes()
        {
            Assert.That(count(dp_full), Is.EqualTo(16));
        }

        [Test]
        public void TestDpChartWithUnusedLanesStillReportsSixteenLanes()
        {
            // A real Backbeat chart ("Nyan Jumper [DP_LOKINOTHER]") only writes a subset of its lanes;
            // jbms-parser still classifies it as BEAT_14K (16 lanes) because 2P and 7th-key channels exist.
            const string chart = """
                                 #WAV01 hit.wav
                                 #00111:01
                                 #00112:01
                                 #00118:01
                                 #00121:01
                                 #00126:01
                                 """;

            Assert.That(count(chart), Is.EqualTo(16));
        }

        [Test]
        public void TestTenKeyChartReportsTwelveLanes()
        {
            const string chart = """
                                 #WAV01 hit.wav
                                 #00116:01
                                 #00111:01
                                 #00112:01
                                 #00113:01
                                 #00114:01
                                 #00115:01
                                 #00126:01
                                 #00121:01
                                 #00122:01
                                 #00123:01
                                 #00124:01
                                 #00125:01
                                 """;

            Assert.That(count(chart), Is.EqualTo(12));
        }

        [Test]
        public void TestPmsChartReportsNineLanes()
        {
            const string chart = """
                                 #WAV01 hit.wav
                                 #00111:01
                                 #00112:01
                                 #00113:01
                                 """;

            Assert.That(count(chart, "pms"), Is.EqualTo(9));
        }

        [Test]
        public void TestPlayerHeaderAloneDoesNotWidenTheMode()
        {
            const string chart = """
                                 #PLAYER 2
                                 #WAV01 hit.wav
                                 #00111:01
                                 #00112:01
                                 #00113:01
                                 #00114:01
                                 #00115:01
                                 """;

            Assert.That(count(chart), Is.EqualTo(6), "jbms-parser derives the mode from channels; #PLAYER only produces consistency warnings");
        }

        [Test]
        public void TestZeroFilledChannelLinesDoNotWidenTheMode()
        {
            const string chart = """
                                 #WAV01 hit.wav
                                 #00116:01
                                 #00121:0000
                                 #00111:01
                                 #00112:01
                                 #00113:01
                                 #00114:01
                                 #00115:01
                                 """;

            Assert.That(count(chart), Is.EqualTo(6), "a measure line with no objects carries no notes and must not select DP");
        }

        [Test]
        public void TestLongNoteAndInvisibleChannelsContributeToModeDetection()
        {
            const string chart = """
                                 #WAV01 hit.wav
                                 #00151:01
                                 #00158:01
                                 #00141:01
                                 """;

            Assert.That(count(chart), Is.EqualTo(16), "LN (5x) and invisible (4x) 2P channels are note channels in jbms-parser");
        }

        [Test]
        public void TestCrlfAndIndentedLinesAreHandled()
        {
            const string chart = "#TITLE CRLF\r\n  #00116:01\r\n#00111:01\r\n";

            Assert.That(count(chart), Is.EqualTo(6));
        }
    }
}
