// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        /// <summary>
        /// Raw BMS channel numbers represented as base-36 numeric values. Note-channel names describe raw channel slots
        /// (the final channel digit), not resolved gameplay lanes; actual lane mapping depends on the chart mode.
        /// </summary>
        internal enum BmsChannel
        {
            /// <summary>Channel 01: background audio.</summary>
            BackgroundSound = 1,
            /// <summary>Channel 02: measure-length multiplier.</summary>
            MeasureRate = 2,
            /// <summary>Channel 03: direct BPM change.</summary>
            BpmChange = 3,
            /// <summary>Channel 04: base BGA image.</summary>
            BgaBase = 4,
            /// <summary>Channel 06: poor-animation BGA sequence.</summary>
            PoorBga = 6,
            /// <summary>Channel 07: overlay BGA image.</summary>
            BgaLayer = 7,
            /// <summary>Channel 08: extended BPM change.</summary>
            ExtendedBpm = 8,
            /// <summary>Channel 09: stop duration.</summary>
            Stop = 9,
            /// <summary>Channel SC: scroll-speed change.</summary>
            Scroll = 28 * 36 + 12,

            /// <summary>Channel 11: player 1 visible channel slot 1.</summary>
            Player1VisibleKey1 = 1 * 36 + 1,
            /// <summary>Channel 12: player 1 visible channel slot 2.</summary>
            Player1VisibleKey2,
            /// <summary>Channel 13: player 1 visible channel slot 3.</summary>
            Player1VisibleKey3,
            /// <summary>Channel 14: player 1 visible channel slot 4.</summary>
            Player1VisibleKey4,
            /// <summary>Channel 15: player 1 visible channel slot 5.</summary>
            Player1VisibleKey5,
            /// <summary>Channel 16: player 1 visible scratch lane.</summary>
            Player1VisibleKey6,
            /// <summary>Channel 17: player 1 visible channel slot 7.</summary>
            Player1VisibleKey7,
            /// <summary>Channel 18: player 1 visible channel slot 8.</summary>
            Player1VisibleKey8,
            /// <summary>Channel 19: player 1 visible channel slot 9.</summary>
            Player1VisibleKey9,

            /// <summary>Channel 21: player 2 visible channel slot 1.</summary>
            Player2VisibleKey1 = 2 * 36 + 1,
            /// <summary>Channel 22: player 2 visible channel slot 2.</summary>
            Player2VisibleKey2,
            /// <summary>Channel 23: player 2 visible channel slot 3.</summary>
            Player2VisibleKey3,
            /// <summary>Channel 24: player 2 visible channel slot 4.</summary>
            Player2VisibleKey4,
            /// <summary>Channel 25: player 2 visible channel slot 5.</summary>
            Player2VisibleKey5,
            /// <summary>Channel 26: player 2 visible scratch lane.</summary>
            Player2VisibleKey6,
            /// <summary>Channel 27: player 2 visible channel slot 7.</summary>
            Player2VisibleKey7,
            /// <summary>Channel 28: player 2 visible channel slot 8.</summary>
            Player2VisibleKey8,
            /// <summary>Channel 29: player 2 visible channel slot 9.</summary>
            Player2VisibleKey9,

            /// <summary>Channel 31: player 1 invisible channel slot 1.</summary>
            Player1InvisibleKey1 = 3 * 36 + 1,
            /// <summary>Channel 32: player 1 invisible channel slot 2.</summary>
            Player1InvisibleKey2,
            /// <summary>Channel 33: player 1 invisible channel slot 3.</summary>
            Player1InvisibleKey3,
            /// <summary>Channel 34: player 1 invisible channel slot 4.</summary>
            Player1InvisibleKey4,
            /// <summary>Channel 35: player 1 invisible channel slot 5.</summary>
            Player1InvisibleKey5,
            /// <summary>Channel 36: player 1 invisible scratch lane.</summary>
            Player1InvisibleKey6,
            /// <summary>Channel 37: player 1 invisible channel slot 7.</summary>
            Player1InvisibleKey7,
            /// <summary>Channel 38: player 1 invisible channel slot 8.</summary>
            Player1InvisibleKey8,
            /// <summary>Channel 39: player 1 invisible channel slot 9.</summary>
            Player1InvisibleKey9,

            /// <summary>Channel 41: player 2 invisible channel slot 1.</summary>
            Player2InvisibleKey1 = 4 * 36 + 1,
            /// <summary>Channel 42: player 2 invisible channel slot 2.</summary>
            Player2InvisibleKey2,
            /// <summary>Channel 43: player 2 invisible channel slot 3.</summary>
            Player2InvisibleKey3,
            /// <summary>Channel 44: player 2 invisible channel slot 4.</summary>
            Player2InvisibleKey4,
            /// <summary>Channel 45: player 2 invisible channel slot 5.</summary>
            Player2InvisibleKey5,
            /// <summary>Channel 46: player 2 invisible scratch lane.</summary>
            Player2InvisibleKey6,
            /// <summary>Channel 47: player 2 invisible channel slot 7.</summary>
            Player2InvisibleKey7,
            /// <summary>Channel 48: player 2 invisible channel slot 8.</summary>
            Player2InvisibleKey8,
            /// <summary>Channel 49: player 2 invisible channel slot 9.</summary>
            Player2InvisibleKey9,

            /// <summary>Channel 51: player 1 long-note channel slot 1.</summary>
            Player1LongKey1 = 5 * 36 + 1,
            /// <summary>Channel 52: player 1 long-note channel slot 2.</summary>
            Player1LongKey2,
            /// <summary>Channel 53: player 1 long-note channel slot 3.</summary>
            Player1LongKey3,
            /// <summary>Channel 54: player 1 long-note channel slot 4.</summary>
            Player1LongKey4,
            /// <summary>Channel 55: player 1 long-note channel slot 5.</summary>
            Player1LongKey5,
            /// <summary>Channel 56: player 1 long-note scratch lane.</summary>
            Player1LongKey6,
            /// <summary>Channel 57: player 1 long-note channel slot 7.</summary>
            Player1LongKey7,
            /// <summary>Channel 58: player 1 long-note channel slot 8.</summary>
            Player1LongKey8,
            /// <summary>Channel 59: player 1 long-note channel slot 9.</summary>
            Player1LongKey9,

            /// <summary>Channel 61: player 2 long-note channel slot 1.</summary>
            Player2LongKey1 = 6 * 36 + 1,
            /// <summary>Channel 62: player 2 long-note channel slot 2.</summary>
            Player2LongKey2,
            /// <summary>Channel 63: player 2 long-note channel slot 3.</summary>
            Player2LongKey3,
            /// <summary>Channel 64: player 2 long-note channel slot 4.</summary>
            Player2LongKey4,
            /// <summary>Channel 65: player 2 long-note channel slot 5.</summary>
            Player2LongKey5,
            /// <summary>Channel 66: player 2 long-note scratch lane.</summary>
            Player2LongKey6,
            /// <summary>Channel 67: player 2 long-note channel slot 7.</summary>
            Player2LongKey7,
            /// <summary>Channel 68: player 2 long-note channel slot 8.</summary>
            Player2LongKey8,
            /// <summary>Channel 69: player 2 long-note channel slot 9.</summary>
            Player2LongKey9,

            /// <summary>Channel D1: player 1 mine channel slot 1.</summary>
            Player1MineKey1 = 13 * 36 + 1,
            /// <summary>Channel D2: player 1 mine channel slot 2.</summary>
            Player1MineKey2,
            /// <summary>Channel D3: player 1 mine channel slot 3.</summary>
            Player1MineKey3,
            /// <summary>Channel D4: player 1 mine channel slot 4.</summary>
            Player1MineKey4,
            /// <summary>Channel D5: player 1 mine channel slot 5.</summary>
            Player1MineKey5,
            /// <summary>Channel D6: player 1 mine scratch lane.</summary>
            Player1MineKey6,
            /// <summary>Channel D7: player 1 mine channel slot 7.</summary>
            Player1MineKey7,
            /// <summary>Channel D8: player 1 mine channel slot 8.</summary>
            Player1MineKey8,
            /// <summary>Channel D9: player 1 mine channel slot 9.</summary>
            Player1MineKey9,

            /// <summary>Channel E1: player 2 mine channel slot 1.</summary>
            Player2MineKey1 = 14 * 36 + 1,
            /// <summary>Channel E2: player 2 mine channel slot 2.</summary>
            Player2MineKey2,
            /// <summary>Channel E3: player 2 mine channel slot 3.</summary>
            Player2MineKey3,
            /// <summary>Channel E4: player 2 mine channel slot 4.</summary>
            Player2MineKey4,
            /// <summary>Channel E5: player 2 mine channel slot 5.</summary>
            Player2MineKey5,
            /// <summary>Channel E6: player 2 mine scratch lane.</summary>
            Player2MineKey6,
            /// <summary>Channel E7: player 2 mine channel slot 7.</summary>
            Player2MineKey7,
            /// <summary>Channel E8: player 2 mine channel slot 8.</summary>
            Player2MineKey8,
            /// <summary>Channel E9: player 2 mine channel slot 9.</summary>
            Player2MineKey9,
        }

        /// <summary>
        /// Semantic category assigned to a raw BMS channel during decoding.
        /// </summary>
        public enum BmsChannelKind
        {
            /// <summary>Background audio on channel 01.</summary>
            BackgroundSound,
            /// <summary>Measure-length multiplier on channel 02.</summary>
            MeasureRate,
            /// <summary>Direct BPM change on channel 03.</summary>
            BpmChange,
            /// <summary>Base BGA image on channel 04.</summary>
            BgaBase,
            /// <summary>Poor-animation BGA sequence on channel 06.</summary>
            PoorBga,
            /// <summary>Overlay BGA image on channel 07.</summary>
            BgaLayer,
            /// <summary>Extended BPM change on channel 08.</summary>
            ExtendedBpm,
            /// <summary>Stop-duration event on channel 09.</summary>
            Stop,
            /// <summary>Scroll-speed change on channel SC.</summary>
            Scroll,
            /// <summary>Playable visible note on a mapped key or scratch lane.</summary>
            VisibleNote,
            /// <summary>Invisible note event on a mapped key or scratch lane.</summary>
            InvisibleNote,
            /// <summary>Long-note event on a mapped key or scratch lane.</summary>
            LongNote,
            /// <summary>Mine event on a mapped key or scratch lane.</summary>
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
