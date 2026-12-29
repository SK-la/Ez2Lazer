// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Screens;

namespace osu.Game.Rulesets
{
    /// <summary>
    /// Allows a ruleset to provide a dedicated solo song-select screen.
    /// </summary>
    public interface IRulesetDedicatedSoloSongSelectFactory
    {
        /// <summary>
        /// Creates the dedicated solo song-select screen for this ruleset.
        /// </summary>
        OsuScreen CreateDedicatedSoloSongSelect();
    }
}
