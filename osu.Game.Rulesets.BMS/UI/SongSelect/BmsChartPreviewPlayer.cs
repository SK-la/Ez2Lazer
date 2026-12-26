// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Containers;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.EzOsuGame.Overlays;

namespace osu.Game.Rulesets.BMS.UI.SongSelect
{
    /// <summary>
    /// BMS-native chart preview player, written specifically for the BMS song-select screen.
    ///
    /// Design rationale: BMS has no separate "BGM track" — everything (notes and background) is just
    /// a sample placed on a channel at a specific time. This player therefore treats hit-object
    /// samples and <see cref="BmsBackgroundSoundEvent"/>s as a single ordered timeline of samples,
    /// exactly the way the BMS standard intends, and schedules each sample independently via
    /// <see cref="Scheduler.AddDelayed(Action, double, bool)"/>. That avoids the silent-miss problem of
    /// <c>EzPreviewTrackManager</c>'s coarse 16ms / 5ms-tolerance update loop on dense BMS keysound
    /// charts, where most note samples used to fall outside the trigger window.
    ///
    /// Samples are resolved from a prepared <see cref="BmsKeysoundManager"/> cache on the
    /// supplied <see cref="BMSWorkingBeatmap"/> — no runtime disk IO during preview.
    /// </summary>
    public partial class BmsChartPreviewPlayer : CompositeDrawable, IExternalPreviewPlaybackSource
    {
        /// <summary>
        /// Globally enable or disable this preview player. Mirrors <c>EzPreviewTrackManager.EnabledBindable</c>.
        /// </summary>
        public BindableBool EnabledBindable { get; } = new BindableBool();

        /// <summary>
        /// Override the preview start time (ms). When null, the chart's metadata <c>PreviewTime</c> is used,
        /// or 0 if that's missing.
        /// </summary>
        public double? OverridePreviewStartTime { get; set; }

        /// <summary>
        /// When true, the preview restarts at <see cref="OverridePreviewStartTime"/> after every event has
        /// fired (or after <see cref="LoopAfter"/> has elapsed since start). True by default to mirror
        /// osu.Game's looping song-select preview UX.
        /// </summary>
        public bool Loop { get; set; } = true;

        /// <summary>
        /// Maximum runtime per loop (ms). When the preview reaches this time it loops back to start.
        /// Defaults to 30 seconds, like osu.Game's preview.
        /// </summary>
        public double LoopAfter { get; set; } = 30_000;

        /// <summary>
        /// Cap one-shot scheduler tasks per loop so dense keysound charts do not flood the framework scheduler.
        /// </summary>
        private const int max_scheduled_samples_per_loop = 200;

        private BMSWorkingBeatmap? currentBeatmap;
        private BmsKeysoundManager? previewKeysoundManager;
        private double previewStartTime;
        private readonly List<TimedSample> timeline = new List<TimedSample>();
        private readonly List<ScheduledDelegate> scheduledTriggers = new List<ScheduledDelegate>();
        private readonly List<SampleChannel> activeChannels = new List<SampleChannel>();
        private readonly Action loopRestartAction;
        private ScheduledDelegate? loopRestartDelegate;

        private bool playing;
        private bool playbackClockRunning;
        private double playbackPosition;
        private double playbackStartClockTime;
        private double loopStartTime;

        /// <summary>
        /// Set while the chart's samples are still being decoded off-thread; scheduling starts once they are ready.
        /// </summary>
        private Task? pendingPreload;

        public BmsChartPreviewPlayer()
        {
            loopRestartAction = restartLoop;
        }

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
        /// Start a fresh preview for <paramref name="beatmap"/>. Stops any in-flight preview first.
        /// Returns true if the preview successfully started, false if disabled or no events were collected.
        /// </summary>
        public bool StartPreview(BMSWorkingBeatmap beatmap)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            StopPreview();

            if (!EnabledBindable.Value)
                return false;

            if (BmsAnalyticsScanService.IsRunning)
                return false;

            currentBeatmap = beatmap;

            beatmap.PrepareAudio(preloadKeysounds: true);
            previewKeysoundManager = beatmap.KeysoundManager;

            collectTimeline(beatmap);

            if (timeline.Count == 0)
            {
                Logger.Log("[BMS] BmsChartPreviewPlayer: no preview events for chart, falling back to silent.", LoggingTarget.Runtime, LogLevel.Debug);
                return false;
            }

            previewStartTime = OverridePreviewStartTime ?? beatmap.BeatmapInfo.Metadata.PreviewTime;
            if (previewStartTime < 0)
                previewStartTime = 0;

            double playbackEndTime = getPlaybackEndTime();

            if (playbackEndTime > 0 && previewStartTime >= playbackEndTime)
                previewStartTime = 0;

            loopStartTime = previewStartTime;
            seekPlaybackClock(loopStartTime);

            playing = true;

            // Decoding a chart's whole sample set is too slow to do inline on the update thread, so wait for the
            // background decode started by PrepareAudio rather than resolving samples one by one during the first loop.
            Task? preload = previewKeysoundManager?.PreloadTask;

            if (preload is { IsCompleted: false })
            {
                pendingPreload = preload;
                return true;
            }

            scheduleAllSamples();
            return true;
        }

        protected override void Update()
        {
            base.Update();

            if (pendingPreload == null)
                return;

            if (!pendingPreload.IsCompleted)
                return;

            pendingPreload = null;

            if (!playing || currentBeatmap == null)
                return;

            scheduleAllSamples();
        }

        public void StopPreview()
        {
            playing = false;
            pendingPreload = null;
            playbackClockRunning = false;
            playbackPosition = 0;
            playbackStartClockTime = 0;

            foreach (var d in scheduledTriggers)
                d.Cancel();

            scheduledTriggers.Clear();

            loopRestartDelegate?.Cancel();
            loopRestartDelegate = null;

            stopActiveChannels();

            // Release the background decode so scrolling the carousel does not leave a preload running per chart.
            previewKeysoundManager?.CancelPreload();

            timeline.Clear();
            currentBeatmap = null;
            previewKeysoundManager = null;
        }

        /// <inheritdoc />
        public void Seek(double time)
        {
            if (!playing || currentBeatmap == null)
                return;

            double endTime = getPlaybackEndTime();
            double maxSeekTime = endTime > 0 ? Math.Max(0, endTime - 1) : Math.Max(0, time);
            loopStartTime = Math.Clamp(time, 0, maxSeekTime);
            seekPlaybackClock(loopStartTime);

            foreach (var trigger in scheduledTriggers)
                trigger.Cancel();

            scheduledTriggers.Clear();
            loopRestartDelegate?.Cancel();
            loopRestartDelegate = null;
            stopActiveChannels();

            if (pendingPreload is { IsCompleted: false })
                return;

            scheduleAllSamples();
        }

        protected override void Dispose(bool isDisposing)
        {
            StopPreview();
            base.Dispose(isDisposing);
        }

        private void collectTimeline(BMSWorkingBeatmap beatmap)
        {
            timeline.Clear();

            // 1) Background channels — exposed directly on BMSBeatmap.
            if (beatmap.Beatmap is BMSBeatmap bmsBeatmap)
            {
                foreach (BmsBackgroundSoundEvent evt in bmsBeatmap.BackgroundSoundEvents)
                {
                    if (string.IsNullOrEmpty(evt.Filename))
                        continue;

                    timeline.Add(new TimedSample(evt.Time, evt.Filename, isBackground: true));
                }
            }

            // 2) Note key-sounds from the same decoded BMSBeatmap as BGM events, so both
            //    streams share one time base. GetPlayableBeatmap conversion can shift note times.
            addHitObjectSamples(beatmap.Beatmap.HitObjects);

            timeline.Sort((a, b) => a.Time.CompareTo(b.Time));
        }

        private void addHitObjectSamples(IEnumerable<HitObject> hitObjects)
        {
            foreach (HitObject ho in hitObjects)
            {
                foreach (var sample in ho.Samples)
                {
                    if (sample is ConvertHitObjectParser.FileHitSampleInfo fileSample && !string.IsNullOrEmpty(fileSample.Filename))
                        timeline.Add(new TimedSample(ho.StartTime, fileSample.Filename, isBackground: false));
                }

                if (ho.NestedHitObjects.Count > 0)
                    addHitObjectSamples(ho.NestedHitObjects);
            }
        }

        private void scheduleAllSamples()
        {
            if (currentBeatmap == null)
                return;

            loopRestartDelegate?.Cancel();
            loopRestartDelegate = null;

            double horizonTime = Math.Min(loopStartTime + LoopAfter, getPlaybackEndTime());
            int scheduled = 0;

            for (int i = 0; i < timeline.Count; i++)
            {
                TimedSample evt = timeline[i];
                double currentTime = CurrentTime;

                if (evt.Time < currentTime - 1)
                    continue;

                if (evt.Time > horizonTime)
                    break;

                if (scheduled >= max_scheduled_samples_per_loop)
                    break;

                double delay = Math.Max(0, evt.Time - currentTime);
                var captured = evt;

                scheduledTriggers.Add(Scheduler.AddDelayed(() => triggerSample(captured), delay));
                scheduled++;
            }

            startPlaybackClock();

            if (Loop)
                loopRestartDelegate = Scheduler.AddDelayed(loopRestartAction, Math.Max(1, horizonTime - CurrentTime));
        }

        private void triggerSample(TimedSample evt)
        {
            if (!playing || previewKeysoundManager == null)
                return;

            try
            {
                var sample = previewKeysoundManager.GetPreparedSample(evt.Filename);

                if (sample == null)
                    return;

                SampleChannel channel = sample.GetChannel();
                channel.Play();
                activeChannels.Add(channel);

                pruneStoppedChannels();
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] BmsChartPreviewPlayer: failed to play sample '{evt.Filename}': {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
            }
        }

        private void pruneStoppedChannels()
        {
            for (int i = activeChannels.Count - 1; i >= 0; i--)
            {
                SampleChannel ch = activeChannels[i];

                if (ch.Playing)
                    continue;

                if (!ch.IsDisposed && !ch.ManualFree)
                {
                    try
                    {
                        ch.Dispose();
                    }
                    catch
                    {
                        // ignored — disposal race with audio thread is harmless here.
                    }
                }

                activeChannels.RemoveAt(i);
            }
        }

        private void stopActiveChannels()
        {
            foreach (SampleChannel ch in activeChannels)
            {
                try
                {
                    ch.Stop();

                    if (!ch.IsDisposed && !ch.ManualFree)
                        ch.Dispose();
                }
                catch
                {
                    // ignored — see pruneStoppedChannels.
                }
            }

            activeChannels.Clear();
        }

        private void restartLoop()
        {
            if (!playing || currentBeatmap == null)
                return;

            // Cancel the current set of scheduled triggers and active channels, then restart.
            foreach (var d in scheduledTriggers)
                d.Cancel();

            scheduledTriggers.Clear();
            stopActiveChannels();

            loopStartTime = previewStartTime;
            seekPlaybackClock(loopStartTime);
            scheduleAllSamples();
            // scheduleAllSamples re-arms loopRestartDelegate.
        }

        private double getPlaybackEndTime()
        {
            if (currentBeatmap == null)
                return 0;

            double beatmapLength = currentBeatmap.BeatmapInfo.Length;

            if (beatmapLength > 0)
                return beatmapLength;

            double lastSampleTime = timeline.Count == 0 ? 0 : timeline[^1].Time;
            return Math.Max(lastSampleTime, previewStartTime + LoopAfter);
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

        private readonly struct TimedSample
        {
            public TimedSample(double time, string filename, bool isBackground)
            {
                Time = time;
                Filename = filename;
                IsBackground = isBackground;
            }

            public double Time { get; }
            public string Filename { get; }

            // Currently informational only — consumers may want to weight or mute one of the streams in future.
            public bool IsBackground { get; }
        }
    }
}
