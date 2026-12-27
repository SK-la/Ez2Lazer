// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ListExtensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Extensions.TypeExtensions;
using osu.Framework.Graphics;
using osu.Framework.Input;
using osu.Framework.Lists;
using osu.Framework.Utils;
using osu.Game.Audio;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Audio;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Diagnostics;
using osu.Game.EzOsuGame.Timing;
using osu.Game.Graphics;
using osu.Game.Overlays;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects.Pooling;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Play;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Objects.Drawables
{
    [Cached(typeof(DrawableHitObject))]
    public abstract partial class DrawableHitObject : PoolableDrawableWithLifetime<HitObjectLifetimeEntry>, IAnimationTimeReference
    {
        /// <summary>
        /// Invoked after this <see cref="DrawableHitObject"/>'s applied <see cref="HitObject"/> has had its defaults applied.
        /// </summary>
        public event Action<DrawableHitObject> DefaultsApplied;

        /// <summary>
        /// Invoked after a <see cref="HitObject"/> has been applied to this <see cref="DrawableHitObject"/>.
        /// </summary>
        public event Action<DrawableHitObject> HitObjectApplied;

        /// <summary>
        /// The <see cref="HitObject"/> currently represented by this <see cref="DrawableHitObject"/>.
        /// </summary>
        public HitObject HitObject => Entry?.HitObject;

        /// <summary>
        /// The parenting <see cref="DrawableHitObject"/>, if any.
        /// </summary>
        [CanBeNull]
        protected internal DrawableHitObject ParentHitObject { get; internal set; }

        /// <summary>
        /// The colour used for various elements of this DrawableHitObject.
        /// </summary>
        public readonly Bindable<Color4> AccentColour = new Bindable<Color4>(Color4.Gray);

        protected PausableSkinnableSound Samples { get; private set; }

        private bool samplesLoaded;

        public virtual IEnumerable<HitSampleInfo> GetSamples() => HitObject.Samples;

        private readonly List<DrawableHitObject> nestedHitObjects = new List<DrawableHitObject>();
        public SlimReadOnlyListWrapper<DrawableHitObject> NestedHitObjects => nestedHitObjects.AsSlimReadOnly();

        /// <summary>
        /// Whether this object should handle any user input events.
        /// </summary>
        public bool HandleUserInput { get; set; } = true;

        public override bool PropagatePositionalInputSubTree => HandleUserInput;

        public override bool PropagateNonPositionalInputSubTree => HandleUserInput;

        /// <summary>
        /// Invoked by this or a nested <see cref="DrawableHitObject"/> after a <see cref="JudgementResult"/> has been applied.
        /// </summary>
        public event Action<DrawableHitObject, JudgementResult> OnNewResult;

        /// <summary>
        /// Invoked by this or a nested <see cref="DrawableHitObject"/> prior to a <see cref="JudgementResult"/> being reverted.
        /// </summary>
        /// <remarks>
        /// This is only invoked if this <see cref="DrawableHitObject"/> is alive when the result is reverted.
        /// </remarks>
        public event Action<DrawableHitObject, JudgementResult> OnRevertResult;

        /// <summary>
        /// Invoked when a new nested hit object is created by <see cref="CreateNestedHitObject" />.
        /// </summary>
        internal event Action<DrawableHitObject> OnNestedDrawableCreated;

        /// <summary>
        /// Whether a visual indicator should be displayed when a scoring result occurs.
        /// </summary>
        public virtual bool DisplayResult => true;

        /// <summary>
        /// The scoring result of this <see cref="DrawableHitObject"/>.
        /// </summary>
        public JudgementResult Result => Entry?.Result;

        /// <summary>
        /// Whether this <see cref="DrawableHitObject"/> has been hit. This occurs if <see cref="Result"/> is hit.
        /// Note: This does NOT include nested hitobjects.
        /// </summary>
        public bool IsHit => Result?.IsHit ?? false;

        /// <summary>
        /// Whether this <see cref="DrawableHitObject"/> has been judged.
        /// Note: This does NOT include nested hitobjects.
        /// </summary>
        public bool Judged => Entry?.Judged ?? false;

        /// <summary>
        /// Whether this <see cref="DrawableHitObject"/> and all of its nested <see cref="DrawableHitObject"/>s have been judged.
        /// </summary>
        public bool AllJudged => Entry?.AllJudged ?? false;

        /// <summary>
        /// The relative X position of this hit object for sample playback balance adjustment.
        /// </summary>
        /// <remarks>
        /// This is a range of 0..1 (0 for far-left, 0.5 for centre, 1 for far-right).
        /// Dampening is post-applied to ensure the effect is not too intense.
        /// </remarks>
        protected virtual float SamplePlaybackPosition => 0.5f;

        public readonly Bindable<double> StartTimeBindable = new Bindable<double>();
        private readonly BindableList<HitSampleInfo> samplesBindable = new BindableList<HitSampleInfo>();
        private readonly Bindable<int> comboIndexBindable = new Bindable<int>();

        private readonly IBindable<float> positionalHitsoundsLevel = new Bindable<float>();
        private readonly IBindable<float> comboColourBrightness = new Bindable<float>();
        private readonly Bindable<int> comboIndexWithOffsetsBindable = new Bindable<int>();

        protected override bool RequiresChildrenUpdate => true;

        public override bool IsPresent => base.IsPresent || State.Value == ArmedState.Idle && Clock.IsNotNull() && Clock.CurrentTime >= LifetimeStart;

        private readonly Bindable<ArmedState> state = new Bindable<ArmedState>();

        /// <summary>
        /// The state of this <see cref="DrawableHitObject"/>.
        /// </summary>
        /// <remarks>
        /// For pooled hitobjects, <see cref="ApplyCustomUpdateState"/> is recommended to be used instead for better editor/rewinding support.
        /// </remarks>
        public IBindable<ArmedState> State => state;

        [Resolved(CanBeNull = true)]
        private IPooledHitObjectProvider pooledObjectProvider { get; set; }

        [Resolved(CanBeNull = true)]
        [CanBeNull]
        private GameplayState gameplayState { get; set; }

        [Resolved(CanBeNull = true)]
        private DrawableRuleset drawableRuleset { get; set; }

        /// <summary>[Ez] 供判定诊断经此走到帧稳定时钟 / gameplay 时钟读插值漂移；不参与玩法逻辑。</summary>
        internal DrawableRuleset EzDrawableRuleset => drawableRuleset;

        [Resolved(CanBeNull = true)]
        private Ez2ConfigManager ezConfig { get; set; }

        [Resolved(CanBeNull = true)]
        private EditorPreviewAudioController editorPreviewAudioController { get; set; }

        [Resolved(CanBeNull = true)]
        private MusicController musicController { get; set; }

        /// <summary>
        /// Whether a preview timeline owns this object's sample playback.
        /// </summary>
        protected bool SamplesHandledByPreviewTimeline => editorPreviewAudioController?.IsActive == true
                                                          || musicController?.PreviewPlaybackSource?.HandlesHitObjectSamples == true;

        private bool autoPlayPlusSampleTriggered;
        private bool autoPlayPlusSamplePlayed;
        private bool autoplayPlusEnabled;
        private bool ownerLifetime;
        private double ezOffset;

        /// <summary>
        /// Whether the initialization logic in <see cref="Playfield" /> has applied.
        /// </summary>
        internal bool IsInitialized;

        /// <summary>
        /// The minimum allowable volume for sample playback.
        /// <see cref="Samples"/> quieter than that will be forcibly played at this volume instead.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Drawable hitobjects adding their own custom samples, or other sample playback sources
        /// (i.e. <see cref="GameplaySampleTriggerSource"/>) must enforce this themselves.
        /// </para>
        /// <para>
        /// This sample volume floor is present in stable, although it is set at 8% rather than 5%.
        /// See: https://github.com/peppy/osu-stable-reference/blob/3ea48705eb67172c430371dcfc8a16a002ed0d3d/osu!/Audio/AudioEngine.cs#L1070,
        /// https://github.com/peppy/osu-stable-reference/blob/3ea48705eb67172c430371dcfc8a16a002ed0d3d/osu!/Audio/AudioEngine.cs#L1404-L1405.
        /// The reason why it is 5% here is that the 8% cap was enforced in a silent manner
        /// (i.e. the minimum selectable volume in the editor was 5%, but it would be played at 8% anyways),
        /// which is confusing and arbitrary, so we're just doing 5% here at the cost of sacrificing strict parity.
        /// </para>
        /// </remarks>
        public const int MINIMUM_SAMPLE_VOLUME = 5;

        /// <summary>
        /// Creates a new <see cref="DrawableHitObject"/>.
        /// </summary>
        /// <param name="initialHitObject">
        /// The <see cref="HitObject"/> to be initially applied to this <see cref="DrawableHitObject"/>.
        /// If <c>null</c>, a hitobject is expected to be later applied via <see cref="PoolableDrawableWithLifetime{TEntry}.Apply"/> (or automatically via pooling).
        /// </param>
        protected DrawableHitObject([CanBeNull] HitObject initialHitObject = null)
        {
            if (initialHitObject == null) return;

            Entry = new SyntheticHitObjectEntry(initialHitObject);
            ensureEntryHasResult();
        }

        [BackgroundDependencyLoader]
        private void load(IGameplaySettings gameplaySettings, ISkinSource skinSource)
        {
            positionalHitsoundsLevel.BindTo(gameplaySettings.PositionalHitsoundsLevel);
            comboColourBrightness.BindTo(gameplaySettings.ComboColourNormalisationAmount);

            // Explicit non-virtual function call in case a DrawableHitObject overrides AddInternal.
            base.AddInternal(Samples = new PausableSkinnableSound
            {
                MinimumSampleVolume = MINIMUM_SAMPLE_VOLUME
            });

            CurrentSkin = skinSource;
            CurrentSkin.SourceChanged += skinSourceChanged;

            // Choose the appropriate offset bindable once during load to avoid runtime reflection/namespace checks.
            if (ezConfig != null)
            {
                ownerLifetime = ezConfig.Get<bool>(Ez2Setting.HitObjectLifetimeUsesOwnTime);
                autoplayPlusEnabled = ezConfig.Get<KeySoundPreviewMode>(Ez2Setting.KeySoundPreviewMode) == KeySoundPreviewMode.AutoPlayPlus;

                if (drawableRuleset != null)
                {
                    int onlineId = drawableRuleset.Ruleset.RulesetInfo.OnlineID;

                    ezOffset = onlineId == 3
                        ? ezConfig.Get<double>(Ez2Setting.OffsetPlusMania)
                        : ezConfig.Get<double>(Ez2Setting.OffsetPlusNonMania);
                }
            }
        }

        protected override void LoadAsyncComplete()
        {
            base.LoadAsyncComplete();
            skinChanged();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            comboIndexBindable.BindValueChanged(_ => UpdateComboColour());
            comboIndexWithOffsetsBindable.BindValueChanged(_ => UpdateComboColour(), true);

            comboColourBrightness.BindValueChanged(_ => UpdateComboColour());

            samplesBindable.BindCollectionChanged((_, _) =>
            {
                if (samplesLoaded)
                    LoadSamples();
            });

            // Apply transforms
            updateStateFromResult();
        }

        /// <summary>
        /// Applies a new <see cref="HitObject"/> to be represented by this <see cref="DrawableHitObject"/>.
        /// A new <see cref="HitObjectLifetimeEntry"/> is automatically created and applied to this <see cref="DrawableHitObject"/>.
        /// </summary>
        public void Apply([NotNull] HitObject hitObject)
        {
            ArgumentNullException.ThrowIfNull(hitObject);

            Apply(new SyntheticHitObjectEntry(hitObject));
        }

        protected sealed override void OnApply(HitObjectLifetimeEntry entry)
        {
            Debug.Assert(Entry != null);

            // LifetimeStart is already computed using HitObjectLifetimeEntry's InitialLifetimeOffset.
            // We override this with DHO's InitialLifetimeOffset for a non-pooled DHO.
            if (entry is SyntheticHitObjectEntry)
                LifetimeStart = HitObject.StartTime - InitialLifetimeOffset;

            ensureEntryHasResult();

            entry.RevertResult += onRevertResult;

            foreach (var h in HitObject.NestedHitObjects)
            {
                var pooledDrawableNested = pooledObjectProvider?.GetPooledDrawableRepresentation(h, this);
                var drawableNested = pooledDrawableNested
                                     ?? CreateNestedHitObject(h)
                                     ?? throw new InvalidOperationException($"{nameof(CreateNestedHitObject)} returned null for {h.GetType().ReadableName()}.");

                // Only invoke the event for non-pooled DHOs, otherwise the event will be fired by the playfield.
                if (pooledDrawableNested == null)
                    OnNestedDrawableCreated?.Invoke(drawableNested);

                drawableNested.OnNewResult += onNewResult;
                drawableNested.OnRevertResult += onNestedRevertResult;
                drawableNested.ApplyCustomUpdateState += onApplyCustomUpdateState;

                // This is only necessary for non-pooled DHOs. For pooled DHOs, this is handled inside GetPooledDrawableRepresentation().
                // Must be done before the nested DHO is added to occur before the nested Apply()!
                drawableNested.ParentHitObject = this;

                nestedHitObjects.Add(drawableNested);

                // assume that synthetic entries are not pooled and therefore need to be managed from within the DHO.
                // this is important for the correctness of value of flags such as `AllJudged`.
                if (drawableNested.Entry is SyntheticHitObjectEntry syntheticNestedEntry)
                    Entry.NestedEntries.Add(syntheticNestedEntry);

                AddNestedHitObject(drawableNested);
            }

            StartTimeBindable.BindTo(HitObject.StartTimeBindable);

            if (HitObject is IHasComboInformation combo)
            {
                comboIndexBindable.BindTo(combo.ComboIndexBindable);
                comboIndexWithOffsetsBindable.BindTo(combo.ComboIndexWithOffsetsBindable);
            }

            samplesBindable.BindTo(HitObject.SamplesBindable);
            HitObject.DefaultsApplied += onDefaultsApplied;

            OnApply();
            HitObjectApplied?.Invoke(this);

            // If not loaded, the state update happens in LoadComplete().
            if (IsLoaded)
            {
                updateStateFromResult();

                // Combo colour may have been applied via a bindable flow while no object entry was attached.
                // Update here to ensure we're in a good state.
                UpdateComboColour();
            }

            resetAutoPlayPlusSampleState();
        }

        private void updateStateFromResult()
        {
            if (Result.IsHit)
                UpdateState(ArmedState.Hit, true);
            else if (Result.HasResult)
                UpdateState(ArmedState.Miss, true);
            else
                UpdateState(ArmedState.Idle, true);
        }

        protected sealed override void OnFree(HitObjectLifetimeEntry entry)
        {
            Debug.Assert(Entry != null);

            StartTimeBindable.UnbindFrom(HitObject.StartTimeBindable);

            if (HitObject is IHasComboInformation combo)
            {
                comboIndexBindable.UnbindFrom(combo.ComboIndexBindable);
                comboIndexWithOffsetsBindable.UnbindFrom(combo.ComboIndexWithOffsetsBindable);
            }

            samplesBindable.UnbindFrom(HitObject.SamplesBindable);

            // 回收时一并重置自动播样状态。
            resetAutoPlayPlusSampleState();

            // Release the samples for other hitobjects to use.
            samplesLoaded = false;
            Samples?.ClearSamples();

            foreach (var obj in nestedHitObjects)
            {
                obj.OnNewResult -= onNewResult;
                obj.OnRevertResult -= onNestedRevertResult;
                obj.ApplyCustomUpdateState -= onApplyCustomUpdateState;
            }

            nestedHitObjects.Clear();
            // clean up synthetic entries manually added in `Apply()`.
            Entry.NestedEntries.RemoveAll(nestedEntry => nestedEntry is SyntheticHitObjectEntry);
            ClearNestedHitObjects();

            // Changes to `HitObject` properties trigger default application, which triggers `State` updates.
            // When a new hitobject is applied, `OnApply()` automatically performs a state update.
            HitObject.DefaultsApplied -= onDefaultsApplied;

            entry.RevertResult -= onRevertResult;

            OnFree();

            ParentHitObject = null;

            clearExistingStateTransforms();
        }

        /// <summary>
        /// Invoked for this <see cref="DrawableHitObject"/> to take on any values from a newly-applied <see cref="HitObject"/>.
        /// This is also fired after any changes which occurred via an <see cref="osu.Game.Rulesets.Objects.HitObject.ApplyDefaults"/> call.
        /// </summary>
        protected virtual void OnApply()
        {
        }

        /// <summary>
        /// Invoked for this <see cref="DrawableHitObject"/> to revert any values previously taken on from the currently-applied <see cref="HitObject"/>.
        /// This is also fired after any changes which occurred via an <see cref="osu.Game.Rulesets.Objects.HitObject.ApplyDefaults"/> call.
        /// </summary>
        protected virtual void OnFree()
        {
        }

        /// <summary>
        /// Invoked by the base <see cref="DrawableHitObject"/> to populate samples, once on initial load and potentially again on any change to the samples collection.
        /// </summary>
        protected virtual void LoadSamples()
        {
            var samples = GetSamples().ToArray();

            if (samples.Length <= 0)
                return;

            Samples.Samples = samples.Cast<ISampleInfo>().ToArray();
        }

        private void onNewResult(DrawableHitObject drawableHitObject, JudgementResult result) => OnNewResult?.Invoke(drawableHitObject, result);

        private void onRevertResult()
        {
            resetAutoPlayPlusSampleState();
            UpdateState(ArmedState.Idle);
            OnRevertResult?.Invoke(this, Result);
        }

        private void onNestedRevertResult(DrawableHitObject drawableHitObject, JudgementResult result) => OnRevertResult?.Invoke(drawableHitObject, result);

        private void onApplyCustomUpdateState(DrawableHitObject drawableHitObject, ArmedState state) => ApplyCustomUpdateState?.Invoke(drawableHitObject, state);

        private void onDefaultsApplied(HitObject hitObject)
        {
            Debug.Assert(Entry != null);
            Apply(Entry);

            // Applied defaults indicate a change in hit object state.
            // We need to update the judgement result time to the new end time
            // and update state to ensure the hit object fades out at the correct time.
            if (Result is not null)
            {
                Result.TimeOffset = 0;
                UpdateState(State.Value, true);
            }

            DefaultsApplied?.Invoke(this);
        }

        /// <summary>
        /// Invoked by the base <see cref="DrawableHitObject"/> to add nested <see cref="DrawableHitObject"/>s to the hierarchy.
        /// </summary>
        /// <param name="hitObject">The <see cref="DrawableHitObject"/> to be added.</param>
        protected virtual void AddNestedHitObject(DrawableHitObject hitObject)
        {
        }

        /// <summary>
        /// Invoked by the base <see cref="DrawableHitObject"/> to remove all previously-added nested <see cref="DrawableHitObject"/>s.
        /// </summary>
        protected virtual void ClearNestedHitObjects()
        {
        }

        /// <summary>
        /// Creates the drawable representation for a nested <see cref="HitObject"/>.
        /// </summary>
        /// <param name="hitObject">The <see cref="HitObject"/>.</param>
        /// <returns>The drawable representation for <paramref name="hitObject"/>.</returns>
        protected virtual DrawableHitObject CreateNestedHitObject(HitObject hitObject) => null;

        #region State / Transform Management

        /// <summary>
        /// Invoked by this or a nested <see cref="DrawableHitObject"/> to apply a custom state that can override the default implementation.
        /// </summary>
        public event Action<DrawableHitObject, ArmedState> ApplyCustomUpdateState;

        protected override void ClearInternal(bool disposeChildren = true) =>
            // See sample addition in load method.
            throw new InvalidOperationException(
                $"Should never clear a {nameof(DrawableHitObject)} as the base implementation adds components. If attempting to use {nameof(InternalChild)} or {nameof(InternalChildren)}, using {nameof(AddInternal)} or {nameof(AddRangeInternal)} instead.");

        protected void UpdateState(ArmedState newState, bool force = false)
        {
            if (State.Value == newState && !force)
                return;

            LifetimeEnd = double.MaxValue;

            clearExistingStateTransforms();

            double initialTransformsTime = HitObject.StartTime - InitialLifetimeOffset;

            AnimationStartTime.Value = initialTransformsTime;

            using (BeginAbsoluteSequence(initialTransformsTime))
                UpdateInitialTransforms();

            using (BeginAbsoluteSequence(StateUpdateTime))
                UpdateStartTimeStateTransforms();

            using (BeginAbsoluteSequence(HitStateUpdateTime))
                UpdateHitStateTransforms(newState);

            // 未判定也不结束生命周期：判定与输入继续按原时间进行，只把视觉在自身结束时间处收掉。
            if (newState == ArmedState.Idle && HideVisualsAfterOwnTime)
            {
                using (BeginAbsoluteSequence(HitStateUpdateTime))
                    this.FadeOut();
            }

            state.Value = newState;

            if (LifetimeEnd == double.MaxValue && (state.Value != ArmedState.Idle || HitObject.HitWindows == null))
                LifetimeEnd = Math.Max(LatestTransformEndTime, HitStateUpdateTime + (Samples?.Length ?? 0));

            // apply any custom state overrides
            ApplyCustomUpdateState?.Invoke(this, newState);

            // AutoPlayPlus 已在物件时刻为它发过声，命中判定不再重复触发。
            if (!force && newState == ArmedState.Hit && !autoPlayPlusSamplePlayed)
                PlaySamples();
        }

        private void clearExistingStateTransforms()
        {
            base.ApplyTransformsAt(double.MinValue, true);

            // has to call this method directly (not ClearTransforms) to bypass the local ClearTransformsAfter override.
            base.ClearTransformsAfter(double.MinValue, true);
        }

        /// <summary>
        /// Reapplies the current <see cref="ArmedState"/>.
        /// </summary>
        public void RefreshStateTransforms() => UpdateState(State.Value, true);

        /// <summary>
        /// Apply (generally fade-in) transforms leading into the <see cref="HitObject"/> start time.
        /// By default, this will fade in the object from zero with no duration.
        /// </summary>
        /// <remarks>
        /// This is called once before every <see cref="UpdateHitStateTransforms"/>. This is to ensure a good state in the case
        /// the <see cref="JudgementResult.TimeOffset"/> was negative and potentially altered the pre-hit transforms.
        /// </remarks>
        protected virtual void UpdateInitialTransforms()
        {
            this.FadeInFromZero();
        }

        /// <summary>
        /// Apply passive transforms at the <see cref="HitObject"/>'s StartTime.
        /// This is called each time <see cref="State"/> changes.
        /// Previous states are automatically cleared.
        /// </summary>
        protected virtual void UpdateStartTimeStateTransforms()
        {
        }

        /// <summary>
        /// Apply transforms based on the current <see cref="ArmedState"/>. This call is offset by <see cref="HitStateUpdateTime"/> (HitObject.EndTime + Result.Offset), equivalent to when the user hit the object.
        /// If <see cref="Drawable.LifetimeEnd"/> was not set during this call, <see cref="Drawable.Expire"/> will be invoked.
        /// Previous states are automatically cleared.
        /// </summary>
        /// <param name="state">The new armed state.</param>
        protected virtual void UpdateHitStateTransforms(ArmedState state)
        {
        }

        public override void ClearTransformsAfter(double time, bool propagateChildren = false, string targetMember = null)
        {
            // Parent calls to this should be blocked for safety, as we are manually handling this in updateState.
        }

        public override void ApplyTransformsAt(double time, bool propagateChildren = false)
        {
            // Parent calls to this should be blocked for safety, as we are manually handling this in updateState.
        }

        #endregion

        #region Skinning

        protected ISkinSource CurrentSkin { get; private set; }

        private void skinSourceChanged() => Scheduler.AddOnce(skinChanged);

        private void skinChanged()
        {
            UpdateComboColour();

            ApplySkin(CurrentSkin, true);

            if (IsLoaded)
                UpdateState(State.Value, true);
        }

        protected void UpdateComboColour()
        {
            if (!(HitObject is IHasComboInformation combo)) return;

            Color4 colour = combo.GetComboColour(CurrentSkin);

            // Normalise the combo colour to the given brightness level.
            if (comboColourBrightness.Value != 0)
            {
                colour = Interpolation.ValueAt(Math.Abs(comboColourBrightness.Value), colour, new HSPAColour(colour) { P = 0.6f }.ToColor4(), 0, 1);
            }

            AccentColour.Value = colour;
        }

        /// <summary>
        /// Called when a change is made to the skin.
        /// </summary>
        /// <param name="skin">The new skin.</param>
        /// <param name="allowFallback">Whether fallback to default skin should be allowed if the custom skin is missing this resource.</param>
        protected virtual void ApplySkin(ISkinSource skin, bool allowFallback)
        {
        }

        /// <summary>
        /// Calculate the position to be used for sample playback at a specified X position (0..1).
        /// </summary>
        /// <param name="position">The lookup X position. Generally should be <see cref="SamplePlaybackPosition"/>.</param>
        protected double CalculateSamplePlaybackBalance(double position)
            => CalculateSamplePlaybackBalance(position, positionalHitsoundsLevel.Value);

        /// <summary>
        /// Calculate a sample's balance from a 0..1 playfield position and the user's positional hitsounds setting.
        /// </summary>
        /// <param name="position">The lookup X position (0 for far-left, 0.5 for centre, 1 for far-right).</param>
        /// <param name="positionalHitsoundsLevel">The user's positional hitsounds strength.</param>
        public static double CalculateSamplePlaybackBalance(double position, double positionalHitsoundsLevel)
        {
            double balanceAdjustAmount = positionalHitsoundsLevel * 2;
            double returnedValue = balanceAdjustAmount * (position - 0.5f);

            // Rounded to reduce the overhead of audio adjustments (which are currently bindable heavy).
            // Balance is very hard to perceive in small increments anyways.
            return Math.Round(returnedValue, 2);
        }

        /// <summary>
        /// Plays all the hit sounds for this <see cref="DrawableHitObject"/>.
        /// This is invoked automatically when this <see cref="DrawableHitObject"/> is hit.
        /// </summary>
        public virtual void PlaySamples()
        {
            if (SamplesHandledByPreviewTimeline)
                return;

            if (Samples != null)
            {
                Samples.Balance.Value = CalculateSamplePlaybackBalance(SamplePlaybackPosition);
                Samples.Play();
                gameplayState?.ApplySamples(Samples.Samples);
            }
        }

        /// <summary>
        /// Stops playback of all relevant samples. Generally only looping samples should be stopped by this, and the rest let to play out.
        /// Automatically called when <see cref="DrawableHitObject{TObject}"/>'s lifetime has been exceeded.
        /// </summary>
        public virtual void StopAllSamples()
        {
            if (Samples?.Looping == true)
                Samples.Stop();
        }

        private void resetAutoPlayPlusSampleState()
        {
            autoPlayPlusSampleTriggered = false;
            autoPlayPlusSamplePlayed = false;
        }

        private void updateAutoPlayPlusSamplePlayback()
        {
            if (!autoplayPlusEnabled || Entry == null)
                return;

            if (Judged)
                return;

            if (Time.Current < HitObject.StartTime)
            {
                resetAutoPlayPlusSampleState();
                return;
            }

            if (autoPlayPlusSampleTriggered || Time.Current - Time.Elapsed > HitObject.StartTime)
                return;

            if (!samplesLoaded)
            {
                samplesLoaded = true;
                LoadSamples();
            }

            autoPlayPlusSampleTriggered = true;
            autoPlayPlusSamplePlayed = true;
            PlaySamples();
        }

        #endregion

        protected override void Update()
        {
            // We use a flag here to load samples only when they are required to be played.
            // Why in Update and not PlaySamples? Because some hit object implementations may expect LoadSamples to be called to load custom samples
            // (slider slide sound as an example).
            //
            // This is best effort optimisation (over previous method of loading and de-pooling in `OnApply`) due to requiring knowledge of
            // hitobjects' metadata. For cases like sliders with many repeats, there can be a sudden request to de-pool (ie slider with many repeats)
            // hundreds of samples, causing a gameplay stutter.
            //
            // Note that we already have optimisations in OsuPlayfield for this but it applies to DrawableHitObjects and not samples.
            //
            // This is definitely not the end of optimisation of sample loading, but the structure of gameplay samples is going to take some
            // time to dismantle and optimise. Optimally:
            //
            // - we would want to remove as much of the drawable overheads from samples as possible (currently two drawables per sample worst case)
            // - pool the rawest representation of samples possible (if required at that point).
            // - infer metadata at beatmap load to asynchronously preload the samples (into memory / bass).
            if (!samplesLoaded && !SamplesHandledByPreviewTimeline)
            {
                samplesLoaded = true;
                LoadSamples();
            }

            if (!SamplesHandledByPreviewTimeline)
                updateAutoPlayPlusSamplePlayback();

            base.Update();
        }

        public override bool UpdateSubTreeMasking() => false;

        /// <summary>
        /// Whether automiss timing is driven by an owning ruleset scheduler.
        /// </summary>
        protected bool AutomissHandledExternally { get; set; }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            if (!AutomissHandledExternally)
                UpdateResult(false);
        }

        /// <summary>
        /// An offset prior to the start time of <see cref="HitObject"/> at which this <see cref="DrawableHitObject"/> may begin displaying contents.
        /// By default, <see cref="DrawableHitObject"/>s are assumed to display their contents within 10 seconds prior to the start time of <see cref="HitObject"/>.
        /// </summary>
        /// <remarks>
        /// The initial transformation (<see cref="UpdateInitialTransforms"/>) starts at this offset before the start time of <see cref="HitObject"/>.
        /// </remarks>
        protected virtual double InitialLifetimeOffset => 10000;

        /// <summary>
        /// The time at which state transforms should be applied that line up to <see cref="HitObject"/>'s StartTime.
        /// This is used to offset calls to <see cref="UpdateStartTimeStateTransforms"/>.
        /// </summary>
        public double StateUpdateTime => HitObject.StartTime;

        /// <summary>
        /// 控制命中后状态变换是否固定使用物件自身时间作为基准。
        /// </summary>
        protected virtual bool HitObjectLifetimeUsesOwnTime => ownerLifetime;

        /// <summary>
        /// 是否在物件自身结束时间到达时收掉视觉。
        /// 与生命周期无关：判定与输入仍按原时间进行，只影响“超过判定线后是否还看得见”。
        /// 嵌套物件的显隐由父物件管理，因此默认只作用于顶层物件。
        /// </summary>
        protected virtual bool HideVisualsAfterOwnTime => HitObjectLifetimeUsesOwnTime && ParentHitObject == null;

        /// <summary>
        /// 当前物件命中后状态变换所使用的时间基准。
        /// 默认使用实际判定时间；启用 Ez 生命周期开关后改为使用物件自身结束时间。
        /// </summary>
        public double HitStateUpdateTime => HitObjectLifetimeUsesOwnTime ? HitObject.GetEndTime() : Result?.TimeAbsolute ?? HitObject.GetEndTime();

        /// <summary>
        /// Will be called at least once after this <see cref="DrawableHitObject"/> has become not alive.
        /// </summary>
        public virtual void OnKilled()
        {
            foreach (var nested in NestedHitObjects)
                nested.OnKilled();

            // failsafe to ensure looping samples don't get stuck in a playing state.
            // this could occur in a non-frame-stable context where DrawableHitObjects get killed before a SkinnableSound has the chance to be stopped.
            StopAllSamples();

            UpdateResult(false);
        }

        protected void ApplyMaxResult() => ApplyResult((r, _) => r.Type = r.Judgement.MaxResult);
        protected void ApplyMinResult() => ApplyResult((r, _) => r.Type = r.Judgement.MinResult);

        protected void ApplyResult(HitResult type) => ApplyResult(static (result, state) => result.Type = state, type);

        protected void ApplyResult(Action<JudgementResult, DrawableHitObject> application) => ApplyResult(application, this);

        /// <summary>
        /// Applies the <see cref="Result"/> of this <see cref="DrawableHitObject"/>, notifying responders such as
        /// the <see cref="ScoreProcessor"/> of the <see cref="JudgementResult"/>.
        /// </summary>
        /// <param name="application">The callback that applies changes to the <see cref="JudgementResult"/>. Using a `static` delegate is recommended to avoid allocation overhead.</param>
        /// <param name="state">
        /// Use this parameter to pass any data that <paramref name="application"/> requires
        /// to apply a result, so that it can remain a `static` delegate and thus not allocate.
        /// </param>
        protected void ApplyResult<T>(Action<JudgementResult, T> application, T state)
            => ApplyResult(application, state, Time.Current);

        /// <summary>
        /// Applies the <see cref="Result"/> of this <see cref="DrawableHitObject"/> using an explicit raw time.
        /// Used by kernel-driven judgement so the authoritative event time is preserved instead of the frame clock.
        /// </summary>
        protected void ApplyResult<T>(Action<JudgementResult, T> application, T state, double rawTime)
        {
            if (Result.HasResult)
                throw new InvalidOperationException("Cannot apply result on a hitobject that already has a result.");

            EzJudgmentDiagnostics.ChainEnterApplyResult();

            application?.Invoke(Result, state);

            if (!Result.HasResult)
                throw new InvalidOperationException($"{GetType().ReadableName()} applied a {nameof(JudgementResult)} but did not update {nameof(JudgementResult.Type)}.");

            HitResultExtensions.ValidateHitResultPair(Result.Judgement.MaxResult, Result.Judgement.MinResult);

            if (!Result.Type.IsValidHitResult(Result.Judgement.MinResult, Result.Judgement.MaxResult))
            {
                throw new InvalidOperationException(
                    $"{GetType().ReadableName()} applied an invalid hit result (was: {Result.Type}, expected: [{Result.Judgement.MinResult} ... {Result.Judgement.MaxResult}]).");
            }

            Result.RawTime = rawTime;
            Result.GameplayRate = (Clock as IGameplayClock)?.GetTrueGameplayRate() ?? Clock.Rate;

            // 已命中后不应再触发自动播样。
            autoPlayPlusSampleTriggered = true;

            if (Result.HasResult)
                UpdateState(Result.IsHit ? ArmedState.Hit : ArmedState.Miss);

            OnNewResult?.Invoke(this, Result);

            EzJudgmentDiagnostics.ChainExitApplyResult();
        }

        /// <summary>
        /// 分发新的判定结果，但不会将当前 <see cref="DrawableHitObject"/> 标记为已判定。
        /// 适用于一个note需要打出多个判定，这些结果应被计数器统计但不应终止物体的生命周期。
        /// <para>注意此方法本意为语法糖，不会唯一指向poor判定。优先使用下方显示指定用法</para>
        /// </summary>
        /// <remarks>
        /// 此方法会填充 <see cref="Result"/> 的时间信息并触发 <see cref="OnNewResult"/> 事件，
        /// 但不会调用 <see cref="UpdateState"/> 或将该条目标记为已判定。
        /// </remarks>
        protected void DispatchNewResult()
        {
            if (Result == null) return;

            // Populate timing info so processors can compute offsets.
            Result.RawTime = Time.Current;
            Result.GameplayRate = (Clock as IGameplayClock)?.GetTrueGameplayRate() ?? Clock.Rate;

            OnNewResult?.Invoke(this, Result);
        }

        /// <summary>
        /// 分发一个瞬时的判定结果，不修改存储的 <see cref="Result"/>。
        /// 适用于报告中间结果（如 "poor"），同时保持物体的生命周期状态不变。
        /// </summary>
        /// <param name="transientType">要报告的临时 <see cref="HitResult"/>。</param>
        protected void DispatchNewResult(HitResult transientType)
        {
            var transient = CreateResult(HitObject.Judgement);
            if (transient == null) return;

            transient.Type = transientType;
            transient.RawTime = Time.Current;
            transient.GameplayRate = (Clock as IGameplayClock)?.GetTrueGameplayRate() ?? Clock.Rate;

            // Mark this result as a non-final (transient) result so consumers can
            // distinguish between intermediate reports (eg. Poor) and final applied results.
            transient.IsFinal = false;

            OnNewResult?.Invoke(this, transient);
        }

        /// <summary>
        /// Processes this <see cref="DrawableHitObject"/>, checking if a scoring result has occurred.
        /// </summary>
        /// <param name="userTriggered">Whether the user triggered this process.</param>
        /// <returns>Whether a scoring result has occurred from this <see cref="DrawableHitObject"/> or any nested <see cref="DrawableHitObject"/>.</returns>
        protected bool UpdateResult(bool userTriggered)
        {
            EzJudgmentDiagnostics.ChainEnterUpdateResult();

            // It's possible for input to get into a bad state when rewinding gameplay, so results should not be processed
            if ((Clock as IGameplayClock)?.IsRewinding == true)
                return false;

            if (Judged)
                return false;

            double timeOffset = Time.Current - HitObject.GetEndTime();

            if (ezOffset != 0)
                timeOffset += ezOffset;

            // [Ez] 子帧时间修正：使用上一帧的时钟值进行判断后进行补偿。
            // 按键在上一次 FSC 时钟更新和现在之间被按下；插值到实际按键时间。
            long keyTs = 0;

            if (userTriggered)
            {
                keyTs = InputManager.EzSubFrameTimestamp;
                double rate = (Clock as IGameplayClock)?.Rate ?? 1.0;
                timeOffset += EzSubFrameCorrection.GetCorrectionMs(keyTs, rate);
            }

            if (userTriggered && EzJudgmentDiagnostics.Enabled)
                EzJudgmentDiagnostics.Capture(this, timeOffset, keyTs);

            EzJudgmentDiagnostics.ChainEnterCheckForResult();
            CheckForResult(userTriggered, timeOffset);
            EzJudgmentDiagnostics.ChainExitCheckForResult(Judged);

            return Judged;
        }

        /// <summary>
        /// Checks if a scoring result has occurred for this <see cref="DrawableHitObject"/>.
        /// </summary>
        /// <remarks>
        /// If a scoring result has occurred, this method must invoke ApplyResult to update the result and notify responders.
        /// </remarks>
        /// <param name="userTriggered">Whether the user triggered this check.</param>
        /// <param name="timeOffset">The offset from the end time of the <see cref="HitObject"/> at which this check occurred.
        /// A <paramref name="timeOffset"/> &gt; 0 implies that this check occurred after the end time of the <see cref="HitObject"/>. </param>
        protected virtual void CheckForResult(bool userTriggered, double timeOffset)
        {
        }

        /// <summary>
        /// Creates the <see cref="JudgementResult"/> that represents the scoring result for this <see cref="DrawableHitObject"/>.
        /// </summary>
        /// <param name="judgement">The <see cref="Judgement"/> that provides the scoring information.</param>
        protected internal virtual JudgementResult CreateResult(Judgement judgement) => new JudgementResult(HitObject, judgement);

        private void ensureEntryHasResult()
        {
            Debug.Assert(Entry != null);
            Entry.Result ??= CreateResult(HitObject.Judgement)
                             ?? throw new InvalidOperationException($"{GetType().ReadableName()} must provide a {nameof(JudgementResult)} through {nameof(CreateResult)}.");
        }

        protected override void Dispose(bool isDisposing)
        {
            if (Entry != null)
                Entry.RevertResult -= onRevertResult;

            base.Dispose(isDisposing);

            if (HitObject != null)
                HitObject.DefaultsApplied -= onDefaultsApplied;

            if (CurrentSkin != null)
                CurrentSkin.SourceChanged -= skinSourceChanged;

            // Safeties against shooting in foot in cases where these are bound by external entities (like playfield) that don't clean up.
            OnNestedDrawableCreated = null;
            OnNewResult = null;
            OnRevertResult = null;
            DefaultsApplied = null;
            HitObjectApplied = null;
            gameplayState = null;
            drawableRuleset = null;
        }

        public Bindable<double> AnimationStartTime { get; } = new BindableDouble();
    }

    public abstract partial class DrawableHitObject<TObject> : DrawableHitObject
        where TObject : HitObject
    {
        public new TObject HitObject => (TObject)base.HitObject;

        protected DrawableHitObject([CanBeNull] TObject hitObject)
            : base(hitObject)
        {
        }
    }
}
