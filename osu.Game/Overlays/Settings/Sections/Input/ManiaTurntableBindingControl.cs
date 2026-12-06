// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Input;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Graphics;
using osu.Game.Localisation;
using osuTK;

namespace osu.Game.Overlays.Settings.Sections.Input
{
    internal partial class ManiaTurntableBindingControl : FillFlowContainer, IFilterable, IAdditionalKeyBindingControl
    {
        private const float bind_travel_threshold = 0.03f;

        private readonly int variant;
        private readonly int keyNumber;
        private readonly Dictionary<(string device, int axis), float> lastValues = new Dictionary<(string, int), float>();
        private readonly Dictionary<(string device, int axis), float> travelled = new Dictionary<(string, int), float>();

        private readonly KeyCapButton bindingButton;
        private readonly KeyCapButton clearButton;

        private ScratchAxisDeviceTracker tracker = null!;
        private ManiaTurntableBindingStore bindings = null!;
        private Bindable<bool> scratchAxisEnabled = null!;
        private readonly Bindable<bool> isDefault = new BindableBool(true);
        private (string device, int axis, string name, float travel)? bestCandidate;
        private bool listening;

        public IEnumerable<LocalisableString> FilterTerms => new LocalisableString[] { "turntable", "scratch", "axis", "转盘" };

        public bool MatchingFilter { get; set; }

        public bool FilteringActive { get; set; }

        IBindable<bool> IAdditionalKeyBindingControl.IsDefault => isDefault;

        public override bool AcceptsFocus => listening;

        public ManiaTurntableBindingControl(int variant, int keyNumber)
        {
            this.variant = variant;
            this.keyNumber = keyNumber;

            AutoSizeAxes = Axes.Y;
            Children = new Drawable[]
            {
                bindingButton = new KeyCapButton(toggleListening)
                {
                    Text = EzSettingsStrings.MANIA_TURNTABLE_KEYCAP_UNBOUND,
                },
                clearButton = new KeyCapButton(clearBinding)
                {
                    Text = "×",
                    TooltipText = InputSettingsStrings.ClearBindingButton,
                },
            };
        }

        [BackgroundDependencyLoader]
        private void load(Ez2ConfigManager config, EzConfigStore configStore, ScratchAxisDeviceTracker scratchTracker)
        {
            tracker = scratchTracker;
            bindings = configStore.ManiaTurntableBindings;
            scratchAxisEnabled = config.GetBindable<bool>(Ez2Setting.ScratchAxisEnabled);

            tracker.AxisMoved += onAxisMoved;
            bindings.BindingsChanged += refresh;
            scratchAxisEnabled.ValueChanged += onScratchAxisEnabledChanged;
            refresh();
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (listening && e.Key == osuTK.Input.Key.Escape)
            {
                stopListening();
                refresh();
                return true;
            }

            return base.OnKeyDown(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (!IsLoaded)
                return;

            tracker.AxisMoved -= onAxisMoved;
            bindings.BindingsChanged -= refresh;
            scratchAxisEnabled.ValueChanged -= onScratchAxisEnabledChanged;

            base.Dispose(isDisposing);
        }

        private void toggleListening()
        {
            if (listening)
                stopListening();
            else
                startListening();

            refresh();
        }

        private void startListening()
        {
            listening = true;
            bestCandidate = null;
            lastValues.Clear();
            travelled.Clear();
            GetContainingFocusManager()?.ChangeFocus(this);
        }

        private void stopListening()
        {
            listening = false;
            bestCandidate = null;
            lastValues.Clear();
            travelled.Clear();

            if (HasFocus)
                GetContainingFocusManager()?.ChangeFocus(null);
        }

        private void clearBinding()
        {
            stopListening();

            try
            {
                bindings.ClearBinding(variant, keyNumber);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to save Mania turntable binding");
            }

            refresh();
        }

        void IAdditionalKeyBindingControl.RestoreDefaults() => clearBinding();

        private void onAxisMoved(JoystickDeviceAxis axis)
        {
            if (!listening)
                return;

            string device = !string.IsNullOrEmpty(axis.Guid) ? axis.Guid : $"id:{axis.InstanceId}";
            var key = (device, axis.AxisIndex);

            if (!lastValues.TryGetValue(key, out float last))
            {
                lastValues[key] = axis.Value;
                travelled[key] = 0;
                return;
            }

            float delta = Math.Abs(ScratchAxisProcessor.ShortestDelta(last, axis.Value));
            lastValues[key] = axis.Value;

            if (delta < 0.001f)
                return;

            float travel = travelled.GetValueOrDefault(key) + delta;
            travelled[key] = travel;

            if (bestCandidate == null || travel > bestCandidate.Value.travel)
                bestCandidate = (device, axis.AxisIndex, axis.Name, travel);

            if (travel < bind_travel_threshold)
                return;

            var candidate = bestCandidate.Value;
            var binding = new ScratchAxisBinding(candidate.device, candidate.axis, candidate.name);
            stopListening();

            try
            {
                bindings.SetBinding(variant, keyNumber, binding);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to save Mania turntable binding");
            }

            refresh();
        }

        private void refresh()
        {
            if (listening)
            {
                bindingButton.Text = EzSettingsStrings.MANIA_TURNTABLE_KEYCAP_LISTENING;
                bindingButton.TooltipText = EzSettingsStrings.MANIA_TURNTABLE_BINDING_LISTENING;
                clearButton.Enabled.Value = false;
                return;
            }

            var binding = decorate(bindings.GetBinding(variant, keyNumber));
            isDefault.Value = binding.IsEmpty;
            string name = binding.IsEmpty
                ? EzSettingsStrings.MANIA_TURNTABLE_BINDING_NONE.ToString()
                : binding.ToDisplayString();

            bindingButton.Text = binding.IsEmpty || !scratchAxisEnabled.Value
                ? EzSettingsStrings.MANIA_TURNTABLE_KEYCAP_UNBOUND
                : LocalisableString.Format(EzSettingsStrings.MANIA_TURNTABLE_KEYCAP_AXIS.ToString(), (binding.AxisIndex + 1));
            bindingButton.TooltipText = scratchAxisEnabled.Value
                ? EzSettingsStrings.MANIA_TURNTABLE_BINDING_LABEL.Format(name)
                : EzSettingsStrings.MANIA_TURNTABLE_BINDING_DISABLED.Format(name);

            clearButton.Enabled.Value = !binding.IsEmpty;
        }

        private void onScratchAxisEnabledChanged(ValueChangedEvent<bool> _) => refresh();

        private ScratchAxisBinding decorate(ScratchAxisBinding binding)
        {
            if (binding.IsEmpty || !string.IsNullOrEmpty(binding.DeviceName))
                return binding;

            string? name = tracker.GetDeviceName(binding.DeviceGuid);

            if (!string.IsNullOrEmpty(name) && name.Length > 24)
                name = name[..8] + "…" + name[^4..];

            return string.IsNullOrEmpty(name)
                ? binding
                : new ScratchAxisBinding(binding.DeviceGuid, binding.AxisIndex, name);
        }

        private partial class KeyCapButton : SettingsButtonV2
        {
            private OverlayColourProvider colourProvider = null!;

            public KeyCapButton(Action action)
            {
                RelativeSizeAxes = Axes.None;
                Size = new Vector2(65, 30);
                Action = action;
                Content.CornerRadius = 3;
                Content.CornerExponent = 2.5f;
                SpriteText.Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold);
                SpriteText.Spacing = new Vector2(1, 0);
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider provider)
            {
                colourProvider = provider;
                BackgroundColour = provider.Background5;
                SpriteText.Colour = provider.Content1;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                Triangles?.Alpha = 0;
            }

            protected override bool OnHover(HoverEvent e)
            {
                bool handled = base.OnHover(e);
                Background.FadeColour(colourProvider.Light4, 120, Easing.OutQuint);
                SpriteText.FadeColour(osuTK.Graphics.Color4.Black, 120, Easing.OutQuint);
                return handled;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                base.OnHoverLost(e);
                Background.FadeColour(colourProvider.Background5, 240, Easing.OutQuint);
                SpriteText.FadeColour(colourProvider.Content1, 240, Easing.OutQuint);
            }
        }
    }
}
