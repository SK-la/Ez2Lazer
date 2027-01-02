// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Skinning;
using osu.Game.Storyboards;
using FileInfo = System.IO.FileInfo;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// A WorkingBeatmap that loads directly from BMS files on disk,
    /// without importing into the osu! database.
    /// </summary>
    public class BMSWorkingBeatmap : WorkingBeatmap, IPreviewAudioEventProvider
    {
        private readonly string bmsFilePath;
        private readonly AudioManager audioManager;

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

        /// <summary>
        /// The single selected asset source for this chart. A null provider means the chart is loaded from its local folder.
        /// </summary>
        public IBmsChartResourceProvider? ResourceProvider { get; }

        /// <summary>
        /// The library source that owns this working beatmap. Resource and audio resolution stay strictly within this source.
        /// </summary>
        public BmsLibrarySource LibrarySource { get; }

        public BmsKeySoundManager? KeySoundManager { get; private set; }

        /// <summary>
        /// Fixed 1-based #RANDOM branch choices for this working beatmap instance.
        /// Captured on first decode when not supplied upfront so preview and gameplay stay consistent.
        /// </summary>
        public IReadOnlyList<int>? SelectedRandoms { get; private set; }

        /// <summary>
        /// Fixes the #RANDOM branch selection used when decoding this working beatmap.
        /// Must be called before <see cref="GetBeatmap"/> caches a decoded chart, or resets the cached beatmap when changed.
        /// </summary>
        public void SetSelectedRandoms(IReadOnlyList<int>? selectedRandoms)
        {
            SelectedRandoms = selectedRandoms?.ToArray();
            cachedBeatmap = null;
        }

        /// <summary>
        /// Prepares external folder samples before preview or gameplay (no IO after this).
        /// </summary>
        /// <remarks>
        /// The background BGM timeline is installed even when keySound preloading is disabled: it is
        /// plain chart metadata, and without it <see cref="UI.BmsPlayer"/>-driven BGM stays silent while
        /// note keySounds still resolve lazily through the skin.
        /// </remarks>
        public void PrepareAudio(bool preloadKeySounds = true)
        {
            KeySoundManager ??= new BmsKeySoundManager(audioManager, FolderPath, ResourceProvider);

            if (Beatmap is BMSBeatmap bmsBeatmap)
            {
                if (preloadKeySounds)
                    KeySoundManager.Prepare(bmsBeatmap.HitObjects, bmsBeatmap.BackgroundSoundEvents);
                else
                    KeySoundManager.EnsureBackgroundSoundEvents(bmsBeatmap.BackgroundSoundEvents);
            }

            BmsRuntimeAudioContext.RegisterKeySoundManager(KeySoundManager);
        }

        public IEnumerable<PreviewAudioEvent> GetPreviewAudioEvents(IBeatmap beatmap)
        {
            PrepareAudio(preloadKeySounds: false);

            var events = new List<PreviewAudioEvent>();

            foreach (HitObject hitObject in beatmap.HitObjects)
                addHitObjectPreviewEvents(hitObject, events);

            if (Beatmap is BMSBeatmap bmsBeatmap)
            {
                foreach (BmsBackgroundSoundEvent backgroundSound in bmsBeatmap.BackgroundSoundEvents)
                {
                    if (!string.IsNullOrEmpty(backgroundSound.Filename))
                    {
                        var sampleInfo = new ConvertHitObjectParser.FileHitSampleInfo(backgroundSound.Filename, 100);
                        events.Add(new PreviewAudioEvent(backgroundSound.Time, sampleInfo, PreviewAudioVolume.Unadjusted, 1));
                    }
                }
            }

            return events;
        }

        public bool TryResolvePreviewSample(ISampleInfo sampleInfo, out ISample? sample)
        {
            if (sampleInfo is ConvertHitObjectParser.FileHitSampleInfo fileSample)
            {
                PrepareAudio(preloadKeySounds: false);
                sample = KeySoundManager?.GetPreparedSample(fileSample.Filename);
                return true;
            }

            sample = null;
            return false;
        }

        private static void addHitObjectPreviewEvents(HitObject hitObject, ICollection<PreviewAudioEvent> events)
        {
            IEnumerable<HitSampleInfo> samples = hitObject.Samples;

            if (hitObject is IBmsKeySoundProvider keySoundProvider && keySoundProvider.KeySoundSamples.Count > 0)
                samples = keySoundProvider.KeySoundSamples;
            else if (hitObject.AuxiliarySamples.Count > 0)
                samples = hitObject.AuxiliarySamples;

            ISampleInfo[] sampleInfos = samples.OfType<ConvertHitObjectParser.FileHitSampleInfo>().Cast<ISampleInfo>().ToArray();

            if (sampleInfos.Length > 0)
                events.Add(new PreviewAudioEvent(hitObject.StartTime, sampleInfos, PreviewAudioVolume.Unadjusted, 1));

            foreach (HitObject nestedHitObject in hitObject.NestedHitObjects)
                addHitObjectPreviewEvents(nestedHitObject, events);
        }

        /// <summary>
        /// Construct a working beatmap directly from a BMS file on disk.
        /// </summary>
        /// <param name="bmsFilePath">Absolute path to the .bms / .bme / .bml / .pms chart.</param>
        /// <param name="audioManager">Audio manager (mandatory; required for keySound playback).</param>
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
            ResourceProvider = resourceProvider;
            LibrarySource = resourceProvider != null || BackbeatVirtualLibrary.IsBackbeatBeatmap(BeatmapInfo)
                ? BmsLibrarySource.Backbeat
                : BmsLibrarySource.Local;

            if (chartDescription != null && string.IsNullOrWhiteSpace(BeatmapInfo.Metadata.Title))
                BeatmapInfo.Metadata.Title = chartDescription;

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
                EndTimeObjectCount = chartCache?.EndTimeObjectCount ?? -1,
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

            foreach (string stem in stems)
            {
                foreach (string extension in BmsFileExtensions.IMAGE_EXTENSIONS)
                {
                    string[] files = Directory.GetFiles(folderPath, $"*{stem}*{extension}", SearchOption.TopDirectoryOnly);

                    if (files.Length > 0)
                        return Path.GetFileName(files[0]);
                }
            }

            return null;
        }

        /// <summary>
        /// Resolves the song-select background for a chart: declared <c>#STAGEFILE</c> / <c>#BACKBMP</c>, then folder fallbacks.
        /// </summary>
        public static string? ResolveChartBackgroundFile(string chartPath)
        {
            string folderPath = Path.GetDirectoryName(chartPath) ?? string.Empty;
            return ResolveBackgroundFile(folderPath, readDeclaredBackgroundFile(chartPath));
        }

        private static string? readDeclaredBackgroundFile(string chartPath)
        {
            if (string.IsNullOrWhiteSpace(chartPath) || !File.Exists(chartPath))
                return null;

            try
            {
                string? stageFile = null;
                string? backBmp = null;

                foreach (string rawLine in BmsChartTextEncoding.SplitLines(BmsChartTextEncoding.DecodeFile(chartPath)))
                {
                    string line = rawLine.Trim();

                    if (tryReadHeaderValue(line, "STAGEFILE", out string stageValue))
                        stageFile = stageValue.Replace('\\', '/');
                    else if (tryReadHeaderValue(line, "BACKBMP", out string backValue))
                        backBmp = backValue.Replace('\\', '/');
                }

                if (!string.IsNullOrEmpty(stageFile))
                    return stageFile;

                return string.IsNullOrEmpty(backBmp) ? null : backBmp;
            }
            catch
            {
                return null;
            }
        }

        private static bool tryReadHeaderValue(string line, string command, out string value)
        {
            value = string.Empty;

            if (line.Length <= command.Length + 2 || line[0] != '#')
                return false;

            if (string.Compare(line, 1, command, 0, command.Length, StringComparison.OrdinalIgnoreCase) != 0)
                return false;

            value = line.Substring(command.Length + 2).Trim();
            return value.Length > 0;
        }

        private string? resolveBackgroundFile(string? declaredFile)
        {
            if (ResourceProvider == null)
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
                using Stream stream = ResourceProvider?.OpenChartStream() ?? File.OpenRead(bmsFilePath);
                using var reader = new LineBufferedReader(stream);
                var decoder = new BMSBeatmapDecoder(isPms: false, selectedRandoms: SelectedRandoms).ConfigureForPath(bmsFilePath);
                var result = decoder.Decode(reader);

                if (result is BMSBeatmap bmsBeatmap)
                {
                    cachedBeatmap = bmsBeatmap;

                    if (SelectedRandoms == null && bmsBeatmap.ResolvedRandoms.Count > 0)
                        SelectedRandoms = bmsBeatmap.ResolvedRandoms.ToArray();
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

        public override Texture? GetBackground()
        {
            string? backgroundFile = BeatmapInfo.Metadata.BackgroundFile;

            if (ResourceProvider != null)
            {
                // Same candidate rules as local folders (#STAGEFILE/#BACKBMP, then stage/bg names, extension
                // fallback and #BANNER), resolved against the provider's files and loaded via the same texture store.
                try
                {
                    backgroundFile = BmsArtworkResolver.ResolveStageBackground(ResourceProvider, null) ?? backgroundFile;

                    if (string.IsNullOrWhiteSpace(backgroundFile))
                        return null;

                    return localBackgroundStore?.Get(backgroundFile.Replace('\\', '/'));
                }
                catch
                {
                    return null;
                }
            }

            if (localBackgroundStore == null)
                return null;

            // GetBackground may run before chart metadata has been parsed.
            {
                _ = GetBeatmap();
                backgroundFile = BeatmapInfo.Metadata.BackgroundFile;
            }

            backgroundFile = resolveBackgroundFile(backgroundFile);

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
            // BMS doesn't have a main track - keySounds ARE the track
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
            KeySoundManager ??= new BmsKeySoundManager(audioManager, FolderPath, ResourceProvider);
            return new BMSExternalSampleSkin(new BMSSkin(KeySoundManager), KeySoundManager);
        }

        public override Stream? GetStream(string storagePath)
        {
            if (LibrarySource == BmsLibrarySource.Backbeat)
                return ResourceProvider?.OpenStream(storagePath);

            return new BmsFolderChartResourceProvider(bmsFilePath).OpenStream(storagePath);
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

                foreach (string extension in BmsFileExtensions.AUDIO_EXTENSIONS)
                {
                    string candidate = Path.Combine(folderPath, directory, baseName + extension);

                    if (File.Exists(candidate))
                        return candidate;
                }
            }

            foreach (string extension in BmsFileExtensions.FOLDER_AUDIO_SEARCH_PATTERNS)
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
