// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Configuration;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Registers bundled outline (TTF) UI fonts from <c>osu.Game.Resources</c>.
    /// Legacy <see cref="Graphics.Typeface"/> family ids keep their BMFont-style lookup names.
    /// </summary>
    public static class EzBundledFontBootstrap
    {
        private const string inter_variable = @"Fonts/Inter/InterVariable";
        private const string inter_italic = @"Fonts/Inter/InterVariable-Italic";

        /// <summary>
        /// Optional Noto outline files (drop TTF/OTF beside <c>LICENSE.txt</c>). Each name is probed with <see cref="OsuGameBase.ResourcesContainFont"/>.
        /// </summary>
        /// <summary>简体中文随包回退（拉丁由 <see cref="inter_variable"/> 覆盖）。</summary>
        private static readonly string[] noto_outline_assets =
        {
            @"Fonts/Noto/NotoSansSC-VF",
            @"Fonts/Noto/NotoSansSC-Regular",
            @"Fonts/Noto/NotoSansSC-Medium",
        };

        public static void Register(OsuGameBase game)
        {
            RegisterInter(game);
            RegisterNotoOutlines(game);
        }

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

            addTorusFamily(upright, "Light");
            addTorusFamily(upright, "Regular");
            addTorusFamily(upright, "Semi Bold", "SemiBold");
            addTorusFamily(upright, "Bold");

            upright.AddInstance("Light", "Venera-Light");
            upright.AddInstance("Bold", "Venera-Bold");
            upright.AddInstance("Black", "Venera-Black");

            addInterFamily(upright, "Light");
            addInterFamily(upright, "Regular");
            addInterFamily(upright, "Semi Bold", "SemiBold");
            addInterFamily(upright, "Bold");

            if (!game.ResourcesContainFont(inter_italic))
                return;

            var italic = game.AddVariableFont(game.Resources, inter_italic);

            addInterItalicFamily(italic, "Light");
            addInterItalicFamily(italic, "Regular");
            addInterItalicFamily(italic, "Semi Bold", "SemiBold");
            addInterItalicFamily(italic, "Bold");
        }

        private static void addTorusFamily(osu.Framework.IO.Stores.OutlineFontStore store, string instance, string? suffix = null)
        {
            suffix ??= instance;

            store.AddInstance(instance, $"Torus-{suffix}");
            store.AddInstance(instance, $"Torus-Alternate-{suffix}");
        }

        private static void addInterFamily(osu.Framework.IO.Stores.OutlineFontStore store, string instance, string? suffix = null)
        {
            suffix ??= instance;
            store.AddInstance(instance, $"Inter-{suffix}");
        }

        private static void addInterItalicFamily(osu.Framework.IO.Stores.OutlineFontStore store, string instance, string? suffix = null)
        {
            suffix ??= instance;
            store.AddInstance(instance, $"Inter-{suffix}Italic");
        }

        private static void registerNotoOutlines(OsuGameBase game)
        {
            int loaded = 0;

            foreach (string asset in noto_outline_assets)
            {
                if (!game.ResourcesContainFont(asset))
                    continue;

                try
                {
                    game.AddOutlineFont(game.Resources, asset);
                    loaded++;
                }
                catch (Exception ex)
                {
                    Logger.Log($"Bundled Noto outline skipped ({asset}): {ex.Message}", Ez2ConfigManager.LOGGER_NAME);
                }
            }

            if (loaded > 0)
                Logger.Log($"Bundled Noto outlines registered: {loaded}", Ez2ConfigManager.LOGGER_NAME);
        }
    }
}
