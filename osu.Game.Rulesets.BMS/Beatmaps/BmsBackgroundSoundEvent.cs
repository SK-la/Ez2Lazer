// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Represents a background (non-note) sound event in BMS.
    /// </summary>
    public class BmsBackgroundSoundEvent
    {
        public BmsBackgroundSoundEvent(double time, string filename, bool isPrimaryBgm = false)
        {
            Time = time;
            Filename = filename;
            IsPrimaryBgm = isPrimaryBgm;
        }

        public double Time { get; }

        public string Filename { get; }

        /// <summary>
        /// True for BMS channel 01, the chart's primary background stream. Its first event may be
        /// scheduled before gameplay is ready and should still start when playback catches up.
        /// </summary>
        public bool IsPrimaryBgm { get; }
    }
}
