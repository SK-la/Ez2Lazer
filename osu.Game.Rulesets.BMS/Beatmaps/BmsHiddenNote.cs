// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// A decoded invisible note from BMS invisible-note channels (31-39 / 41-49).
    /// Decoded only; invisible notes are not playable.
    /// </summary>
    public sealed class BmsHiddenNote
    {
        public BmsHiddenNote(double time, int column, string? filename, bool isScratch = false)
        {
            Time = time;
            Column = column;
            Filename = filename;
            IsScratch = isScratch;
        }

        /// <summary>Time in milliseconds.</summary>
        public double Time { get; }

        /// <summary>Resolved gameplay column.</summary>
        public int Column { get; }

        /// <summary>Resolved keysound filename, or <c>null</c> when the WAV id is undefined.</summary>
        public string? Filename { get; }

        /// <summary>Whether the hidden note lies on a scratch lane.</summary>
        public bool IsScratch { get; }
    }
}
