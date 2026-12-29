// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Logging;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Overlays;
using osu.Game.Storyboards;

namespace osu.Game.Screens.Play
{
    /// <summary>
    /// A <see cref="GameplayClockContainer"/> which uses a <see cref="WorkingBeatmap"/> as a source.
    /// <para>
    /// This is the most complete <see cref="GameplayClockContainer"/> which takes into account all user and platform offsets,
    /// and provides implementations for user actions such as skipping or adjusting playback rates that may occur during gameplay.
    /// </para>
    /// </summary>
    /// <remarks>
    /// This is intended to be used as a single controller for gameplay, or as a reference source for other <see cref="GameplayClockContainer"/>s.
    /// </remarks>
    public partial class MasterGameplayClockContainer : GameplayClockContainer, IBeatSyncProvider
    {
        /// <summary>
        /// Duration before gameplay start time required before skip button displays.
        /// </summary>
        public const double MINIMUM_SKIP_TIME = 1000;

        public readonly BindableNumber<double> UserPlaybackRate = new BindableDouble(1)
        {
            MinValue = 0.05,
            MaxValue = 2,
            Precision = 0.01,
        };

        /// <summary>
        /// Whether the audio playback rate should be validated.
        /// Mostly disabled for tests.
        /// </summary>
        internal bool ShouldValidatePlaybackRate { get; init; }

        /// <summary>
        /// Whether the audio playback is within acceptable ranges.
        /// Will become false if audio playback is not going as expected.
        /// </summary>
        public IBindable<bool> PlaybackRateValid => playbackRateValid;

        private readonly Bindable<bool> playbackRateValid = new Bindable<bool>(true);

        private readonly IBeatmap beatmap;

        private Track track;

        private double? introSkipDestination;

        [Resolved]
        private MusicController musicController { get; set; } = null!;

        /// <summary>
        /// Create a new master gameplay clock container.
        /// </summary>
        /// <param name="working">The beatmap to be used for time and metadata references.</param>
        /// <param name="gameplayStartTime">The latest time which should be used when introducing gameplay. Will be used when skipping forward.</param>
        public MasterGameplayClockContainer(WorkingBeatmap working, double gameplayStartTime)
            : base(working.Track, applyOffsets: true, requireDecoupling: true)
        {
            beatmap = working.Beatmap;
            track = working.Track;

            GameplayStartTime = gameplayStartTime;
            StartTime = findEarliestStartTime(gameplayStartTime, beatmap, working.Storyboard);
        }

        private static double findEarliestStartTime(double gameplayStartTime, IBeatmap beatmap, Storyboard storyboard)
        {
            // here we are trying to find the time to start playback from the "zero" point.
            // generally this is either zero, or some point earlier than zero in the case of storyboards, lead-ins etc.

            // start with the originally provided latest time (if before zero).
            double time = Math.Min(0, gameplayStartTime);

            // if a storyboard is present, it may dictate the appropriate start time by having events in negative time space.
            // this is commonly used to display an intro before the audio track start.
            double? firstStoryboardEvent = storyboard.EarliestEventTime;
            if (firstStoryboardEvent != null)
                time = Math.Min(time, firstStoryboardEvent.Value);

            // some beatmaps specify a current lead-in time which should be used instead of the ruleset-provided value when available.
            // this is not available as an option in the live editor but can still be applied via .osu editing.
            double firstHitObjectTime = beatmap.HitObjects.First().StartTime;
            if (beatmap.AudioLeadIn > 0)
                time = Math.Min(time, firstHitObjectTime - beatmap.AudioLeadIn);

            return time;
        }

        /// <summary>
        /// Whether the clock is currently frozen in place before t=0 for intro lane/speed adjustments.
        /// </summary>
        public bool IsHoldingIntroForAdjustment { get; private set; }

        internal bool IsIntroHoldArmed => introHoldArmed;

        internal event Action? IntroHoldGatePassed;

        internal Func<double>? IntroHoldWallClockMs { get; init; }

        private const double intro_hold_gate_ceiling_ms = -10;

        private bool introHoldConfigured;
        private double introHoldConfiguredGateTime;
        private double introHoldReleaseGraceMs;
        private double introHoldMaxMs;

        private bool introHoldArmed;
        private double introHoldGateTime;
        private bool introHoldGatePassed;
        private bool introHoldAdjustActive;
        private bool introHoldHasPendingAdjustment;
        private double? introHoldLastAdjustWallTimeMs;
        private double? introHoldStartWallTimeMs;
        private bool resettingIntroHold;

        public override void Seek(double time)
        {
            elapsedValidationTime = null;

            base.Seek(time);

            if (!resettingIntroHold)
            {
                releaseIntroAdjustmentHold(resumeIfUnpaused: true);

                if (introHoldArmed && !introHoldGatePassed && time > introHoldGateTime)
                    markIntroHoldGatePassed();
            }
        }

        public override void Reset(double? time = null, bool startClock = false)
        {
            bool wasUnpaused = !IsPaused.Value;
            resettingIntroHold = true;

            try
            {
                base.Reset(time, startClock);
            }
            finally
            {
                resettingIntroHold = false;
            }

            resetIntroHoldState();

            // When Reset() is invoked while already unpaused, base.Reset() stops GameplayClock without toggling IsPaused,
            // so base.Start() returns early. Restart GameplayClock via SchedulerAfterChildren to match Start() semantics.
            if (wasUnpaused && !IsPaused.Value)
            {
                SchedulerAfterChildren.Add(() =>
                {
                    if (!IsPaused.Value && !IsHoldingIntroForAdjustment && !GameplayClock.IsRunning)
                        StartGameplayClock();
                });
            }
        }

        protected override void StartGameplayClock()
        {
            addAdjustmentsToTrack();
            base.StartGameplayClock();
        }

        protected override void StopGameplayClock()
        {
            releaseIntroAdjustmentHold(resumeIfUnpaused: false);
            base.StopGameplayClock();
        }

        /// <summary>
        /// Arms an in-place pre-zero hold gate that freezes <see cref="GameplayClockContainer.GameplayClock"/> without
        /// toggling <see cref="GameplayClockContainer.IsPaused"/> or rewinding time while intro adjustments are active.
        /// Long-intro beatmaps (<see cref="GameplayClockContainer.StartTime"/> &gt;= -10) are never armed.
        /// </summary>
        /// <param name="holdGateTime">Beatmap time (ms, must be &lt; 0) at which active adjustments hold playback.</param>
        /// <param name="releaseGraceMs">Wall-clock grace duration (ms) after the last adjustment before releasing.</param>
        /// <param name="maxHoldMs">Maximum wall-clock duration (ms) playback may remain frozen.</param>
        public void ConfigureIntroAdjustmentHold(double holdGateTime, double releaseGraceMs, double maxHoldMs)
        {
            releaseIntroAdjustmentHold(resumeIfUnpaused: true);

            introHoldConfigured = false;
            introHoldArmed = false;
            introHoldGatePassed = false;

            if (!double.IsFinite(holdGateTime) || holdGateTime >= 0)
                return;

            double clampedGraceMs = double.IsFinite(releaseGraceMs) ? Math.Max(0, releaseGraceMs) : 0;
            double clampedMaxMs = double.IsFinite(maxHoldMs) ? Math.Max(0, maxHoldMs) : 0;

            if (clampedMaxMs <= 0)
                return;

            introHoldConfigured = true;
            introHoldConfiguredGateTime = holdGateTime;
            introHoldReleaseGraceMs = clampedGraceMs;
            introHoldMaxMs = clampedMaxMs;

            armIntroHoldIfEligible();

            if (introHoldArmed && introHoldAdjustActive)
            {
                introHoldHasPendingAdjustment = true;
                introHoldLastAdjustWallTimeMs = currentIntroHoldWallTimeMs();
            }
        }

        /// <summary>
        /// Updates whether a continuous intro adjustment control is currently held active.
        /// </summary>
        public void SetIntroAdjustmentActive(bool isActive)
        {
            introHoldAdjustActive = isActive;

            if (!introHoldArmed || introHoldGatePassed)
                return;

            if (isActive || introHoldHasPendingAdjustment || IsHoldingIntroForAdjustment)
            {
                introHoldHasPendingAdjustment = true;
                introHoldLastAdjustWallTimeMs = currentIntroHoldWallTimeMs();
            }
        }

        /// <summary>
        /// Records a discrete intro adjustment pulse (such as a scroll speed step).
        /// </summary>
        public void PulseIntroAdjustment()
        {
            if (!introHoldArmed || introHoldGatePassed)
                return;

            introHoldHasPendingAdjustment = true;
            introHoldLastAdjustWallTimeMs = currentIntroHoldWallTimeMs();
        }

        /// <summary>
        /// Notifies the clock of an intro adjustment state change.
        /// </summary>
        public void NotifyIntroAdjustment(bool isActive) => SetIntroAdjustmentActive(isActive);

        /// <summary>
        /// Immediately releases any active intro adjustment hold and resumes playback if unpaused.
        /// </summary>
        public void ReleaseIntroAdjustmentHold() => releaseIntroAdjustmentHold(resumeIfUnpaused: true);

        /// <summary>
        /// Ensures gameplay starts with at least <paramref name="leadInBeatmapMs"/> beatmap milliseconds of intro lead-in
        /// (anchored either before the first hit object or before track time <c>0</c>)
        /// and protects that lead-in window from being skipped past.
        /// </summary>
        /// <param name="leadInBeatmapMs">Minimum lead-in duration in beatmap milliseconds.</param>
        /// <param name="firstObjectTime">Optional first hit object start time; defaults to the beatmap's first hit object.</param>
        /// <param name="anchorBeforeTrackStart">
        /// When <see langword="true"/>, anchors the protected lead-in directly before track time <c>0</c> (<c>-leadInBeatmapMs</c>)
        /// instead of <c>firstObjectTime - leadInBeatmapMs</c>.
        /// </param>
        /// <returns>The effective intro skip destination, or <see langword="null"/> if no lead-in override was applied.</returns>
        public double? ApplyMinimumIntroLeadIn(double leadInBeatmapMs, double? firstObjectTime = null, bool anchorBeforeTrackStart = false)
        {
            if (!double.IsFinite(leadInBeatmapMs) || leadInBeatmapMs <= 0)
            {
                introSkipDestination = null;
                return null;
            }

            double protectedIntroStart;

            if (anchorBeforeTrackStart)
            {
                protectedIntroStart = -leadInBeatmapMs;
            }
            else
            {
                double firstTime = firstObjectTime
                                   ?? (beatmap.HitObjects.Count > 0 ? beatmap.HitObjects[0].StartTime : GameplayStartTime);
                protectedIntroStart = firstTime - leadInBeatmapMs;
            }

            StartTime = Math.Min(StartTime, protectedIntroStart);

            double skipDestination = Math.Min(GameplayStartTime - MINIMUM_SKIP_TIME, protectedIntroStart);
            introSkipDestination = skipDestination;
            return skipDestination;
        }

        /// <summary>
        /// Skip forward to the next valid skip point.
        /// </summary>
        /// <param name="fullLength"><c>true</c> to skip as close to gameplay as possible, or <c>false</c> to skip only to the next valid skip point.</param>
        public void Skip(bool fullLength = false)
        {
            ReleaseIntroAdjustmentHold();

            double skipTarget = introSkipDestination ?? (GameplayStartTime - MINIMUM_SKIP_TIME);

            if (introSkipDestination.HasValue)
            {
                if (GameplayClock.CurrentTime >= skipTarget)
                    return;
            }
            else if (GameplayClock.CurrentTime > skipTarget)
            {
                return;
            }

            if (!fullLength && StartTime < -10000 && GameplayClock.CurrentTime < 0 && skipTarget > 6000)
                // double skip exception for storyboards with very long intros
                skipTarget = 0;

            Seek(skipTarget);
        }

        /// <summary>
        /// Changes the backing clock to avoid using the originally provided track.
        /// </summary>
        public void StopUsingBeatmapClock()
        {
            removeAdjustmentsFromTrack();

            track = new TrackVirtual(track.Length);
            track.Seek(CurrentTime);
            if (IsRunning)
                track.Start();
            ChangeSource(track);

            addAdjustmentsToTrack();
        }

        protected override void Update()
        {
            base.Update();
            updateIntroAdjustmentHold();
            checkPlaybackValidity();
        }

        private double currentIntroHoldWallTimeMs()
            => IntroHoldWallClockMs?.Invoke() ?? (Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency);

        private void armIntroHoldIfEligible()
        {
            if (!introHoldConfigured || StartTime >= intro_hold_gate_ceiling_ms || introHoldConfiguredGateTime >= 0)
            {
                introHoldArmed = false;
                return;
            }

            introHoldGateTime = Math.Max(StartTime, introHoldConfiguredGateTime);
            introHoldArmed = true;
        }

        private void resetIntroHoldState()
        {
            IsHoldingIntroForAdjustment = false;
            introHoldGatePassed = false;
            introHoldStartWallTimeMs = null;
            introHoldHasPendingAdjustment = introHoldAdjustActive;
            introHoldLastAdjustWallTimeMs = introHoldAdjustActive ? currentIntroHoldWallTimeMs() : null;

            armIntroHoldIfEligible();
        }

        private void releaseIntroAdjustmentHold(bool resumeIfUnpaused)
        {
            bool wasHolding = IsHoldingIntroForAdjustment;

            IsHoldingIntroForAdjustment = false;
            introHoldStartWallTimeMs = null;
            introHoldHasPendingAdjustment = false;
            introHoldLastAdjustWallTimeMs = null;

            if (wasHolding && resumeIfUnpaused)
            {
                markIntroHoldGatePassed();

                if (!IsPaused.Value && !GameplayClock.IsRunning)
                {
                    elapsedValidationTime = null;
                    GameplayClock.Start();
                }
            }
        }

        private void updateIntroAdjustmentHold()
        {
            if (!introHoldArmed || introHoldGatePassed)
                return;

            if (IsPaused.Value)
                return;

            if (!IsHoldingIntroForAdjustment && !GameplayClock.IsRunning)
                return;

            double currentTime = GameplayClock.CurrentTime;

            // Never freeze once audio playback has crossed t=0.
            if (!IsHoldingIntroForAdjustment && currentTime >= 0)
            {
                markIntroHoldGatePassed();
                return;
            }

            if (currentTime < introHoldGateTime)
                return;

            double now = currentIntroHoldWallTimeMs();

            if (IsHoldingIntroForAdjustment)
            {
                bool withinMaxHold = introHoldStartWallTimeMs.HasValue && (now - introHoldStartWallTimeMs.Value) < introHoldMaxMs;

                if (withinMaxHold && isIntroAdjustmentStillActive(now))
                    return;

                IsHoldingIntroForAdjustment = false;
                introHoldStartWallTimeMs = null;
                introHoldHasPendingAdjustment = false;
                introHoldLastAdjustWallTimeMs = null;
                markIntroHoldGatePassed();

                elapsedValidationTime = null;
                GameplayClock.Start();
                return;
            }

            if (isIntroAdjustmentStillActive(now))
            {
                IsHoldingIntroForAdjustment = true;
                introHoldStartWallTimeMs = now;
                GameplayClock.Stop();
                return;
            }

            if (currentTime > introHoldGateTime || introHoldGateTime > StartTime)
                markIntroHoldGatePassed();
        }

        private bool isIntroAdjustmentStillActive(double nowWallTimeMs)
        {
            if (introHoldAdjustActive)
                return true;

            if (!introHoldHasPendingAdjustment || !introHoldLastAdjustWallTimeMs.HasValue)
                return false;

            return (nowWallTimeMs - introHoldLastAdjustWallTimeMs.Value) < introHoldReleaseGraceMs;
        }

        private void markIntroHoldGatePassed()
        {
            if (introHoldGatePassed)
                return;

            introHoldGatePassed = true;
            IntroHoldGatePassed?.Invoke();
        }

        #region Clock validation (ensure things are running correctly for local gameplay)

        private double elapsedGameplayClockTime;
        private double? elapsedValidationTime;
        private int playbackDiscrepancyCount;

        private const int allowed_playback_discrepancies = 5;

        private void checkPlaybackValidity()
        {
            if (!ShouldValidatePlaybackRate)
                return;

            if (GameplayClock.IsRunning)
            {
                elapsedGameplayClockTime += GameplayClock.ElapsedFrameTime;

                if (elapsedValidationTime == null)
                    elapsedValidationTime = elapsedGameplayClockTime;
                else
                    elapsedValidationTime += GameplayClock.Rate * Time.Elapsed;

                if (Math.Abs(elapsedGameplayClockTime - elapsedValidationTime!.Value) > 300)
                {
                    if (playbackDiscrepancyCount++ > allowed_playback_discrepancies)
                    {
                        if (playbackRateValid.Value)
                        {
                            playbackRateValid.Value = false;
                            Logger.Log("System audio playback is not working as expected. Some online functionality will not work.\n\nPlease check your audio drivers.", level: LogLevel.Important);
                        }
                    }
                    else
                    {
                        Logger.Log(
                            $"Playback discrepancy detected ({playbackDiscrepancyCount} of allowed {allowed_playback_discrepancies}): {elapsedGameplayClockTime:N1} vs {elapsedValidationTime:N1}");
                    }

                    elapsedValidationTime = null;
                }
            }
        }

        #endregion

        private bool speedAdjustmentsApplied;

        private void addAdjustmentsToTrack()
        {
            if (speedAdjustmentsApplied)
                return;

            musicController.ResetTrackAdjustments();

            track.BindAdjustments(AdjustmentsFromMods);
            track.AddAdjustment(AdjustableProperty.Frequency, UserPlaybackRate);

            speedAdjustmentsApplied = true;
        }

        private void removeAdjustmentsFromTrack()
        {
            if (!speedAdjustmentsApplied)
                return;

            track.UnbindAdjustments(AdjustmentsFromMods);
            track.RemoveAdjustment(AdjustableProperty.Frequency, UserPlaybackRate);

            speedAdjustmentsApplied = false;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            removeAdjustmentsFromTrack();
        }

        ControlPointInfo IBeatSyncProvider.ControlPoints => beatmap.ControlPointInfo;
        ChannelAmplitudes IHasAmplitudes.CurrentAmplitudes => track.CurrentAmplitudes;
        IClock IBeatSyncProvider.Clock => this;
    }
}
