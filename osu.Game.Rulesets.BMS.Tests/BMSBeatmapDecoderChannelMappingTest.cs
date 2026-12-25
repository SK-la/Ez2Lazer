// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BMSBeatmapDecoderChannelMappingTest
    {
        [TestCase(1, "BackgroundSound")]
        [TestCase(2, "MeasureRate")]
        [TestCase(3, "BpmChange")]
        [TestCase(4, "BgaBase")]
        [TestCase(6, "PoorBga")]
        [TestCase(7, "BgaLayer")]
        [TestCase(8, "ExtendedBpm")]
        [TestCase(9, "Stop")]
        [TestCase(1020, "Scroll")]
        public void TestGlobalChannelClassification(int channel, string expectedKind)
        {
            Assert.That(BMSBeatmapDecoder.tryDescribeChannel(channel, BMSBeatmapDecoder.BmsMode.Beat5K, out BMSBeatmapDecoder.BmsChannelInfo channelInfo), Is.True);
            Assert.That(channelInfo.Kind.ToString(), Is.EqualTo(expectedKind));
        }

        [TestCase("Beat5K", 37, 1, 0, 1, 0, false)]
        [TestCase("Beat5K", 42, 1, 5, 0, 5, true)]
        [TestCase("Beat7K", 44, 1, 7, 6, 5, false)]
        [TestCase("Beat7K", 45, 1, 8, 7, 6, false)]
        [TestCase("Beat10K", 73, 2, 0, 6, 6, false)]
        [TestCase("Beat10K", 78, 2, 5, 11, 11, true)]
        [TestCase("Beat14K", 80, 2, 7, 13, 13, false)]
        [TestCase("Beat14K", 81, 2, 8, 14, 14, false)]
        [TestCase("Popn9K", 37, 1, 0, 0, 0, false)]
        [TestCase("Popn9K", 74, 2, 1, 5, 5, false)]
        public void TestVisibleChannelClassification(string mode, int channel, int side, int offset, int column, int lane, bool isScratch)
        {
            BMSBeatmapDecoder.BmsMode bmsMode = parseMode(mode);
            Assert.That(BMSBeatmapDecoder.tryDescribeChannel(channel, bmsMode, out BMSBeatmapDecoder.BmsChannelInfo info), Is.True);
            Assert.That(info.Kind.ToString(), Is.EqualTo("VisibleNote"));
            Assert.That(info.PlayerSide, Is.EqualTo(side));
            Assert.That(info.LaneOffset, Is.EqualTo(offset));
            Assert.That(info.Lane, Is.EqualTo(lane));
            Assert.That(BMSBeatmapDecoder.keyToColumn(lane, bmsMode), Is.EqualTo(column));
            Assert.That(BMSBeatmapDecoder.isScratchKey(lane, bmsMode), Is.EqualTo(isScratch));
        }

        [TestCase("Beat5K", 37, 181, "LongNote")]
        [TestCase("Beat7K", 44, 188, "LongNote")]
        [TestCase("Beat10K", 73, 217, "LongNote")]
        [TestCase("Beat14K", 81, 225, "LongNote")]
        [TestCase("Popn9K", 37, 181, "LongNote")]
        [TestCase("Beat5K", 37, 109, "InvisibleNote")]
        [TestCase("Beat7K", 45, 117, "InvisibleNote")]
        [TestCase("Beat10K", 78, 150, "InvisibleNote")]
        [TestCase("Beat14K", 80, 152, "InvisibleNote")]
        [TestCase("Popn9K", 37, 109, "InvisibleNote")]
        [TestCase("Beat5K", 37, 469, "Mine")]
        [TestCase("Beat7K", 45, 477, "Mine")]
        [TestCase("Beat10K", 78, 510, "Mine")]
        [TestCase("Beat14K", 80, 512, "Mine")]
        [TestCase("Popn9K", 37, 469, "Mine")]
        public void TestAuxiliaryChannelsUseVisibleLaneMap(string mode, int visibleChannel, int channel, string expectedKind)
        {
            BMSBeatmapDecoder.BmsMode bmsMode = parseMode(mode);
            Assert.That(BMSBeatmapDecoder.tryDescribeChannel(visibleChannel, bmsMode, out BMSBeatmapDecoder.BmsChannelInfo visibleInfo), Is.True);
            Assert.That(BMSBeatmapDecoder.tryDescribeChannel(channel, bmsMode, out BMSBeatmapDecoder.BmsChannelInfo actualInfo), Is.True);
            Assert.That(actualInfo.Kind.ToString(), Is.EqualTo(expectedKind));
            Assert.That(actualInfo.Lane, Is.EqualTo(visibleInfo.Lane));
        }

        [TestCase("Beat5K", 44)]
        [TestCase("Beat5K", 45)]
        [TestCase("Beat10K", 80)]
        [TestCase("Beat10K", 81)]
        [TestCase("Popn9K", 42)]
        [TestCase("Popn9K", 43)]
        [TestCase("Popn9K", 44)]
        [TestCase("Popn9K", 45)]
        public void TestUnsupportedModeChannelHasNoLane(string mode, int channel)
        {
            Assert.That(BMSBeatmapDecoder.tryDescribeChannel(channel, parseMode(mode), out BMSBeatmapDecoder.BmsChannelInfo info), Is.True);
            Assert.That(info.Lane, Is.EqualTo(-1));
        }

        private static BMSBeatmapDecoder.BmsMode parseMode(string mode) => mode switch
        {
            "Beat5K" => BMSBeatmapDecoder.BmsMode.Beat5K,
            "Beat7K" => BMSBeatmapDecoder.BmsMode.Beat7K,
            "Beat10K" => BMSBeatmapDecoder.BmsMode.Beat10K,
            "Beat14K" => BMSBeatmapDecoder.BmsMode.Beat14K,
            "Popn9K" => BMSBeatmapDecoder.BmsMode.Popn9K,
            _ => throw new System.ArgumentOutOfRangeException(nameof(mode)),
        };
    }
}
