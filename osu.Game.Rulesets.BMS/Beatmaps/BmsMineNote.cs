// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// A decoded mine note from BMS mine channels (D1-D9 / E1-E9). Decoded only; not a playable hit object.
    /// </summary>
    public sealed class BmsMineNote
    {
        public BmsMineNote(double time, int column, double damage, bool isScratch = false, string? filename = null)
        {
            Time = time;
            Column = column;
            Damage = damage;
            IsScratch = isScratch;
            Filename = filename;
        }

        /// <summary>Time in milliseconds.</summary>
        public double Time { get; }

        /// <summary>Resolved gameplay column.</summary>
        public int Column { get; }

        /// <summary>Mine damage value (raw channel value, base-62 normalised like lr2oraja).</summary>
        public double Damage { get; }

        /// <summary>Whether the mine lies on a scratch lane.</summary>
        public bool IsScratch { get; }

        /// <summary>Keysound played when the mine is hit. lr2oraja uses WAV id 00.</summary>
        public string? Filename { get; }
    }
}
