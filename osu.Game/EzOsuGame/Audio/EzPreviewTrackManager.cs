// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Containers;
using osu.Framework.Logging;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Edit.Checks.Components;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Storyboards;

namespace osu.Game.EzOsuGame.Audio
{
    /// <summary>
    /// Song Select 非游戏预览。一个播放时钟驱动主音乐轨与谱面 note、storyboard 样本事件。
    /// </summary>
    /// <remarks>
    /// note 音效只播谱面自身的键音：皮肤兜底的默认命中音与 whistle / clap / finish 附加层都不属于 note 音，预览里不发声。
    /// </remarks>
    public partial class EzPreviewTrackManager : CompositeDrawable, IExternalPreviewPlaybackSource
    {
        public BindableBool EnabledBindable { get; } = new BindableBool();

        // 预览时，谱面包内 hitsound 音效文件达到阈值才启用 note 预览，避免把少量固定音效误判成 keysound。
        private const int hitsound_threshold = 10;
        private const double loop_detection_threshold_ms = 200;
        private const double minimum_track_loop_length_ms = loop_detection_threshold_ms;
        private const int max_cached_beatmaps = 3; // LRU 缓存：最多保留最近 3 首谱面的调度表

        private readonly SampleSchedulerState sampleScheduler = new SampleSchedulerState();
        private readonly PlaybackState playback = new PlaybackState();
        private readonly PreviewAudioSession audioSession = new PreviewAudioSession();

        private Track? currentTrack;
        private IWorkingBeatmap? currentBeatmap;
        private IBindable<double> hitsoundVolume = null!;
        private IBindable<double> musicVolume = null!;
        private bool previewStoryboardCarriesMusic;
        private bool previewStoryboardIsNoteAudio;

        // LRU 缓存：按 BeatmapID 缓存调度数据，避免跨难度复用。
        private readonly LinkedList<string> beatmapAccessOrder = new LinkedList<string>();
        private readonly Dictionary<string, BeatmapSampleCache> sampleCache = new Dictionary<string, BeatmapSampleCache>();

        /// <summary>
        /// 覆盖预览起点时间（毫秒）。若为 null，则使用谱面元数据的 PreviewTime。
        /// 供未来 Mod / 编辑器场景使用；SongSelect 默认不设置。
        /// </summary>
        public double? OverridePreviewStartTime { get; set; }

        /// <inheritdoc />
        public bool IsActive => playback.IsPlaying;

        /// <inheritdoc />
        public bool HandlesHitObjectSamples => true;

        /// <inheritdoc />
        public bool HandlesStoryboardSamples => true;

        /// <inheritdoc />
        public double CurrentTime => Math.Clamp(playback.ManuallyPaused ? playback.LogicalClockTime : getLogicalPlaybackTime(), 0, Math.Max(0, playback.PreviewEndTime));

        /// <inheritdoc />
        public double EndTime => Math.Max(0, playback.PreviewEndTime);

        /// <inheritdoc />
        public bool IsRunning
        {
            get
            {
                if (!playback.IsPlaying || playback.ManuallyPaused)
                    return false;

                return !previewMainAudioAvailable || playback.ShortBgmOneShotMode || currentTrack?.IsRunning == true;
            }
        }

        /// <inheritdoc />
        public void Seek(double time)
        {
            if (!playback.IsPlaying)
                return;

            double clamped = playback.PreviewEndTime > 0 ? Math.Clamp(time, 0, playback.PreviewEndTime) : Math.Max(0, time);

            if (currentTrack != null && currentTrack.Length > 0)
                currentTrack.Seek(clamped);

            double trackTime = currentTrack?.CurrentTime ?? clamped;
            playback.TrackLoopCount = 0;
            playback.TrackTimeOffset = clamped - trackTime;
            playback.LastTrackTime = trackTime;
            playback.TrackPausedExternally = false;
            playback.ShortBgmMutedAfterFirstLoop = false;
            playback.ResetLogicalClock(clamped, Time.Current);

            audioSession.Seek(clamped);

            if (!playback.ManuallyPaused)
                audioSession.AdvanceTo(clamped);
        }

        /// <inheritdoc />
        public void SetPlaying(bool shouldPlay)
        {
            if (!playback.IsPlaying)
                return;

            if (shouldPlay)
            {
                if (playback.ManuallyPaused)
                {
                    playback.ManuallyPaused = false;
                    playback.LastLogicalClockTime = Time.Current;
                }

                audioSession.ResumeSamples();

                if (previewMainAudioAvailable && currentTrack?.IsRunning != true)
                    currentTrack?.StartAsync();

                return;
            }

            if (playback.ManuallyPaused)
                return;

            playback.LogicalClockTime = getLogicalPlaybackTime();
            playback.LastLogicalClockTime = Time.Current;
            playback.ManuallyPaused = true;
            currentTrack?.StopAsync();
            audioSession.PauseSamples();
        }

        /// <inheritdoc />
        public void Restart() => Seek(playback.PreviewStartTime);

        private bool previewMainAudioAvailable;
        private bool previewHitSoundsEnabled;
        private bool previewStoryboardEnabled;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager configManager, AudioManager audioManager)
        {
            hitsoundVolume = configManager.GetBindable<double>(OsuSetting.HitsoundVolume);
            musicVolume = audioManager.VolumeTrack;
        }

        protected override void Dispose(bool isDisposing)
        {
            StopPreview();

            if (isDisposing)
            {
                EnabledBindable.UnbindAll();
                sampleScheduler.Reset();
                audioSession.Dispose();
                sampleCache.Clear();
                beatmapAccessOrder.Clear();
            }

            base.Dispose(isDisposing);
        }

        /// <summary>
        /// 为指定谱面启动预览。若命中音效数量低于阈值且无 storyboard 样本，返回 false（仅 BGM）。
        /// </summary>
        /// <param name="ignoreEnabled">
        /// 预览开关关闭时也启动。用于主 BGM 只存在于 storyboard 的谱面：这类谱面没有别的音频来源，
        /// 预览开关本该只关 note 音，关掉 storyboard 会让整首音乐消失。
        /// </param>
        public bool StartPreview(IWorkingBeatmap beatmap, bool ignoreEnabled = false, bool preserveCurrentTrackPosition = false)
        {
            StopPreview();

            if (!EnabledBindable.Value && !ignoreEnabled)
            {
                var playable = EzPlayableBeatmapCache.GetShared(beatmap, beatmap.BeatmapInfo.Ruleset);
                prepareTrackLoop(beatmap, playable);
                return false;
            }

            currentBeatmap = beatmap;
            currentTrack = prepareTrack(beatmap);
            var playableBeatmapForLoop = EzPlayableBeatmapCache.GetShared(beatmap, beatmap.BeatmapInfo.Ruleset);
            prepareTrackLoop(beatmap, playableBeatmapForLoop);
            previewStoryboardCarriesMusic = StoryboardSampleInfoExtensions.CarriesBackgroundMusicIn(beatmap);
            previewStoryboardIsNoteAudio = StoryboardSampleInfoExtensions.IsNoteAudioIn(beatmap.BeatmapInfo.Ruleset);
            previewMainAudioAvailable = currentTrack is not null and not TrackVirtual;

            if (currentTrack == null)
                Logger.Log("EzPreviewTrackManager: currentTrack is null (falling back?)", Ez2ConfigManager.LOGGER_NAME, LogLevel.Debug);

            playback.ResetPlaybackProgress();

            var playableBeatmap = playableBeatmapForLoop;
            previewHitSoundsEnabled = fastCheckShouldPreviewHitSounds(beatmap, hitsound_threshold);
            previewStoryboardEnabled = hasStoryboardSamples(beatmap.Storyboard);

            // 预览开关关上、且主 BGM 走 storyboard 时，只留 storyboard 这一路音乐，note 音不随开关打开而发声。
            if (!EnabledBindable.Value && StoryboardSampleInfoExtensions.CarriesBackgroundMusicIn(beatmap))
                previewHitSoundsEnabled = false;

            if (!previewHitSoundsEnabled && !previewStoryboardEnabled)
                return false;

            return startEnhancedPreview(beatmap, playableBeatmap, preserveCurrentTrackPosition);
        }

        private void prepareTrackLoop(IWorkingBeatmap beatmap, IBeatmap playableBeatmap)
        {
            beatmap.PrepareTrackForPreview(true);
            var track = beatmap.Track;
            if (track is TrackVirtual)
                return;

            if (shouldTreatMainAudioAsOneShot(beatmap, track.Length, playableBeatmap))
                return;

            if (track.Length - track.RestartPoint > minimum_track_loop_length_ms)
                return;

            double start = track.Length * 0.4;
            track.RestartPoint = track.Length - start <= minimum_track_loop_length_ms ? 0 : start;
        }

        public void StopPreview() => stopPreviewInternal();

        private void stopPreviewInternal(bool saveCache = true)
        {
            playback.IsPlaying = false;
            audioSession.Stop();
            clearSampleCaches();

            if (saveCache)
                saveCurrentBeatmapToCache();

            currentBeatmap = null;
            currentTrack = null;
            previewStoryboardCarriesMusic = false;
            previewStoryboardIsNoteAudio = false;
            previewMainAudioAvailable = false;
            previewHitSoundsEnabled = false;
            previewStoryboardEnabled = false;
            playback.ResetPlaybackProgress();
        }

        /// <summary>
        /// 按谱面包内实际音效文件数量判断（排除主音频轨），而非 note 上的 sample 引用数。
        /// </summary>
        private static bool fastCheckShouldPreviewHitSounds(IWorkingBeatmap beatmap, int threshold)
            => countBeatmapHitsoundFiles(beatmap) >= threshold;

        private static int countBeatmapHitsoundFiles(IWorkingBeatmap beatmap)
        {
            var files = beatmap.BeatmapInfo.BeatmapSet?.Files;
            if (files == null)
                return 0;

            string mainAudio = beatmap.BeatmapInfo.Metadata.AudioFile;
            int count = 0;

            foreach (var file in files)
            {
                if (!string.IsNullOrEmpty(mainAudio)
                    && string.Equals(file.Filename, mainAudio, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (AudioCheckUtils.HasAudioExtension(file.Filename))
                    count++;
            }

            return count;
        }

        private static bool hasStoryboardSamples(Storyboard? storyboard)
        {
            if (storyboard?.Layers == null)
                return false;

            foreach (var layer in storyboard.Layers)
            {
                if (layer.Elements.OfType<StoryboardSampleInfo>().Any())
                    return true;
            }

            return false;
        }

        private bool startEnhancedPreview(IWorkingBeatmap beatmap, IBeatmap playableBeatmap, bool preserveCurrentTrackPosition)
        {
            try
            {
                playback.PreviewStartTime = OverridePreviewStartTime ?? beatmap.BeatmapInfo.Metadata.PreviewTime;

                double trackTimelineEndTime = currentTrack?.Length ?? 0;

                if (playback.PreviewStartTime < 0 || playback.PreviewStartTime > trackTimelineEndTime)
                {
                    playback.PreviewStartTime = previewMainAudioAvailable
                        ? trackTimelineEndTime * 0.4
                        : 0;
                }

                if (previewMainAudioAvailable && currentTrack != null
                                              && trackTimelineEndTime - currentTrack.RestartPoint <= minimum_track_loop_length_ms)
                {
                    playback.PreviewStartTime = trackTimelineEndTime * 0.4;

                    if (trackTimelineEndTime - playback.PreviewStartTime <= minimum_track_loop_length_ms)
                        playback.PreviewStartTime = 0;

                    currentTrack.RestartPoint = playback.PreviewStartTime;
                }

                double trackLoopLength = Math.Max(1, trackTimelineEndTime - playback.PreviewStartTime);
                double scheduleWindowStart = playback.PreviewStartTime;
                double longestHitTimeEstimate = playableBeatmap.GetLastObjectTime();
                double longestStoryboardTimeEstimate = beatmap.Storyboard?.LatestEventTime ?? 0;
                double scheduleWindowEnd = Math.Max(
                    Math.Max(playback.PreviewStartTime + trackLoopLength, longestHitTimeEstimate),
                    longestStoryboardTimeEstimate);

                clearSampleCaches();
                bool cacheHit = restoreFromCache(beatmap);

                if (!cacheHit)
                {
                    if (previewHitSoundsEnabled)
                    {
                        prepareHitSounds(playableBeatmap, scheduleWindowStart, scheduleWindowEnd);
                        sampleScheduler.LongestHitTime = longestHitTimeEstimate;
                    }
                    else
                    {
                        sampleScheduler.ScheduledHitSounds.Clear();
                        sampleScheduler.LongestHitTime = 0;
                    }

                    if (previewStoryboardEnabled)
                    {
                        prepareStoryboardSamples(beatmap.Storyboard, scheduleWindowStart, scheduleWindowEnd);
                        sampleScheduler.LongestStoryboardTime = longestStoryboardTimeEstimate;
                    }
                    else
                    {
                        sampleScheduler.ScheduledStoryboardSamples.Clear();
                        sampleScheduler.LongestStoryboardTime = 0;
                    }
                }

                double longestEventTime = Math.Max(
                    previewHitSoundsEnabled ? sampleScheduler.LongestHitTime : 0,
                    previewStoryboardEnabled ? sampleScheduler.LongestStoryboardTime : 0);

                double effectivePreviewEndTime = Math.Max(longestEventTime, getEffectivePreviewEndTime(beatmap, playableBeatmap));
                double mainAudioEndTime = previewMainAudioAvailable ? trackTimelineEndTime : 0;

                playback.PreviewEndTime = Math.Max(trackTimelineEndTime, effectivePreviewEndTime);

                if (playback.PreviewEndTime <= playback.PreviewStartTime)
                    playback.PreviewEndTime = Math.Max(trackTimelineEndTime, playback.PreviewStartTime + 1);

                playback.TrackLoopLength = Math.Max(1, trackTimelineEndTime - (currentTrack?.RestartPoint ?? playback.PreviewStartTime));
                playback.ShortBgmOneShotMode = previewMainAudioAvailable
                                               && shouldTreatMainAudioAsOneShot(beatmap, mainAudioEndTime, playableBeatmap);
                playback.ResetPlaybackProgress();
                playback.ResetLogicalClock(playback.PreviewStartTime, Time.Current);

                if (sampleScheduler.ScheduledHitSounds.Count == 0 && sampleScheduler.ScheduledStoryboardSamples.Count == 0)
                {
                    stopPreviewInternal();
                    return false;
                }

                audioSession.SetTimeline(createAudioEvents(), resolvePreviewSample, configurePreviewSample);

                bool preservePlayingMainAudio = preserveCurrentTrackPosition
                                                && previewMainAudioAvailable
                                                && currentTrack?.IsRunning == true;

                if (!preservePlayingMainAudio)
                    currentTrack?.Seek(playback.PreviewStartTime);

                if (currentTrack != null)
                {
                    currentTrack.Volume.Value = 1f;
                    currentTrack.Looping = true;
                }

                audioSession.Seek(playback.PreviewStartTime);
                playback.IsPlaying = true;
                updateSamples();
                return playback.IsPlaying;
            }
            catch (Exception ex)
            {
                Logger.Log($"EzPreviewTrackManager: startEnhancedPreview error: {ex}", Ez2ConfigManager.LOGGER_NAME, LogLevel.Debug);
                stopPreviewInternal(saveCache: false);
                return false;
            }
        }

        protected override void Update()
        {
            base.Update();
            updateSamples();
        }

        private void prepareHitSounds(IBeatmap beatmap, double windowStart, double windowEnd)
        {
            sampleScheduler.ScheduledHitSounds.Clear();

            foreach (var ho in beatmap.HitObjects)
                schedule(ho);

            void schedule(HitObject ho)
            {
                if (ho.StartTime >= windowStart && ho.StartTime <= windowEnd)
                {
                    var samples = collectNoteSamples(ho.Samples);

                    if (samples.Length > 0)
                    {
                        sampleScheduler.ScheduledHitSounds.Add(new ScheduledHitSound
                        {
                            Time = ho.StartTime,
                            Samples = samples,
                        });
                    }
                }

                foreach (var n in ho.NestedHitObjects)
                    schedule(n);
            }
        }

        private void prepareStoryboardSamples(Storyboard? storyboard, double windowStart, double windowEnd)
        {
            sampleScheduler.ScheduledStoryboardSamples.Clear();

            if (storyboard?.Layers == null)
                return;

            foreach (var layer in storyboard.Layers)
            {
                foreach (var element in layer.Elements)
                {
                    if (element is StoryboardSampleInfo s && s.StartTime >= windowStart && s.StartTime <= windowEnd)
                    {
                        sampleScheduler.ScheduledStoryboardSamples.Add(new ScheduledStoryboardSample
                        {
                            Time = s.StartTime,
                            Sample = s,
                        });
                    }
                }
            }
        }

        private List<PreviewAudioEvent> createAudioEvents()
        {
            var events = new List<PreviewAudioEvent>();

            if (previewHitSoundsEnabled)
            {
                foreach (ScheduledHitSound hitSound in sampleScheduler.ScheduledHitSounds)
                    events.Add(new PreviewAudioEvent(hitSound.Time, hitSound.Samples, PreviewAudioVolume.Hitsound, 1));
            }

            bool storyboardUsesHitsoundVolume = previewStoryboardIsNoteAudio && !previewStoryboardCarriesMusic;

            if (previewStoryboardEnabled)
            {
                foreach (ScheduledStoryboardSample storyboardSample in sampleScheduler.ScheduledStoryboardSamples)
                {
                    PreviewAudioVolume volume = storyboardUsesHitsoundVolume || storyboardSample.Sample.IsHitsound
                        ? PreviewAudioVolume.Hitsound
                        : previewStoryboardCarriesMusic ? PreviewAudioVolume.Music : PreviewAudioVolume.Unadjusted;

                    float sampleVolume = (float)Math.Clamp(storyboardSample.Sample.Volume / 100.0, 0, 1);
                    events.Add(new PreviewAudioEvent(storyboardSample.Time, storyboardSample.Sample, volume, sampleVolume));
                }
            }

            return events;
        }

        private ISample? resolvePreviewSample(ISampleInfo sampleInfo) => sampleInfo switch
        {
            HitSampleInfo hitSample => resolveHitSample(hitSample),
            StoryboardSampleInfo storyboardSample => resolveStoryboardSample(storyboardSample),
            _ => currentBeatmap?.Skin.GetSample(sampleInfo),
        };

        private void configurePreviewSample(SampleChannel channel, PreviewAudioEvent audioEvent, ISampleInfo sampleInfo)
        {
            if (currentTrack != null)
            {
                channel.AddAdjustment(AdjustableProperty.Frequency, currentTrack.AggregateFrequency);
                channel.AddAdjustment(AdjustableProperty.Tempo, currentTrack.AggregateTempo);
            }

            if (sampleInfo is HitSampleInfo hitSample)
                channel.Volume.Value = (float)Math.Clamp(Math.Max(hitSample.Volume, DrawableHitObject.MINIMUM_SAMPLE_VOLUME) / 100.0, 0, 1);

            switch (audioEvent.Volume)
            {
                case PreviewAudioVolume.Hitsound:
                    channel.AddAdjustment(AdjustableProperty.Volume, hitsoundVolume);
                    break;

                case PreviewAudioVolume.Music:
                    channel.AddAdjustment(AdjustableProperty.Volume, musicVolume);
                    break;
            }
        }

        private void clearSampleCaches()
        {
            sampleScheduler.HitSampleCache.Clear();
            sampleScheduler.StoryboardSampleCache.Clear();
        }

        private void updateSamples()
        {
            if (!playback.IsPlaying || playback.ManuallyPaused)
                return;

            double physicalTime = currentTrack?.CurrentTime ?? playback.LogicalClockTime;

            if (currentTrack?.IsRunning != true)
            {
                if (currentTrack?.IsDisposed == true)
                {
                    StopPreview();
                    return;
                }

                if (!playback.TrackPausedExternally)
                {
                    audioSession.PauseSamples();
                    playback.TrackPausedExternally = true;
                }

                if (!previewMainAudioAvailable || playback.ShortBgmOneShotMode)
                {
                    audioSession.ResumeSamples();
                    advanceLogicalClock();
                    schedulePreviewEventsAt(playback.LogicalClockTime);
                    playback.LastTrackTime = physicalTime;
                    return;
                }

                playback.LastLogicalClockTime = Time.Current;
                playback.LastTrackTime = physicalTime;
                return;
            }

            playback.TrackPausedExternally = false;
            audioSession.ResumeSamples();

            advanceLogicalClock();

            double logicalTime;

            if (previewMainAudioAvailable)
            {
                double loopDetectionThreshold = Math.Min(loop_detection_threshold_ms, playback.TrackLoopLength / 2);

                if (playback.LastTrackTime != 0 && physicalTime + loopDetectionThreshold < playback.LastTrackTime)
                {
                    playback.TrackLoopCount++;

                    if (playback.ShortBgmOneShotMode && !playback.ShortBgmMutedAfterFirstLoop)
                    {
                        currentTrack.Volume.Value = 0f;
                        playback.ShortBgmMutedAfterFirstLoop = true;
                    }
                }

                double trackTime = physicalTime + playback.TrackTimeOffset + playback.TrackLoopCount * playback.TrackLoopLength;

                logicalTime = Math.Max(trackTime, playback.LogicalClockTime);
            }
            else
            {
                logicalTime = playback.LogicalClockTime;
            }

            schedulePreviewEventsAt(logicalTime);
            playback.LastTrackTime = physicalTime;
        }

        private double getLogicalPlaybackTime()
        {
            if (!playback.IsPlaying)
                return 0;

            if (playback.ManuallyPaused)
                return playback.LogicalClockTime;

            double logicalTime = playback.LogicalClockTime;

            if (previewMainAudioAvailable && currentTrack != null)
            {
                double trackTime = currentTrack.CurrentTime + playback.TrackTimeOffset + playback.TrackLoopCount * playback.TrackLoopLength;
                logicalTime = Math.Max(logicalTime, trackTime);
            }

            return logicalTime;
        }

        private void advanceLogicalClock()
        {
            double schedulerTime = Time.Current;
            double elapsed = Math.Max(0, schedulerTime - playback.LastLogicalClockTime);
            playback.LastLogicalClockTime = schedulerTime;
            playback.LogicalClockTime += elapsed;
        }

        private void schedulePreviewEventsAt(double logicalTime)
        {
            if (logicalTime > playback.PreviewEndTime)
            {
                audioSession.AdvanceTo(playback.PreviewEndTime);
                extendPreviewEndTimeForSamples();

                if (logicalTime > playback.PreviewEndTime)
                    restartPreviewCycle();
                else
                    audioSession.AdvanceTo(logicalTime);

                return;
            }

            audioSession.AdvanceTo(logicalTime);
            extendPreviewEndTimeForSamples();
        }

        private void extendPreviewEndTimeForSamples()
        {
            playback.PreviewEndTime = Math.Max(playback.PreviewEndTime, audioSession.LatestSampleEndTime);
        }

        private void restartPreviewCycle()
        {
            audioSession.Seek(playback.PreviewStartTime);
            playback.ResetPlaybackProgress();
            playback.ResetLogicalClock(playback.PreviewStartTime, Time.Current);

            if (currentTrack != null)
            {
                currentTrack.Volume.Value = 1f;
                currentTrack.Looping = true;
                currentTrack.Seek(playback.PreviewStartTime);
            }
        }

        private static string? getHitSampleCacheKey(HitSampleInfo info)
        {
            if (!isNoteSample(info))
                return null;

            return info.LookupNames.FirstOrDefault() ?? info.Name;
        }

        /// <summary>
        /// 只有 note 自身携带的谱面音效算预览键音：皮肤兜底的默认命中音与命中音附加层都不发声。
        /// </summary>
        /// <remarks>
        /// <see cref="HitSampleInfo.UseBeatmapSamples"/> 为 false 的样本只能从皮肤解析（例如没有自定义音效的
        /// note 落到 <c>normal-hitnormal</c>），预览不播这类皮肤音效；whistle / clap / finish 是叠加在
        /// note 上的附加层，也不是 note 自身的键音。
        /// </remarks>
        private static bool isNoteSample(HitSampleInfo info)
        {
            if (!info.UseBeatmapSamples)
                return false;

            return info.Name is not (HitSampleInfo.HIT_WHISTLE or HitSampleInfo.HIT_CLAP or HitSampleInfo.HIT_FINISH);
        }

        /// <summary>
        /// 取出物件样本中的 note 键音；没有则返回空数组，避免为空物件建立调度条目。
        /// </summary>
        private static HitSampleInfo[] collectNoteSamples(IList<HitSampleInfo> samples)
        {
            return samples.Where(isNoteSample).ToArray();
        }

        private ISample? resolveHitSample(HitSampleInfo info)
        {
            string? key = getHitSampleCacheKey(info);

            if (string.IsNullOrEmpty(key))
                return null;

            if (sampleScheduler.HitSampleCache.TryGetValue(key, out var cached))
            {
                if (cached is AudioComponent { IsDisposed: true })
                    sampleScheduler.HitSampleCache.Remove(key);
                else
                    return cached;
            }

            ISample? sample = currentBeatmap?.Skin.GetSample(info);
            sampleScheduler.HitSampleCache[key] = sample;
            return sample;
        }

        private ISample? resolveStoryboardSample(StoryboardSampleInfo info)
        {
            string normalizedPath = info.Path.Replace('\\', '/');
            bool resolvesThroughHitsoundStore = info.IsHitsound || previewStoryboardCarriesMusic || previewStoryboardIsNoteAudio;
            string cacheKey = $"{normalizedPath}|{resolvesThroughHitsoundStore}";

            if (sampleScheduler.StoryboardSampleCache.TryGetValue(cacheKey, out var cached))
            {
                if (cached is AudioComponent { IsDisposed: true })
                    sampleScheduler.StoryboardSampleCache.Remove(cacheKey);
                else
                    return cached;
            }

            ISampleInfo sampleInfo = info.IsHitsound || !(previewStoryboardCarriesMusic || previewStoryboardIsNoteAudio)
                ? info
                : new HitsoundClassifiedStoryboardSampleInfo(info);
            ISample? sample = currentBeatmap?.Skin.GetSample(sampleInfo);
            sampleScheduler.StoryboardSampleCache[cacheKey] = sample;
            return sample;
        }

        private void clearEnhancedElements()
        {
            audioSession.Stop();
            sampleScheduler.Reset();
            playback.IsPlaying = false;
            playback.ShortBgmOneShotMode = false;
            playback.ShortBgmMutedAfterFirstLoop = false;
        }

        private void saveCurrentBeatmapToCache()
        {
            if (currentBeatmap == null)
                return;

            string? beatmapCacheKey = getBeatmapCacheKey(currentBeatmap.BeatmapInfo);

            if (string.IsNullOrEmpty(beatmapCacheKey))
                return;

            if (!sampleCache.TryGetValue(beatmapCacheKey, out var cache))
            {
                cache = new BeatmapSampleCache();
                sampleCache[beatmapCacheKey] = cache;
            }

            cache.ScheduledHitSounds = sampleScheduler.ScheduledHitSounds.ToArray();
            cache.ScheduledStoryboardSamples = sampleScheduler.ScheduledStoryboardSamples.ToArray();
            cache.PreviewStartTime = playback.PreviewStartTime;
            cache.HitSoundsEnabled = previewHitSoundsEnabled;
            cache.StoryboardEnabled = previewStoryboardEnabled;
            cache.LongestHitTime = sampleScheduler.LongestHitTime;
            cache.LongestStoryboardTime = sampleScheduler.LongestStoryboardTime;

            beatmapAccessOrder.Remove(beatmapCacheKey);
            beatmapAccessOrder.AddFirst(beatmapCacheKey);

            while (beatmapAccessOrder.Count > max_cached_beatmaps)
            {
                string? oldest = beatmapAccessOrder.Last?.Value;

                if (oldest != null)
                {
                    sampleCache.Remove(oldest);
                    beatmapAccessOrder.RemoveLast();
                }
            }
        }

        private bool restoreFromCache(IWorkingBeatmap beatmap)
        {
            string? beatmapCacheKey = getBeatmapCacheKey(beatmap.BeatmapInfo);

            if (string.IsNullOrEmpty(beatmapCacheKey))
                return false;

            if (!sampleCache.TryGetValue(beatmapCacheKey, out var cache)
                || cache.PreviewStartTime != playback.PreviewStartTime
                || cache.HitSoundsEnabled != previewHitSoundsEnabled
                || cache.StoryboardEnabled != previewStoryboardEnabled)
                return false;

            sampleScheduler.ScheduledHitSounds.Clear();
            sampleScheduler.ScheduledHitSounds.AddRange(cache.ScheduledHitSounds);

            sampleScheduler.ScheduledStoryboardSamples.Clear();
            sampleScheduler.ScheduledStoryboardSamples.AddRange(cache.ScheduledStoryboardSamples);

            sampleScheduler.LongestHitTime = cache.LongestHitTime;
            sampleScheduler.LongestStoryboardTime = cache.LongestStoryboardTime;

            beatmapAccessOrder.Remove(beatmapCacheKey);
            beatmapAccessOrder.AddFirst(beatmapCacheKey);

            return true;
        }

        private static string? getBeatmapCacheKey(IBeatmapInfo? beatmapInfo)
        {
            if (beatmapInfo == null)
                return null;

            if (beatmapInfo is BeatmapInfo localBeatmap && localBeatmap.ID != Guid.Empty)
                return localBeatmap.ID.ToString();

            if (!string.IsNullOrWhiteSpace(beatmapInfo.MD5Hash))
                return beatmapInfo.MD5Hash;

            return beatmapInfo.GetDisplayTitle();
        }

        private struct ScheduledHitSound
        {
            public double Time;
            public HitSampleInfo[] Samples;
        }

        private struct ScheduledStoryboardSample
        {
            public double Time;
            public StoryboardSampleInfo Sample;
        }

        private sealed class PlaybackState
        {
            public bool IsPlaying;
            public bool TrackPausedExternally;

            public double PreviewStartTime;
            public double PreviewEndTime;

            public double LastTrackTime;

            public double TrackLoopLength;
            public int TrackLoopCount;
            public double TrackTimeOffset;

            public double LogicalClockTime;
            public double LastLogicalClockTime;

            public bool ShortBgmOneShotMode;
            public bool ShortBgmMutedAfterFirstLoop;
            public bool ManuallyPaused;

            public void ResetPlaybackProgress()
            {
                LastTrackTime = 0;
                TrackLoopCount = 0;
                TrackTimeOffset = 0;
                LogicalClockTime = 0;
                LastLogicalClockTime = 0;
                ShortBgmMutedAfterFirstLoop = false;
                TrackPausedExternally = false;
                ManuallyPaused = false;
            }

            public void ResetLogicalClock(double previewStartTime, double schedulerTime)
            {
                LogicalClockTime = previewStartTime;
                LastLogicalClockTime = schedulerTime;
            }
        }

        private sealed class SampleSchedulerState
        {
            public readonly List<ScheduledHitSound> ScheduledHitSounds = new List<ScheduledHitSound>();
            public readonly List<ScheduledStoryboardSample> ScheduledStoryboardSamples = new List<ScheduledStoryboardSample>();
            public readonly Dictionary<string, ISample?> HitSampleCache = new Dictionary<string, ISample?>();
            public readonly Dictionary<string, ISample?> StoryboardSampleCache = new Dictionary<string, ISample?>();

            public double LongestHitTime;
            public double LongestStoryboardTime;

            public void Reset()
            {
                ScheduledHitSounds.Clear();
                ScheduledStoryboardSamples.Clear();
                HitSampleCache.Clear();
                StoryboardSampleCache.Clear();
                LongestHitTime = 0;
                LongestStoryboardTime = 0;
            }
        }

        private sealed class BeatmapSampleCache
        {
            public ScheduledHitSound[] ScheduledHitSounds { get; set; } = Array.Empty<ScheduledHitSound>();
            public ScheduledStoryboardSample[] ScheduledStoryboardSamples { get; set; } = Array.Empty<ScheduledStoryboardSample>();
            public double PreviewStartTime { get; set; }
            public bool HitSoundsEnabled { get; set; }
            public bool StoryboardEnabled { get; set; }
            public double LongestHitTime { get; set; }
            public double LongestStoryboardTime { get; set; }
        }

        private Track? prepareTrack(IWorkingBeatmap beatmap)
        {
            var beatmapTrack = beatmap.Track;

            if (beatmapTrack is TrackVirtual)
                beatmapTrack.Length = getVirtualTimelineLength(beatmap);

            return beatmapTrack;
        }

        private static double getEffectivePreviewEndTime(IWorkingBeatmap beatmap, IBeatmap playableBeatmap)
        {
            double previewTime = Math.Max(0, beatmap.BeatmapInfo.Metadata.PreviewTime);

            double mappedEndTime = 0;

            if (playableBeatmap.HitObjects.Any())
                mappedEndTime = playableBeatmap.GetLastObjectTime();
            else if (beatmap.BeatmapInfo.Length > 0)
                mappedEndTime = previewTime + beatmap.BeatmapInfo.Length;

            double storyboardEndTime = beatmap.Storyboard?.LatestEventTime ?? 0;
            return Math.Max(previewTime, Math.Max(mappedEndTime, storyboardEndTime));
        }

        private bool shouldTreatMainAudioAsOneShot(IWorkingBeatmap beatmap, double mainAudioLengthMs, IBeatmap playableBeatmap)
            => mainAudioLengthMs > 0 && mainAudioLengthMs < getEffectivePreviewEndTime(beatmap, playableBeatmap);

        private double getVirtualTimelineLength(IWorkingBeatmap beatmap)
        {
            double previewTime = Math.Max(0, OverridePreviewStartTime ?? beatmap.BeatmapInfo.Metadata.PreviewTime);
            var playableBeatmap = EzPlayableBeatmapCache.GetShared(beatmap, beatmap.BeatmapInfo.Ruleset);
            double lastRelevantTime = getEffectivePreviewEndTime(beatmap, playableBeatmap);
            lastRelevantTime = Math.Max(previewTime, lastRelevantTime);

            double beatLength = beatmap.Beatmap.ControlPointInfo.TimingPointAt(lastRelevantTime).BeatLength;

            if (double.IsNaN(beatLength) || double.IsInfinity(beatLength) || beatLength <= 0)
                beatLength = 1000;

            double tailPadding = Math.Max(beatLength * 4, 1000);
            return Math.Max(lastRelevantTime + tailPadding, previewTime + tailPadding);
        }
    }
}
