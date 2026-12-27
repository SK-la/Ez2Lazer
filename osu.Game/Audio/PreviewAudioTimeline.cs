// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Storyboards;

namespace osu.Game.Audio
{
    /// <summary>
    /// A sample event on a preview's master timeline.
    /// </summary>
    public readonly struct PreviewAudioEvent
    {
        /// <summary>
        /// The event's position in milliseconds.
        /// </summary>
        public readonly double Time;

        /// <summary>
        /// The sample definitions to resolve and play together when the event becomes due.
        /// </summary>
        public IReadOnlyList<ISampleInfo> SampleInfos { get; }

        /// <summary>
        /// The volume domain used by the playback host.
        /// </summary>
        public readonly PreviewAudioVolume Volume;

        /// <summary>
        /// The sample's volume as a value between 0 and 1.
        /// </summary>
        public readonly float SampleVolume;

        public PreviewAudioEvent(double time, ISampleInfo sampleInfo, PreviewAudioVolume volume, float sampleVolume)
            : this(time, new[] { sampleInfo }, volume, sampleVolume)
        {
        }

        public PreviewAudioEvent(double time, IReadOnlyList<ISampleInfo> sampleInfos, PreviewAudioVolume volume, float sampleVolume)
        {
            ArgumentNullException.ThrowIfNull(sampleInfos);

            if (sampleInfos.Count == 0)
                throw new ArgumentException("A preview audio event must contain at least one sample definition.", nameof(sampleInfos));

            Time = time;
            SampleInfos = sampleInfos;
            Volume = volume;
            SampleVolume = sampleVolume;
        }
    }

    /// <summary>
    /// The volume control applied to a preview sample event.
    /// </summary>
    public enum PreviewAudioVolume
    {
        /// <summary>
        /// The event follows the configured hitsound volume.
        /// </summary>
        Hitsound,

        /// <summary>
        /// The event follows the configured music volume.
        /// </summary>
        Music,

        /// <summary>
        /// The event uses only its own sample volume.
        /// </summary>
        Unadjusted,
    }

    /// <summary>
    /// Provides rule-set-specific sample events and sample resolution for non-gameplay previews.
    /// </summary>
    public interface IPreviewAudioEventProvider
    {
        /// <summary>
        /// Creates sample events for the supplied beatmap, including any rule-set-owned background events.
        /// </summary>
        IEnumerable<PreviewAudioEvent> GetPreviewAudioEvents(IBeatmap beatmap);

        /// <summary>
        /// Attempts to resolve a sample using rule-set-owned resources.
        /// </summary>
        /// <returns>Whether the provider owns this sample definition, even if the sample could not be loaded.</returns>
        bool TryResolvePreviewSample(ISampleInfo sampleInfo, out ISample? sample);
    }

    internal sealed class HitsoundClassifiedStoryboardSampleInfo : StoryboardSampleInfo
    {
        private readonly StoryboardSampleInfo inner;

        public HitsoundClassifiedStoryboardSampleInfo(StoryboardSampleInfo inner)
            : base(inner.Source, inner.Path, inner.StartTime, inner.Volume)
        {
            this.inner = inner;
        }

        public override bool IsHitsound => true;

        public override int Volume => inner.Volume;

        public override IEnumerable<string> LookupNames => inner.LookupNames;
    }

    /// <summary>
    /// Advances timestamped sample events against a caller-provided playback position.
    /// </summary>
    public sealed class PreviewAudioTimeline
    {
        private PreviewAudioEvent[] events = Array.Empty<PreviewAudioEvent>();
        private int nextEventIndex;

        /// <summary>
        /// The number of sample events in the timeline.
        /// </summary>
        public int Count => events.Length;

        /// <summary>
        /// Replaces the event list, preserving source order for events with equal timestamps.
        /// </summary>
        public void SetEvents(IEnumerable<PreviewAudioEvent> audioEvents)
        {
            ArgumentNullException.ThrowIfNull(audioEvents);

            events = audioEvents
                     .Select((audioEvent, index) => (audioEvent, index))
                     .OrderBy(entry => entry.audioEvent.Time)
                     .ThenBy(entry => entry.index)
                     .Select(entry => entry.audioEvent)
                     .ToArray();

            nextEventIndex = 0;
        }

        /// <summary>
        /// Moves the event cursor to the first event at or after <paramref name="time"/>.
        /// </summary>
        public void Seek(double time)
        {
            int low = 0;
            int high = events.Length;

            while (low < high)
            {
                int middle = low + (high - low) / 2;

                if (events[middle].Time < time)
                    low = middle + 1;
                else
                    high = middle;
            }

            nextEventIndex = low;
        }

        /// <summary>
        /// Delivers every event due at or before <paramref name="time"/> in timestamp order.
        /// </summary>
        /// <returns>The number of delivered events.</returns>
        public int AdvanceTo(double time, Action<PreviewAudioEvent> deliver)
        {
            ArgumentNullException.ThrowIfNull(deliver);

            int delivered = 0;

            while (nextEventIndex < events.Length && events[nextEventIndex].Time <= time)
            {
                PreviewAudioEvent audioEvent = events[nextEventIndex++];
                deliver(audioEvent);
                delivered++;
            }

            return delivered;
        }
    }

    /// <summary>
    /// Plays resolved sample events from a preview timeline and owns their active channels.
    /// </summary>
    /// <remarks>
    /// The caller supplies the authoritative playback position. The timeline resolves each sample only when its event
    /// becomes due, and seeking resets the event cursor so events from the skipped interval are not played.
    /// </remarks>
    public sealed class PreviewAudioSession : IDisposable
    {
        private readonly PreviewAudioTimeline timeline = new PreviewAudioTimeline();
        private readonly List<ActiveSampleChannel> activeChannels = new List<ActiveSampleChannel>();
        private readonly BindableNumber<double> playbackFrequency = new BindableNumber<double>(1);
        private readonly Action<PreviewAudioEvent> playEvent;
        private Func<ISampleInfo, ISample?>? resolveSample;
        private Action<SampleChannel, PreviewAudioEvent, ISampleInfo>? configureChannel;
        private bool disposed;

        public PreviewAudioSession()
        {
            playEvent = play;
        }

        /// <summary>
        /// The number of events in the current timeline.
        /// </summary>
        public int EventCount => timeline.Count;

        /// <summary>
        /// The latest known end time of any resolved sample on the current timeline.
        /// </summary>
        public double LatestSampleEndTime { get; private set; }

        /// <summary>
        /// Installs a new timeline and its on-demand sample resolver.
        /// </summary>
        public void SetTimeline(IEnumerable<PreviewAudioEvent> events, Func<ISampleInfo, ISample?> sampleResolver, Action<SampleChannel, PreviewAudioEvent, ISampleInfo>? channelConfigurer = null)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ArgumentNullException.ThrowIfNull(sampleResolver);

            stopActiveChannels();
            timeline.SetEvents(events);
            resolveSample = sampleResolver;
            configureChannel = channelConfigurer;
            LatestSampleEndTime = 0;
        }

        /// <summary>
        /// Resets playback to the first event at or after the given position and stops currently playing preview samples.
        /// </summary>
        public void Seek(double time)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            stopActiveChannels();
            timeline.Seek(time);
        }

        /// <summary>
        /// Plays all sample definitions in events due at or before <paramref name="time"/>.
        /// </summary>
        /// <returns>The number of events delivered, including events whose sample could not be resolved.</returns>
        public int AdvanceTo(double time)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            int delivered = timeline.AdvanceTo(time, playEvent);
            updateLoadedSampleEndTimes();
            pruneStoppedChannels();
            return delivered;
        }

        /// <summary>
        /// Stops active sample channels while preserving the event cursor.
        /// </summary>
        public void StopSamples()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            stopActiveChannels();
        }

        /// <summary>
        /// Pauses active sample channels while retaining their playback positions and the event cursor.
        /// </summary>
        public void PauseSamples()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            playbackFrequency.Value = 0;
        }

        /// <summary>
        /// Resumes active sample channels from their paused positions.
        /// </summary>
        public void ResumeSamples()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            playbackFrequency.Value = 1;
        }

        /// <summary>
        /// Stops active preview samples and removes the current timeline.
        /// </summary>
        public void Stop()
        {
            if (disposed)
                return;

            StopSamples();
            playbackFrequency.Value = 1;
            timeline.SetEvents(Array.Empty<PreviewAudioEvent>());
            resolveSample = null;
            configureChannel = null;
            LatestSampleEndTime = 0;
        }

        public void Dispose()
        {
            if (disposed)
                return;

            Stop();
            disposed = true;
        }

        private void play(PreviewAudioEvent audioEvent)
        {
            foreach (ISampleInfo sampleInfo in audioEvent.SampleInfos)
            {
                SampleChannel? channel = null;

                try
                {
                    ISample? sample = resolveSample?.Invoke(sampleInfo);

                    if (sample == null)
                        continue;

                    channel = sample.GetChannel();
                    channel.Volume.Value = audioEvent.SampleVolume;
                    channel.AddAdjustment(AdjustableProperty.Frequency, playbackFrequency);
                    configureChannel?.Invoke(channel, audioEvent, sampleInfo);
                    channel.Play();
                    activeChannels.Add(new ActiveSampleChannel(channel, sample, audioEvent.Time));
                }
                catch (Exception ex)
                {
                    if (channel != null)
                        disposeChannel(channel);

                    Logger.Log($"Preview audio sample failed: {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                }
            }
        }

        private void pruneStoppedChannels()
        {
            for (int i = activeChannels.Count - 1; i >= 0; i--)
            {
                SampleChannel channel = activeChannels[i].Channel;

                if (!channel.IsDisposed && channel.Playing)
                    continue;

                disposeChannel(channel);
                activeChannels.RemoveAt(i);
            }
        }

        private void stopActiveChannels()
        {
            foreach (ActiveSampleChannel activeChannel in activeChannels)
            {
                try
                {
                    activeChannel.Channel.Stop();
                    disposeChannel(activeChannel.Channel);
                }
                catch
                {
                    // The audio thread may dispose a channel concurrently.
                }
            }

            activeChannels.Clear();
        }

        private void updateLoadedSampleEndTimes()
        {
            foreach (ActiveSampleChannel activeChannel in activeChannels)
            {
                if (activeChannel.Sample.IsLoaded)
                    LatestSampleEndTime = Math.Max(LatestSampleEndTime, activeChannel.StartTime + activeChannel.Sample.Length);
            }
        }

        private static void disposeChannel(SampleChannel channel)
        {
            if (channel.IsDisposed || channel.ManualFree)
                return;

            try
            {
                channel.Dispose();
            }
            catch
            {
                // The audio thread may dispose a channel concurrently.
            }
        }

        private readonly struct ActiveSampleChannel
        {
            public readonly SampleChannel Channel;
            public readonly ISample Sample;
            public readonly double StartTime;

            public ActiveSampleChannel(SampleChannel channel, ISample sample, double startTime)
            {
                Channel = channel;
                Sample = sample;
                StartTime = startTime;
            }
        }
    }
}
