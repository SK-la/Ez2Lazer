// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Framework.Text;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Graphics;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Registers bundled outline fonts from <c>osu.Game.Resources</c> (<see cref="EzBundledFontPaths"/>).
    /// HarmonyOS Sans is registered under <see cref="EzUiFontIds"/> lookup names for <see cref="Typeface"/> roles.
    /// </summary>
    public static class EzBundledFontBootstrap
    {
        /// <summary>Registers bundled UI fonts from the resources assembly.</summary>
        public static void Register(OsuGameBase game)
        {
            ArgumentNullException.ThrowIfNull(game);

            registerHarmonySansUi(game);
        }

        /// <summary>
        /// Registers outline-capable packaged emoji fallbacks. Call after <see cref="EzUiFontBootstrap.RegisterSystemEmojiFallback"/>.
        /// </summary>
        public static void RegisterPackagedEmojiFallbacks(OsuGameBase game)
        {
            ArgumentNullException.ThrowIfNull(game);
            registerPackagedOutlines(game);
        }

        private static void registerHarmonySansUi(OsuGameBase game)
        {
            if (!game.ResourcesContainFont(EzBundledFontPaths.HARMONY_SANS_SC))
            {
                Logger.Log("Bundled HarmonyOS Sans SC missing from resources; UI outline fonts unavailable.", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                return;
            }

            var sans = new EzBundledFontStore(game.FontRenderer, game.Resources, EzBundledFontPaths.HARMONY_SANS_SC);
            game.Fonts.AddStore(sans);

            addUiRoleAliases(sans, EzUiFontIds.BUNDLED_UI_DEFAULT, FontWeight.Light);
            addUiRoleAliases(sans, EzUiFontIds.BUNDLED_UI_DEFAULT, FontWeight.Regular);
            addUiRoleAliases(sans, EzUiFontIds.BUNDLED_UI_DEFAULT, FontWeight.SemiBold);
            addUiRoleAliases(sans, EzUiFontIds.BUNDLED_UI_DEFAULT, FontWeight.Bold);

            addUiRoleAliases(sans, EzUiFontIds.BUNDLED_TITLE_ALTERNATE, FontWeight.Light);
            addUiRoleAliases(sans, EzUiFontIds.BUNDLED_TITLE_ALTERNATE, FontWeight.Regular);
            addUiRoleAliases(sans, EzUiFontIds.BUNDLED_TITLE_ALTERNATE, FontWeight.SemiBold);
            addUiRoleAliases(sans, EzUiFontIds.BUNDLED_TITLE_ALTERNATE, FontWeight.Bold);

            addUiRoleAliases(sans, EzUiFontIds.BUNDLED_NUMERIC, FontWeight.Light);
            addUiRoleAliases(sans, EzUiFontIds.BUNDLED_NUMERIC, FontWeight.Regular);
            addUiRoleAliases(sans, EzUiFontIds.BUNDLED_NUMERIC, FontWeight.Bold);
            addUiRoleAliases(sans, EzUiFontIds.BUNDLED_NUMERIC, FontWeight.Black);

            Logger.Log("Bundled HarmonyOS Sans SC registered using its default face; variable instances are disabled pending compatibility verification.", Ez2ConfigManager.LOGGER_NAME);
        }

        private static void registerPackagedOutlines(OsuGameBase game)
        {
            foreach (string assetName in EzBundledFontPaths.PACKAGED_OUTLINE_FALLBACKS)
                tryAddPackagedOutline(game, assetName);
        }

        private static void addUiRoleAliases(EzBundledFontStore store, string rootLookupId, FontWeight weight)
        {
            string lookup = EzSystemFontVariantRegistry.GetLookupId(rootLookupId, weight, italic: false);
            store.AddInstance(lookup);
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

        private sealed class EzBundledFontStore : FontStore
        {
            private readonly OutlineFont font;

            public EzBundledFontStore(IRenderer renderer, IResourceStore<byte[]> resources, string fontName)
                : base(renderer, null, 100, TextureFilteringMode.Linear)
            {
                font = new OutlineFont(resources, fontName, 0)
                {
                    Resolution = 100
                };
            }

            public void AddInstance(string name)
            {
                AddTextureSource(new OutlineGlyphStore(font, (FontVariation?)null, name));
            }

            protected override void Dispose(bool disposing)
            {
                try
                {
                    base.Dispose(disposing);
                }
                finally
                {
                    if (disposing)
                        font.Dispose();
                }
            }
        }
    }
}
