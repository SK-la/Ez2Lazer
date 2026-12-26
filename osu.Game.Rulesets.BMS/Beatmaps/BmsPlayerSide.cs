// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Side associated with a player-specific BMS note channel.
    /// </summary>
    /// <remarks>This identifies the player side encoded by a note channel and does not describe the chart mode.</remarks>
    public enum BmsPlayerSide
    {
        /// <summary>No player side applies to this channel.</summary>
        None,

        /// <summary>Player 1 note channel.</summary>
        Player1,

        /// <summary>Player 2 note channel.</summary>
        Player2,
    }
}
