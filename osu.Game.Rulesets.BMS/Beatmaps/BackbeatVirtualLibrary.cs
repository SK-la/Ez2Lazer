// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Security.Cryptography;
using System.Text;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ExternalLibraries;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Virtual identity and content-root layout for Backbeat charts projected into the normal library.
    /// The root is a stable path under EzBMS, but no files are written there; resource reads are served
    /// by <see cref="Audio.BackbeatExternalResourceSource"/>.
    /// </summary>
    public static class BackbeatVirtualLibrary
    {
        public const string VIRTUAL_DIRECTORY_NAME = "backbeat-virtual";

        public static string GetRootDirectory(Storage storage)
            => Path.Combine(BmsStoragePaths.GetStorageRootPath(storage), VIRTUAL_DIRECTORY_NAME);

        public static string GetContentRoot(Storage storage, string bundleId)
            => Path.Combine(GetRootDirectory(storage), bundleId);

        public static bool TryGetBundleId(BeatmapSetInfo? beatmapSet, out string bundleId)
        {
            bundleId = string.Empty;

            return beatmapSet != null && TryGetBundleId(beatmapSet.ExternalContentRoot, out bundleId);
        }

        public static bool TryGetBundleId(string? contentRoot, out string bundleId)
        {
            bundleId = string.Empty;

            if (string.IsNullOrWhiteSpace(contentRoot))
                return false;

            try
            {
                string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(contentRoot));
                string directory = Path.GetFileName(Path.GetDirectoryName(full) ?? string.Empty);
                string name = Path.GetFileName(full);

                if (!string.Equals(directory, VIRTUAL_DIRECTORY_NAME, StringComparison.Ordinal))
                    return false;

                if (!isBundleId(name))
                    return false;

                bundleId = name;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string GetChartFilename(string bundleId, string extension)
        {
            string normalisedExtension = extension.Trim().TrimStart('.').ToLowerInvariant();
            return string.IsNullOrEmpty(normalisedExtension) ? bundleId : $"{bundleId}.{normalisedExtension}";
        }

        public static string GetVirtualChartPath(string bundleId, string extension)
            => Path.Combine(VIRTUAL_DIRECTORY_NAME, GetChartFilename(bundleId, extension));

        public static Guid CreateSetId(string bundleId) => createId("set:", bundleId);

        public static Guid CreateBeatmapId(string bundleId) => createId("chart:", bundleId);

        public static string CreateSetHash(Storage storage, string bundleId)
            => ExternalBeatmapPathEncoding.Encode(GetContentRoot(storage, bundleId));

        private static bool isBundleId(string value)
            => value.Length == 66
               && value.StartsWith("b-", StringComparison.Ordinal)
               && value.AsSpan(2).IndexOfAnyExcept("0123456789abcdef".AsSpan()) < 0;

        private static Guid createId(string prefix, string bundleId)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(prefix + bundleId));
            return new Guid(hash.AsSpan(0, 16));
        }
    }
}
