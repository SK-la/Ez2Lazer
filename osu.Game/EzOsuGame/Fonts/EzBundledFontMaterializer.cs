// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;

namespace osu.Game.EzOsuGame.Fonts
{
    internal static class EzBundledFontMaterializer
    {
        public static Stream? OpenResourceFontStream(IResourceStore<byte[]> resources, string assetName)
        {
            foreach (string ext in new[] { ".ttf", ".otf", ".ttc", ".woff", string.Empty })
            {
                Stream? stream = resources.GetStream(assetName + ext);

                if (stream != null)
                    return stream;
            }

            return null;
        }

        public static string? MaterializeToCache(Storage storage, IResourceStore<byte[]> resources, string assetName)
        {
            using Stream? source = OpenResourceFontStream(resources, assetName);

            if (source == null)
                return null;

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
    }
}
