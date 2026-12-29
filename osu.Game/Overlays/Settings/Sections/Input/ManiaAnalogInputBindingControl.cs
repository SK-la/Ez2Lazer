// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Input;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;

namespace osu.Game.Overlays.Settings.Sections.Input
{
    internal partial class ManiaAnalogInputBindingControl : KeyBindingRow.KeyButton, IFilterable, IHasTooltip, IAdditionalKeyBindingControl
    {
        private const float bind_travel_threshold = 0.03f;

        private readonly int variant;
        private readonly int keyNumber;
        private readonly Dictionary<(string device, int axis), float> lastValues = new Dictionary<(string, int), float>();
        private readonly Dictionary<(string device, int axis), float> travelled = new Dictionary<(string, int), float>();

        private ScratchAxisDeviceTracker tracker = null!;
        private ManiaTurntableBindingStore bindings = null!;
        private Bindable<bool> scratchAxisEnabled = null!;
        private readonly Bindable<bool> isDefault = new BindableBool(true);
        private (string device, int axis, string name, float travel)? bestCandidate;
        private bool listening;
        private Action? bindingCompleted;

        public IEnumerable<LocalisableString> FilterTerms => new LocalisableString[] { "analog", "axis", "controller", "gamepad", "joystick", "模拟输入", "转盘", "手台" };

        public bool MatchingFilter { get; set; }

        public bool FilteringActive { get; set; }

        IBindable<bool> IAdditionalKeyBindingControl.IsDefault => isDefault;

        public LocalisableString TooltipText { get; private set; }

        public ManiaAnalogInputBindingControl(object action, int variant, int keyNumber)
        {
            this.variant = variant;
            this.keyNumber = keyNumber;

            KeyBinding.Value = new RealmKeyBinding(action, new KeyCombination(InputKey.None), @"mania", variant);
            SetDisplayText(InputSettingsStrings.ActionHasNoKeyBinding.ToUpper(), 0.4f);
        }

        void IAdditionalKeyBindingControl.StartBinding(Action completed)
        {
            bindingCompleted = completed;
            startListening();
        }

        void IAdditionalKeyBindingControl.CancelBinding()
        {
            bindingCompleted = null;
            stopListening();
        }

        void IAdditionalKeyBindingControl.ClearBinding() => clearBinding();

        [BackgroundDependencyLoader]
        private void load(Ez2ConfigManager config, EzConfigStore configStore, ScratchAxisDeviceTracker scratchTracker)
        {
            tracker = scratchTracker;
            bindings = configStore.ManiaTurntableBindings;
            scratchAxisEnabled = config.GetBindable<bool>(Ez2Setting.ScratchAxisEnabled);

            tracker.AxisMoved += onAxisMoved;
            tracker.ButtonChanged += onButtonChanged;
            bindings.BindingsChanged += refresh;
            scratchAxisEnabled.ValueChanged += onScratchAxisEnabledChanged;
            refresh();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (IsLoaded)
            {
                tracker.AxisMoved -= onAxisMoved;
                tracker.ButtonChanged -= onButtonChanged;
                bindings.BindingsChanged -= refresh;
                scratchAxisEnabled.ValueChanged -= onScratchAxisEnabledChanged;
            }

            base.Dispose(isDisposing);
        }

        private void startListening()
        {
            listening = true;
            bestCandidate = null;
            lastValues.Clear();
            travelled.Clear();
            refresh();
        }

        private void stopListening()
        {
            listening = false;
            bestCandidate = null;
            lastValues.Clear();
            travelled.Clear();
            refresh();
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
                Logger.Error(ex, "Failed to clear Mania controller binding");
            }

            refresh();
        }

        private void onButtonChanged(JoystickDeviceButton button)
        {
            if (!listening || !button.IsPressed || !ControllerButtonBinding.IsSupportedButton(button.Button))
                return;

            string deviceKey = ScratchAxisDeviceTracker.ResolveDeviceKey(button);
            var binding = new ControllerButtonBinding(deviceKey, button.Button, button.Name);
            stopListening();

            try
            {
                bindings.SetButtonBinding(variant, keyNumber, binding);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to save Mania controller button binding");
            }

            refresh();
            completeBinding();
        }

        private void onAxisMoved(JoystickDeviceAxis axis)
        {
            if (!listening)
                return;

            string device = ScratchAxisDeviceTracker.ResolveDeviceKey(axis);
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
            completeBinding();
        }

        private void completeBinding()
        {
            var completed = bindingCompleted;
            bindingCompleted = null;
            completed?.Invoke();
        }

        private void refresh()
        {
            if (listening)
            {
                SetDisplayText(EzSettingsStrings.MANIA_ANALOG_KEYCAP_LISTENING);
                TooltipText = EzSettingsStrings.MANIA_ANALOG_BINDING_LISTENING;
                return;
            }

            var axisBinding = decorate(bindings.GetBinding(variant, keyNumber));

            if (!axisBinding.IsEmpty)
            {
                isDefault.Value = false;
                string axisCap = LocalisableString.Format(EzSettingsStrings.MANIA_ANALOG_KEYCAP_AXIS.ToString(), axisBinding.AxisIndex + 1).ToString();
                string? shortTag = JoystickDeviceIdentity.ExtractShortTag(axisBinding.DeviceGuid);
                SetDisplayText(string.IsNullOrEmpty(shortTag) ? axisCap : $"[{shortTag}] {axisCap}", 1);

                string description = axisBinding.ToDisplayString();
                TooltipText = scratchAxisEnabled.Value
                    ? EzSettingsStrings.MANIA_ANALOG_BINDING_LABEL.Format(description)
                    : EzSettingsStrings.MANIA_ANALOG_BINDING_DISABLED.Format(description);
                return;
            }

            var buttonBinding = decorateButton(bindings.GetButtonBinding(variant, keyNumber));

            if (!buttonBinding.IsEmpty)
            {
                isDefault.Value = false;
                string btnCap = buttonBinding.ToShortButtonLabel();
                string? shortTag = JoystickDeviceIdentity.ExtractShortTag(buttonBinding.DeviceKey);
                SetDisplayText(string.IsNullOrEmpty(shortTag) ? btnCap : $"[{shortTag}] {btnCap}", 1);
                TooltipText = EzSettingsStrings.MANIA_CONTROLLER_BUTTON_BINDING_LABEL.Format(buttonBinding.ToDisplayString());
                return;
            }

            isDefault.Value = true;
            SetDisplayText(InputSettingsStrings.ActionHasNoKeyBinding.ToUpper(), 0.4f);

            string emptyDescription = EzSettingsStrings.MANIA_ANALOG_BINDING_NONE.ToString();
            TooltipText = scratchAxisEnabled.Value
                ? EzSettingsStrings.MANIA_ANALOG_BINDING_LABEL.Format(emptyDescription)
                : EzSettingsStrings.MANIA_ANALOG_BINDING_DISABLED.Format(emptyDescription);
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

        private ControllerButtonBinding decorateButton(ControllerButtonBinding binding)
        {
            if (binding.IsEmpty || !string.IsNullOrEmpty(binding.DeviceName))
                return binding;

            string? name = tracker.GetDeviceName(binding.DeviceKey);

            if (!string.IsNullOrEmpty(name) && name.Length > 24)
                name = name[..8] + "…" + name[^4..];

            return string.IsNullOrEmpty(name)
                ? binding
                : new ControllerButtonBinding(binding.DeviceKey, binding.Button, name);
        }
    }
}
