// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using osu.Framework.Extensions;
using osu.Framework.Input;
using osu.Framework.Input.States;
using osu.Framework.Logging;
using osu.Framework.Platform;

namespace osu.Game.EzOsuGame.Input
{
    /// <summary>
    /// 设备级手柄按键绑定：稳定设备键（GUID + Serial/Path）+ 手柄按键（支持同型号双台隔离）。
    /// 序列化格式：<c>deviceKey|buttonInt</c>。
    /// </summary>
    public readonly struct ControllerButtonBinding : IEquatable<ControllerButtonBinding>
    {
        public string DeviceKey { get; }
        public JoystickButton Button { get; }
        public string DeviceName { get; }

        public bool IsEmpty => string.IsNullOrEmpty(DeviceKey) || Button == 0;

        public ControllerButtonBinding(string deviceKey, JoystickButton button, string deviceName = "")
        {
            DeviceKey = deviceKey;
            Button = button;
            DeviceName = deviceName;
        }

        public static ControllerButtonBinding Empty => new ControllerButtonBinding(string.Empty, 0);

        public static bool IsSupportedButton(JoystickButton button)
        {
            if (!button.IsRepresentable())
                return false;

            // 轴方向虚拟键由转盘轴绑定管理，不作为按键绑定
            if (button >= JoystickButton.FirstAxisNegative && button < JoystickButton.FirstHatUp)
                return false;

            return true;
        }

        public static ControllerButtonBinding Parse(string? stored)
        {
            if (string.IsNullOrWhiteSpace(stored))
                return Empty;

            int sep = stored.LastIndexOf('|');
            if (sep <= 0 || sep >= stored.Length - 1)
                return Empty;

            string deviceKey = stored[..sep];
            if (!int.TryParse(stored[(sep + 1)..], out int rawButton))
                return Empty;

            var button = (JoystickButton)rawButton;
            if (!IsSupportedButton(button))
                return Empty;

            return new ControllerButtonBinding(deviceKey, button);
        }

        public override string ToString()
        {
            if (IsEmpty)
                return string.Empty;

            return $"{DeviceKey}|{(int)Button}";
        }

        public string ToShortButtonLabel()
        {
            if (Button >= JoystickButton.FirstButton && Button <= JoystickButton.Button128)
                return $"B{(int)Button - (int)JoystickButton.FirstButton + 1}";

            return Button.ToString();
        }

        public string ToDisplayString()
        {
            if (IsEmpty)
                return "(none)";

            string? shortTag = JoystickDeviceIdentity.ExtractShortTag(DeviceKey);
            string name = string.IsNullOrEmpty(DeviceName) ? DeviceKey : DeviceName;

            if (name.Length > 24 && string.IsNullOrEmpty(DeviceName))
                name = name[..8] + "…" + name[^4..];

            if (!string.IsNullOrEmpty(shortTag) && !name.Contains($"[{shortTag}]", StringComparison.OrdinalIgnoreCase))
                name = $"{name} [{shortTag}]";

            string btnLabel = Button >= JoystickButton.FirstButton && Button <= JoystickButton.Button128
                ? $"Btn {(int)Button - (int)JoystickButton.FirstButton + 1}"
                : Button.ToString();

            return $"{name} / {btnLabel}";
        }

        public bool Equals(ControllerButtonBinding other) =>
            string.Equals(DeviceKey, other.DeviceKey, StringComparison.OrdinalIgnoreCase)
            && Button == other.Button;

        public override bool Equals(object? obj) => obj is ControllerButtonBinding other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(DeviceKey ?? string.Empty), (int)Button);
    }

    /// <summary>
    /// A turntable axis assigned to a Mania key in a specific key-count variant.
    /// </summary>
    public readonly record struct ManiaTurntableKeyBinding(int Variant, int KeyNumber, ScratchAxisBinding Axis);

    /// <summary>
    /// A device-scoped controller button assigned to a Mania key in a specific key-count variant.
    /// </summary>
    public readonly record struct ManiaControllerButtonBinding(int Variant, int KeyNumber, ControllerButtonBinding Button);

    /// <summary>
    /// Persists per-column Mania controller bindings (turntable axes and device-scoped joystick buttons)
    /// under the global Ez config directory.
    /// </summary>
    public sealed class ManiaTurntableBindingStore
    {
        public const string FILENAME = "ManiaTurntableKeyBindings.json";

        private static readonly JsonSerializerSettings json_settings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore,
        };

        private readonly Storage storage;
        private readonly Lock sync = new Lock();
        private readonly Dictionary<(int variant, int keyNumber), ScratchAxisBinding> bindings = new Dictionary<(int, int), ScratchAxisBinding>();
        private readonly Dictionary<(int variant, int keyNumber), ControllerButtonBinding> buttonBindings = new Dictionary<(int, int), ControllerButtonBinding>();

        /// <summary>
        /// Raised after a persisted binding is added, changed, or removed.
        /// </summary>
        public event Action? BindingsChanged;

        public ManiaTurntableBindingStore(Storage configStorage)
        {
            storage = configStorage;
            load();
        }

        public ScratchAxisBinding GetBinding(int variant, int keyNumber)
        {
            lock (sync)
                return bindings.GetValueOrDefault((variant, keyNumber), ScratchAxisBinding.Empty);
        }

        public ControllerButtonBinding GetButtonBinding(int variant, int keyNumber)
        {
            lock (sync)
                return buttonBindings.GetValueOrDefault((variant, keyNumber), ControllerButtonBinding.Empty);
        }

        public IReadOnlyList<ManiaTurntableKeyBinding> GetBindingsForVariant(int variant)
        {
            lock (sync)
            {
                return bindings.Where(entry => entry.Key.variant == variant)
                               .OrderBy(entry => entry.Key.keyNumber)
                               .Select(entry => new ManiaTurntableKeyBinding(entry.Key.variant, entry.Key.keyNumber, entry.Value))
                               .ToArray();
            }
        }

        public IReadOnlyList<ManiaControllerButtonBinding> GetButtonBindingsForVariant(int variant)
        {
            lock (sync)
            {
                return buttonBindings.Where(entry => entry.Key.variant == variant)
                                     .OrderBy(entry => entry.Key.keyNumber)
                                     .Select(entry => new ManiaControllerButtonBinding(entry.Key.variant, entry.Key.keyNumber, entry.Value))
                                     .ToArray();
            }
        }

        public IReadOnlyList<ScratchAxisBinding> GetAllAxisBindings()
        {
            lock (sync)
                return bindings.Values.Distinct().ToArray();
        }

        public bool SetBinding(int variant, int keyNumber, ScratchAxisBinding axis)
        {
            validateKey(variant, keyNumber);
            validateAxis(axis);

            lock (sync)
            {
                var key = (variant, keyNumber);

                bool hasPreviousButton = buttonBindings.TryGetValue(key, out var previousButton);
                bool hadPreviousAxis = bindings.TryGetValue(key, out var previousAxis);

                if (hadPreviousAxis && previousAxis.Equals(axis) && !hasPreviousButton)
                    return false;

                bindings[key] = axis;
                buttonBindings.Remove(key);

                try
                {
                    saveUnlocked();
                }
                catch
                {
                    if (hadPreviousAxis)
                        bindings[key] = previousAxis;
                    else
                        bindings.Remove(key);

                    if (hasPreviousButton)
                        buttonBindings[key] = previousButton;

                    throw;
                }
            }

            BindingsChanged?.Invoke();
            return true;
        }

        public bool SetButtonBinding(int variant, int keyNumber, ControllerButtonBinding button)
        {
            validateKey(variant, keyNumber);
            validateButton(button);

            lock (sync)
            {
                var key = (variant, keyNumber);

                bool hadPreviousButton = buttonBindings.TryGetValue(key, out var previousButton);
                bool hadPreviousAxis = bindings.TryGetValue(key, out var previousAxis);

                if (hadPreviousButton && previousButton.Equals(button) && !hadPreviousAxis)
                    return false;

                buttonBindings[key] = button;
                bindings.Remove(key);

                try
                {
                    saveUnlocked();
                }
                catch
                {
                    if (hadPreviousButton)
                        buttonBindings[key] = previousButton;
                    else
                        buttonBindings.Remove(key);

                    if (hadPreviousAxis)
                        bindings[key] = previousAxis;

                    throw;
                }
            }

            BindingsChanged?.Invoke();
            return true;
        }

        public bool ClearBinding(int variant, int keyNumber)
        {
            validateKey(variant, keyNumber);

            lock (sync)
            {
                var key = (variant, keyNumber);
                bool removedAxis = bindings.Remove(key, out var previousAxis);
                bool removedButton = buttonBindings.Remove(key, out var previousButton);

                if (!removedAxis && !removedButton)
                    return false;

                try
                {
                    saveUnlocked();
                }
                catch
                {
                    if (removedAxis)
                        bindings[key] = previousAxis;

                    if (removedButton)
                        buttonBindings[key] = previousButton;

                    throw;
                }
            }

            BindingsChanged?.Invoke();
            return true;
        }

        public bool ClearVariant(int variant)
        {
            if (variant is < 1 or > 20)
                throw new ArgumentOutOfRangeException(nameof(variant));

            lock (sync)
            {
                var removedAxes = bindings.Where(entry => entry.Key.variant == variant)
                                          .ToDictionary(entry => entry.Key, entry => entry.Value);
                var removedButtons = buttonBindings.Where(entry => entry.Key.variant == variant)
                                                   .ToDictionary(entry => entry.Key, entry => entry.Value);

                if (removedAxes.Count == 0 && removedButtons.Count == 0)
                    return false;

                foreach (var key in removedAxes.Keys)
                    bindings.Remove(key);

                foreach (var key in removedButtons.Keys)
                    buttonBindings.Remove(key);

                try
                {
                    saveUnlocked();
                }
                catch
                {
                    foreach (var entry in removedAxes)
                        bindings[entry.Key] = entry.Value;

                    foreach (var entry in removedButtons)
                        buttonBindings[entry.Key] = entry.Value;

                    throw;
                }
            }

            BindingsChanged?.Invoke();
            return true;
        }

        private void load()
        {
            if (!storage.Exists(FILENAME))
                return;

            try
            {
                using var stream = storage.GetStream(FILENAME);

                if (stream == null)
                    return;

                using var reader = new StreamReader(stream, Encoding.UTF8);
                var document = JsonConvert.DeserializeObject<Document>(reader.ReadToEnd(), json_settings);

                if (document?.Bindings == null)
                    return;

                foreach (var entry in document.Bindings)
                {
                    if (!isValidKey(entry.Variant, entry.KeyNumber))
                        continue;

                    if (!string.IsNullOrWhiteSpace(entry.Axis))
                    {
                        var axis = ScratchAxisBinding.Parse(entry.Axis);

                        if (isValidAxis(axis))
                        {
                            bindings[(entry.Variant, entry.KeyNumber)] = axis;
                            buttonBindings.Remove((entry.Variant, entry.KeyNumber));
                            continue;
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(entry.Button))
                    {
                        var button = ControllerButtonBinding.Parse(entry.Button);

                        if (isValidButton(button))
                        {
                            buttonBindings[(entry.Variant, entry.KeyNumber)] = button;
                            bindings.Remove((entry.Variant, entry.KeyNumber));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to load Mania turntable key bindings {FILENAME}");
            }
        }

        private void saveUnlocked()
        {
            var allKeys = bindings.Keys.Concat(buttonBindings.Keys)
                                  .Distinct()
                                  .OrderBy(k => k.variant)
                                  .ThenBy(k => k.keyNumber);

            var entries = new List<Entry>();

            foreach (var key in allKeys)
            {
                if (bindings.TryGetValue(key, out var axis))
                {
                    entries.Add(new Entry
                    {
                        Variant = key.variant,
                        KeyNumber = key.keyNumber,
                        Axis = axis.ToString(),
                    });
                }
                else if (buttonBindings.TryGetValue(key, out var button))
                {
                    entries.Add(new Entry
                    {
                        Variant = key.variant,
                        KeyNumber = key.keyNumber,
                        Button = button.ToString(),
                    });
                }
            }

            var document = new Document
            {
                Bindings = entries,
            };

            using (var stream = storage.CreateFileSafely(FILENAME))
            using (var writer = new StreamWriter(stream, Encoding.UTF8))
                writer.Write(JsonConvert.SerializeObject(document, json_settings));
        }

        private static void validateKey(int variant, int keyNumber)
        {
            if (variant is < 1 or > 20)
                throw new ArgumentOutOfRangeException(nameof(variant));

            if (keyNumber < 1 || keyNumber > variant)
                throw new ArgumentOutOfRangeException(nameof(keyNumber), "The key number must exist in the Mania variant.");
        }

        private static bool isValidKey(int variant, int keyNumber) =>
            variant is >= 1 and <= 20 && keyNumber >= 1 && keyNumber <= variant;

        private static void validateAxis(ScratchAxisBinding axis)
        {
            if (!isValidAxis(axis))
                throw new ArgumentException("A turntable binding must identify a device and a valid joystick axis.", nameof(axis));
        }

        private static void validateButton(ControllerButtonBinding button)
        {
            if (!isValidButton(button))
                throw new ArgumentException("A controller button binding must identify a device and a valid joystick button.", nameof(button));
        }

        private static bool isValidAxis(ScratchAxisBinding axis) =>
            !axis.IsEmpty
            && !string.IsNullOrWhiteSpace(axis.DeviceGuid)
            && axis.AxisIndex >= 0
            && axis.AxisIndex < JoystickState.MAX_AXES;

        private static bool isValidButton(ControllerButtonBinding button) =>
            !button.IsEmpty
            && !string.IsNullOrWhiteSpace(button.DeviceKey)
            && ControllerButtonBinding.IsSupportedButton(button.Button);

        private sealed class Document
        {
            public int Version { get; set; } = 1;
            public List<Entry> Bindings { get; set; } = new List<Entry>();
        }

        private sealed class Entry
        {
            public int Variant { get; set; }
            public int KeyNumber { get; set; }
            public string? Axis { get; set; }
            public string? Button { get; set; }
        }
    }
}
