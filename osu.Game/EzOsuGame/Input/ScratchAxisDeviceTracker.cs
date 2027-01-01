// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Input;
using osu.Framework.Input.Handlers.Joystick;
using osu.Framework.Input.States;
using osu.Framework.Platform;
using osu.Framework.Threading;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Layout;

namespace osu.Game.EzOsuGame.Input
{
    /// <summary>
    /// 订阅 <see cref="JoystickHandler.DeviceAxisChanged"/> 与 <see cref="JoystickHandler.DeviceButtonChanged"/>，
    /// 按稳定设备键（<see cref="JoystickDeviceAxis.DeviceKey"/>）隔离同型号多台手台的轴值表与按键 FIFO 事件流，
    /// 供转盘/手台绑定与 Mania/Catch/选曲游玩读取。
    /// </summary>
    [Cached]
    public partial class ScratchAxisDeviceTracker : Component
    {
        private readonly ConcurrentDictionary<(string deviceKey, int axis), float> valuesByDevice =
            new ConcurrentDictionary<(string, int), float>(DeviceAxisKeyComparer.Instance);

        private readonly ConcurrentDictionary<string, string> namesByDevice =
            new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> devicesByBaseGuid =
            new ConcurrentDictionary<string, ConcurrentDictionary<string, byte>>(StringComparer.OrdinalIgnoreCase);

        private readonly ConcurrentQueue<JoystickDeviceButton> pendingButtonEvents = new ConcurrentQueue<JoystickDeviceButton>();

        /// <summary>
        /// 任意设备轴发生变化时（已调度到更新线程）。
        /// </summary>
        public event Action<JoystickDeviceAxis>? AxisMoved;

        /// <summary>
        /// 任意设备手柄按键发生变化时（在更新线程按 FIFO 顺序派发，不丢失同帧边沿）。
        /// </summary>
        public event Action<JoystickDeviceButton>? ButtonChanged;

        private JoystickHandler? joystickHandler;
        private Scheduler? scheduler;

        private Bindable<string> scratchAxisL = null!;
        private Bindable<string> scratchAxisR = null!;
        private ManiaTurntableBindingStore? turntableBindings;

        public static string ResolveDeviceKey(JoystickDeviceAxis axis) =>
            !string.IsNullOrEmpty(axis.DeviceKey) ? axis.DeviceKey
            : !string.IsNullOrEmpty(axis.Guid) ? axis.Guid
            : $"id:{axis.InstanceId}";

        public static string ResolveDeviceKey(JoystickDeviceButton button) =>
            !string.IsNullOrEmpty(button.DeviceKey) ? button.DeviceKey
            : !string.IsNullOrEmpty(button.Guid) ? button.Guid
            : $"id:{button.InstanceId}";

        [BackgroundDependencyLoader]
        private void load(GameHost host, Ez2ConfigManager config, EzConfigStore ezConfigStore)
        {
            scheduler = host.UpdateThread.Scheduler;
            joystickHandler = host.AvailableInputHandlers.OfType<JoystickHandler>().FirstOrDefault();

            if (joystickHandler != null)
            {
                joystickHandler.DeviceAxisChanged += onDeviceAxisChanged;
                joystickHandler.DeviceButtonChanged += onDeviceButtonChanged;
            }

            turntableBindings = ezConfigStore.ManiaTurntableBindings;
            turntableBindings.BindingsChanged += updateContinuousAxes;

            scratchAxisL = config.GetBindable<string>(Ez2Setting.ScratchAxisL);
            scratchAxisR = config.GetBindable<string>(Ez2Setting.ScratchAxisR);

            scratchAxisL.BindValueChanged(_ => updateContinuousAxes());
            scratchAxisR.BindValueChanged(_ => updateContinuousAxes(), true);
        }

        protected override void Update()
        {
            base.Update();

            while (pendingButtonEvents.TryDequeue(out var buttonEvent))
                ButtonChanged?.Invoke(buttonEvent);
        }

        /// <summary>
        /// 告知框架哪些轴是转盘：转盘停在何处便留在何处，框架据轴值合成的方向按键会一直处于按下态，
        /// 从而让所有 Exact 匹配的键位组合整局失效。
        /// </summary>
        private void updateContinuousAxes()
        {
            ManiaTurntableBindingStore? currentTurntableBindings = turntableBindings;

            if (currentTurntableBindings == null)
                return;

            var sources = new[] { scratchAxisL.Value, scratchAxisR.Value }
                          .Select(ScratchAxisBinding.Parse)
                          .Concat(currentTurntableBindings.GetAllAxisBindings())
                          .Where(isValidAxis)
                          .Select(b => (JoystickAxisSource)b.AxisIndex)
                          .Distinct();

            joystickHandler?.SetContinuousAxes(sources);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (joystickHandler != null)
            {
                joystickHandler.DeviceAxisChanged -= onDeviceAxisChanged;
                joystickHandler.DeviceButtonChanged -= onDeviceButtonChanged;
            }

            if (isDisposing && turntableBindings is { } currentTurntableBindings)
                currentTurntableBindings.BindingsChanged -= updateContinuousAxes;

            base.Dispose(isDisposing);
        }

        /// <summary>
        /// 读取绑定对应的当前轴值。尚无该设备轴采样时返回 false（不要用 0 冒充）。
        /// 兼容旧版仅存模型 GUID（不含 <c>#</c> 后缀）的配置：仅在当前只接入 1 台该型号设备时回退匹配，
        /// 双台同型号绝不串台。
        /// </summary>
        public bool TryGetValue(ScratchAxisBinding binding, out float value)
        {
            value = 0;

            if (binding.IsEmpty || string.IsNullOrEmpty(binding.DeviceGuid))
                return false;

            if (valuesByDevice.TryGetValue((binding.DeviceGuid, binding.AxisIndex), out value))
                return true;

            if (tryResolveSoleLegacyDeviceKey(binding.DeviceGuid, out string resolvedKey))
                return valuesByDevice.TryGetValue((resolvedKey, binding.AxisIndex), out value);

            return false;
        }

        /// <summary>
        /// 仅在已有采样时返回轴值；否则返回 0（不应用于转动检测）。
        /// </summary>
        public float GetValue(ScratchAxisBinding binding) =>
            TryGetValue(binding, out float value) ? value : 0;

        /// <summary>
        /// 判断事件来源设备是否匹配已绑定的设备键（精确匹配优先；旧版纯 GUID 仅单台接入时兼容匹配）。
        /// </summary>
        public bool MatchesDevice(string boundDeviceKey, string incomingDeviceKey, string incomingBaseGuid)
        {
            if (string.IsNullOrEmpty(boundDeviceKey) || string.IsNullOrEmpty(incomingDeviceKey))
                return false;

            if (string.Equals(boundDeviceKey, incomingDeviceKey, StringComparison.OrdinalIgnoreCase))
                return true;

            if (!boundDeviceKey.Contains('#')
                && string.Equals(boundDeviceKey, incomingBaseGuid, StringComparison.OrdinalIgnoreCase)
                && tryResolveSoleLegacyDeviceKey(boundDeviceKey, out string soleKey))
            {
                return string.Equals(soleKey, incomingDeviceKey, StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        public string? GetDeviceName(string deviceKey)
        {
            if (string.IsNullOrEmpty(deviceKey))
                return null;

            if (namesByDevice.TryGetValue(deviceKey, out string? name))
                return name;

            if (tryResolveSoleLegacyDeviceKey(deviceKey, out string soleKey)
                && namesByDevice.TryGetValue(soleKey, out name))
            {
                return name;
            }

            return null;
        }

        internal void RegisterSampleForTesting(JoystickDeviceAxis axis) => recordAxis(axis, dispatchToScheduler: false);

        internal void EnqueueButtonForTesting(JoystickDeviceButton button) => onDeviceButtonChanged(button);

        internal void DisconnectDeviceForTesting(string deviceKey) => onDeviceDisconnected(deviceKey);

        private void onDeviceDisconnected(string deviceKey)
        {
            if (string.IsNullOrEmpty(deviceKey))
                return;

            namesByDevice.TryRemove(deviceKey, out _);

            foreach (var entry in valuesByDevice)
            {
                if (string.Equals(entry.Key.deviceKey, deviceKey, StringComparison.OrdinalIgnoreCase))
                    valuesByDevice.TryRemove(entry.Key, out _);
            }

            string baseGuid = JoystickDeviceIdentity.ExtractBaseGuid(deviceKey);

            if (!string.IsNullOrEmpty(baseGuid) && devicesByBaseGuid.TryGetValue(baseGuid, out var set))
            {
                set.TryRemove(deviceKey, out _);

                if (set.IsEmpty)
                    devicesByBaseGuid.TryRemove(baseGuid, out _);
            }
        }

        private void onDeviceAxisChanged(JoystickDeviceAxis axis) => recordAxis(axis, dispatchToScheduler: true);

        private void recordAxis(JoystickDeviceAxis axis, bool dispatchToScheduler)
        {
            string deviceKey = ResolveDeviceKey(axis);
            if (!namesByDevice.ContainsKey(deviceKey))
                registerDeviceIdentity(deviceKey, axis.Guid, axis.Name);

            valuesByDevice[(deviceKey, axis.AxisIndex)] = axis.Value;

            if (dispatchToScheduler && AxisMoved != null)
            {
                var captured = axis;
                scheduler?.Add(() => AxisMoved?.Invoke(captured), false);
            }
        }

        private void onDeviceButtonChanged(JoystickDeviceButton button)
        {
            string deviceKey = ResolveDeviceKey(button);
            if (!namesByDevice.ContainsKey(deviceKey))
                registerDeviceIdentity(deviceKey, button.Guid, button.Name);
            pendingButtonEvents.Enqueue(button);
        }

        private void registerDeviceIdentity(string deviceKey, string rawGuid, string name)
        {
            namesByDevice[deviceKey] = string.IsNullOrEmpty(name) ? deviceKey : name;

            string baseGuid = !string.IsNullOrEmpty(rawGuid)
                ? JoystickDeviceIdentity.ExtractBaseGuid(rawGuid)
                : JoystickDeviceIdentity.ExtractBaseGuid(deviceKey);

            if (!string.IsNullOrEmpty(baseGuid))
            {
                var set = devicesByBaseGuid.GetOrAdd(baseGuid, _ => new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase));
                set[deviceKey] = 0;
            }
        }

        private bool tryResolveSoleLegacyDeviceKey(string boundKey, out string resolvedKey)
        {
            resolvedKey = string.Empty;

            if (boundKey.Contains('#'))
                return false;

            if (!devicesByBaseGuid.TryGetValue(boundKey, out var set) || set.Count != 1)
                return false;

            foreach (string candidate in set.Keys)
            {
                resolvedKey = candidate;
                return true;
            }

            return false;
        }

        private static bool isValidAxis(ScratchAxisBinding binding) =>
            !binding.IsEmpty && binding.AxisIndex >= 0 && binding.AxisIndex < JoystickState.MAX_AXES;

        private sealed class DeviceAxisKeyComparer : IEqualityComparer<(string deviceKey, int axis)>
        {
            public static readonly DeviceAxisKeyComparer Instance = new DeviceAxisKeyComparer();

            public bool Equals((string deviceKey, int axis) x, (string deviceKey, int axis) y) =>
                x.axis == y.axis && string.Equals(x.deviceKey, y.deviceKey, StringComparison.OrdinalIgnoreCase);

            public int GetHashCode((string deviceKey, int axis) obj) =>
                HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.deviceKey), obj.axis);
        }
    }
}
