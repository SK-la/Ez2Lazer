// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        /// <summary>
        /// Raw global BMS channel numbers represented as base-36 numeric values.
        /// </summary>
        /// <remarks>
        /// See the <see href="https://hitkey.nekokan.dyndns.info/cmds.htm#CHANNEL-MAPPING-TABLE">BMS channel mapping reference</see>.
        /// Note channels are encoded by row and lane rather than listed individually. Row characters 1/2 indicate visible notes,
        /// 3/4 invisible notes, 5/6 long notes, and D/E mines. In each pair, the first row is P1, the second is P2,
        /// and the final base-36 digit selects one of the nine lanes supported by this decoder.
        /// </remarks>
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
            Scroll = 28 * BmsObjectRadix.Base36 + 12,
        }

        internal readonly struct BmsChannelInfo
        {
            public readonly BmsChannelKind Kind;
            public readonly BmsPlayerSide PlayerSide;
            public readonly int LaneOffset;
            public readonly int Lane;

            public BmsChannelInfo(BmsChannelKind kind, BmsPlayerSide playerSide = BmsPlayerSide.None, int laneOffset = -1, int lane = -1)
            {
                Kind = kind;
                PlayerSide = playerSide;
                LaneOffset = laneOffset;
                Lane = lane;
            }
        }

        internal static bool TryDescribeChannel(int channelValue, BmsMode mode, out BmsChannelInfo info)
        {
            BmsChannelKind? globalKind = (BmsChannel)channelValue switch
            {
                BmsChannel.BackgroundSound => BmsChannelKind.BackgroundSound,
                BmsChannel.MeasureRate => BmsChannelKind.MeasureRate,
                BmsChannel.BpmChange => BmsChannelKind.BpmChange,
                BmsChannel.BgaBase => BmsChannelKind.BgaBase,
                BmsChannel.PoorBga => BmsChannelKind.PoorBga,
                BmsChannel.BgaLayer => BmsChannelKind.BgaLayer,
                BmsChannel.ExtendedBpm => BmsChannelKind.ExtendedBpm,
                BmsChannel.Stop => BmsChannelKind.Stop,
                BmsChannel.Scroll => BmsChannelKind.Scroll,
                _ => null,
            };

            if (globalKind != null)
            {
                info = new BmsChannelInfo(globalKind.Value);
                return true;
            }

            int channelRow = channelValue / (int)BmsObjectRadix.Base36;
            int laneOffset = channelValue % (int)BmsObjectRadix.Base36 - 1;

            if (channelRow < 1 || laneOffset < 0 || laneOffset >= 9 || !tryGetNoteChannelKind(channelRow, out BmsChannelKind noteKind))
            {
                info = default;
                return false;
            }

            BmsPlayerSide playerSide = channelRow % 2 == 1 ? BmsPlayerSide.Player1 : BmsPlayerSide.Player2;
            int assignmentOffset = playerSide == BmsPlayerSide.Player1 ? 0 : 9;
            int lane = GetChannelAssign(mode)[assignmentOffset + laneOffset];

            info = new BmsChannelInfo(noteKind, playerSide, laneOffset, lane);
            return true;
        }

        private static bool tryGetNoteChannelKind(int channelRow, out BmsChannelKind kind)
        {
            // Each note-channel kind uses one row per player, with the second player in the adjacent row.
            int group = (channelRow + 1) / 2;

            switch (group)
            {
                case 1:
                    kind = BmsChannelKind.VisibleNote;
                    return true;

                case 2:
                    kind = BmsChannelKind.InvisibleNote;
                    return true;

                case 3:
                    kind = BmsChannelKind.LongNote;
                    return true;

                case 7:
                    kind = BmsChannelKind.Mine;
                    return true;

                default:
                    kind = default;
                    return false;
            }
        }
    }
}
