// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BMSBeatmapDecoderChannelMappingTest
    {
        [TestCase(1, BmsChannelKind.BackgroundSound)]
        [TestCase(2, BmsChannelKind.MeasureRate)]
        [TestCase(3, BmsChannelKind.BpmChange)]
        [TestCase(4, BmsChannelKind.BgaBase)]
        [TestCase(6, BmsChannelKind.PoorBga)]
        [TestCase(7, BmsChannelKind.BgaLayer)]
        [TestCase(8, BmsChannelKind.ExtendedBpm)]
        [TestCase(9, BmsChannelKind.Stop)]
        [TestCase(1020, BmsChannelKind.Scroll)]
        public void TestGlobalChannelClassification(int channel, BmsChannelKind expectedKind)
        {
            Assert.That(BMSBeatmapDecoder.TryDescribeChannel(channel, BmsMode.Beat5K, out BMSBeatmapDecoder.BmsChannelInfo channelInfo), Is.True);
            Assert.That(channelInfo.Kind, Is.EqualTo(expectedKind));
            Assert.That(channelInfo.PlayerSide, Is.EqualTo(BmsPlayerSide.None));
        }

        [TestCase(BmsMode.Beat5K, 37, BmsPlayerSide.Player1, 0, 1, 0, false)]
        [TestCase(BmsMode.Beat5K, 42, BmsPlayerSide.Player1, 5, 0, 5, true)]
        [TestCase(BmsMode.Beat7K, 44, BmsPlayerSide.Player1, 7, 6, 5, false)]
        [TestCase(BmsMode.Beat7K, 45, BmsPlayerSide.Player1, 8, 7, 6, false)]
        [TestCase(BmsMode.Beat10K, 73, BmsPlayerSide.Player2, 0, 6, 6, false)]
        [TestCase(BmsMode.Beat10K, 78, BmsPlayerSide.Player2, 5, 11, 11, true)]
        [TestCase(BmsMode.Beat14K, 80, BmsPlayerSide.Player2, 7, 13, 13, false)]
        [TestCase(BmsMode.Beat14K, 81, BmsPlayerSide.Player2, 8, 14, 14, false)]
        [TestCase(BmsMode.Popn9K, 37, BmsPlayerSide.Player1, 0, 0, 0, false)]
        [TestCase(BmsMode.Popn9K, 74, BmsPlayerSide.Player2, 1, 5, 5, false)]
        public void TestVisibleChannelClassification(BmsMode mode, int channel, BmsPlayerSide side, int offset, int column, int lane, bool isScratch)
        {
            Assert.That(BMSBeatmapDecoder.TryDescribeChannel(channel, mode, out BMSBeatmapDecoder.BmsChannelInfo info), Is.True);
            Assert.That(info.Kind, Is.EqualTo(BmsChannelKind.VisibleNote));
            Assert.That(info.PlayerSide, Is.EqualTo(side));
            Assert.That(info.LaneOffset, Is.EqualTo(offset));
            Assert.That(info.Lane, Is.EqualTo(lane));
            Assert.That(BMSBeatmapDecoder.KeyToColumn(lane, mode), Is.EqualTo(column));
            Assert.That(BMSBeatmapDecoder.IsScratchKey(lane, mode), Is.EqualTo(isScratch));
        }

        [TestCase(BmsMode.Beat5K, 37, BmsPlayerSide.Player1, 181, BmsChannelKind.LongNote)]
        [TestCase(BmsMode.Beat7K, 44, BmsPlayerSide.Player1, 188, BmsChannelKind.LongNote)]
        [TestCase(BmsMode.Beat10K, 73, BmsPlayerSide.Player2, 217, BmsChannelKind.LongNote)]
        [TestCase(BmsMode.Beat14K, 81, BmsPlayerSide.Player2, 225, BmsChannelKind.LongNote)]
        [TestCase(BmsMode.Popn9K, 37, BmsPlayerSide.Player1, 181, BmsChannelKind.LongNote)]
        [TestCase(BmsMode.Beat5K, 37, BmsPlayerSide.Player1, 109, BmsChannelKind.InvisibleNote)]
        [TestCase(BmsMode.Beat7K, 45, BmsPlayerSide.Player1, 117, BmsChannelKind.InvisibleNote)]
        [TestCase(BmsMode.Beat10K, 78, BmsPlayerSide.Player2, 150, BmsChannelKind.InvisibleNote)]
        [TestCase(BmsMode.Beat14K, 80, BmsPlayerSide.Player2, 152, BmsChannelKind.InvisibleNote)]
        [TestCase(BmsMode.Popn9K, 37, BmsPlayerSide.Player1, 109, BmsChannelKind.InvisibleNote)]
        [TestCase(BmsMode.Beat5K, 37, BmsPlayerSide.Player1, 469, BmsChannelKind.Mine)]
        [TestCase(BmsMode.Beat7K, 45, BmsPlayerSide.Player1, 477, BmsChannelKind.Mine)]
        [TestCase(BmsMode.Beat10K, 78, BmsPlayerSide.Player2, 510, BmsChannelKind.Mine)]
        [TestCase(BmsMode.Beat14K, 80, BmsPlayerSide.Player2, 512, BmsChannelKind.Mine)]
        [TestCase(BmsMode.Popn9K, 37, BmsPlayerSide.Player1, 469, BmsChannelKind.Mine)]
        public void TestAuxiliaryChannelsUseVisibleLaneMap(BmsMode mode, int visibleChannel, BmsPlayerSide expectedPlayerSide, int channel, BmsChannelKind expectedKind)
        {
            Assert.That(BMSBeatmapDecoder.TryDescribeChannel(visibleChannel, mode, out BMSBeatmapDecoder.BmsChannelInfo visibleInfo), Is.True);
            Assert.That(BMSBeatmapDecoder.TryDescribeChannel(channel, mode, out BMSBeatmapDecoder.BmsChannelInfo actualInfo), Is.True);
            Assert.That(actualInfo.Kind, Is.EqualTo(expectedKind));
            Assert.That(actualInfo.PlayerSide, Is.EqualTo(expectedPlayerSide));
            Assert.That(actualInfo.Lane, Is.EqualTo(visibleInfo.Lane));
        }

        [TestCase(BmsMode.Beat5K, 44)]
        [TestCase(BmsMode.Beat5K, 45)]
        [TestCase(BmsMode.Beat10K, 80)]
        [TestCase(BmsMode.Beat10K, 81)]
        [TestCase(BmsMode.Popn9K, 42)]
        [TestCase(BmsMode.Popn9K, 43)]
        [TestCase(BmsMode.Popn9K, 44)]
        [TestCase(BmsMode.Popn9K, 45)]
        public void TestUnsupportedModeChannelHasNoLane(BmsMode mode, int channel)
        {
            Assert.That(BMSBeatmapDecoder.TryDescribeChannel(channel, mode, out BMSBeatmapDecoder.BmsChannelInfo info), Is.True);
            Assert.That(info.Lane, Is.EqualTo(-1));
        }

        [TestCase(36)]
        [TestCase(46)]
        [TestCase(253)]
        [TestCase(289)]
        [TestCase(433)]
        public void TestInvalidNoteChannelRowsAreRejected(int channel)
        {
            Assert.That(BMSBeatmapDecoder.TryDescribeChannel(channel, BmsMode.Beat5K, out _), Is.False);
        }
    }
}
