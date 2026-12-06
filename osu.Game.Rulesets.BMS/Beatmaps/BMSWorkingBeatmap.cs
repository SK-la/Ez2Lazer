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
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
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
        private readonly BmsChartSourceReference sourceReference;
        private readonly BmsBackbeatStoreRepository? backbeatRepository;
        private readonly BmsBackbeatResourceStore? backbeatResourceStore;
        private readonly AudioManager audioManager;
        private readonly BMSChartCache? chartCache;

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
        public void PrepareAudio(bool preloadKeysounds = true)
        {
            KeysoundManager ??= createKeysoundManager();
            BmsRuntimeAudioContext.RegisterKeysoundManager(KeysoundManager);

            if (!preloadKeysounds || KeysoundManager.IsPrepared)
                return;

            if (Beatmap is BMSBeatmap bmsBeatmap)
                KeysoundManager.Prepare(bmsBeatmap.HitObjects, bmsBeatmap.BackgroundSoundEvents);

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
            : base(beatmapInfoOverride ?? createBeatmapInfo(bmsFilePath, chartCache), audioManager)
        {
            this.bmsFilePath = bmsFilePath;
            sourceReference = BmsChartSourceReference.ForFile(bmsFilePath);
            FolderPath = Path.GetDirectoryName(bmsFilePath) ?? string.Empty;
            this.audioManager = audioManager;
            this.chartCache = chartCache;

            if (renderer != null && Directory.Exists(FolderPath))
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

        internal BMSWorkingBeatmap(
            BmsChartSourceReference sourceReference,
            BmsBackbeatStoreRepository backbeatRepository,
            AudioManager audioManager,
            IRenderer? renderer = null,
            BMSChartCache? chartCache = null,
            BeatmapInfo? beatmapInfoOverride = null)
            : base(beatmapInfoOverride ?? createBeatmapInfo(sourceReference, chartCache), audioManager)
        {
            if (sourceReference.Kind != BmsChartSourceKind.Backbeat)
                throw new ArgumentException("A Backbeat source reference is required.", nameof(sourceReference));

            this.sourceReference = sourceReference;
            this.backbeatRepository = backbeatRepository;
            this.audioManager = audioManager;
            this.chartCache = chartCache;
            bmsFilePath = string.Empty;
            FolderPath = string.Empty;
            backbeatResourceStore = new BmsBackbeatResourceStore(backbeatRepository, sourceReference.BundleId!);

            if (renderer != null)
            {
                var loader = new TextureLoaderStore(backbeatResourceStore);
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
                Hash = chartCache?.Md5Hash ?? string.Empty,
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

        private static BeatmapInfo createBeatmapInfo(BmsChartSourceReference sourceReference, BMSChartCache? chartCache)
        {
            if (sourceReference.Kind == BmsChartSourceKind.File)
                return createBeatmapInfo(sourceReference.ChartPath!, chartCache);

            var beatmapInfo = new BeatmapInfo(new BMSRuleset().RulesetInfo)
            {
                ID = sourceReference.BeatmapId,
                Hash = sourceReference.ScoreHash,
                MD5Hash = sourceReference.ScoreHash,
                Metadata = new BeatmapMetadata
                {
                    Title = chartCache?.Title ?? sourceReference.FileName ?? "BMS",
                    Artist = chartCache?.Artist ?? string.Empty,
                    Source = "Backbeat",
                    AudioFile = chartCache?.PreviewFile ?? chartCache?.AudioFile ?? string.Empty,
                },
                DifficultyName = chartCache?.SubTitle ?? sourceReference.FileName ?? "BMS",
                Difficulty = new BeatmapDifficulty
                {
                    CircleSize = chartCache?.KeyCount > 0 ? chartCache.KeyCount : 7,
                },
                BPM = chartCache?.Bpm ?? 0,
                Length = chartCache?.Duration ?? 0,
                TotalObjectCount = chartCache?.TotalNotes ?? -1,
                EndTimeObjectCount = chartCache?.LongNoteCount ?? chartCache?.TotalNotes ?? -1,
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

            string[] stems = { "stagefile", "stage", "bg", "backbmp", "back" };
            string[] extensions = { ".png", ".jpg", ".jpeg", ".bmp" };

            foreach (string stem in stems)
            {
                foreach (string extension in extensions)
                {
                    string[] files = Directory.GetFiles(folderPath, $"*{stem}*{extension}", SearchOption.TopDirectoryOnly);

                    if (files.Length > 0)
                        return Path.GetFileName(files[0]);
                }
            }

            return null;
        }

        protected override IBeatmap GetBeatmap()
        {
            if (cachedBeatmap != null)
                return cachedBeatmap;

            try
            {
                using Stream stream = sourceReference.Kind == BmsChartSourceKind.Backbeat
                    ? backbeatRepository!.OpenChart(sourceReference.BundleId!)
                    : File.OpenRead(bmsFilePath);
                using var reader = new LineBufferedReader(stream);
                var decoder = new BMSBeatmapDecoder();
                var result = decoder.Decode(reader);

                if (result is BMSBeatmap bmsBeatmap)
                {
                    cachedBeatmap = bmsBeatmap;
                    // Update BeatmapInfo with parsed metadata
                    BeatmapInfo.Ruleset = cachedBeatmap.BeatmapInfo.Ruleset;
                    BeatmapInfo.Metadata.Title = cachedBeatmap.BeatmapInfo.Metadata.Title;
                    BeatmapInfo.Metadata.Artist = cachedBeatmap.BeatmapInfo.Metadata.Artist;
                    BeatmapInfo.Metadata.Source = sourceReference.Kind == BmsChartSourceKind.Backbeat ? "Backbeat" : "BMS Import";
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
                Logger.Error(ex, $"Failed to parse BMS chart: {sourceReference.Key}");

                if (sourceReference.Kind == BmsChartSourceKind.Backbeat)
                    throw;

                return new BMSBeatmap();
            }
        }

        public override Texture? GetBackground()
        {
            if (localBackgroundStore == null)
                return null;

            // GetBackground() may run before GetBeatmap() has populated Metadata.BackgroundFile from the parsed
            // chart, so eagerly trigger one chart parse to learn the actual filename.
            string? backgroundFile = BeatmapInfo.Metadata.BackgroundFile;

            if (string.IsNullOrEmpty(backgroundFile))
            {
                _ = GetBeatmap();
                backgroundFile = BeatmapInfo.Metadata.BackgroundFile;
            }

            backgroundFile = backbeatResourceStore?.ResolveBackground(backgroundFile)
                             ?? ResolveBackgroundFile(FolderPath, backgroundFile);

            if (string.IsNullOrEmpty(backgroundFile))
                return null;

            var texture = localBackgroundStore.Get(backgroundFile);

            if (texture == null)
            {
                Logger.Log($"BMS background not found: {backgroundFile}", LoggingTarget.Runtime, LogLevel.Debug);
                return null;
            }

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
            KeysoundManager ??= createKeysoundManager();
            return new BMSSkin(KeysoundManager);
        }

        public override Stream? GetStream(string storagePath)
        {
            if (backbeatResourceStore != null)
                return backbeatResourceStore.GetStream(storagePath);

            // Try to load from the BMS folder
            string fullPath = Path.Combine(FolderPath, storagePath);
            if (File.Exists(fullPath))
                return File.OpenRead(fullPath);

            return null;
        }

        private BmsKeysoundManager createKeysoundManager()
        {
            if (backbeatResourceStore != null)
                return new BmsKeysoundManager(audioManager, backbeatResourceStore, backbeatResourceStore.ResolvePath);

            return new BmsKeysoundManager(audioManager, FolderPath);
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
