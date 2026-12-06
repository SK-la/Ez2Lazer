// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using osu.Framework.IO.Stores;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Synchronous probe for faces that can be rasterized through <see cref="OutlineGlyphStore"/> at UI resolution.
    /// </summary>
    internal static class EzOutlineFontProbe
    {
        public static bool CanLoadFromFile(string path, int faceIndex = 0)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;

            try
            {
                using var store = new OutlineGlyphStore(path, "__ez_outline_probe__", faceIndex);
                store.LoadFontAsync().GetAwaiter().GetResult();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool CanLoadFromResources(IResourceStore<byte[]> store, string assetName)
        {
            try
            {
                using var probe = new OutlineGlyphStore(store, assetName);
                probe.LoadFontAsync().GetAwaiter().GetResult();
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Load plus at least one probe emoji must resolve through <see cref="OutlineGlyphStore.Get(int)"/> without throwing.
        /// Catches CBDT / broken colour faces that only fail once emoji glyphs are touched.
        /// </summary>
        public static bool CanRenderProbeEmojiFromFile(string path, int faceIndex = 0)
            => canRenderProbeEmoji(() =>
            {
                var store = new OutlineGlyphStore(path, "__ez_emoji_raster_probe__", faceIndex);
                store.LoadFontAsync().GetAwaiter().GetResult();
                return store;
            });

        public static bool CanRenderProbeEmojiFromResources(IResourceStore<byte[]> store, string assetName)
            => canRenderProbeEmoji(() =>
            {
                var glyphStore = new OutlineGlyphStore(store, assetName);
                glyphStore.LoadFontAsync().GetAwaiter().GetResult();
                return glyphStore;
            });

        private static bool canRenderProbeEmoji(Func<OutlineGlyphStore> createStore)
        {
            OutlineGlyphStore? glyphStore = null;

            try
            {
                glyphStore = createStore();

                foreach (int codepoint in EzSystemEmojiFace.PROBE_CODEPOINTS)
                {
                    try
                    {
                        if (glyphStore.Get(codepoint) != null)
                            return true;
                    }
                    catch
                    {
                        return false;
                    }
                }

                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                glyphStore?.Dispose();
            }
        }
    }
}
