// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// A decoded BGA (background animation) reference from BMS channels 04/06/07.
    /// Decoded for parity with lr2oraja; gameplay does not consume it yet.
    /// </summary>
    public sealed class BmsBgaEvent
    {
        public BmsBgaEvent(double time, BmsBgaLayer layer, int bmpId, string? filename)
        {
            Time = time;
            Layer = layer;
            BmpId = bmpId;
            Filename = filename;
        }

        /// <summary>Event time in milliseconds.</summary>
        public double Time { get; }

        /// <summary>Which BGA channel produced this reference.</summary>
        public BmsBgaLayer Layer { get; }

        /// <summary>Parsed BMS BMP id (the <c>xx</c> in <c>#BMPxx</c>).</summary>
        public int BmpId { get; }

        /// <summary>Resolved BMP filename, or <c>null</c> when the id is undefined.</summary>
        public string? Filename { get; }
    }
}
