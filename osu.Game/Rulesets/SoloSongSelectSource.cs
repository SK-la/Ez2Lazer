// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Localization;

namespace osu.Game.Rulesets
{
    /// <summary>
    /// Source used to create the solo song-select screen.
    /// </summary>
    public enum SoloSongSelectSource
    {
        [LocalisableDescription(typeof(EzSongSelectStrings), nameof(EzSongSelectStrings.SOLO_SCREEN_SOURCE_GENERIC))]
        Generic,

        [LocalisableDescription(typeof(EzSongSelectStrings), nameof(EzSongSelectStrings.SOLO_SCREEN_SOURCE_SCRIPT))]
        Script,

        [LocalisableDescription(typeof(EzSongSelectStrings), nameof(EzSongSelectStrings.SOLO_SCREEN_SOURCE_DEDICATED))]
        Dedicated,
    }
}
