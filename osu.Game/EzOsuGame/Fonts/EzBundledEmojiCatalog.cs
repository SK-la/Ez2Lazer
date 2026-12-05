// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
using osu.Game.Resources;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Packaged emoji faces included in font settings only when they load through the UI outline path.
    /// </summary>
    internal static class EzBundledEmojiCatalog
    {
        private static readonly string[] emoji_assets =
        {
            EzBundledFontPaths.HMOS_EMOJI_COMPAT,
            EzBundledFontPaths.HMOS_EMOJI_FLAGS,
        };

        public static void AppendEntries(IDictionary<string, EzSystemFontEntry> byFamily, Storage storage)
        {
            ArgumentNullException.ThrowIfNull(byFamily);
            ArgumentNullException.ThrowIfNull(storage);

            var resources = new DllResourceStore(OsuResources.ResourceAssembly);

            foreach (string assetName in emoji_assets)
            {
                var entry = tryCreateBundledEntry(resources, storage, assetName);

                if (entry != null)
                    byFamily.TryAdd(entry.Value.Family, entry.Value);
            }
        }

        private static EzSystemFontEntry? tryCreateBundledEntry(IResourceStore<byte[]> resources, Storage storage, string assetName)
        {
            using Stream? stream = openResourceFontStream(resources, assetName);

            if (stream == null)
                return null;

            string? cachedPath = materializeToCache(storage, assetName, stream);

            if (cachedPath == null)
                return null;

            return EzSystemEmojiFace.TryCreateListEntry(cachedPath, faceIndex: 0, getDisplayName(assetName));
        }

        private static Stream? openResourceFontStream(IResourceStore<byte[]> resources, string assetName)
        {
            foreach (string ext in new[] { ".ttf", ".otf", ".ttc", ".woff", string.Empty })
            {
                Stream? stream = resources.GetStream(assetName + ext);

                if (stream != null)
                    return stream;
            }

            return null;
        }

        private static string? materializeToCache(Storage storage, string assetName, Stream source)
        {
            string fileName = $"{Path.GetFileName(assetName)}.ttf";
            string relative = Path.Combine("cache", "bundled-fonts", fileName);
            string fullPath = storage.GetFullPath(relative);

            try
            {
                string? directory = Path.GetDirectoryName(fullPath);

                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                if (!File.Exists(fullPath) || new FileInfo(fullPath).Length != source.Length)
                {
                    long originalPosition = source.CanSeek ? source.Position : 0;
                    string tmp = fullPath + ".tmp";

                    using (var file = File.Create(tmp))
                        source.CopyTo(file);

                    File.Move(tmp, fullPath, overwrite: true);

                    if (source.CanSeek)
                        source.Position = originalPosition;
                }

                return fullPath;
            }
            catch
            {
                return null;
            }
        }

        private static string getDisplayName(string assetName)
        {
            string key = Path.GetFileName(assetName);

            return key switch
            {
                "HMOSColorEmojiCompat" => "HarmonyOS Color Emoji (随包)",
                "HMOSColorEmojiFlags" => "HarmonyOS Color Emoji Flags (随包)",
                _ => key,
            };
        }
    }
}
