// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Stable <see cref="osu.Framework.Graphics.Sprites.FontUsage"/> family ids for FontStore lookup.
    /// </summary>
    public static class EzUiFontIds
    {
        public const string UI_DEFAULT = "EzSys-UiDefault";
        public const string UI_DEFAULT_LOCALIZED = "EzSys-UiDefault-Loc";
        public const string TITLE_ALTERNATE = "EzSys-TitleAlternate";
        public const string TITLE_ALTERNATE_LOCALIZED = "EzSys-TitleAlternate-Loc";
        public const string NUMERIC = "EzSys-Numeric";
        public const string BUNDLED_UI_DEFAULT = "EzSys-Bundled-UiDefault";
        public const string BUNDLED_TITLE_ALTERNATE = "EzSys-Bundled-TitleAlternate";
        public const string BUNDLED_NUMERIC = "EzSys-Bundled-Numeric";
        public const string BUNDLED_SYMBOL = "EzSys-Bundled-Symbol";
        public const string GAMEPLAY = "EzSys-Gameplay";

        /// <summary>
        /// Platform colour emoji outline font, registered ahead of packaged colour emoji for empty-name fallback.
        /// </summary>
        public const string EMOJI = "EzSys-Emoji";
    }
}