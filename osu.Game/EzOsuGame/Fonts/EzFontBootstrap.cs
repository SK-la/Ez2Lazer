// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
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

            EzUiFontBootstrap.RegisterLocalizedFallbacks(game, ezConfig);
            EzUiFontBootstrap.RegisterSystemEmojiFallback(game, ezConfig);
            EzBundledFontBootstrap.Register(game);
            EzBundledFontBootstrap.RegisterPackagedEmojiFallbacks(game);

            game.Fonts.AddStore(new OsuIcon.OsuIconStore(game.Textures));
        }

        public static void ApplySettings(OsuGameBase game, Ez2ConfigManager ezConfig)
            => EzUiFontBootstrap.Apply(game, ezConfig);
    }
}