// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Input;
using osu.Framework.Platform;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Input;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Rulesets.Mania.EzMania.Input;

namespace osu.Game.Rulesets.Mania
{
    public partial class ManiaInputManager
    {
        private readonly ScratchAxisPair scratchAxes = new ScratchAxisPair();
        private readonly List<ManiaTurntableActionBinding> turntableActionBindings = new List<ManiaTurntableActionBinding>();
        private readonly List<ManiaControllerButtonActionBinding> controllerButtonBindings = new List<ManiaControllerButtonActionBinding>();

        private ScratchAxisDeviceTracker scratchTracker = null!;
        private ManiaTurntableBindingStore turntableBindings = null!;
        private GameHost host = null!;

        private Bindable<bool> scratchEnabled = null!;
        private Bindable<bool> skipEmptyEdge = null!;
        private Bindable<string> leftBinding = null!;
        private Bindable<string> rightBinding = null!;
        private Bindable<double> deadzone = null!;
        private Bindable<int> stopThreshold = null!;

        private bool leftInjected;
        private bool rightInjected;
        private bool scratchPolling;
        private ManiaAction leftInjectedAction;
        private ManiaAction rightInjectedAction;

        [BackgroundDependencyLoader]
        private void loadScratchAxis(Ez2ConfigManager ezConfig, ScratchAxisDeviceTracker tracker, GameHost gameHost, EzConfigStore ezConfigStore)
        {
            scratchTracker = tracker;
            host = gameHost;
            turntableBindings = ezConfigStore.ManiaTurntableBindings;

            scratchEnabled = ezConfig.GetBindable<bool>(Ez2Setting.ScratchAxisEnabled);
            skipEmptyEdge = ezConfig.GetBindable<bool>(Ez2Setting.ManiaSkipEmptyEdgeColumns);
            leftBinding = ezConfig.GetBindable<string>(Ez2Setting.ScratchAxisL);
            rightBinding = ezConfig.GetBindable<string>(Ez2Setting.ScratchAxisR);
            deadzone = ezConfig.GetBindable<double>(Ez2Setting.ScratchAxisDeadzone);
            stopThreshold = ezConfig.GetBindable<int>(Ez2Setting.ScratchAxisStopThreshold);

            scratchAxes.LeftBinding.BindTo(leftBinding);
            scratchAxes.RightBinding.BindTo(rightBinding);
            scratchAxes.BindTuning(deadzone, stopThreshold);

            scratchEnabled.BindValueChanged(_ => releaseInjectedAxes(), true);
            skipEmptyEdge.BindValueChanged(_ => releaseInjectedAxes());

            scratchTracker.ButtonChanged += onDeviceButtonChanged;
            turntableBindings.BindingsChanged += onTurntableBindingsChanged;
            rebuildTurntableActionBindings();
        }

        protected override void Update()
        {
            base.Update();

            if (ReplayInputHandler != null)
                releaseInjectedButtons();

            pollScratchAxes();
        }

        /// <summary>
        /// 屏蔽会产生串台或误触发的旧版无设备号 <see cref="JoystickButton"/>：
        /// <list type="bullet">
        /// <item>模拟皿开启时，屏蔽所有轴方向虚拟键（对齐 beatoraja）；</item>
        /// <item>当前键型配置了设备级手台按键绑定时，屏蔽所有无设备号手柄按键，避免双台同型号串台或双打。</item>
        /// </list>
        /// </summary>
        internal bool ShouldSuppressJoystickButton(JoystickButton button)
        {
            bool isAxisButton = button >= JoystickButton.FirstAxisNegative && button < JoystickButton.FirstHatUp;

            if (isAxisButton)
                return scratchEnabled.Value;

            return controllerButtonBindings.Count > 0;
        }

        internal bool ShouldSuppressJoystickAxisButton(JoystickButton button) =>
            ShouldSuppressJoystickButton(button);

        private void onDeviceButtonChanged(JoystickDeviceButton evt)
        {
            if (ReplayInputHandler != null || controllerButtonBindings.Count == 0)
                return;

            string incomingKey = ScratchAxisDeviceTracker.ResolveDeviceKey(evt);

            foreach (var binding in controllerButtonBindings)
            {
                if (binding.Button.Button != evt.Button)
                    continue;

                if (!scratchTracker.MatchesDevice(binding.Button.DeviceKey, incomingKey, evt.Guid))
                    continue;

                if (evt.IsPressed)
                {
                    if (!binding.IsInjected)
                    {
                        bool alreadyPressed = isActionPressedByControllerButton(binding.Action);
                        binding.IsInjected = true;

                        if (!alreadyPressed)
                            KeyBindingContainer.TriggerPressed(binding.Action);
                    }
                }
                else if (binding.IsInjected)
                {
                    binding.IsInjected = false;

                    if (!isActionPressedByControllerButton(binding.Action))
                        KeyBindingContainer.TriggerReleased(binding.Action);
                }
            }
        }

        private bool isActionPressedByControllerButton(ManiaAction action)
        {
            foreach (var binding in controllerButtonBindings)
            {
                if (binding.IsInjected && binding.Action == action)
                    return true;
            }

            return false;
        }

        private void pollScratchAxes()
        {
            if (ReplayInputHandler != null || !scratchEnabled.Value)
            {
                if (scratchPolling || hasInjectedAxes())
                    releaseInjectedAxes();

                scratchPolling = false;
                return;
            }

            scratchPolling = true;

            double wallTime = host.UpdateThread.Clock.CurrentTime;

            if (ManiaScratchColumnTemplate.TryResolve(variant, skipEmptyEdge.Value, out int leftCol, out int rightCol))
            {
                scratchAxes.UpdateFrom(scratchTracker, wallTime);

                var leftAxis = ScratchAxisBinding.Parse(leftBinding.Value);
                var rightAxis = ScratchAxisBinding.Parse(rightBinding.Value);

                syncInjection(scratchAxes.Left.IsPressed.Value && !isCustomBinding(leftAxis), ManiaAction.Key1 + leftCol, ref leftInjected, ref leftInjectedAction);
                syncInjection(scratchAxes.Right.IsPressed.Value && !isCustomBinding(rightAxis), ManiaAction.Key1 + rightCol, ref rightInjected, ref rightInjectedAction);
            }
            else
            {
                syncInjection(false, leftInjectedAction, ref leftInjected, ref leftInjectedAction);
                syncInjection(false, rightInjectedAction, ref rightInjected, ref rightInjectedAction);
                scratchAxes.Reset();
            }

            foreach (var binding in turntableActionBindings)
            {
                if (scratchTracker.TryGetValue(binding.Axis, out float value))
                    binding.Processor.Update(value, wallTime);
                else
                    binding.Processor.UpdateMissing(wallTime);

                bool isInjected = binding.IsInjected;
                var injectedAction = binding.InjectedAction;
                syncInjection(binding.Processor.IsPressed.Value, binding.Action, ref isInjected, ref injectedAction);
                binding.IsInjected = isInjected;
                binding.InjectedAction = injectedAction;
            }
        }

        private void syncInjection(bool nowPressed, ManiaAction action, ref bool injected, ref ManiaAction injectedAction)
        {
            if (nowPressed == injected && (injectedAction == action || !injected))
                return;

            if (nowPressed)
            {
                if (injected && injectedAction != action)
                    KeyBindingContainer.TriggerReleased(injectedAction);

                KeyBindingContainer.TriggerPressed(action);
                injected = true;
                injectedAction = action;
            }
            else if (injected)
            {
                KeyBindingContainer.TriggerReleased(injectedAction);
                injected = false;
            }
        }

        private void releaseInjectedAxes()
        {
            if (leftInjected)
            {
                KeyBindingContainer.TriggerReleased(leftInjectedAction);
                leftInjected = false;
            }

            if (rightInjected)
            {
                KeyBindingContainer.TriggerReleased(rightInjectedAction);
                rightInjected = false;
            }

            foreach (var binding in turntableActionBindings)
            {
                if (binding.IsInjected)
                {
                    KeyBindingContainer.TriggerReleased(binding.InjectedAction);
                    binding.IsInjected = false;
                }

                binding.Processor.Reset();
            }

            scratchAxes.Reset();
        }

        private void releaseInjectedButtons()
        {
            foreach (var binding in controllerButtonBindings)
            {
                if (!binding.IsInjected)
                    continue;

                binding.IsInjected = false;

                if (!isActionPressedByControllerButton(binding.Action))
                    KeyBindingContainer.TriggerReleased(binding.Action);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (!IsLoaded)
                return;

            releaseInjectedAxes();
            releaseInjectedButtons();

            scratchTracker.ButtonChanged -= onDeviceButtonChanged;
            turntableBindings.BindingsChanged -= onTurntableBindingsChanged;

            base.Dispose(isDisposing);
        }

        private void onTurntableBindingsChanged() => rebuildTurntableActionBindings();

        private void rebuildTurntableActionBindings()
        {
            releaseInjectedAxes();
            releaseInjectedButtons();
            turntableActionBindings.Clear();
            controllerButtonBindings.Clear();

            foreach (var binding in turntableBindings.GetBindingsForVariant(variant))
            {
                if (binding.KeyNumber < 1 || binding.KeyNumber > variant)
                    continue;

                var processor = new ScratchAxisProcessor();
                processor.Deadzone.BindTo(deadzone);
                processor.StopThreshold.BindTo(stopThreshold);

                var action = ManiaAction.Key1 + (binding.KeyNumber - 1);
                turntableActionBindings.Add(new ManiaTurntableActionBinding(binding.Axis, action, processor));
            }

            foreach (var binding in turntableBindings.GetButtonBindingsForVariant(variant))
            {
                if (binding.KeyNumber < 1 || binding.KeyNumber > variant)
                    continue;

                var action = ManiaAction.Key1 + (binding.KeyNumber - 1);
                controllerButtonBindings.Add(new ManiaControllerButtonActionBinding(binding.Button, action));
            }
        }

        private bool isCustomBinding(ScratchAxisBinding axis)
        {
            if (axis.IsEmpty)
                return false;

            foreach (var binding in turntableActionBindings)
            {
                if (binding.Axis.Equals(axis))
                    return true;
            }

            return false;
        }

        private bool hasInjectedAxes()
        {
            if (leftInjected || rightInjected)
                return true;

            foreach (var binding in turntableActionBindings)
            {
                if (binding.IsInjected)
                    return true;
            }

            return false;
        }

        private sealed class ManiaTurntableActionBinding
        {
            public ScratchAxisBinding Axis { get; }
            public ManiaAction Action { get; }
            public ScratchAxisProcessor Processor { get; }
            public bool IsInjected { get; set; }
            public ManiaAction InjectedAction { get; set; }

            public ManiaTurntableActionBinding(ScratchAxisBinding axis, ManiaAction action, ScratchAxisProcessor processor)
            {
                Axis = axis;
                Action = action;
                Processor = processor;
                InjectedAction = action;
            }
        }

        private sealed class ManiaControllerButtonActionBinding
        {
            public ControllerButtonBinding Button { get; }
            public ManiaAction Action { get; }
            public bool IsInjected { get; set; }

            public ManiaControllerButtonActionBinding(ControllerButtonBinding button, ManiaAction action)
            {
                Button = button;
                Action = action;
            }
        }
    }
}
