// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// A decoded STOP sequence from BMS channel 09. The chart time stalls for <see cref="DurationMs"/>
    /// starting at <see cref="Time"/>.
    /// </summary>
    public sealed class BmsStopEvent
    {
        public BmsStopEvent(double time, double durationMs)
        {
            Time = time;
            DurationMs = durationMs;
        }

        /// <summary>Time in milliseconds at which the stop begins.</summary>
        public double Time { get; }

        /// <summary>Stop duration in milliseconds.</summary>
        public double DurationMs { get; }
    }
}
