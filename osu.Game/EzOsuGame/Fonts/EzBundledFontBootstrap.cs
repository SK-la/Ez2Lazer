// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Configuration;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Registers bundled outline fonts from <c>osu.Game.Resources</c> (<see cref="EzBundledFontPaths"/>).
    /// <see cref="Graphics.Typeface"/> lookup names (Torus / Venera) map onto HarmonyOS Sans instances.
    /// </summary>
    public static class EzBundledFontBootstrap
    {
        /// <summary>Registers UI variable fonts and packaged emoji outlines present in the resources assembly.</summary>
        public static void Register(OsuGameBase game)
        {
            ArgumentNullException.ThrowIfNull(game);

            registerHarmonySansUi(game);
            registerHarmonySymbol(game);
            registerPackagedOutlines(game);
        }

        private static void registerHarmonySansUi(OsuGameBase game)
        {
            if (!game.ResourcesContainFont(EzBundledFontPaths.harmony_sans_sc))
            {
                Logger.Log("Bundled HarmonyOS Sans SC missing from resources; Torus/Venera outlines unavailable.", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                return;
            }

            var sans = game.AddVariableFont(game.Resources, EzBundledFontPaths.harmony_sans_sc);

            addTorusFamily(sans, "Light", "Light");
            addTorusFamily(sans, "Regular", "Regular");
            addTorusFamily(sans, "SemiBold", "SemiBold");
            addTorusFamily(sans, "Bold", "Bold");

            sans.AddInstance("Light", "Venera-Light");
            sans.AddInstance("Regular", "Venera-Regular");
            sans.AddInstance("Bold", "Venera-Bold");
            sans.AddInstance("Black", "Venera-Black");

            Logger.Log("Bundled HarmonyOS Sans SC registered (Torus/Venera aliases).", Ez2ConfigManager.LOGGER_NAME);
        }

        private static void registerHarmonySymbol(OsuGameBase game)
        {
            if (!game.ResourcesContainFont(EzBundledFontPaths.harmony_symbol_vf))
                return;

            try
            {
                var symbol = game.AddVariableFont(game.Resources, EzBundledFontPaths.harmony_symbol_vf);
                symbol.AddInstance("Regular", "HMSymbol-Regular");
                symbol.AddInstance("Bold", "HMSymbol-Bold");
            }
            catch (Exception ex)
            {
                Logger.Log($"Bundled HMSymbolVF skipped ({EzBundledFontPaths.harmony_symbol_vf}): {ex.Message}", Ez2ConfigManager.LOGGER_NAME);
            }
        }

        private static void registerPackagedOutlines(OsuGameBase game)
        {
            foreach (string assetName in EzBundledFontPaths.packaged_outline_fallbacks)
                tryAddPackagedOutline(game, assetName);
        }

        private static void addTorusFamily(osu.Framework.IO.Stores.OutlineFontStore store, string instance, string suffix)
        {
            store.AddInstance(instance, $"Torus-{suffix}");
            store.AddInstance(instance, $"Torus-Alternate-{suffix}");
        }

        private static void tryAddPackagedOutline(OsuGameBase game, string assetName)
        {
            if (!game.ResourcesContainFont(assetName))
                return;

            if (!EzOutlineFontProbe.CanLoadFromResources(game.Resources, assetName))
            {
                Logger.Log($"Packaged outline skipped ({assetName}): not usable as UI outline (e.g. CBDT colour emoji).", Ez2ConfigManager.LOGGER_NAME);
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
