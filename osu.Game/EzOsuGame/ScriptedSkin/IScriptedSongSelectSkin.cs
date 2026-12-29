// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Logging;
using osu.Game.Rulesets;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.ScriptedSkin
{
    /// <summary>
    /// Optional whole-screen song-select interface for a scripted skin.
    /// A scripted skin implementing this interface can provide an entire song-select screen
    /// replacing the standard solo song-select screen, while owning its own song-select HUD layout.
    /// </summary>
    public interface IScriptedSongSelectSkin
    {
        /// <summary>
        /// Creates a whole song-select screen for the active ruleset, or returns <see langword="null"/>
        /// to fall back to the standard solo song-select screen.
        /// </summary>
        /// <param name="ruleset">The active ruleset, if known.</param>
        ScriptedSongSelectScreen? CreateSongSelectScreen(RulesetInfo? ruleset);

        /// <summary>
        /// Extracts an <see cref="IScriptedSongSelectSkin"/> implementation from a live <see cref="Skin"/>,
        /// unwrapping <see cref="ScriptedSkinWrapper"/> and <see cref="SkinScriptedSkinAdapter"/> when present.
        /// </summary>
        static IScriptedSongSelectSkin? FromSkin(Skin? skin)
        {
            if (skin is IScriptedSongSelectSkin direct)
                return direct;

            if (skin is ScriptedSkinWrapper wrapper)
            {
                IScriptedSkin scripted = wrapper.GetScriptedSkin();

                if (scripted is IScriptedSongSelectSkin provider)
                    return provider;

                if (scripted is SkinScriptedSkinAdapter adapter && adapter.UnderlyingSkin is IScriptedSongSelectSkin adaptedProvider)
                    return adaptedProvider;
            }

            return null;
        }

        /// <summary>
        /// Attempts to create a whole song-select screen from <paramref name="skin"/> for <paramref name="ruleset"/>.
        /// Returns <see langword="null"/> if the skin does not provide one or if creation fails.
        /// </summary>
        static ScriptedSongSelectScreen? TryCreateScreen(Skin? skin, RulesetInfo? ruleset)
        {
            var provider = FromSkin(skin);

            if (provider == null)
                return null;

            try
            {
                return provider.CreateSongSelectScreen(ruleset);
            }
            catch (Exception ex)
            {
                Logger.Log($"Error in scripted skin CreateSongSelectScreen: {ex.Message}", LoggingTarget.Runtime, LogLevel.Error);
                return null;
            }
        }
    }
}
