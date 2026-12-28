// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

namespace osu.Game.Rulesets.BMS.Configuration
{
    /// <summary>
    /// Default song-select interface entered when choosing Solo play in BMS mode.
    /// Each of the three interfaces owns its own song-select HUD layout layer:
    /// <see cref="Solo"/> uses <c>SongSelect.json</c>,
    /// <see cref="ScriptSkin"/> uses <c>SongSelect.ScriptSkin.json</c> when the active scripted skin provides a whole song-select screen (falling back to <see cref="Solo"/> otherwise),
    /// and <see cref="Dedicated"/> uses <c>SongSelect.BmsDedicated.json</c>.
    /// </summary>
    public enum BmsDefaultSongSelect
    {
        [Description("Solo 选歌（标准）")]
        Solo,

        [Description("脚本皮肤选歌")]
        ScriptSkin,

        [Description("BMS 专用选歌")]
        Dedicated,
    }
}
