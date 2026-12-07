// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Bindables;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Configuration;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Registers the global colour-emoji outline fallback chain (<see cref="EzUiFontIds.EMOJI"/> then packaged fallbacks)
    /// and supports rebuilding it when <see cref="Ez2Setting.UiFontEmoji"/> changes at runtime.
    /// </summary>
    internal static class EzEmojiFontChain
    {
        private static readonly List<OutlineGlyphStore> registeredStores = new List<OutlineGlyphStore>();
        private static Bindable<string>? emojiSetting;

        internal static void PrepareForNewGameInstance()
        {
            emojiSetting = null;
            registeredStores.Clear();
        }

        public static void Register(OsuGameBase game, Ez2ConfigManager ezConfig)
        {
            ArgumentNullException.ThrowIfNull(game);
            ArgumentNullException.ThrowIfNull(ezConfig);

            unregisterAll(game);
            registerSystemSlot(game, ezConfig);
            registerPackagedFallbacks(game);
        }

        public static void BindHotReload(OsuGameBase game, Ez2ConfigManager ezConfig)
        {
            ArgumentNullException.ThrowIfNull(game);
            ArgumentNullException.ThrowIfNull(ezConfig);

            if (emojiSetting != null)
                return;

            emojiSetting = ezConfig.GetBindable<string>(Ez2Setting.UiFontEmoji);
            emojiSetting.BindValueChanged(_ =>
            {
                Register(game, ezConfig);
                // Empty-name fallback and per-slot misses can pin the old emoji face until cleared.
                game.Fonts.EvictGlyphCache(_ => true);
            });
        }

        private static void unregisterAll(OsuGameBase game)
        {
            foreach (OutlineGlyphStore store in registeredStores)
            {
                game.Fonts.RemoveTextureStore(store);
                store.Dispose();
            }

            registeredStores.Clear();
        }

        private static void registerSystemSlot(OsuGameBase game, Ez2ConfigManager ezConfig)
        {
            EzSystemFontEntry? entry = EzUiFontBootstrap.ResolveConfiguredEmojiEntry(ezConfig);

            if (entry == null)
            {
                Logger.Log("Ez system emoji: no face for current settings; packaged emoji remains fallback.", Ez2ConfigManager.LOGGER_NAME);
                return;
            }

            try
            {
                var store = new OutlineGlyphStore(entry.Value.Path, EzUiFontIds.EMOJI, entry.Value.FaceIndex);
                game.Fonts.AddColourEmojiGlyphStore(store);
                registeredStores.Add(store);
                Logger.Log($"Ez system emoji: {entry.Value.Family} -> {EzUiFontIds.EMOJI} ({entry.Value.Path})", Ez2ConfigManager.LOGGER_NAME);
            }
            catch (Exception ex)
            {
                Logger.Log($"Ez system emoji: failed to load '{entry.Value.Path}': {ex.Message}", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
            }
        }

        private static void registerPackagedFallbacks(OsuGameBase game)
        {
            foreach (string assetName in EzBundledFontPaths.PACKAGED_OUTLINE_FALLBACKS)
            {
                if (!game.ResourcesContainFont(assetName))
                    continue;

                if (!EzOutlineFontProbe.CanRenderProbeEmojiFromResources(game.Resources, assetName))
                {
                    Logger.Log($"Packaged outline skipped ({assetName}): cannot render probe emoji via outline store.", Ez2ConfigManager.LOGGER_NAME);
                    continue;
                }

                try
                {
                    var store = new OutlineGlyphStore(game.Resources, assetName);
                    game.Fonts.AddColourEmojiGlyphStore(store);
                    registeredStores.Add(store);
                    Logger.Log($"Packaged outline registered ({assetName}).", Ez2ConfigManager.LOGGER_NAME);
                }
                catch (Exception ex)
                {
                    Logger.Log($"Packaged outline skipped ({assetName}): {ex.Message}", Ez2ConfigManager.LOGGER_NAME);
                }
            }
        }
    }
}
