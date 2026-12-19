// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.Objects;
using osu.Game.Skinning;
using osu.Game.Storyboards;
using FileInfo = System.IO.FileInfo;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// A WorkingBeatmap that loads directly from BMS files on disk,
    /// without importing into the osu! database.
    /// </summary>
    public class BMSWorkingBeatmap : WorkingBeatmap
    {
        private readonly string bmsFilePath;
        private readonly AudioManager audioManager;
        private readonly BMSChartCache? chartCache;
        private readonly IBmsChartResourceProvider? resourceProvider;

        /// <summary>
        /// Per-instance texture store rooted at <see cref="FolderPath"/>. Each chart owns its own cache so
        /// folders that share a filename (e.g. every chart having a "bg.png") never collide on the global
        /// <c>TextureStore</c>'s key-by-filename cache.
        /// </summary>
        private readonly LargeTextureStore? localBackgroundStore;

        private BMSBeatmap? cachedBeatmap;

        /// <summary>
        /// Gets the folder path containing the BMS file.
        /// </summary>
        public string FolderPath { get; }

        public BmsKeysoundManager? KeysoundManager { get; private set; }

        /// <summary>
        /// Prepares external folder samples before preview or gameplay (no IO after this).
        /// </summary>
        /// <remarks>
        /// The background BGM timeline is installed even when keysound preloading is disabled: it is
        /// plain chart metadata, and without it <see cref="UI.BmsPlayer"/>-driven BGM stays silent while
        /// note keysounds still resolve lazily through the skin.
        /// </remarks>
        public void PrepareAudio(bool preloadKeysounds = true)
        {
            KeysoundManager ??= new BmsKeysoundManager(audioManager, FolderPath, resourceProvider);

            if (Beatmap is BMSBeatmap bmsBeatmap)
            {
                if (preloadKeysounds)
                    KeysoundManager.Prepare(bmsBeatmap.HitObjects, bmsBeatmap.BackgroundSoundEvents);
                else
                    KeysoundManager.EnsureBackgroundSoundEvents(bmsBeatmap.BackgroundSoundEvents);
            }

            BmsRuntimeAudioContext.RegisterKeysoundManager(KeysoundManager);
        }

        /// <summary>
        /// Construct a working beatmap directly from a BMS file on disk.
        /// </summary>
        /// <param name="bmsFilePath">Absolute path to the .bms / .bme / .bml / .pms chart.</param>
        /// <param name="audioManager">Audio manager (mandatory; required for keysound playback).</param>
        /// <param name="renderer">Optional renderer; required to load backgrounds. Pass null if backgrounds aren't needed (e.g. in headless tests).</param>
        /// <param name="chartCache">Optional pre-parsed cache of chart metadata.</param>
        /// <param name="beatmapInfoOverride">
        /// Optional <see cref="BeatmapInfo"/> to use instead of the one synthesised from <paramref name="bmsFilePath"/>.
        /// Pass a detached copy of the realm-managed BeatmapInfo for the chart so downstream consumers
        /// (FooterButtonOptions etc.) can look it up by <see cref="BeatmapInfo.ID"/>.
        /// </param>
        public BMSWorkingBeatmap(
            string bmsFilePath,
            AudioManager audioManager,
            IRenderer? renderer = null,
            BMSChartCache? chartCache = null,
            BeatmapInfo? beatmapInfoOverride = null)
            : this(bmsFilePath, audioManager, renderer, chartCache, beatmapInfoOverride, null, null)
        {
        }

        public BMSWorkingBeatmap(
            string bmsFilePath,
            AudioManager audioManager,
            IRenderer? renderer,
            BMSChartCache? chartCache,
            BeatmapInfo? beatmapInfoOverride,
            IBmsChartResourceProvider? resourceProvider,
            string? chartDescription)
            : base(beatmapInfoOverride ?? createBeatmapInfo(bmsFilePath, chartCache), audioManager)
        {
            this.bmsFilePath = bmsFilePath;
            FolderPath = Path.GetDirectoryName(bmsFilePath) ?? string.Empty;
            this.audioManager = audioManager;
            this.chartCache = chartCache;
            this.resourceProvider = resourceProvider;

            if (chartDescription != null)
            {
                BeatmapInfo.Metadata.Title = chartDescription;
                BeatmapInfo.Metadata.Artist = "Backbeat";
                BeatmapInfo.DifficultyName = Path.GetFileNameWithoutExtension(bmsFilePath);
            }

            if (renderer != null && resourceProvider != null)
            {
                var loader = new TextureLoaderStore(new BmsProviderResourceStore(resourceProvider));
                localBackgroundStore = new LargeTextureStore(renderer, loader);
            }
            else if (renderer != null && Directory.Exists(FolderPath))
            {
                // Build a per-chart store rather than calling textures.AddTextureSource on the shared
                // global TextureStore. The global cache keys by filename only, so multiple BMS folders
                // each containing "bg.png" would all return the first cached texture → all charts ended
                // up showing the same background.
                var storage = new NativeStorage(FolderPath);
                var loader = new TextureLoaderStore(new StorageBackedResourceStore(storage));
                localBackgroundStore = new LargeTextureStore(renderer, loader);
            }
        }

        /// <summary>
        /// Create a BeatmapInfo from BMS file path (minimal info for display).
        /// Full parsing happens in GetBeatmap().
        /// </summary>
        private static BeatmapInfo createBeatmapInfo(string bmsFilePath, BMSChartCache? chartCache)
        {
            var fileInfo = new FileInfo(bmsFilePath);

            string? title = chartCache?.Title;
            if (string.IsNullOrWhiteSpace(title))
                title = fileInfo.Name;

            string? artist = chartCache?.Artist;
            if (string.IsNullOrWhiteSpace(artist))
                artist = "BMS";

            string? difficultyName = chartCache?.SubTitle;
            if (string.IsNullOrWhiteSpace(difficultyName))
                difficultyName = Path.GetFileNameWithoutExtension(bmsFilePath);

            var beatmapInfo = new BeatmapInfo(new BMSRuleset().RulesetInfo)
            {
                ID = BmsChartIdentity.CreateBeatmapId(bmsFilePath),
                Metadata = new BeatmapMetadata
                {
                    Title = title,
                    Artist = artist,
                    Source = "BMS Import",
                    AudioFile = sanitiseAudioReference(chartCache?.PreviewFile ?? chartCache?.AudioFile, chartCache?.FolderPath ?? fileInfo.DirectoryName) ?? string.Empty,
                },
                DifficultyName = difficultyName,
                Difficulty = new BeatmapDifficulty
                {
                    CircleSize = chartCache?.KeyCount ?? 7,
                },
                BPM = chartCache?.Bpm ?? 0,
                Length = chartCache?.Duration ?? 0,
                MD5Hash = chartCache?.Md5Hash ?? string.Empty,
                Hash = File.Exists(bmsFilePath) ? BmsContentHash.ComputeFile(bmsFilePath).PreferredScoreHash : chartCache?.Md5Hash ?? string.Empty,
                TotalObjectCount = chartCache?.TotalNotes ?? -1,
                EndTimeObjectCount = chartCache?.TotalNotes ?? -1,
                BeatmapSet = new BeatmapSetInfo
                {
                    OnlineID = -1,
                },
            };

            if (chartCache != null)
            {
                beatmapInfo.Metadata.PreviewTime = chartCache.PreviewTime;
                beatmapInfo.Metadata.BackgroundFile = string.Empty;
            }

            return beatmapInfo;
        }

        private static string? sanitiseAudioReference(string? raw, string? baseFolder)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            string trimmed = raw.Trim();
            trimmed = trimmed.Replace('\\', '/');

            if (!Path.IsPathRooted(trimmed))
                return trimmed;

            if (!string.IsNullOrWhiteSpace(baseFolder))
            {
                try
                {
                    string fullBase = Path.GetFullPath(baseFolder);
                    string fullPath = Path.GetFullPath(trimmed);
                    string relative = Path.GetRelativePath(fullBase, fullPath);

                    if (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative))
                        return relative.Replace('\\', '/');
                }
                catch
                {
                    // Fall back to file name below.
                }
            }

            return Path.GetFileName(trimmed);
        }

        private static readonly string[] background_stems = { "stagefile", "stage", "bg", "backbmp", "back" };
        private static readonly string[] background_extensions = { ".png", ".jpg", ".jpeg", ".bmp" };

        public static string? ResolveBackgroundFile(string folderPath, string? declaredFile)
        {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
                return null;

            if (!string.IsNullOrWhiteSpace(declaredFile))
            {
                string trimmed = declaredFile.Trim().Replace('\\', '/');
                string combined = Path.Combine(folderPath, trimmed);

                if (File.Exists(combined))
                    return trimmed;

                string fileName = Path.GetFileName(trimmed);

                if (!string.IsNullOrEmpty(fileName) && File.Exists(Path.Combine(folderPath, fileName)))
                    return fileName;
            }

            string? best = null;
            int bestRank = int.MaxValue;

            try
            {
                foreach (string path in Directory.EnumerateFiles(folderPath, "*", SearchOption.TopDirectoryOnly))
                {
                    string fileName = Path.GetFileName(path);

                    if (!tryRankBackgroundFileName(fileName, out int rank))
                        continue;

                    if (rank < bestRank || (rank == bestRank && string.CompareOrdinal(fileName, best) < 0))
                    {
                        bestRank = rank;
                        best = fileName;
                    }
                }
            }
            catch
            {
                return best;
            }

            return best;
        }

        /// <summary>
        /// Resolves a background image from a virtual asset path list using the same declared-file and
        /// stage/bg fallback rules as a local chart folder.
        /// </summary>
        public static string? ResolveBackgroundFile(IReadOnlyCollection<string> assetPaths, string? declaredFile)
        {
            if (assetPaths.Count == 0)
                return null;

            if (!string.IsNullOrWhiteSpace(declaredFile))
            {
                string trimmed = declaredFile.Trim().Replace('\\', '/');

                foreach (string path in assetPaths)
                {
                    if (path.Replace('\\', '/').Equals(trimmed, StringComparison.OrdinalIgnoreCase))
                        return path;
                }

                string declaredName = fileNameOfNormalizedPath(trimmed);

                if (!string.IsNullOrEmpty(declaredName))
                {
                    foreach (string path in assetPaths)
                    {
                        string normalized = path.Replace('\\', '/');

                        // Local folder lookup only tries the declared basename at the top level.
                        if (isTopLevelPath(normalized) && fileNameOfNormalizedPath(normalized).Equals(declaredName, StringComparison.OrdinalIgnoreCase))
                            return path;
                    }
                }
            }

            string? best = null;
            int bestRank = int.MaxValue;

            foreach (string path in assetPaths)
            {
                string normalized = path.Replace('\\', '/');

                // Local folder fallback scans the chart folder top level only.
                if (!isTopLevelPath(normalized))
                    continue;

                string fileName = fileNameOfNormalizedPath(normalized);

                if (!tryRankBackgroundFileName(fileName, out int rank))
                    continue;

                if (rank < bestRank || (rank == bestRank && string.CompareOrdinal(normalized, best) < 0))
                {
                    bestRank = rank;
                    best = path;
                }
            }

            return best;
        }

        private static bool isTopLevelPath(string normalizedPath) => !normalizedPath.Contains('/');

        private static string fileNameOfNormalizedPath(string normalizedPath)
        {
            int separator = normalizedPath.LastIndexOf('/');
            return separator < 0 ? normalizedPath : normalizedPath.Substring(separator + 1);
        }

        private static bool tryRankBackgroundFileName(string fileName, out int rank)
        {
            rank = 0;
            string extension = Path.GetExtension(fileName);
            int extensionIndex = Array.FindIndex(background_extensions, candidate => candidate.Equals(extension, StringComparison.OrdinalIgnoreCase));

            if (extensionIndex < 0)
                return false;

            string stem = Path.GetFileNameWithoutExtension(fileName);
            int stemIndex = Array.FindIndex(background_stems, candidate => stem.Contains(candidate, StringComparison.OrdinalIgnoreCase));

            if (stemIndex < 0)
                return false;

            rank = stemIndex * background_extensions.Length + extensionIndex;
            return true;
        }

        /// <summary>
        /// Reads only the stage/back background header from a chart stream, without decoding notes or building the beatmap.
        /// </summary>
        public static string? ReadBackgroundFile(Stream chartStream)
        {
            using var reader = new LineBufferedReader(chartStream);
            return ReadBackgroundFile(BmsChartTextEncoding.ReadLines(reader));
        }

        private static string? ReadBackgroundFile(IEnumerable<string> lines)
        {
            string stageFile = string.Empty;

            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();

                if (line.Length == 0 || line.StartsWith('*') || !line.StartsWith('#'))
                    continue;

                int spaceIndex = line.IndexOfAny(new[] { ' ', '\t' }, 1);

                if (spaceIndex <= 1)
                    continue;

                string header = line.Substring(1, spaceIndex - 1).Trim();
                string value = line.Substring(spaceIndex + 1).Trim();

                if (header.Equals("STAGEFILE", StringComparison.OrdinalIgnoreCase))
                    stageFile = value;
                else if (header.Equals("BACKBMP", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(stageFile))
                    stageFile = value;
            }

            return string.IsNullOrEmpty(stageFile) ? null : stageFile;
        }

        private string? readChartBackgroundFile()
        {
            try
            {
                string? backgroundFile;

                if (resourceProvider != null)
                {
                    byte[] bytes = readProviderChartBytes(resourceProvider);
                    IReadOnlyCollection<string>? assetPaths = resourceProvider is IBmsChartAssetIndex assetIndex ? assetIndex.AssetPaths : null;
                    string text = BmsChartTextEncoding.DecodeBytesWithAssetReferences(bytes, assetPaths);
                    backgroundFile = ReadBackgroundFile(BmsChartTextEncoding.SplitLines(text));
                }
                else
                {
                    using Stream stream = File.OpenRead(bmsFilePath);
                    backgroundFile = ReadBackgroundFile(stream);
                }

                if (!string.IsNullOrEmpty(backgroundFile))
                    BeatmapInfo.Metadata.BackgroundFile = backgroundFile;

                return backgroundFile;
            }
            catch
            {
                return null;
            }
        }

        private static byte[] readProviderChartBytes(IBmsChartResourceProvider provider)
        {
            if (provider is BackbeatBmsChart backbeatChart)
                return backbeatChart.ChartData.ToArray();

            using Stream stream = provider.OpenChartStream();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }

        private string? resolveBackgroundFile(string? declaredFile)
        {
            if (resourceProvider == null)
                return ResolveBackgroundFile(FolderPath, declaredFile);

            if (!string.IsNullOrWhiteSpace(declaredFile))
                return declaredFile.Trim().Replace('\\', '/');

            return null;
        }

        protected override IBeatmap GetBeatmap()
        {
            if (cachedBeatmap != null)
                return cachedBeatmap;

            try
            {
                var decoder = new BMSBeatmapDecoder();
                BMSBeatmap? decoded;

                if (resourceProvider != null)
                {
                    byte[] bytes = readProviderChartBytes(resourceProvider);
                    IReadOnlyCollection<string>? assetPaths = resourceProvider is IBmsChartAssetIndex assetIndex ? assetIndex.AssetPaths : null;
                    string text = BmsChartTextEncoding.DecodeBytesWithAssetReferences(bytes, assetPaths);
                    var beatmap = new BMSBeatmap();
                    decoder.ParseLines(BmsChartTextEncoding.SplitLines(text), beatmap);
                    decoded = beatmap;
                }
                else
                {
                    using Stream stream = File.OpenRead(bmsFilePath);
                    using var reader = new LineBufferedReader(stream);
                    decoded = decoder.Decode(reader) as BMSBeatmap;
                }

                if (decoded != null)
                {
                    cachedBeatmap = decoded;
                    // Update BeatmapInfo with parsed metadata
                    BeatmapInfo.Ruleset = cachedBeatmap.BeatmapInfo.Ruleset;
                    BeatmapInfo.Metadata.Title = cachedBeatmap.BeatmapInfo.Metadata.Title;
                    BeatmapInfo.Metadata.Artist = cachedBeatmap.BeatmapInfo.Metadata.Artist;
                    BeatmapInfo.Metadata.Source = "BMS Import";
                    BeatmapInfo.Metadata.AudioFile = sanitiseAudioReference(cachedBeatmap.BeatmapInfo.Metadata.AudioFile, FolderPath) ?? string.Empty;
                    BeatmapInfo.Metadata.BackgroundFile = cachedBeatmap.BeatmapInfo.Metadata.BackgroundFile;
                    BeatmapInfo.Metadata.PreviewTime = cachedBeatmap.BeatmapInfo.Metadata.PreviewTime;
                    BeatmapInfo.DifficultyName = cachedBeatmap.BeatmapInfo.DifficultyName;
                    BeatmapInfo.Difficulty = cachedBeatmap.BeatmapInfo.Difficulty.Clone();
                    BeatmapInfo.BPM = cachedBeatmap.BeatmapInfo.BPM;
                }
                else
                {
                    cachedBeatmap = new BMSBeatmap();
                }

                return cachedBeatmap;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to parse BMS file: {bmsFilePath}");
                return new BMSBeatmap();
            }
        }

        public BmsBackgroundTextureSource? GetBackgroundSource()
        {
            string? backgroundFile = BeatmapInfo.Metadata.BackgroundFile;

            if (resourceProvider != null)
            {
                if (localBackgroundStore == null)
                    return null;

                if (string.IsNullOrEmpty(backgroundFile))
                    backgroundFile = readChartBackgroundFile();

                if (resourceProvider is IBmsChartAssetIndex assetIndex)
                {
                    string? resolved = ResolveBackgroundFile(assetIndex.AssetPaths, backgroundFile);

                    if (string.IsNullOrWhiteSpace(resolved))
                        return null;

                    return new BmsBackgroundTextureSource(localBackgroundStore, resolved.Replace('\\', '/'));
                }

                if (!string.IsNullOrWhiteSpace(backgroundFile))
                    return new BmsBackgroundTextureSource(localBackgroundStore, backgroundFile.Trim().Replace('\\', '/'));

                return null;
            }

            if (localBackgroundStore == null)
                return null;

            // GetBackground may run before chart metadata has been parsed; only the header matters here.
            if (string.IsNullOrEmpty(backgroundFile))
                backgroundFile = readChartBackgroundFile();

            backgroundFile = resolveBackgroundFile(backgroundFile);

            if (string.IsNullOrEmpty(backgroundFile))
                return null;

            return new BmsBackgroundTextureSource(localBackgroundStore, backgroundFile);
        }

        public override Texture? GetBackground()
        {
            BmsBackgroundTextureSource? source = GetBackgroundSource();
            Texture? texture = source?.Prepare();

            if (texture == null && source != null)
                Logger.Log($"BMS background not found: {source.Key}", LoggingTarget.Runtime, LogLevel.Debug);

            return texture;
        }

        protected override Track GetBeatmapTrack()
        {
            // BMS doesn't have a main track - keysounds ARE the track
            // We need to create a virtual track of the appropriate length
            var beatmap = GetBeatmap();
            double length = 0;

            if (beatmap.HitObjects.Count > 0)
            {
                var lastObject = beatmap.HitObjects.MaxBy(h => h.GetEndTime());
                if (lastObject != null)
                    length = lastObject.GetEndTime() + 2000; // Add 2 seconds padding
            }

            return audioManager.Tracks.GetVirtual(Math.Max(length, 60000));
        }

        protected override Storyboard GetStoryboard()
        {
            var storyboard = base.GetStoryboard();

            if (GetBeatmap() is not BMSBeatmap beatmap || beatmap.BackgroundSoundEvents.Count == 0)
                return storyboard;

            BmsStoryboardPreviewAugment.Augment(storyboard, beatmap.BackgroundSoundEvents);
            return storyboard;
        }

        protected override ISkin GetSkin()
        {
            KeysoundManager ??= new BmsKeysoundManager(audioManager, FolderPath, resourceProvider);
            return new BMSSkin(KeysoundManager);
        }

        public override Stream? GetStream(string storagePath)
        {
            if (resourceProvider != null)
                return resourceProvider.OpenStream(storagePath);

            string fullPath = Path.Combine(FolderPath, storagePath);
            if (File.Exists(fullPath))
                return File.OpenRead(fullPath);

            return null;
        }

        internal static string? ResolveAudioPath(string folderPath, string? relativePath)
        {
            if (!string.IsNullOrWhiteSpace(relativePath))
            {
                string normalisedRelativePath = relativePath.Replace('/', Path.DirectorySeparatorChar);
                string directPath = Path.Combine(folderPath, normalisedRelativePath);

                if (File.Exists(directPath))
                    return directPath;

                string directory = Path.GetDirectoryName(normalisedRelativePath) ?? string.Empty;
                string baseName = Path.GetFileNameWithoutExtension(normalisedRelativePath);

                foreach (string extension in new[] { ".wav", ".ogg", ".mp3", ".flac" })
                {
                    string candidate = Path.Combine(folderPath, directory, baseName + extension);

                    if (File.Exists(candidate))
                        return candidate;
                }
            }

            foreach (string extension in new[] { "*.ogg", "*.mp3", "*.wav", "*.flac" })
            {
                string? fallback = Directory.GetFiles(folderPath, extension, SearchOption.TopDirectoryOnly)
                                            .OrderBy(static path => path, StringComparer.OrdinalIgnoreCase)
                                            .FirstOrDefault();

                if (fallback != null)
                    return fallback;
            }

            return null;
        }
    }
}
