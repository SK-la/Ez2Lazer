// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Configuration;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Registers bundled outline fonts from <c>osu.Game.Resources</c> (<see cref="EzBundledFontPaths"/>).
    /// </summary>
    public static class EzBundledFontBootstrap
    {
        private static readonly string[] harmony_ui_roots =
        {
            EzUiFontIds.BUNDLED_UI_DEFAULT,
            EzUiFontIds.BUNDLED_TITLE_ALTERNATE,
            EzUiFontIds.BUNDLED_NUMERIC,
        };

        public static void Register(OsuGameBase game)
        {
            ArgumentNullException.ThrowIfNull(game);

            registerHarmonySansUi(game);
            registerHarmonySymbol(game);
        }

        public static void RegisterPackagedEmojiFallbacks(OsuGameBase game)
        {
            ArgumentNullException.ThrowIfNull(game);

            foreach (string assetName in EzBundledFontPaths.PACKAGED_OUTLINE_FALLBACKS)
                tryAddPackagedOutline(game, assetName);
        }

        private static void registerHarmonySansUi(OsuGameBase game)
        {
            if (!game.ResourcesContainFont(EzBundledFontPaths.HARMONY_SANS_SC))
            {
                Logger.Log("Bundled HarmonyOS Sans SC missing from resources; UI outline fonts unavailable.", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                return;
            }

            string path = game.MaterializeBundledFontToCache(EzBundledFontPaths.HARMONY_SANS_SC);

            if (string.IsNullOrEmpty(path))
            {
                Logger.Log("Bundled HarmonyOS Sans SC could not be materialized.", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                return;
            }

            foreach (string root in harmony_ui_roots)
                EzSystemFontVariantRegistry.RegisterFromPath(game, path, faceIndex: 0, root);

            Logger.Log("Bundled HarmonyOS Sans SC registered via path (same registry as settings fonts).", Ez2ConfigManager.LOGGER_NAME);
        }

        private static void registerHarmonySymbol(OsuGameBase game)
        {
            if (!game.ResourcesContainFont(EzBundledFontPaths.HARMONY_SYMBOL_VF))
                return;

            string path = game.MaterializeBundledFontToCache(EzBundledFontPaths.HARMONY_SYMBOL_VF);

            if (string.IsNullOrEmpty(path))
                return;

            try
            {
                EzSystemFontVariantRegistry.RegisterFromPath(game, path, faceIndex: 0, EzUiFontIds.BUNDLED_SYMBOL);
            }
            catch (Exception ex)
            {
                Logger.Log($"Bundled HMSymbolVF skipped ({EzBundledFontPaths.HARMONY_SYMBOL_VF}): {ex.Message}", Ez2ConfigManager.LOGGER_NAME);
            }
        }

        private static void tryAddPackagedOutline(OsuGameBase game, string assetName)
        {
            if (!game.ResourcesContainFont(assetName))
                return;

            if (!EzOutlineFontProbe.CanRenderProbeEmojiFromResources(game.Resources, assetName))
            {
                Logger.Log($"Packaged outline skipped ({assetName}): cannot render probe emoji via outline store.", Ez2ConfigManager.LOGGER_NAME);
                return;
            }

            try
            {
                game.AddOutlineFont(game.Resources, assetName);
                Logger.Log($"Packaged outline registered ({assetName}).", Ez2ConfigManager.LOGGER_NAME);
            }
            catch (Exception ex)
            {
                Logger.Log($"Packaged outline skipped ({assetName}): {ex.Message}", Ez2ConfigManager.LOGGER_NAME);
            }
        }
    }
}
