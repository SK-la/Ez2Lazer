// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;

namespace osu.Game.EzOsuGame.Layout
{
    /// <summary>
    /// A song select screen other than <c>SoloSongSelect</c> that owns its own song-select HUD layout.
    /// The Ez skin editor treats such a screen as the song select scene and edits
    /// <see cref="SongSelectHudContainer"/> instead of the shared solo song select layout, so each
    /// custom song select screen can be laid out separately. The interface is generic: it does not
    /// name any ruleset or screen.
    /// </summary>
    public interface IEzCustomSongSelectHudScreen
    {
        /// <summary>
        /// Layout JSON file of this screen's song select HUD. Must differ from <see cref="EzLayoutFiles.SONG_SELECT"/>
        /// so the solo song select layout is not shared.
        /// </summary>
        string SongSelectHudLayoutFile { get; }

        /// <summary>
        /// The live HUD container of this screen, or null before it is created.
        /// </summary>
        EzLayoutContainer? SongSelectHudContainer { get; }

        /// <summary>
        /// Component types this screen offers in the song select HUD library, in addition to the global components.
        /// </summary>
        IReadOnlyList<Type> SongSelectHudComponentTypes { get; }

        /// <summary>
        /// Attempts to view a screen object as a custom song select HUD screen.
        /// Accepts <see cref="object"/> so generic editor callers in <c>osu.Game</c> do not depend on
        /// any concrete screen implementation existing in the same assembly or solution.
        /// </summary>
        static IEzCustomSongSelectHudScreen? From(object? screen) => screen as IEzCustomSongSelectHudScreen;
    }
}
