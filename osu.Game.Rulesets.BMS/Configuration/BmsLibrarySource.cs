// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

namespace osu.Game.Rulesets.BMS.Configuration
{
    /// <summary>
    /// Selects the single active BMS library source loaded into song select.
    /// Local and Backbeat libraries are isolated at load time and never mixed into one pool.
    /// </summary>
    public enum BmsLibrarySource
    {
        [Description("Local")]
        Local,

        [Description("Backbeat")]
        Backbeat,
    }
}
