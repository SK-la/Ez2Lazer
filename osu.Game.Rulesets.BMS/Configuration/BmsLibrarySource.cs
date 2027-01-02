// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

namespace osu.Game.Rulesets.BMS.Configuration
{
    /// <summary>
    /// Identifies a BMS library source. <see cref="MultiSource"/> is the multi-source query entry point used by song select;
    /// <see cref="Local"/> and <see cref="Backbeat"/> remain for single-source helpers and tests.
    /// </summary>
    public enum BmsLibrarySource
    {
        [Description("Local")]
        Local,

        [Description("Backbeat")]
        Backbeat,

        [Description("MultiSource")]
        MultiSource,
    }
}
