// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Screens;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.ScriptedSkin
{
    /// <summary>
    /// Base <see cref="OsuScreen"/> for a whole song-select screen provided by a scripted skin.
    /// Owns its own song-select HUD layout container backed by <see cref="EzLayoutFiles.SCRIPT_SKIN_SONG_SELECT"/>,
    /// keeping its HUD layer separate from solo song select (<see cref="EzLayoutFiles.SONG_SELECT"/>)
    /// and ruleset-dedicated song-select screens, and integrates with the Ez skin editor via
    /// <see cref="IEzCustomSongSelectHudScreen"/>.
    /// </summary>
    public partial class ScriptedSongSelectScreen : OsuScreen, IEzCustomSongSelectHudScreen
    {
        [Resolved(canBeNull: true)]
        private EzConfigLayoutStore? layoutStore { get; set; }

        /// <summary>
        /// Layout JSON file of this screen's song-select HUD.
        /// Defaults to <see cref="EzLayoutFiles.SCRIPT_SKIN_SONG_SELECT"/> and never falls back to
        /// <see cref="EzLayoutFiles.SONG_SELECT"/>.
        /// </summary>
        public virtual string SongSelectHudLayoutFile => EzLayoutFiles.SCRIPT_SKIN_SONG_SELECT;

        public EzLayoutContainer? SongSelectHudContainer { get; private set; }

        public virtual IReadOnlyList<Type> SongSelectHudComponentTypes => Array.Empty<Type>();

        string IEzCustomSongSelectHudScreen.SongSelectHudLayoutFile => resolveHudLayoutFile();

        protected override void LoadComplete()
        {
            base.LoadComplete();
            EnsureSongSelectHudAttached();
        }

        /// <summary>
        /// Ensures <see cref="SongSelectHudContainer"/> is created and attached above the screen's content.
        /// Safe to call from subclasses during loading if they need to hook <see cref="EzLayoutContainer"/> events early.
        /// </summary>
        protected void EnsureSongSelectHudAttached()
        {
            if (SongSelectHudContainer != null || layoutStore == null)
                return;

            SongSelectHudContainer = new EzLayoutContainer(layoutStore, resolveHudLayoutFile(), null, GlobalSkinnableContainers.SongSelect)
            {
                RelativeSizeAxes = Axes.Both,
                Depth = float.MinValue,
            };

            AddInternal(SongSelectHudContainer);
        }

        private string resolveHudLayoutFile()
        {
            string? candidate = SongSelectHudLayoutFile;

            if (string.IsNullOrWhiteSpace(candidate)
                || string.Equals(candidate, EzLayoutFiles.SONG_SELECT, StringComparison.OrdinalIgnoreCase))
            {
                return EzLayoutFiles.SCRIPT_SKIN_SONG_SELECT;
            }

            return candidate;
        }
    }
}
