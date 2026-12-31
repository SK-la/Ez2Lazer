// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps.Persistence
{
    /// <summary>
    /// Canonical folder identifiers stored in the library index so folder lookups are plain B-Tree index operations.
    /// </summary>
    internal static class BmsFolderKeys
    {
        /// <summary>
        /// Normalises separators to '/' and removes trailing separators, preserving the original casing for display.
        /// </summary>
        public static string NormaliseFolderPath(string path)
            => path.Replace('\\', '/').TrimEnd('/');

        /// <summary>
        /// Canonical, case-insensitive key of a folder path.
        /// </summary>
        public static string CreateFolderKey(string path)
            => NormaliseFolderPath(path).ToLowerInvariant();

        /// <summary>
        /// Canonical key of the parent folder, or an empty string when the folder has no parent.
        /// </summary>
        public static string GetParentKey(string folderKey)
        {
            int slash = folderKey.LastIndexOf('/');

            if (slash < 0)
                return string.Empty;

            // Keep the leading separator of UNC-style paths ("//server") instead of producing an empty parent.
            if (slash == 0)
                return folderKey.Length > 1 && folderKey[1] == '/' ? "/" : string.Empty;

            string parent = folderKey[..slash];

            if (parent.Length > 0 && parent.All(c => c == '/'))
                return "/";

            return parent.TrimEnd('/');
        }

        /// <summary>
        /// Display path (with '/' separators) of the parent folder.
        /// </summary>
        public static string GetParentPath(string normalisedPath)
        {
            int slash = normalisedPath.LastIndexOf('/');

            if (slash < 0)
                return string.Empty;

            if (slash == 0)
                return normalisedPath.Length > 1 && normalisedPath[1] == '/' ? "/" : string.Empty;

            string parent = normalisedPath[..slash];

            if (parent.Length > 0 && parent.All(c => c == '/'))
                return "/";

            return parent.TrimEnd('/');
        }

        /// <summary>
        /// Display name of a normalised folder path.
        /// </summary>
        public static string GetFolderName(string normalisedPath)
        {
            int slash = normalisedPath.LastIndexOf('/');
            return slash < 0 ? normalisedPath : normalisedPath[(slash + 1)..];
        }
    }
}
