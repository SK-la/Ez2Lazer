// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Platform;
using osu.Game.Resources;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Packaged emoji faces exposed in font settings when they pass outline probes.
    /// </summary>
    internal static class EzBundledEmojiCatalog
    {
        public static void AppendEntries(IDictionary<string, EzSystemFontEntry> byFamily, Storage storage)
        {
            ArgumentNullException.ThrowIfNull(byFamily);
            ArgumentNullException.ThrowIfNull(storage);

            var resources = new osu.Framework.IO.Stores.DllResourceStore(OsuResources.ResourceAssembly);

            foreach (string assetName in EzBundledFontPaths.SETTINGS_EMOJI_ASSETS)
            {
                var entry = tryCreateBundledEntry(resources, storage, assetName);

                if (entry != null)
                    byFamily.TryAdd(entry.Value.Family, entry.Value);
            }
        }

        private static EzSystemFontEntry? tryCreateBundledEntry(osu.Framework.IO.Stores.IResourceStore<byte[]> resources, Storage storage, string assetName)
        {
            string? cachedPath = EzBundledFontMaterializer.MaterializeToCache(storage, resources, assetName);

            if (cachedPath == null)
                return null;

            return EzSystemEmojiFace.TryCreateListEntry(cachedPath, faceIndex: 0, getDisplayName(assetName));
        }

        private static string getDisplayName(string assetName)
        {
            string key = System.IO.Path.GetFileName(assetName);

            return key switch
            {
                "HMOSColorEmojiCompat" => "HarmonyOS Color Emoji (随包)",
                "HMOSColorEmojiFlags" => "HarmonyOS Color Emoji Flags (随包)",
                _ => key,
            };
        }
    }
}