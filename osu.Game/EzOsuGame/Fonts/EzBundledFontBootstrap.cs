// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Framework.Text;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Graphics;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Registers bundled outline fonts from <c>osu.Game.Resources</c> (<see cref="EzBundledFontPaths"/>).
    /// </summary>
    public static class EzBundledFontBootstrap
    {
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

            OutlineFontStore sans = game.AddVariableFont(game.Resources, EzBundledFontPaths.HARMONY_SANS_SC);

            registerUiRole(sans, EzUiFontIds.BUNDLED_UI_DEFAULT);
            registerUiRole(sans, EzUiFontIds.BUNDLED_TITLE_ALTERNATE);
            registerNumericRole(sans, EzUiFontIds.BUNDLED_NUMERIC);
            registerBundledItalicVariants(game, sans);

            Logger.Log("Bundled HarmonyOS Sans SC VF registered (named instances per FontWeight).", Ez2ConfigManager.LOGGER_NAME);
        }

        private static void registerHarmonySymbol(OsuGameBase game)
        {
            if (!game.ResourcesContainFont(EzBundledFontPaths.HARMONY_SYMBOL_VF))
                return;

            try
            {
                OutlineFontStore symbol = game.AddVariableFont(game.Resources, EzBundledFontPaths.HARMONY_SYMBOL_VF);
                symbol.AddInstance("Regular", "HMSymbol-Regular");
                symbol.AddInstance("Bold", "HMSymbol-Bold");
            }
            catch (Exception ex)
            {
                Logger.Log($"Bundled HMSymbolVF skipped ({EzBundledFontPaths.HARMONY_SYMBOL_VF}): {ex.Message}", Ez2ConfigManager.LOGGER_NAME);
            }
        }

        private static void registerBundledItalicVariants(OsuGameBase game, OutlineFontStore sans)
        {
            string? path = game.MaterializeBundledFontToCache(EzBundledFontPaths.HARMONY_SANS_SC);

            if (path == null)
                return;

            EzSystemFontFaceInfo info = EzSystemFontFaceInfoReader.Read(path, faceIndex: 0);

            if (!info.SupportsItalic)
                return;

            foreach (string root in new[] { EzUiFontIds.BUNDLED_UI_DEFAULT, EzUiFontIds.BUNDLED_TITLE_ALTERNATE, EzUiFontIds.BUNDLED_NUMERIC })
            {
                addItalicVariant(sans, info, root, FontWeight.Light);
                addItalicVariant(sans, info, root, FontWeight.Regular);
                addItalicVariant(sans, info, root, FontWeight.Medium);
                addItalicVariant(sans, info, root, FontWeight.SemiBold);
                addItalicVariant(sans, info, root, FontWeight.Bold);
                addItalicVariant(sans, info, root, FontWeight.Black);
            }
        }

        private static void addItalicVariant(OutlineFontStore store, EzSystemFontFaceInfo info, string rootLookupId, FontWeight weight)
        {
            string lookup = EzSystemFontVariantRegistry.GetLookupId(rootLookupId, weight, italic: true);
            FontVariation variation = info.CreateVariation((int)weight, italic: true);
            store.AddInstance(variation, lookup);
        }

        private static void registerUiRole(OutlineFontStore store, string rootLookupId)
        {
            addNamedInstance(store, rootLookupId, FontWeight.Light, "Light");
            addNamedInstance(store, rootLookupId, FontWeight.Regular, "Regular");
            addNamedInstance(store, rootLookupId, FontWeight.Medium, "Medium");
            addNamedInstance(store, rootLookupId, FontWeight.SemiBold, "SemiBold");
            addNamedInstance(store, rootLookupId, FontWeight.Bold, "Bold");
        }

        private static void registerNumericRole(OutlineFontStore store, string rootLookupId)
        {
            addNamedInstance(store, rootLookupId, FontWeight.Light, "Light");
            addNamedInstance(store, rootLookupId, FontWeight.Regular, "Regular");
            addNamedInstance(store, rootLookupId, FontWeight.Medium, "Medium");
            addNamedInstance(store, rootLookupId, FontWeight.Bold, "Bold");
            addNamedInstance(store, rootLookupId, FontWeight.Black, "Black");
        }

        private static void addNamedInstance(OutlineFontStore store, string rootLookupId, FontWeight weight, string namedInstance)
        {
            string lookup = EzSystemFontVariantRegistry.GetLookupId(rootLookupId, weight, italic: false);
            store.AddInstance(namedInstance, lookup);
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