// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Configuration;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Registers bundled outline (TTF) fonts from <c>osu.Game.Resources</c> (<c>Fonts/</c> root, no subfolders).
    /// Stable <see cref="Graphics.Typeface"/> family ids remain aliases for existing font call sites.
    /// </summary>
    public static class EzBundledFontBootstrap
    {
        private const string harmony_sans_sc = @"Fonts/HarmonyOS_Sans_SC";
        private const string harmony_symbol_vf = @"Fonts/HMSymbolVF";
        private const string hmos_emoji_compat = @"Fonts/HMOSColorEmojiCompat";
        private const string hmos_emoji_flags = @"Fonts/HMOSColorEmojiFlags";
        private const string twemoji_mozilla = @"Fonts/Twemoji.Mozilla";
        private const string noto_emoji_regular = @"Fonts/NotoEmoji-Regular";

        /// <summary>Registers all packaged UI and emoji outline fonts from the resources assembly.</summary>
        public static void Register(OsuGameBase game)
        {
            ArgumentNullException.ThrowIfNull(game);

            registerHarmonySansUi(game);
            registerHarmonySymbol(game);
            tryAddPackagedOutline(game, harmony_sans_sc);
            registerPackagedEmoji(game);
        }

        private static void registerHarmonySansUi(OsuGameBase game)
        {
            if (!game.ResourcesContainFont(harmony_sans_sc))
            {
                Logger.Log("Bundled HarmonyOS Sans SC missing from resources; Torus/Venera/Inter outlines unavailable.", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                return;
            }

            var sans = game.AddVariableFont(game.Resources, harmony_sans_sc);

            addTorusFamily(sans, "Light", "Light");
            addTorusFamily(sans, "Regular", "Regular");
            addTorusFamily(sans, "SemiBold", "SemiBold");
            addTorusFamily(sans, "Bold", "Bold");

            sans.AddInstance("Light", "Venera-Light");
            sans.AddInstance("Regular", "Venera-Regular");
            sans.AddInstance("Bold", "Venera-Bold");
            sans.AddInstance("Black", "Venera-Black");

            addInterFamily(sans, "Light", "Light");
            addInterFamily(sans, "Regular", "Regular");
            addInterFamily(sans, "SemiBold", "SemiBold");
            addInterFamily(sans, "Bold", "Bold");

            Logger.Log("Bundled HarmonyOS Sans SC registered (Torus/Venera/Inter aliases).", Ez2ConfigManager.LOGGER_NAME);
        }

        private static void registerHarmonySymbol(OsuGameBase game)
        {
            if (!game.ResourcesContainFont(harmony_symbol_vf))
                return;

            try
            {
                var symbol = game.AddVariableFont(game.Resources, harmony_symbol_vf);
                symbol.AddInstance("Regular", "HMSymbol-Regular");
                symbol.AddInstance("Bold", "HMSymbol-Bold");
                tryAddPackagedOutline(game, harmony_symbol_vf);
            }
            catch (Exception ex)
            {
                Logger.Log($"Bundled HMSymbolVF skipped ({harmony_symbol_vf}): {ex.Message}", Ez2ConfigManager.LOGGER_NAME);
            }
        }

        private static void registerPackagedEmoji(OsuGameBase game)
        {
            tryAddPackagedOutline(game, hmos_emoji_compat);
            tryAddPackagedOutline(game, hmos_emoji_flags);
            tryAddPackagedOutline(game, twemoji_mozilla);
            tryAddPackagedOutline(game, noto_emoji_regular);
        }

        private static void addTorusFamily(osu.Framework.IO.Stores.OutlineFontStore store, string instance, string suffix)
        {
            store.AddInstance(instance, $"Torus-{suffix}");
            store.AddInstance(instance, $"Torus-Alternate-{suffix}");
        }

        private static void addInterFamily(osu.Framework.IO.Stores.OutlineFontStore store, string instance, string suffix)
        {
            store.AddInstance(instance, $"Inter-{suffix}");
        }

        private static void tryAddPackagedOutline(OsuGameBase game, string assetName)
        {
            if (!game.ResourcesContainFont(assetName))
                return;

            try
            {
                game.AddOutlineFont(game.Resources, assetName);
            }
            catch (Exception ex)
            {
                Logger.Log($"Packaged outline skipped ({assetName}): {ex.Message}", Ez2ConfigManager.LOGGER_NAME);
            }
        }
    }
}
