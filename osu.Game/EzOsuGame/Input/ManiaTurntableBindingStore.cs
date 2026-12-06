// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using osu.Framework.Input.States;
using osu.Framework.Logging;
using osu.Framework.Platform;

namespace osu.Game.EzOsuGame.Input
{
    /// <summary>
    /// A turntable axis assigned to a Mania key in a specific key-count variant.
    /// </summary>
    public readonly record struct ManiaTurntableKeyBinding(int Variant, int KeyNumber, ScratchAxisBinding Axis);

    /// <summary>
    /// Persists per-column Mania turntable bindings under the global Ez config directory.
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

                if (bindings.TryGetValue(key, out var existing) && existing.Equals(axis))
                    return false;

                bool hadPrevious = bindings.TryGetValue(key, out var previous);
                bindings[key] = axis;

                try
                {
                    saveUnlocked();
                }
                catch
                {
                    if (hadPrevious)
                        bindings[key] = previous;
                    else
                        bindings.Remove(key);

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
                if (!bindings.Remove((variant, keyNumber), out var previous))
                    return false;

                try
                {
                    saveUnlocked();
                }
                catch
                {
                    bindings[(variant, keyNumber)] = previous;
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
                var removed = bindings.Where(entry => entry.Key.variant == variant)
                                      .ToDictionary(entry => entry.Key, entry => entry.Value);

                if (removed.Count == 0)
                    return false;

                foreach (var key in removed.Keys)
                    bindings.Remove(key);

                try
                {
                    saveUnlocked();
                }
                catch
                {
                    foreach (var entry in removed)
                        bindings[entry.Key] = entry.Value;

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

                    var axis = ScratchAxisBinding.Parse(entry.Axis);

                    if (isValidAxis(axis))
                        bindings[(entry.Variant, entry.KeyNumber)] = axis;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to load Mania turntable key bindings {FILENAME}");
            }
        }

        private void saveUnlocked()
        {
            var document = new Document
            {
                Bindings = bindings.OrderBy(entry => entry.Key.variant)
                                   .ThenBy(entry => entry.Key.keyNumber)
                                   .Select(entry => new Entry
                                   {
                                       Variant = entry.Key.variant,
                                       KeyNumber = entry.Key.keyNumber,
                                       Axis = entry.Value.ToString(),
                                   })
                                   .ToList(),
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

        private static bool isValidAxis(ScratchAxisBinding axis) =>
            !axis.IsEmpty
            && !string.IsNullOrWhiteSpace(axis.DeviceGuid)
            && axis.AxisIndex >= 0
            && axis.AxisIndex < JoystickState.MAX_AXES;

        private sealed class Document
        {
            public int Version { get; set; } = 1;
            public List<Entry> Bindings { get; set; } = new List<Entry>();
        }

        private sealed class Entry
        {
            public int Variant { get; set; }
            public int KeyNumber { get; set; }
            public string Axis { get; set; } = string.Empty;
        }
    }
}
