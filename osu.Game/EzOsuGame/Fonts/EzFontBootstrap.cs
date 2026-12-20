// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.IO.Stores;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Graphics;

namespace osu.Game.EzOsuGame.Fonts
{
    public static class EzFontBootstrap
    {
        public static void Initialise(OsuGameBase game, Ez2ConfigManager ezConfig)
        {
            ArgumentNullException.ThrowIfNull(game);
            ArgumentNullException.ThrowIfNull(ezConfig);

            // Soft restart keeps the process alive but creates a new host, renderer, and font stores.
            prepareForNewGameInstance();

            EzUiFontBootstrap.RegisterLocalizedFallbacks(game, ezConfig);
            EzBundledFontBootstrap.Register(game);
            EzEmojiFontChain.Register(game, ezConfig);

            game.Fonts.AddStore(new OsuIcon.OsuIconStore(game.Textures));

            // Argon total score uses this bitmap face; keep HarmonyOS for the rest of the UI.
            game.Fonts.AddStore(new FontStore(game.FontRenderer, new TimedExpiryGlyphStore(game.Resources, EzBundledFontPaths.TORUS_LIGHT_NUMERIC), scaleAdjust: 600));
        }

        public static void ApplySettings(OsuGameBase game, Ez2ConfigManager ezConfig)
        {
            EzUiFontBootstrap.Apply(game, ezConfig);
            EzEmojiFontChain.BindHotReload(game, ezConfig);
        }

        private static void prepareForNewGameInstance()
        {
            EzUiFontBootstrap.PrepareForNewGameInstance();
            EzSystemFontVariantRegistry.PrepareForNewGameInstance();
            EzEmojiFontChain.PrepareForNewGameInstance();
        }
    }
}