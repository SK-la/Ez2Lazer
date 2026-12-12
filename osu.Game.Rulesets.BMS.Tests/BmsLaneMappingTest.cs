// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsLaneMappingTest
    {
        [Test]
        public void TestScratchMappingMatchesFarEdgesOfDpLayout()
        {
            Assert.That(BmsLaneMapping.ChannelToColumn(16), Is.EqualTo(0));
            Assert.That(BmsLaneMapping.ChannelToColumn(26), Is.EqualTo(15));
            Assert.That(BmsLaneMapping.ChannelToColumn(56), Is.EqualTo(0));
            Assert.That(BmsLaneMapping.ChannelToColumn(66), Is.EqualTo(15));
        }

        [TestCase(16, true)]
        [TestCase(56, true)]
        [TestCase(26, true)]
        [TestCase(66, true)]
        [TestCase(11, false)]
        [TestCase(21, false)]
        public void TestScratchChannelDetection(int channel, bool expected) => Assert.That(BmsLaneMapping.IsScratchChannel(channel), Is.EqualTo(expected));

        [TestCase(16, 0)]
        [TestCase(11, 1)]
        [TestCase(19, 7)]
        [TestCase(21, 8)]
        [TestCase(25, 12)]
        [TestCase(28, 13)]
        [TestCase(29, 14)]
        [TestCase(26, 15)]
        [TestCase(61, 8)]
        [TestCase(65, 12)]
        [TestCase(68, 13)]
        [TestCase(69, 14)]
        [TestCase(66, 15)]
        [TestCase(999, 0)]
        public void TestChannelToColumnMapping(int channel, int expectedColumn) => Assert.That(BmsLaneMapping.ChannelToColumn(channel), Is.EqualTo(expectedColumn));
    }
}
