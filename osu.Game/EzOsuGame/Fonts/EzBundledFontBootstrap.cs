// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Configuration;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Registers bundled outline (TTF) UI fonts from <c>osu.Game.Resources</c>.
    /// Stable <see cref="Graphics.Typeface"/> family ids remain aliases for existing font call sites.
    /// </summary>
    public static class EzBundledFontBootstrap
    {
        private const string inter_variable = @"Fonts/Inter/InterVariable";
        private const string inter_italic = @"Fonts/Inter/InterVariable-Italic";
        private const string inter_instance_prefix = "InterVariable";
        private const string inter_italic_instance_prefix = "InterVariableItalic";
        private const string noto_sc_variable = @"Fonts/Noto/NotoSansSC-VF";

        /// <summary>Registers bundled Inter variable fonts and their legacy family aliases.</summary>
        public static void RegisterInter(OsuGameBase game)
        {
            ArgumentNullException.ThrowIfNull(game);

            registerInter(game);
        }

        /// <summary>Registers bundled Noto outline fonts when present in the resources package.</summary>
        public static void RegisterNotoOutlines(OsuGameBase game)
        {
            ArgumentNullException.ThrowIfNull(game);

            registerNotoOutlines(game);
        }

        private static void registerInter(OsuGameBase game)
        {
            if (!game.ResourcesContainFont(inter_variable))
            {
                Logger.Log("Bundled InterVariable missing from resources; Torus/Venera/Inter outlines unavailable.", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                return;
            }

            var upright = game.AddVariableFont(game.Resources, inter_variable);

            addTorusFamily(upright, $"{inter_instance_prefix}-Light", "Light");
            addTorusFamily(upright, inter_instance_prefix, "Regular");
            addTorusFamily(upright, $"{inter_instance_prefix}-SemiBold", "SemiBold");
            addTorusFamily(upright, $"{inter_instance_prefix}-Bold", "Bold");

            upright.AddInstance($"{inter_instance_prefix}-Light", "Venera-Light");
            upright.AddInstance(inter_instance_prefix, "Venera-Regular");
            upright.AddInstance($"{inter_instance_prefix}-Bold", "Venera-Bold");
            upright.AddInstance($"{inter_instance_prefix}-Black", "Venera-Black");

            addInterFamily(upright, $"{inter_instance_prefix}-Light", "Light");
            addInterFamily(upright, inter_instance_prefix, "Regular");
            addInterFamily(upright, $"{inter_instance_prefix}-SemiBold", "SemiBold");
            addInterFamily(upright, $"{inter_instance_prefix}-Bold", "Bold");

            if (!game.ResourcesContainFont(inter_italic))
                return;

            var italic = game.AddVariableFont(game.Resources, inter_italic);

            addInterItalicFamily(italic, $"{inter_italic_instance_prefix}-Light", "Light");
            addInterItalicFamily(italic, inter_italic_instance_prefix, "Regular");
            addInterItalicFamily(italic, $"{inter_italic_instance_prefix}-SemiBold", "SemiBold");
            addInterItalicFamily(italic, $"{inter_italic_instance_prefix}-Bold", "Bold");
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

        private static void addInterItalicFamily(osu.Framework.IO.Stores.OutlineFontStore store, string instance, string suffix)
        {
            store.AddInstance(instance, $"Inter-{suffix}Italic");
        }

        private static void registerNotoOutlines(OsuGameBase game)
        {
            if (!game.ResourcesContainFont(noto_sc_variable))
                return;

            try
            {
                game.AddOutlineFont(game.Resources, noto_sc_variable);
                Logger.Log("Bundled Noto Sans SC outline registered.", Ez2ConfigManager.LOGGER_NAME);
            }
            catch (Exception ex)
            {
                Logger.Log($"Bundled Noto outline skipped ({noto_sc_variable}): {ex.Message}", Ez2ConfigManager.LOGGER_NAME);
            }
        }
    }
}
