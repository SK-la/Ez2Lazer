// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Screens;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Overlays;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Screens.Edit;
using osu.Game.Skinning;
using osu.Game.Storyboards;

namespace osu.Game.EzOsuGame.Audio
{
    /// <summary>
    /// Plays editor preview samples against the editor's authoritative clock.
    /// </summary>
    internal partial class EditorPreviewAudioController : CompositeDrawable, IExternalPreviewPlaybackSource
    {
        private readonly PreviewAudioSession audioSession = new PreviewAudioSession();

        [Resolved(canBeNull: true)]
        private Editor? editor { get; set; }

        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

        [Resolved]
        private ISkinSource skinSource { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private IBindable<WorkingBeatmap>? workingBeatmap { get; set; }

        [Resolved(canBeNull: true)]
        private IEditorChangeHandler? changeHandler { get; set; }

        [Resolved(canBeNull: true)]
        private MusicController? musicController { get; set; }

        private IBindable<double> hitsoundVolume = null!;
        private IBindable<double> musicVolume = null!;
        private bool seekPending = true;
        private bool wasRunning;
        private bool disposed;
        private bool externallyActive = true;
        private double lastClockTime;
        private double previewEventEndTime;
        private const double preview_event_tail_ms = 1000;

        public double CurrentTime => editorClock.CurrentTime;

        public double EndTime => Math.Max(0, editorClock.TrackLength);

        public bool IsActive => !disposed && externallyActive && (editor == null || editor.IsCurrentScreen() && editor.Mode.Value == EditorScreenMode.Compose);

        /// <inheritdoc />
        public bool HandlesHitObjectSamples => true;

        /// <inheritdoc />
        public bool HandlesStoryboardSamples => true;

        public bool IsRunning => editorClock.IsRunning;

        public EditorPreviewAudioController()
        {
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager configManager, AudioManager audioManager)
        {
            hitsoundVolume = configManager.GetBindable<double>(OsuSetting.HitsoundVolume);
            musicVolume = audioManager.VolumeTrack;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            editorBeatmap.HitObjectAdded += onHitObjectChanged;
            editorBeatmap.HitObjectRemoved += onHitObjectChanged;
            editorBeatmap.HitObjectUpdated += onHitObjectChanged;
            editorBeatmap.BeatmapReprocessed += queueTimelineRebuild;
            editorClock.SeekingOrStopped.ValueChanged += onClockStateChanged;

            if (changeHandler != null)
                changeHandler.OnStateChange += queueTimelineRebuild;

            updateGlobalPlaybackSource();

            rebuildTimeline();
        }

        protected override void Update()
        {
            base.Update();

            updateGlobalPlaybackSource();

            double currentTime = editorClock.CurrentTime;

            if (seekPending || currentTime < lastClockTime)
            {
                if (currentTime != lastClockTime)
                    audioSession.Seek(currentTime);

                seekPending = false;
            }

            bool shouldRun = IsActive
                             && editorClock.IsRunning
                             && !editorClock.SeekingOrStopped.Value
                             && editor?.SamplePlaybackDisabled.Value != true
                             && !editorBeatmap.UpdateInProgress.Value;

            if (!shouldRun)
            {
                bool canDeliverFinalEvents = IsActive
                                             && editor?.SamplePlaybackDisabled.Value != true
                                             && !editorBeatmap.UpdateInProgress.Value;
                bool reachedTimelineEnd = canDeliverFinalEvents && wasRunning && currentTime > lastClockTime && currentTime >= EndTime;

                if (reachedTimelineEnd)
                {
                    // EditorClock may stop on its end boundary before this drawable gets its update.
                    // Deliver events crossed by the final clock step before leaving the timeline.
                    audioSession.AdvanceTo(currentTime);
                    updatePreviewEventEndTime();
                }
                else if (wasRunning)
                    audioSession.PauseSamples();

                if (!reachedTimelineEnd && currentTime != lastClockTime)
                    audioSession.Seek(currentTime);

                wasRunning = false;
                lastClockTime = currentTime;
                return;
            }

            audioSession.ResumeSamples();
            audioSession.AdvanceTo(currentTime);
            updatePreviewEventEndTime();
            wasRunning = true;
            lastClockTime = currentTime;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                if (musicController is { } music && ReferenceEquals(music.PreviewPlaybackSource, this))
                    music.SetPreviewPlaybackSource(null);

                editorBeatmap.HitObjectAdded -= onHitObjectChanged;
                editorBeatmap.HitObjectRemoved -= onHitObjectChanged;
                editorBeatmap.HitObjectUpdated -= onHitObjectChanged;
                editorBeatmap.BeatmapReprocessed -= queueTimelineRebuild;
                editorClock.SeekingOrStopped.ValueChanged -= onClockStateChanged;

                if (changeHandler != null)
                    changeHandler.OnStateChange -= queueTimelineRebuild;

                disposed = true;
                audioSession.Dispose();
                previewEventEndTime = 0;
                editorClock.PreviewEventEndTime = 0;
            }

            base.Dispose(isDisposing);
        }

        public void Seek(double time) => editorClock.Seek(time);

        public void Restart() => Seek(0);

        public void SetPlaying(bool playing)
        {
            if (disposed)
                return;

            if (playing)
            {
                editorClock.Start();
                audioSession.ResumeSamples();
            }
            else
            {
                editorClock.Stop();
                audioSession.PauseSamples();
            }
        }

        internal void SetActive(bool active)
        {
            if (externallyActive == active)
                return;

            externallyActive = active;

            if (active)
            {
                updateGlobalPlaybackSource();
                return;
            }

            audioSession.PauseSamples();
            editorClock.PreviewEventEndTime = 0;

            if (musicController is { } music && ReferenceEquals(music.PreviewPlaybackSource, this))
                music.SetPreviewPlaybackSource(null);
        }

        private void onHitObjectChanged(HitObject _) => queueTimelineRebuild();

        private void queueTimelineRebuild() => Scheduler.AddOnce(rebuildTimeline);

        private void onClockStateChanged(ValueChangedEvent<bool> state)
        {
            if (state.NewValue)
                seekPending = true;
        }

        private void updateGlobalPlaybackSource()
        {
            bool shouldOwnSource = IsActive;
            editorClock.PreviewEventEndTime = shouldOwnSource ? previewEventEndTime : 0;

            if (shouldOwnSource)
                musicController?.SetPreviewPlaybackSource(this);
            else if (musicController is { } music && ReferenceEquals(music.PreviewPlaybackSource, this))
                music.SetPreviewPlaybackSource(null);
        }

        private void updatePreviewEventEndTime()
        {
            double sampleEndTime = audioSession.LatestSampleEndTime;

            if (sampleEndTime <= previewEventEndTime)
                return;

            previewEventEndTime = sampleEndTime;

            if (IsActive)
                editorClock.ExtendPreviewEventEndTime(previewEventEndTime);
        }

        private void rebuildTimeline()
        {
            var events = new List<PreviewAudioEvent>();
            IPreviewAudioEventProvider? eventProvider = workingBeatmap?.Value is IPreviewAudioEventProvider provider ? provider : null;

            if (eventProvider != null)
                events.AddRange(eventProvider.GetPreviewAudioEvents(editorBeatmap.PlayableBeatmap));
            else
            {
                foreach (HitObject hitObject in editorBeatmap.HitObjects)
                    addHitObjectEvents(hitObject, events);
            }

            bool storyboardCarriesMusic = workingBeatmap?.Value is { } working
                                          && StoryboardSampleInfoExtensions.CarriesBackgroundMusicIn(working);
            bool storyboardIsNoteAudio = StoryboardSampleInfoExtensions.IsNoteAudioIn(editorBeatmap.BeatmapInfo.Ruleset);

            foreach (StoryboardLayer layer in editorBeatmap.Storyboard.Layers)
            {
                foreach (IStoryboardElement element in layer.Elements)
                {
                    if (element is not StoryboardSampleInfo sample)
                        continue;

                    PreviewAudioVolume volume = sample.IsHitsound || storyboardIsNoteAudio && !storyboardCarriesMusic
                        ? PreviewAudioVolume.Hitsound
                        : storyboardCarriesMusic ? PreviewAudioVolume.Music : PreviewAudioVolume.Unadjusted;

                    ISampleInfo sampleInfo = sample.IsHitsound || !(storyboardCarriesMusic || storyboardIsNoteAudio)
                        ? sample
                        : new HitsoundClassifiedStoryboardSampleInfo(sample);

                    float sampleVolume = (float)Math.Clamp(sample.Volume / 100.0, 0, 1);
                    events.Add(new PreviewAudioEvent(sample.StartTime, sampleInfo, volume, sampleVolume));
                }
            }

            audioSession.SetTimeline(events, resolveSample, configureSample);
            audioSession.Seek(editorClock.CurrentTime);
            previewEventEndTime = events.Count > 0 ? Math.Max(0, events.Max(audioEvent => audioEvent.Time) + preview_event_tail_ms) : 0;
            editorClock.PreviewEventEndTime = IsActive ? previewEventEndTime : 0;
            seekPending = false;
        }

        private static void addHitObjectEvents(HitObject hitObject, ICollection<PreviewAudioEvent> events)
        {
            ISampleInfo[] sampleInfos = hitObject.Samples
                                                 .Concat(hitObject.AuxiliarySamples)
                                                 .Cast<ISampleInfo>()
                                                 .ToArray();

            if (sampleInfos.Length > 0)
                events.Add(new PreviewAudioEvent(hitObject.StartTime, sampleInfos, PreviewAudioVolume.Hitsound, 1));

            foreach (HitObject nestedHitObject in hitObject.NestedHitObjects)
                addHitObjectEvents(nestedHitObject, events);
        }

        private ISample? resolveSample(ISampleInfo sampleInfo)
        {
            IPreviewAudioEventProvider? eventProvider = workingBeatmap?.Value is IPreviewAudioEventProvider provider ? provider : null;

            if (eventProvider != null && eventProvider.TryResolvePreviewSample(sampleInfo, out ISample? sample))
                return sample;

            return skinSource.GetSample(sampleInfo);
        }

        private void configureSample(SampleChannel channel, PreviewAudioEvent audioEvent, ISampleInfo sampleInfo)
        {
            channel.BindAdjustments(editorClock.AudioAdjustments);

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

                case PreviewAudioVolume.Unadjusted:
                    break;
            }
        }
    }
}
