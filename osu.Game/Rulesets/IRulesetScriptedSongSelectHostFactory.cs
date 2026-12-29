// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.ScriptedSkin;

namespace osu.Game.Rulesets
{
    /// <summary>
    /// Allows a ruleset to provide a custom <see cref="ScriptedSongSelectScreen"/> host when a scripted skin
    /// implements <see cref="IScriptedSongSelectSkin"/> without returning a screen directly.
    /// </summary>
    public interface IRulesetScriptedSongSelectHostFactory
    {
        /// <summary>
        /// Creates the scripted song-select host screen for this ruleset.
        /// </summary>
        ScriptedSongSelectScreen CreateScriptedSoloSongSelect(bool dlbgClosedByCaller = false);
    }
}
