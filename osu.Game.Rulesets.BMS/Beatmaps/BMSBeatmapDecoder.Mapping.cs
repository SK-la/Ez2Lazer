// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        private static int getKeyCount(BmsMode mode) => mode switch
        {
            BmsMode.Beat5K => 6,
            BmsMode.Beat7K => 8,
            BmsMode.Beat10K => 12,
            BmsMode.Beat14K => 16,
            BmsMode.Popn9K => 9,
            _ => 8,
        };

        private static readonly int[] channel_assign_beat5 = { 0, 1, 2, 3, 4, 5, -1, -1, -1, 6, 7, 8, 9, 10, 11, -1, -1, -1 };
        private static readonly int[] channel_assign_beat7 = { 0, 1, 2, 3, 4, 7, -1, 5, 6, 8, 9, 10, 11, 12, 15, -1, 13, 14 };
        private static readonly int[] channel_assign_popn = { 0, 1, 2, 3, 4, -1, -1, -1, -1, -1, 5, 6, 7, 8, -1, -1, -1, -1 };

        internal static int[] getChannelAssign(BmsMode mode) => mode == BmsMode.Popn9K
            ? channel_assign_popn
            : mode is BmsMode.Beat7K or BmsMode.Beat14K
                ? channel_assign_beat7
                : channel_assign_beat5;

        /// <summary>
        /// Maps a jbms-parser lane index to the osu gameplay column, matching <see cref="BmsLaneMapping"/>'s
        /// layout (scratch lanes sit at the edges, key lanes stay in reading order).
        /// </summary>
        internal static int keyToColumn(int key, BmsMode mode) => mode switch
        {
            BmsMode.Beat5K => key == 5 ? 0 : key + 1,
            BmsMode.Beat7K => key == 7 ? 0 : key + 1,
            BmsMode.Beat10K => key < 6 ? (key == 5 ? 0 : key + 1) : key,
            BmsMode.Beat14K => key < 8 ? (key == 7 ? 0 : key + 1) : key,
            BmsMode.Popn9K => key,
            _ => key,
        };

        internal static bool isScratchKey(int key, BmsMode mode) => mode switch
        {
            BmsMode.Beat5K => key == 5,
            BmsMode.Beat7K => key == 7,
            BmsMode.Beat10K => key == 5 || key == 11,
            BmsMode.Beat14K => key == 7 || key == 15,
            _ => false,
        };

        /// <summary>
        /// Collapses the raw SCROLL channel events into effective scroll transitions (the default scroll is 1.0;
        /// events that repeat the current value or land on the same time are folded like jbms-parser timelines).
        /// </summary>
        private IEnumerable<BmsScrollEvent> buildEffectiveScrollEvents()
        {
            var byTime = new SortedDictionary<double, double>();

            foreach (BmsScrollEvent scrollEvent in scroll_events)
                byTime[scrollEvent.Time] = scrollEvent.Value;

            double previousValue = 1.0;

            foreach (KeyValuePair<double, double> point in byTime)
            {
                if (point.Value == previousValue)
                    continue;

                previousValue = point.Value;
                yield return new BmsScrollEvent(point.Key, point.Value);
            }
        }

    }
}
