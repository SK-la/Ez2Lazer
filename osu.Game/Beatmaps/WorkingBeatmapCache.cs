// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using JetBrains.Annotations;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Extensions;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Lists;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Statistics;
using osu.Game.Beatmaps.ExternalLibraries;
using osu.Game.Beatmaps.Formats;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.IO;
using osu.Game.Models;
using osu.Game.Skinning;
using osu.Game.Storyboards;

namespace osu.Game.Beatmaps
{
    public class WorkingBeatmapCache : IBeatmapResourceProvider, IWorkingBeatmapCache
    {
        private readonly WeakList<BeatmapManagerWorkingBeatmap> workingCache = new WeakList<BeatmapManagerWorkingBeatmap>();

        /// <summary>
        /// Beatmap files may specify this filename to denote that they don't have an audio track.
        /// </summary>
        private const string virtual_track_filename = @"virtual";

        /// <summary>
        /// A default representation of a WorkingBeatmap to use when no beatmap is available.
        /// </summary>
        public readonly WorkingBeatmap DefaultBeatmap;

        private readonly AudioManager audioManager;
        private readonly IResourceStore<byte[]> resources;
        private readonly LargeTextureStore largeTextureStore;
        private readonly LargeTextureStore beatmapPanelTextureStore;
        private readonly ITrackStore trackStore;
        private readonly IResourceStore<byte[]> files;
        private readonly RealmAccess realm;

        [CanBeNull]
        private readonly GameHost host;

        public WorkingBeatmapCache(ITrackStore trackStore, AudioManager audioManager, IResourceStore<byte[]> resources, IResourceStore<byte[]> files, WorkingBeatmap defaultBeatmap = null,
                                   GameHost host = null, RealmAccess realm = null)
        {
            DefaultBeatmap = defaultBeatmap;

            this.audioManager = audioManager;
            this.resources = resources;
            this.host = host;
            this.files = files;
            largeTextureStore = new LargeTextureStore(host?.Renderer ?? new DummyRenderer(), host?.CreateTextureLoaderStore(files));
            beatmapPanelTextureStore = new LargeTextureStore(host?.Renderer ?? new DummyRenderer(), new BeatmapPanelBackgroundTextureLoaderStore(host?.CreateTextureLoaderStore(files)));
            this.trackStore = trackStore;
            this.realm = realm;
        }

        public void Invalidate(BeatmapSetInfo info)
        {
            foreach (var b in info.Beatmaps)
                Invalidate(b);
        }

        public void Invalidate(BeatmapInfo info)
        {
            lock (workingCache)
            {
                var working = workingCache.FirstOrDefault(w => info.Equals(w.BeatmapInfo));

                if (working != null)
                {
                    Logger.Log($"Invalidating working beatmap cache for {info}");
                    workingCache.Remove(working);
                    OnInvalidated?.Invoke(working);
                }
            }
        }

        public event Action<WorkingBeatmap> OnInvalidated;

        internal WorkingBeatmap FindCached(BeatmapInfo beatmapInfo)
        {
            if (beatmapInfo == null || ReferenceEquals(beatmapInfo, DefaultBeatmap.BeatmapInfo))
                return null;

            lock (workingCache)
                return workingCache.FirstOrDefault(w => beatmapInfo.Equals(w.BeatmapInfo));
        }

        internal static void RefreshDetachedSetFromRealm(BeatmapSetInfo beatmapSet, RealmAccess realmAccess)
        {
            realmAccess?.Run(r =>
            {
                var freshSet = r.Find<BeatmapSetInfo>(beatmapSet.ID);

                if (freshSet == null)
                    return;

                beatmapSet.HostingKind = freshSet.HostingKind;
                beatmapSet.ExternalContentRoot = freshSet.ExternalContentRoot;
                beatmapSet.Hash = freshSet.Hash;

                // Carousel detach omits Files (see RealmObjectExtensions.beatmap_set_mapper).
                if (beatmapSet.Files.Count == 0 && freshSet.Files.Count > 0)
                {
                    foreach (var file in freshSet.Files)
                    {
                        if (beatmapSet.GetFile(file.Filename) != null)
                            continue;

                        beatmapSet.Files.Add(new RealmNamedFileUsage(new RealmFile { Hash = file.File.Hash }, file.Filename));
                    }
                }
            });
        }

        public virtual WorkingBeatmap GetWorkingBeatmap([CanBeNull] BeatmapInfo beatmapInfo)
        {
            if (beatmapInfo == null || ReferenceEquals(beatmapInfo, DefaultBeatmap.BeatmapInfo))
                return DefaultBeatmap;

            lock (workingCache)
            {
                var working = workingCache.FirstOrDefault(w => beatmapInfo.Equals(w.BeatmapInfo));

                if (working != null)
                    return working;

                beatmapInfo = beatmapInfo.Detach();

                // If this ever gets hit, a request has arrived with an outdated BeatmapInfo.
                // An outdated BeatmapInfo may contain a reference to a previous version of the beatmap's files on disk.
                Debug.Assert(confirmFileHashIsUpToDate(beatmapInfo), "working beatmap returned with outdated path");

                workingCache.Add(working = new BeatmapManagerWorkingBeatmap(beatmapInfo, this));

                // best effort; may be higher than expected.
                GlobalStatistics.Get<int>("Beatmaps", $"Cached {nameof(WorkingBeatmap)}s").Value = workingCache.Count();

                return working;
            }
        }

        private bool confirmFileHashIsUpToDate(BeatmapInfo beatmapInfo)
        {
            string refetchPath = realm.Run(r => r.Find<BeatmapInfo>(beatmapInfo.ID)?.File?.File.Hash);
            return refetchPath == null || refetchPath == beatmapInfo.File?.File.Hash;
        }

        #region IResourceStorageProvider

        TextureStore IBeatmapResourceProvider.LargeTextureStore => largeTextureStore;
        TextureStore IBeatmapResourceProvider.BeatmapPanelTextureStore => beatmapPanelTextureStore;
        ITrackStore IBeatmapResourceProvider.Tracks => trackStore;
        IRenderer IStorageResourceProvider.Renderer => host?.Renderer ?? new DummyRenderer();
        AudioManager IStorageResourceProvider.AudioManager => audioManager;
        RealmAccess IStorageResourceProvider.RealmAccess => realm;
        IResourceStore<byte[]> IStorageResourceProvider.Files => files;
        IResourceStore<byte[]> IStorageResourceProvider.Resources => resources;
        IResourceStore<TextureUpload> IStorageResourceProvider.CreateTextureLoaderStore(IResourceStore<byte[]> underlyingStore) => host?.CreateTextureLoaderStore(underlyingStore);

        #endregion

        private class BeatmapManagerWorkingBeatmap : WorkingBeatmap
        {
            [NotNull]
            private readonly IBeatmapResourceProvider resources;

            private readonly IResourceStore<byte[]> beatmapFileStore;
            private readonly bool beatmapFileStoreIsAuthoritative;

            /// <summary>
            /// Track store mounted on <see cref="beatmapFileStore"/> for externally hosted sets.
            /// Kept alive for the lifetime of this working beatmap so decoded tracks remain valid.
            /// </summary>
            private ITrackStore externalTrackStore;

            /// <summary>
            /// Texture store mounted on <see cref="beatmapFileStore"/> for externally hosted backgrounds.
            /// </summary>
            private LargeTextureStore externalTextureStore;

            public BeatmapManagerWorkingBeatmap(BeatmapInfo beatmapInfo, [NotNull] IBeatmapResourceProvider resources)
                : base(beatmapInfo, resources.AudioManager)
            {
                this.resources = resources;
                beatmapFileStore = createBeatmapFileStore(beatmapInfo, resources);
                beatmapFileStoreIsAuthoritative = beatmapFileStore is IAuthoritativeExternalBeatmapResourceStore;
            }

            private static IResourceStore<byte[]> createBeatmapFileStore(BeatmapInfo beatmapInfo, IBeatmapResourceProvider resources)
            {
                var beatmapSet = beatmapInfo.BeatmapSet;

                if (beatmapSet == null)
                    return resources.Files;

                RefreshDetachedSetFromRealm(beatmapSet, resources.RealmAccess);

                if (!ExternalBeatmapPathEncoding.TryResolveContentRoot(beatmapSet, out string contentRoot))
                {
                    if (ExternalBeatmapPathEncoding.IsExternalSetHash(beatmapSet.Hash))
                        ExternalBeatmapPathEncoding.TryPopulateExternalHosting(beatmapSet);

                    if (!ExternalBeatmapPathEncoding.TryResolveContentRoot(beatmapSet, out contentRoot))
                        return resources.Files;
                }

                IResourceStore<byte[]> virtualStore = ExternalBeatmapResourceSourceRegistry.TryCreateStore(contentRoot);

                if (virtualStore != null)
                    return virtualStore;

                return new ExternalBeatmapFileStore(contentRoot, ExternalBeatmapFileMappingsBuilder.Build(beatmapInfo, resources.RealmAccess));
            }

            protected override IBeatmap GetBeatmap()
            {
                if (BeatmapInfo.Path == null)
                    return new Beatmap { BeatmapInfo = BeatmapInfo };

                try
                {
                    string chartPath = BeatmapInfo.Path;
                    string fileStorePath = BeatmapSetInfo.GetPathForFile(chartPath);
                    var stream = openChartStream(chartPath, fileStorePath);

                    if (stream == null)
                    {
                        // Carousel prefetches many panels; external sets log at Debug to avoid spamming errors during scroll.
                        var logLevel = isExternalChartSet() ? LogLevel.Debug : LogLevel.Error;
                        Logger.Log($"Beatmap failed to load (file {chartPath} not found on disk at expected location {fileStorePath}).", level: logLevel);
                        return new Beatmap { BeatmapInfo = BeatmapInfo };
                    }

                    if (isExternalChartSet())
                        return decodeExternalBeatmap(stream);

                    string streamMD5 = stream.ComputeMD5Hash();
                    string streamSHA2 = stream.ComputeSHA2Hash();

                    if (streamMD5 != BeatmapInfo.MD5Hash)
                    {
                        Logger.Log($"Beatmap failed to load (file {BeatmapInfo.Path} does not have the expected hash).", level: LogLevel.Error);
                        return null;
                    }

                    using (var reader = new LineBufferedReader(stream))
                    {
                        var beatmap = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);

                        beatmap.BeatmapInfo.MD5Hash = streamMD5;
                        beatmap.BeatmapInfo.Hash = streamSHA2;
                        beatmap.BeatmapInfo.UpdateStatisticsFromBeatmap(beatmap);

                        return beatmap;
                    }
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Beatmap failed to load");
                    return null;
                }
            }

            private Stream openChartStream(string chartPath, string fileStorePath)
            {
                if (isExternalChartSet())
                {
                    if (!string.IsNullOrEmpty(fileStorePath))
                    {
                        var stream = GetStream(fileStorePath);

                        if (stream != null)
                            return stream;
                    }

                    return GetStream(chartPath);
                }

                if (!string.IsNullOrEmpty(fileStorePath))
                {
                    var stream = GetStream(fileStorePath);

                    if (stream != null)
                        return stream;
                }

                return GetStream(chartPath);
            }

            private bool isExternalChartSet()
                => BeatmapSetInfo.IsExternallyHosted || ExternalBeatmapPathEncoding.IsExternalSetHash(BeatmapSetInfo.Hash);

            private IBeatmap decodeExternalBeatmap(Stream stream)
            {
                using (var reader = new LineBufferedReader(stream))
                {
                    var beatmap = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
                    beatmap.BeatmapInfo = BeatmapInfo;
                    beatmap.BeatmapInfo.UpdateStatisticsFromBeatmap(beatmap);
                    return beatmap;
                }
            }

            public override Texture GetPanelBackground() => getBackgroundFromStore(resources.BeatmapPanelTextureStore);

            public override Texture GetBackground() => getBackgroundFromStore(resources.LargeTextureStore);

            private Texture getBackgroundFromStore(TextureStore store)
            {
                if (string.IsNullOrEmpty(Metadata?.BackgroundFile))
                    return null;

                try
                {
                    // External sets keep bytes on disk (RegisterExternalHash); global texture stores only see files/.
                    if (isExternalChartSet())
                    {
                        var externalTexture = tryGetExternalBackground(Metadata.BackgroundFile);

                        if (externalTexture != null)
                            return externalTexture;
                    }

                    if (beatmapFileStoreIsAuthoritative)
                        return null;

                    string fileStorePath = BeatmapSetInfo.GetPathForFile(Metadata.BackgroundFile);
                    var texture = store.Get(fileStorePath);

                    if (texture == null)
                    {
                        Logger.Log($"Beatmap background failed to load (file {Metadata.BackgroundFile} not found on disk at expected location {fileStorePath}).");
                        return null;
                    }

                    return texture;
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Background failed to load");
                    return null;
                }
            }

            private Texture tryGetExternalBackground(string backgroundFile)
            {
                var textureStore = getOrCreateExternalTextureStore();

                if (textureStore == null)
                    return null;

                string relative = backgroundFile.Replace('\\', '/');
                string fileStorePath = BeatmapSetInfo.GetPathForFile(backgroundFile);

                return textureStore.Get(relative)
                       ?? (!string.IsNullOrEmpty(fileStorePath) ? textureStore.Get(fileStorePath) : null)
                       ?? textureStore.Get(Path.GetFileName(relative));
            }

            private LargeTextureStore getOrCreateExternalTextureStore()
            {
                if (externalTextureStore != null)
                    return externalTextureStore;

                var loader = resources.CreateTextureLoaderStore(beatmapFileStore);

                if (loader == null)
                    return null;

                return externalTextureStore = new LargeTextureStore(resources.Renderer, loader);
            }

            protected override Track GetBeatmapTrack()
            {
                if (string.IsNullOrEmpty(Metadata?.AudioFile))
                    return null;

                if (Metadata.AudioFile == virtual_track_filename)
                    return null;

                try
                {
                    // External sets: mount content via beatmapFileStore (ExternalBeatmapFileStore), never Tracks.Get(absolutePath).
                    if (isExternalChartSet())
                    {
                        var externalTrack = tryGetExternalTrack(Metadata.AudioFile);

                        if (externalTrack != null)
                            return externalTrack;
                    }

                    if (beatmapFileStoreIsAuthoritative)
                        return null;

                    string fileStorePath = BeatmapSetInfo.GetPathForFile(Metadata.AudioFile);
                    var track = resources.Tracks.Get(fileStorePath);

                    if (track == null)
                    {
                        Logger.Log($"Beatmap failed to load (file {Metadata.AudioFile} not found on disk at expected location {fileStorePath}).", level: LogLevel.Error);
                        return null;
                    }

                    return track;
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Track failed to load");
                    return null;
                }
            }

            private Track tryGetExternalTrack(string audioFile)
            {
                var trackStore = getOrCreateExternalTrackStore();
                string relative = audioFile.Replace('\\', '/');
                string fileStorePath = BeatmapSetInfo.GetPathForFile(audioFile);

                return trackStore.Get(relative)
                       ?? (!string.IsNullOrEmpty(fileStorePath) ? trackStore.Get(fileStorePath) : null)
                       ?? trackStore.Get(Path.GetFileName(relative));
            }

            private ITrackStore getOrCreateExternalTrackStore()
            {
                if (externalTrackStore != null)
                    return externalTrackStore;

                if (resources.AudioManager != null)
                    return externalTrackStore = resources.AudioManager.GetTrackStore(beatmapFileStore);

                return externalTrackStore;
            }

            protected override Waveform GetWaveform()
            {
                if (string.IsNullOrEmpty(Metadata?.AudioFile))
                    return null;

                if (Metadata.AudioFile == virtual_track_filename)
                    return null;

                try
                {
                    string fileStorePath = BeatmapSetInfo.GetPathForFile(Metadata.AudioFile) ?? string.Empty;

                    var trackData = !string.IsNullOrEmpty(fileStorePath)
                        ? GetStream(fileStorePath)
                        : GetStream(Metadata.AudioFile);

                    if (trackData == null)
                    {
                        Logger.Log($"Beatmap waveform failed to load (file {Metadata.AudioFile} not found on disk at expected location {fileStorePath}).", level: LogLevel.Error);
                        return null;
                    }

                    return new Waveform(trackData);
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Waveform failed to load");
                    return null;
                }
            }

            protected override Storyboard GetStoryboard()
            {
                Storyboard storyboard;

                if (BeatmapInfo.Path == null)
                    return new Storyboard();

                try
                {
                    string fileStorePath = BeatmapSetInfo.GetPathForFile(BeatmapInfo.Path);
                    var beatmapFileStream = !string.IsNullOrEmpty(fileStorePath) ? GetStream(fileStorePath) : null;

                    if (beatmapFileStream == null)
                        return new Storyboard { BeatmapInfo = BeatmapInfo };

                    using (var reader = new LineBufferedReader(beatmapFileStream))
                    {
                        Decoder<Storyboard> decoder;

                        try
                        {
                            decoder = Decoder.GetDecoder<Storyboard>(reader);
                        }
                        catch (IOException)
                        {
                            // Non-osu chart files (e.g. BMS) have no storyboard section in osu format.
                            return new Storyboard { BeatmapInfo = BeatmapInfo };
                        }

                        Stream storyboardFileStream = null;

                        string mainStoryboardFilename = getMainStoryboardFilename(BeatmapSetInfo.Metadata);

                        if (BeatmapSetInfo?.Files.FirstOrDefault(f => f.Filename.Equals(mainStoryboardFilename, StringComparison.OrdinalIgnoreCase))?.Filename is string
                            storyboardFilename)
                        {
                            string storyboardFileStorePath = BeatmapSetInfo?.GetPathForFile(storyboardFilename);
                            storyboardFileStream = GetStream(storyboardFileStorePath);

                            if (storyboardFileStream == null)
                                Logger.Log($"Storyboard failed to load (file {storyboardFilename} not found on disk at expected location {storyboardFileStorePath})", level: LogLevel.Error);
                        }

                        if (storyboardFileStream != null)
                        {
                            // Stand-alone storyboard was found, so parse in addition to the beatmap's local storyboard.
                            using (var secondaryReader = new LineBufferedReader(storyboardFileStream))
                                storyboard = decoder.Decode(reader, secondaryReader);
                        }
                        else
                            storyboard = decoder.Decode(reader);
                    }
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Storyboard failed to load");
                    storyboard = new Storyboard();
                }

                storyboard.BeatmapInfo = BeatmapInfo;

                return storyboard;
            }

            protected internal override ISkin GetSkin()
            {
                try
                {
                    IResourceStore<byte[]> externalStore = isExternalChartSet() ? beatmapFileStore : null;
                    return new LegacyBeatmapSkin(BeatmapInfo, resources, externalStore);
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Skin failed to load");
                    return null;
                }
            }

            public override Stream GetStream(string storagePath) => beatmapFileStore.GetStream(storagePath);

            private string getMainStoryboardFilename(IBeatmapMetadataInfo metadata)
            {
                // Matches stable implementation, because it's probably simpler than trying to do anything else.
                // This may need to be reconsidered after we begin storing storyboards in the new editor.
                string baseFilename = (metadata.Artist.Length > 0 ? metadata.Artist + @" - " + metadata.Title : Path.GetFileNameWithoutExtension(metadata.AudioFile))
                                      + (metadata.Author.Username.Length > 0 ? @" (" + metadata.Author.Username + @")" : string.Empty)
                                      + @".osb";
                return baseFilename.GetValidFilename();
            }
        }
    }
}
