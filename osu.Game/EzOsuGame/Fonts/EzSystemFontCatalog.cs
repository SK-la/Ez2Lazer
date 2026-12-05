// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using osu.Framework;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Text;
using osu.Game.EzOsuGame.Configuration;

namespace osu.Game.EzOsuGame.Fonts
{
    /// <summary>
    /// Enumerates installed outline fonts from <see cref="EzSystemFontInstallPaths"/>.
    /// System emoji listing / auto-detect lives in the Emoji partial; probes use <see cref="EzSystemEmojiFace"/>.
    /// </summary>
    public static partial class EzSystemFontCatalog
    {
        public const string NONE_OPTION = "";

        private static readonly Lock cache_lock = new Lock();
        private static IReadOnlyList<EzSystemFontEntry>? cached;
        public static IReadOnlyList<EzSystemFontEntry>? CachedEmoji;
        private static bool styleCatalogLoaded;

        private static readonly Dictionary<string, EzSystemFontEntry?> resolved_families = new Dictionary<string, EzSystemFontEntry?>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, IReadOnlyList<EzSystemFontStyleFace>> resolved_style_faces =
            new Dictionary<string, IReadOnlyList<EzSystemFontStyleFace>>(StringComparer.OrdinalIgnoreCase);

        private static Storage? nameCacheStorage;
        private static EzSystemFontNameCache? nameCache;
        private static bool nameCacheLoaded;

        /// <summary>
        /// Enables persistence of resolved family names under the given storage. Without it every scan reads
        /// every installed font through FreeType.
        /// </summary>
        public static void AttachCache(Storage storage)
        {
            lock (cache_lock)
            {
                if (ReferenceEquals(nameCacheStorage, storage))
                    return;

                nameCacheStorage = storage;
                nameCache = null;
                nameCacheLoaded = false;
                resolved_families.Clear();
                resolved_style_faces.Clear();
                styleCatalogLoaded = false;
            }
        }

        private static EzSystemFontNameCache? getNameCache()
        {
            if (nameCacheStorage == null)
                return null;

            if (!nameCacheLoaded)
            {
                nameCache = EzSystemFontNameCache.Load(nameCacheStorage);
                nameCacheLoaded = true;
            }

            return nameCache;
        }

        /// <summary>
        /// Resolves a single configured family name without requiring the full installed-font catalog.
        /// A previously loaded catalog answers from memory; otherwise the persisted name map is consulted
        /// per font file, which costs one directory enumeration and no FreeType parse for unchanged files.
        /// </summary>
        /// <remarks>
        /// Startup only needs the handful of families named in config, so callers on the startup path should
        /// prefer this over <see cref="GetEntries"/>. Returns null when no installed face declares the family.
        /// Results are memoised, so repeated lookups of the same configured family do not re-enumerate;
        /// the memo is dropped together with <see cref="cached"/> by <see cref="AttachCache"/> and force refresh.
        /// </remarks>
        public static EzSystemFontEntry? TryResolveFamily(string? family)
        {
            if (string.IsNullOrWhiteSpace(family))
                return null;

            lock (cache_lock)
            {
                if (cached != null)
                    return findInOrdered(cached, family);

                if (resolved_families.TryGetValue(family, out var memoised))
                    return memoised;

                var result = resolveFamilyFromDisk(family);
                resolved_families[family] = result;
                return result;
            }
        }

        private static EzSystemFontEntry? resolveFamilyFromDisk(string family)
        {
            var cache = getNameCache();
            string? bestPath = null;
            int bestFaceIndex = 0;
            bool bestPreferred = false;
            var styleFaces = new List<EzSystemFontStyleFace>();
            var visitedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string directory in EzSystemFontInstallPaths.EnumerateFontDirectories())
            {
                if (!Directory.Exists(directory))
                    continue;

                IEnumerable<string> files;

                try
                {
                    var depth = RuntimeInfo.OS == RuntimeInfo.Platform.Windows
                        ? SearchOption.TopDirectoryOnly
                        : SearchOption.AllDirectories;

                    files = Directory.EnumerateFiles(directory, "*.*", depth).Where(isFontFile);
                }
                catch
                {
                    continue;
                }

                foreach (string file in files)
                {
                    if (!visitedPaths.Add(file))
                        continue;

                    try
                    {
                        var info = new FileInfo(file);
                        string resolved;

                        if (cache == null || !cache.TryGet(file, info.Length, info.LastWriteTimeUtc.Ticks, out resolved))
                        {
                            resolved = resolveFamilyName(file);
                            cache?.Store(file, info.Length, info.LastWriteTimeUtc.Ticks, resolved);
                        }

                        bool prefer = isPreferredStyleFile(file);
                        int faceCount = isFontCollection(file) ? EzSystemFontFaceInfoReader.GetFaceCount(file) : 1;

                        for (int faceIndex = 0; faceIndex < faceCount; faceIndex++)
                        {
                            string? faceFamily = faceIndex == 0 ? resolved : OutlineFont.TryGetFamilyName(file, faceIndex);

                            if (!string.Equals(faceFamily, family, StringComparison.OrdinalIgnoreCase))
                                continue;

                            var entry = new EzSystemFontEntry(family, family, file, faceIndex);
                            var faceInfo = EzSystemFontFaceInfoReader.Read(file, faceIndex);
                            styleFaces.Add(new EzSystemFontStyleFace(entry, faceInfo));

                            if (bestPath == null || (prefer && !bestPreferred))
                            {
                                bestPath = file;
                                bestFaceIndex = faceIndex;
                                bestPreferred = prefer;
                            }
                        }
                    }
                    catch
                    {
                        // Skip unreadable / broken fonts.
                    }
                }
            }

            cache?.Save();
            resolved_style_faces[family] = styleFaces;

            return bestPath == null ? null : new EzSystemFontEntry(family, family, bestPath, bestFaceIndex);
        }

        private static EzSystemFontEntry? findInOrdered(IReadOnlyList<EzSystemFontEntry> entries, string family)
        {
            foreach (var entry in entries)
            {
                if (string.Equals(entry.Family, family, StringComparison.OrdinalIgnoreCase))
                    return entry;
            }

            return null;
        }

        private static bool isFontFile(string path)
        {
            string ext = Path.GetExtension(path);

            return ext.Equals(".ttf", StringComparison.OrdinalIgnoreCase)
                   || ext.Equals(".otf", StringComparison.OrdinalIgnoreCase)
                   || ext.Equals(".ttc", StringComparison.OrdinalIgnoreCase);
        }

        private static bool isFontCollection(string path)
            => Path.GetExtension(path).Equals(".ttc", StringComparison.OrdinalIgnoreCase);

        public static IReadOnlyList<EzSystemFontEntry> GetEntries(bool forceRefresh = false)
        {
            lock (cache_lock)
            {
                if (cached != null && !forceRefresh)
                    return cached;

                if (forceRefresh)
                {
                    resolved_families.Clear();
                    resolved_style_faces.Clear();
                    styleCatalogLoaded = false;
                    CachedEmoji = null;
                }

                var byFamily = new Dictionary<string, EzSystemFontEntry>(StringComparer.OrdinalIgnoreCase);
                var cache = getNameCache();

                foreach (string directory in EzSystemFontInstallPaths.EnumerateFontDirectories())
                {
                    if (!Directory.Exists(directory))
                        continue;

                    IEnumerable<string> files;

                    try
                    {
                        // Windows Fonts is mostly flat; Linux/macOS trees nest under family dirs.
                        var depth = RuntimeInfo.OS == RuntimeInfo.Platform.Windows
                            ? SearchOption.TopDirectoryOnly
                            : SearchOption.AllDirectories;

                        files = Directory.EnumerateFiles(directory, "*.*", depth)
                                         .Where(f =>
                                         {
                                             string ext = Path.GetExtension(f);
                                             return ext.Equals(".ttf", StringComparison.OrdinalIgnoreCase)
                                                    || ext.Equals(".otf", StringComparison.OrdinalIgnoreCase)
                                                    || ext.Equals(".ttc", StringComparison.OrdinalIgnoreCase);
                                         });
                    }
                    catch (Exception ex)
                    {
                        Logger.Log($"EzSystemFontCatalog: cannot list {directory}: {ex.Message}", Ez2ConfigManager.LOGGER_NAME);
                        continue;
                    }

                    foreach (string file in files)
                    {
                        try
                        {
                            var info = new FileInfo(file);

                            string defaultFamily;

                            if (cache != null && cache.TryGet(file, info.Length, info.LastWriteTimeUtc.Ticks, out string cachedFamily))
                                defaultFamily = cachedFamily;
                            else
                            {
                                defaultFamily = resolveFamilyName(file);
                                cache?.Store(file, info.Length, info.LastWriteTimeUtc.Ticks, defaultFamily);
                            }

                            bool prefer = isPreferredStyleFile(file);
                            int faceCount = isFontCollection(file) ? EzSystemFontFaceInfoReader.GetFaceCount(file) : 1;

                            for (int faceIndex = 0; faceIndex < faceCount; faceIndex++)
                            {
                                string? family = faceIndex == 0 ? defaultFamily : OutlineFont.TryGetFamilyName(file, faceIndex);

                                if (string.IsNullOrWhiteSpace(family) || isPlaceholderFamilyName(family))
                                    continue;

                                if (!byFamily.TryGetValue(family, out var existing) || prefer && !isPreferredStyleFile(existing.Path))
                                    byFamily[family] = new EzSystemFontEntry(family, family, file, faceIndex);
                            }
                        }
                        catch
                        {
                            // Skip unreadable / broken fonts.
                        }
                    }
                }

                cache?.Save();

                cached = byFamily.Values
                                 .OrderBy(e => e.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                                 .ToList();

                return cached;
            }
        }

        public static IReadOnlyList<EzSystemFontStyleFace> GetStyleFaces(string? family)
        {
            if (string.IsNullOrWhiteSpace(family) || TryResolveFamily(family) == null)
                return Array.Empty<EzSystemFontStyleFace>();

            lock (cache_lock)
            {
                if (!resolved_style_faces.TryGetValue(family, out var faces))
                {
                    if (styleCatalogLoaded)
                        return Array.Empty<EzSystemFontStyleFace>();

                    resolved_style_faces[family] = faces = scanStyleFaces(family);
                }

                return faces;
            }
        }

        /// <summary>Scans and caches style faces for all installed families.</summary>
        public static void PreloadStyleCatalog()
        {
            lock (cache_lock)
            {
                if (styleCatalogLoaded)
                    return;

                foreach (KeyValuePair<string, IReadOnlyList<EzSystemFontStyleFace>> entry in scanAllStyleFaces())
                    resolved_style_faces[entry.Key] = entry.Value;

                styleCatalogLoaded = true;
            }
        }

        public static EzSystemFontStyleFace? FindStyleFace(string? family, double weight, bool italic)
        {
            var faces = GetStyleFaces(family);

            if (faces.Count == 0)
                return null;

            var variable = faces.FirstOrDefault(face => face.Info.IsVariable
                                                        && (italic ? face.Info.SupportsItalic : face.Info.SupportsUpright)
                                                        && (!face.Info.HasWeightAxis || weight <= face.Info.WeightDefault || face.Info.SupportsBold)
                                                        && (!(weight >= 700 && italic) || face.Info.SupportsBoldItalic));

            if (variable.Info.IsVariable)
                return variable;

            var matchingStatic = faces.Where(face => face.Info.IsItalic == italic);

            if (!matchingStatic.Any())
                return null;

            return matchingStatic.MinBy(face => Math.Abs(face.Info.WeightClass - weight));
        }

        private static IReadOnlyList<EzSystemFontStyleFace> scanStyleFaces(string family)
        {
            var faces = new List<EzSystemFontStyleFace>();
            var cache = getNameCache();
            var visitedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string directory in EzSystemFontInstallPaths.EnumerateFontDirectories())
            {
                if (!Directory.Exists(directory))
                    continue;

                IEnumerable<string> files;

                try
                {
                    var depth = RuntimeInfo.OS == RuntimeInfo.Platform.Windows
                        ? SearchOption.TopDirectoryOnly
                        : SearchOption.AllDirectories;

                    files = Directory.EnumerateFiles(directory, "*.*", depth).Where(isFontFile);
                }
                catch
                {
                    continue;
                }

                foreach (string file in files)
                {
                    if (!visitedPaths.Add(file))
                        continue;

                    try
                    {
                        var fileInfo = new FileInfo(file);
                        string resolvedFamily;

                        if (cache == null || !cache.TryGet(file, fileInfo.Length, fileInfo.LastWriteTimeUtc.Ticks, out resolvedFamily))
                        {
                            resolvedFamily = resolveFamilyName(file);
                            cache?.Store(file, fileInfo.Length, fileInfo.LastWriteTimeUtc.Ticks, resolvedFamily);
                        }

                        int faceCount = isFontCollection(file) ? EzSystemFontFaceInfoReader.GetFaceCount(file) : 1;

                        for (int faceIndex = 0; faceIndex < faceCount; faceIndex++)
                        {
                            string? faceFamily = faceIndex == 0 ? resolvedFamily : OutlineFont.TryGetFamilyName(file, faceIndex);

                            if (!string.Equals(faceFamily, family, StringComparison.OrdinalIgnoreCase))
                                continue;

                            faces.Add(new EzSystemFontStyleFace(
                                new EzSystemFontEntry(family, family, file, faceIndex),
                                EzSystemFontFaceInfoReader.Read(file, faceIndex)));
                        }
                    }
                    catch
                    {
                        // Skip unreadable or unsupported font faces.
                    }
                }
            }

            cache?.Save();
            return faces;
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<EzSystemFontStyleFace>> scanAllStyleFaces()
        {
            var facesByFamily = new Dictionary<string, List<EzSystemFontStyleFace>>(StringComparer.OrdinalIgnoreCase);
            var cache = getNameCache();
            var visitedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string directory in EzSystemFontInstallPaths.EnumerateFontDirectories())
            {
                if (!Directory.Exists(directory))
                    continue;

                IEnumerable<string> files;

                try
                {
                    var depth = RuntimeInfo.OS == RuntimeInfo.Platform.Windows
                        ? SearchOption.TopDirectoryOnly
                        : SearchOption.AllDirectories;

                    files = Directory.EnumerateFiles(directory, "*.*", depth).Where(isFontFile);
                }
                catch
                {
                    continue;
                }

                foreach (string file in files)
                {
                    if (!visitedPaths.Add(file))
                        continue;

                    try
                    {
                        var fileInfo = new FileInfo(file);
                        string resolvedFamily;

                        if (cache == null || !cache.TryGet(file, fileInfo.Length, fileInfo.LastWriteTimeUtc.Ticks, out resolvedFamily))
                        {
                            resolvedFamily = resolveFamilyName(file);
                            cache?.Store(file, fileInfo.Length, fileInfo.LastWriteTimeUtc.Ticks, resolvedFamily);
                        }

                        int faceCount = isFontCollection(file) ? EzSystemFontFaceInfoReader.GetFaceCount(file) : 1;

                        for (int faceIndex = 0; faceIndex < faceCount; faceIndex++)
                        {
                            string? family = faceIndex == 0 ? resolvedFamily : OutlineFont.TryGetFamilyName(file, faceIndex);

                            if (string.IsNullOrWhiteSpace(family))
                                continue;

                            var entry = new EzSystemFontEntry(family, family, file, faceIndex);
                            var styleFace = new EzSystemFontStyleFace(entry, EzSystemFontFaceInfoReader.Read(file, faceIndex));

                            if (!facesByFamily.TryGetValue(family, out var faces))
                                facesByFamily[family] = faces = new List<EzSystemFontStyleFace>();

                            faces.Add(styleFace);
                        }
                    }
                    catch
                    {
                        // Skip unreadable or unsupported font faces.
                    }
                }
            }

            cache?.Save();

            var result = new Dictionary<string, IReadOnlyList<EzSystemFontStyleFace>>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, List<EzSystemFontStyleFace>> pair in facesByFamily)
                result[pair.Key] = pair.Value;

            return result;
        }

        private static string resolveFamilyName(string file)
        {
            string? family = OutlineFont.TryGetFamilyName(file, 0);

            if (string.IsNullOrWhiteSpace(family) || isPlaceholderFamilyName(family))
                family = Path.GetFileNameWithoutExtension(file);

            return family;
        }

        public static EzSystemFontEntry? FindByFamily(string? family)
        {
            if (string.IsNullOrWhiteSpace(family))
                return null;

            foreach (var entry in GetEntries())
            {
                if (string.Equals(entry.Family, family, StringComparison.OrdinalIgnoreCase))
                    return entry;
            }

            foreach (var entry in GetEmojiEntries())
            {
                if (string.Equals(entry.Family, family, StringComparison.OrdinalIgnoreCase))
                    return entry;
            }

            return null;
        }

        private static bool isPlaceholderFamilyName(string name)
        {
            foreach (char c in name)
            {
                if (c != '?')
                    return false;
            }

            return name.Length > 0;
        }

        private static bool isPreferredStyleFile(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);

            return name.Contains("Regular", StringComparison.OrdinalIgnoreCase)
                   || name.Contains("正常", StringComparison.OrdinalIgnoreCase)
                   || name.EndsWith("Reg", StringComparison.OrdinalIgnoreCase);
        }
    }

    public readonly record struct EzSystemFontEntry(string Family, string DisplayName, string Path, int FaceIndex);

    public readonly record struct EzSystemFontStyleFace(EzSystemFontEntry Entry, EzSystemFontFaceInfo Info);
}
