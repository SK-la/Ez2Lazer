// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// A decoded SCROLL speed change from the BMS scroll channel.
    /// </summary>
    public sealed class BmsScrollEvent
    {
        public BmsScrollEvent(double time, double value)
        {
            Time = time;
            Value = value;
        }

        /// <summary>Event time in milliseconds.</summary>
        public double Time { get; }

        /// <summary>Scroll speed multiplier.</summary>
        public double Value { get; }
    }
}
