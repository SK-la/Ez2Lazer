// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// BMS BGA channel layer (mirrors jbms-parser channel 04 / 06 / 07).
    /// </summary>
    public enum BmsBgaLayer
    {
        /// <summary>Channel 04: base BGA image.</summary>
        Base,

        /// <summary>Channel 06: POOR hit animation frames.</summary>
        Poor,

        /// <summary>Channel 07: overlay layer BGA.</summary>
        Layer
    }
}
