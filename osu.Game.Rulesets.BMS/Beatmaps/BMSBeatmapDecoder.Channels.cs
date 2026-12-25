// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        internal enum BmsChannel
        {
            BackgroundSound = 1,
            MeasureRate = 2,
            BpmChange = 3,
            BgaBase = 4,
            PoorBga = 6,
            BgaLayer = 7,
            ExtendedBpm = 8,
            Stop = 9,
            Scroll = 28 * 36 + 12,

            Player1VisibleKey1 = 1 * 36 + 1,
            Player1VisibleKey2,
            Player1VisibleKey3,
            Player1VisibleKey4,
            Player1VisibleKey5,
            Player1VisibleKey6,
            Player1VisibleKey7,
            Player1VisibleKey8,
            Player1VisibleKey9,

            Player2VisibleKey1 = 2 * 36 + 1,
            Player2VisibleKey2,
            Player2VisibleKey3,
            Player2VisibleKey4,
            Player2VisibleKey5,
            Player2VisibleKey6,
            Player2VisibleKey7,
            Player2VisibleKey8,
            Player2VisibleKey9,

            Player1InvisibleKey1 = 3 * 36 + 1,
            Player1InvisibleKey2,
            Player1InvisibleKey3,
            Player1InvisibleKey4,
            Player1InvisibleKey5,
            Player1InvisibleKey6,
            Player1InvisibleKey7,
            Player1InvisibleKey8,
            Player1InvisibleKey9,

            Player2InvisibleKey1 = 4 * 36 + 1,
            Player2InvisibleKey2,
            Player2InvisibleKey3,
            Player2InvisibleKey4,
            Player2InvisibleKey5,
            Player2InvisibleKey6,
            Player2InvisibleKey7,
            Player2InvisibleKey8,
            Player2InvisibleKey9,

            Player1LongKey1 = 5 * 36 + 1,
            Player1LongKey2,
            Player1LongKey3,
            Player1LongKey4,
            Player1LongKey5,
            Player1LongKey6,
            Player1LongKey7,
            Player1LongKey8,
            Player1LongKey9,

            Player2LongKey1 = 6 * 36 + 1,
            Player2LongKey2,
            Player2LongKey3,
            Player2LongKey4,
            Player2LongKey5,
            Player2LongKey6,
            Player2LongKey7,
            Player2LongKey8,
            Player2LongKey9,

            Player1MineKey1 = 13 * 36 + 1,
            Player1MineKey2,
            Player1MineKey3,
            Player1MineKey4,
            Player1MineKey5,
            Player1MineKey6,
            Player1MineKey7,
            Player1MineKey8,
            Player1MineKey9,

            Player2MineKey1 = 14 * 36 + 1,
            Player2MineKey2,
            Player2MineKey3,
            Player2MineKey4,
            Player2MineKey5,
            Player2MineKey6,
            Player2MineKey7,
            Player2MineKey8,
            Player2MineKey9,
        }

        public enum BmsChannelKind
        {
            BackgroundSound,
            MeasureRate,
            BpmChange,
            BgaBase,
            PoorBga,
            BgaLayer,
            ExtendedBpm,
            Stop,
            Scroll,
            VisibleNote,
            InvisibleNote,
            LongNote,
            Mine,
        }

        internal readonly struct BmsChannelInfo
        {
            public readonly BmsChannel Channel;
            public readonly BmsChannelKind Kind;
            public readonly int PlayerSide;
            public readonly int LaneOffset;
            public readonly int Lane;

            public BmsChannelInfo(BmsChannel channel, BmsChannelKind kind, int playerSide = 0, int laneOffset = -1, int lane = -1)
            {
                Channel = channel;
                Kind = kind;
                PlayerSide = playerSide;
                LaneOffset = laneOffset;
                Lane = lane;
            }
        }

        private readonly struct BmsNoteChannelGroup
        {
            public readonly BmsChannel FirstChannel;
            public readonly BmsChannelKind Kind;
            public readonly int PlayerSide;
            public readonly int AssignmentOffset;

            public BmsNoteChannelGroup(BmsChannel firstChannel, BmsChannelKind kind, int playerSide, int assignmentOffset)
            {
                FirstChannel = firstChannel;
                Kind = kind;
                PlayerSide = playerSide;
                AssignmentOffset = assignmentOffset;
            }
        }

        private static readonly BmsNoteChannelGroup[] note_channel_groups =
        {
            new BmsNoteChannelGroup(BmsChannel.Player1VisibleKey1, BmsChannelKind.VisibleNote, 1, 0),
            new BmsNoteChannelGroup(BmsChannel.Player2VisibleKey1, BmsChannelKind.VisibleNote, 2, 9),
            new BmsNoteChannelGroup(BmsChannel.Player1InvisibleKey1, BmsChannelKind.InvisibleNote, 1, 0),
            new BmsNoteChannelGroup(BmsChannel.Player2InvisibleKey1, BmsChannelKind.InvisibleNote, 2, 9),
            new BmsNoteChannelGroup(BmsChannel.Player1LongKey1, BmsChannelKind.LongNote, 1, 0),
            new BmsNoteChannelGroup(BmsChannel.Player2LongKey1, BmsChannelKind.LongNote, 2, 9),
            new BmsNoteChannelGroup(BmsChannel.Player1MineKey1, BmsChannelKind.Mine, 1, 0),
            new BmsNoteChannelGroup(BmsChannel.Player2MineKey1, BmsChannelKind.Mine, 2, 9),
        };

        internal static bool tryDescribeChannel(int channelValue, BmsMode mode, out BmsChannelInfo info)
        {
            BmsChannel channel = (BmsChannel)channelValue;

            switch (channel)
            {
                case BmsChannel.BackgroundSound:
                    info = new BmsChannelInfo(channel, BmsChannelKind.BackgroundSound);
                    return true;

                case BmsChannel.MeasureRate:
                    info = new BmsChannelInfo(channel, BmsChannelKind.MeasureRate);
                    return true;

                case BmsChannel.BpmChange:
                    info = new BmsChannelInfo(channel, BmsChannelKind.BpmChange);
                    return true;

                case BmsChannel.BgaBase:
                    info = new BmsChannelInfo(channel, BmsChannelKind.BgaBase);
                    return true;

                case BmsChannel.PoorBga:
                    info = new BmsChannelInfo(channel, BmsChannelKind.PoorBga);
                    return true;

                case BmsChannel.BgaLayer:
                    info = new BmsChannelInfo(channel, BmsChannelKind.BgaLayer);
                    return true;

                case BmsChannel.ExtendedBpm:
                    info = new BmsChannelInfo(channel, BmsChannelKind.ExtendedBpm);
                    return true;

                case BmsChannel.Stop:
                    info = new BmsChannelInfo(channel, BmsChannelKind.Stop);
                    return true;

                case BmsChannel.Scroll:
                    info = new BmsChannelInfo(channel, BmsChannelKind.Scroll);
                    return true;
            }

            int[] channelAssignment = getChannelAssign(mode);

            foreach (BmsNoteChannelGroup group in note_channel_groups)
            {
                int firstChannel = (int)group.FirstChannel;
                int offset = channelValue - firstChannel;

                if (offset < 0 || offset >= 9)
                    continue;

                int lane = channelAssignment[group.AssignmentOffset + offset];
                info = new BmsChannelInfo(channel, group.Kind, group.PlayerSide, offset, lane);
                return true;
            }

            info = default;
            return false;
        }
    }
}
