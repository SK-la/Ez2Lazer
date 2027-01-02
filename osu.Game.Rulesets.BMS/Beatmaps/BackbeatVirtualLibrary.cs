// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Security.Cryptography;
using System.Text;
using osu.Framework.Platform;
using osu.Game.Beatmaps;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>Deterministic identity helpers for standalone Backbeat beatmaps.</summary>
    public static class BackbeatVirtualLibrary
    {
        public const string VIRTUAL_DIRECTORY_NAME = "backbeat-virtual";
        public const string BUNDLE_ID_PREFIX = "b-";
        public const string SCORE_HASH_TAG_MARKER = "scorehashv1";
        private const string bundle_tag_prefix = "backbeat-bundle:";

        public static string GetRootDirectory(Storage storage) => Path.Combine(BmsStoragePaths.GetStorageRootPath(storage), VIRTUAL_DIRECTORY_NAME);
        public static string GetContentRoot(Storage storage, string bundleId) => Path.Combine(GetRootDirectory(storage), bundleId);

        public static bool IsBackbeatBeatmap(BeatmapInfo? beatmap)
            => TryGetBundleId(beatmap, out _);

        public static bool TryGetBundleId(BeatmapInfo? beatmap, out string bundleId)
        {
            bundleId = string.Empty;
            if (beatmap == null)
                return false;

            // Scan the tag list in place: this runs for every beatmap during library cleanup and selection filtering,
            // so splitting the string into an array per row would allocate heavily.
            ReadOnlySpan<char> remaining = beatmap.Metadata.Tags.AsSpan();

            while (!remaining.IsEmpty)
            {
                int separator = remaining.IndexOf(' ');
                ReadOnlySpan<char> token = separator < 0 ? remaining : remaining[..separator];

                if (token.StartsWith(bundle_tag_prefix, StringComparison.Ordinal)
                    && tryValidateBundleId(token[bundle_tag_prefix.Length..], out bundleId))
                    return true;

                if (separator < 0)
                    break;

                remaining = remaining[(separator + 1)..];
            }

            if (beatmap.BeatmapSet != null && TryGetBundleId(beatmap.BeatmapSet, out bundleId))
                return true;

            return false;
        }

        /// <summary>
        /// Uses the same leading <c>bms keyN</c> + feature tag convention as locally imported charts,
        /// plus the <c>backbeat-bundle:</c> identity marker that distinguishes Backbeat entries.
        /// </summary>
        public static string CreateTag(string bundleId, int keyCount, string? marker, string? featureTags = null)
            => $"bms key{Math.Max(1, keyCount)} {bundle_tag_prefix}{bundleId}"
               + (string.IsNullOrWhiteSpace(featureTags) ? string.Empty : $" {featureTags}")
               + (marker == null ? string.Empty : $" {marker}");

        // Retained for callers/tests from the pre-standalone implementation; no synchronizer path creates sets.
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
                if (!string.Equals(directory, VIRTUAL_DIRECTORY_NAME, StringComparison.Ordinal) || !tryValidateBundleId(name, out bundleId))
                    return false;

                return true;
            }
            catch { return false; }
        }

        public static string GetChartFilename(string bundleId, string extension)
        {
            string normalisedExtension = extension.Trim().TrimStart('.').ToLowerInvariant();
            return string.IsNullOrEmpty(normalisedExtension) ? bundleId : $"{bundleId}.{normalisedExtension}";
        }

        public static string GetVirtualChartPath(string bundleId, string extension) => Path.Combine(VIRTUAL_DIRECTORY_NAME, GetChartFilename(bundleId, extension));
        public static Guid CreateSetId(string bundleId) => createId("set:", bundleId);
        public static Guid CreateBeatmapId(string bundleId) => createId("chart:", bundleId);
        public static string CreateSetHash(Storage storage, string bundleId) => GetContentRoot(storage, bundleId);

        private static bool tryValidateBundleId(string? value, out string bundleId)
            => tryValidateBundleId(value.AsSpan(), out bundleId);

        private static bool tryValidateBundleId(ReadOnlySpan<char> value, out string bundleId)
        {
            bundleId = string.Empty;
            if (value.Length != 66 || !value.StartsWith(BUNDLE_ID_PREFIX, StringComparison.Ordinal) || value[2..].IndexOfAnyExcept("0123456789abcdef".AsSpan()) >= 0)
                return false;

            bundleId = value.ToString();
            return true;
        }

        private static Guid createId(string prefix, string bundleId)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(prefix + bundleId));
            return new Guid(hash.AsSpan(0, 16));
        }
    }
}
