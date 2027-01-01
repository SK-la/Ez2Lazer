// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Containers;
using osu.Framework.Logging;
using osu.Game.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;

namespace osu.Game.Rulesets.BMS.UI.SongSelect
{
    /// <summary>
    /// Supplies BMS chart events to the shared preview audio session.
    /// </summary>
    public partial class BmsChartPreviewPlayer : CompositeDrawable, IExternalPreviewPlaybackSource
    {
        /// <summary>
        /// Globally enable or disable this preview player. Mirrors <c>EzPreviewTrackManager.EnabledBindable</c>.
        /// </summary>
        public BindableBool EnabledBindable { get; } = new BindableBool();

        /// <summary>
        /// Override the preview start time in milliseconds. When null, the chart's metadata <c>PreviewTime</c> is used,
        /// or zero if that is missing.
        /// </summary>
        public double? OverridePreviewStartTime { get; set; }

        /// <summary>
        /// Whether playback restarts from the current preview start position after the loop duration.
        /// </summary>
        public bool Loop { get; set; } = true;

        private const double fallback_empty_duration = 30_000;

        /// <summary>
        /// Optional maximum playback duration per loop in milliseconds.
        /// When null (default), playback continues to the full end of the chart before looping,
        /// matching standard song-select track looping in other rulesets.
        /// </summary>
        public double? LoopAfter { get; set; }

        private BMSWorkingBeatmap? currentBeatmap;
        private double previewStartTime;
        private PreviewAudioEvent[] timeline = Array.Empty<PreviewAudioEvent>();
        private readonly PreviewAudioSession audioSession = new PreviewAudioSession();

        private bool playing;
        private bool playbackClockRunning;
        private double playbackPosition;
        private double playbackStartClockTime;
        private double loopStartTime;

        /// <inheritdoc />
        public bool IsActive => playing && currentBeatmap != null;

        /// <inheritdoc />
        public bool HandlesHitObjectSamples => true;

        /// <inheritdoc />
        public double CurrentTime
        {
            get
            {
                if (currentBeatmap == null)
                    return 0;

                double time = playbackPosition;

                if (playbackClockRunning)
                    time += Clock.CurrentTime - playbackStartClockTime;

                return Math.Clamp(time, 0, EndTime);
            }
        }

        /// <inheritdoc />
        public double EndTime => getPlaybackEndTime();

        /// <inheritdoc />
        public bool IsRunning => playing && playbackClockRunning && (Loop || CurrentTime < EndTime);

        /// <summary>
        /// Starts a fresh preview for <paramref name="beatmap"/>. Returns false when preview is disabled or the chart
        /// has no sample events.
        /// </summary>
        public bool StartPreview(BMSWorkingBeatmap beatmap)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            StopPreview();

            if (!EnabledBindable.Value || BmsAnalyticsScanService.IsRunning)
                return false;

            currentBeatmap = beatmap;

            // Install chart metadata without decoding the entire chart's sample set. The shared session resolves each
            // referenced file when its event reaches the playback position.
            timeline = beatmap.GetPreviewAudioEvents(beatmap.Beatmap).ToArray();

            if (timeline.Length == 0)
            {
                Logger.Log("[BMS] BmsChartPreviewPlayer: no preview events for chart, falling back to silent.", LoggingTarget.Runtime, LogLevel.Debug);
                return false;
            }

            audioSession.SetTimeline(timeline, resolveSample);

            previewStartTime = Math.Max(0, OverridePreviewStartTime ?? beatmap.BeatmapInfo.Metadata.PreviewTime);
            double playbackEndTime = getPlaybackEndTime();

            if (playbackEndTime > 0 && previewStartTime >= playbackEndTime)
                previewStartTime = 0;

            loopStartTime = previewStartTime;
            seekPlaybackClock(loopStartTime);
            audioSession.Seek(loopStartTime);
            playing = true;
            startPlaybackClock();
            audioSession.AdvanceTo(loopStartTime);

            return true;
        }

        protected override void Update()
        {
            base.Update();

            if (!playing || !playbackClockRunning)
                return;

            double currentTime = CurrentTime;
            double playbackEndTime = getPlaybackEndTime();
            double loopEndTime = ComputeLoopEndTime(playbackEndTime);

            audioSession.AdvanceTo(Math.Min(currentTime, loopEndTime));

            if (Loop && currentTime >= loopEndTime)
                restartLoop();
            else if (!Loop && currentTime >= playbackEndTime)
            {
                playbackPosition = playbackEndTime;
                playbackClockRunning = false;
            }
        }

        /// <summary>
        /// Stops playback and releases active sample channels.
        /// </summary>
        public void StopPreview()
        {
            playing = false;
            playbackClockRunning = false;
            playbackPosition = 0;
            playbackStartClockTime = 0;
            audioSession.Stop();

            timeline = Array.Empty<PreviewAudioEvent>();
            currentBeatmap = null;
        }

        /// <inheritdoc />
        public void Seek(double time)
        {
            if (!playing || currentBeatmap == null)
                return;

            bool resumePlayback = playbackClockRunning;
            double endTime = getPlaybackEndTime();
            double maxSeekTime = endTime > 0 ? Math.Max(0, endTime - 1) : Math.Max(0, time);
            loopStartTime = Math.Clamp(time, 0, maxSeekTime);
            seekPlaybackClock(loopStartTime);
            audioSession.Seek(loopStartTime);

            if (resumePlayback)
            {
                audioSession.AdvanceTo(loopStartTime);
                startPlaybackClock();
            }
        }

        /// <inheritdoc />
        public void SetPlaying(bool shouldPlay)
        {
            if (!playing || currentBeatmap == null || playbackClockRunning == shouldPlay)
                return;

            if (shouldPlay)
            {
                audioSession.ResumeSamples();
                startPlaybackClock();
                return;
            }

            playbackPosition = CurrentTime;
            playbackClockRunning = false;
            audioSession.PauseSamples();
        }

        /// <inheritdoc />
        public void Restart() => Seek(previewStartTime);

        protected override void Dispose(bool isDisposing)
        {
            StopPreview();

            if (isDisposing)
                audioSession.Dispose();

            base.Dispose(isDisposing);
        }

        private ISample? resolveSample(ISampleInfo sampleInfo)
        {
            try
            {
                if (currentBeatmap?.TryResolvePreviewSample(sampleInfo, out ISample? sample) == true)
                    return sample;
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] BmsChartPreviewPlayer: failed to resolve sample: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
            }

            return null;
        }

        private void restartLoop()
        {
            if (!playing || currentBeatmap == null)
                return;

            loopStartTime = previewStartTime;
            seekPlaybackClock(loopStartTime);
            audioSession.Seek(loopStartTime);
            audioSession.AdvanceTo(loopStartTime);
        }

        internal double ComputeLoopEndTime(double playbackEndTime)
        {
            if (!Loop || LoopAfter == null)
                return playbackEndTime;

            return Math.Min(loopStartTime + Math.Max(1, LoopAfter.Value), playbackEndTime);
        }

        private double getPlaybackEndTime()
        {
            if (currentBeatmap == null)
                return 0;

            double beatmapLength = currentBeatmap.BeatmapInfo.Length;

            double lastSampleTime = 0;

            foreach (PreviewAudioEvent audioEvent in timeline)
                lastSampleTime = Math.Max(lastSampleTime, audioEvent.Time);

            double timelineEnd = Math.Max(Math.Max(beatmapLength, lastSampleTime), audioSession.LatestSampleEndTime);
            return timelineEnd > 0 ? timelineEnd : previewStartTime + (LoopAfter ?? fallback_empty_duration);
        }

        private void seekPlaybackClock(double time)
        {
            playbackPosition = time;
            playbackStartClockTime = Clock.CurrentTime;
        }

        private void startPlaybackClock()
        {
            if (playbackClockRunning)
                return;

            playbackStartClockTime = Clock.CurrentTime;
            playbackClockRunning = true;
        }
    }
}

