// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

namespace osu.Game.Rulesets.BMS.Configuration
{
    /// <summary>
    /// Default song-select interface entered when choosing Solo play in BMS mode.
    /// <see cref="ScriptSkin"/> uses <see cref="Solo"/> with scripted-skin SongSelect HUD customization
    /// rather than a separate screen.
    /// </summary>
    public enum BmsDefaultSongSelect
    {
        [Description("Solo 选歌（标准）")]
        Solo,

        [Description("脚本皮肤选歌（Solo HUD）")]
        ScriptSkin,

        [Description("BMS 专用选歌")]
        Dedicated,
    }
}
