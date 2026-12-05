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
    }
}
