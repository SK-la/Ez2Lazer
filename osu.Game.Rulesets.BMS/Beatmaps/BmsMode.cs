// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Key mode inferred from BMS note channels, including the POPN mode used by PMS charts.
    /// </summary>
    public enum BmsMode
    {
        /// <summary>Single-play 5-key mode with one scratch lane.</summary>
        Beat5K,
        /// <summary>Single-play 7-key mode with one scratch lane.</summary>
        Beat7K,
        /// <summary>Double-play 5-key mode with a scratch lane on each side.</summary>
        Beat10K,
        /// <summary>Double-play 7-key mode with a scratch lane on each side.</summary>
        Beat14K,
        /// <summary>POPN 9-key mode used by PMS charts.</summary>
        Popn9K,
    }
}
