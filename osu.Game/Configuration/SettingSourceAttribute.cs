// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using JetBrains.Annotations;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Extensions.TypeExtensions;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Effects;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays.Settings;
using osu.Game.Utils;

namespace osu.Game.Configuration
{
    /// <summary>
    /// An attribute to mark a bindable as being exposed to the user via settings controls.
    /// Can be used in conjunction with <see cref="SettingSourceExtensions.CreateSettingsControls"/> to automatically create UI controls.
    /// </summary>
    /// <remarks>
    /// All controls with <see cref="OrderPosition"/> set will be placed first in ascending order.
    /// All controls with no <see cref="OrderPosition"/> will come afterward in default order.
    /// </remarks>
    [MeansImplicitUse]
    [AttributeUsage(AttributeTargets.Property)]
    public class SettingSourceAttribute : Attribute, IComparable<SettingSourceAttribute>
    {
        public LocalisableString Label { get; }

        public LocalisableString Description { get; }

        public int? OrderPosition { get; }

        /// <summary>
        /// The type of the settings control which handles this setting source.
        /// </summary>
        /// <remarks>
        /// Must be a type deriving <see cref="SettingsItem{T}"/> with a public parameterless constructor.
        /// </remarks>
        public Type? SettingControlType { get; set; }

        public SettingSourceAttribute(Type declaringType, string label, string? description = null)
        {
            Label = getLocalisableStringFromMember(label) ?? string.Empty;
            Description = getLocalisableStringFromMember(description) ?? string.Empty;

            LocalisableString? getLocalisableStringFromMember(string? member)
            {
                if (member == null)
                    return null;

                var property = declaringType.GetMember(member, BindingFlags.Static | BindingFlags.Public).FirstOrDefault();

                if (property == null)
                    return null;

                switch (property)
                {
                    case FieldInfo f:
                        return (LocalisableString)f.GetValue(null).AsNonNull();

                    case PropertyInfo p:
                        return (LocalisableString)p.GetValue(null).AsNonNull();

                    default:
                        throw new InvalidOperationException($"Member \"{member}\" was not found in type {declaringType} (must be a static field or property)");
                }
            }
        }

        public SettingSourceAttribute(string? label, string? description = null)
        {
            Label = label ?? string.Empty;
            Description = description ?? string.Empty;
        }

        public SettingSourceAttribute(Type declaringType, string label, string description, int orderPosition)
            : this(declaringType, label, description)
        {
            OrderPosition = orderPosition;
        }

        public SettingSourceAttribute(string label, string description, int orderPosition)
            : this(label, description)
        {
            OrderPosition = orderPosition;
        }

        public int CompareTo(SettingSourceAttribute? other)
        {
            if (OrderPosition == other?.OrderPosition)
                return 0;

            // unordered items come last (are greater than any ordered items).
            if (OrderPosition == null)
                return 1;
            if (other?.OrderPosition == null)
                return -1;

            // ordered items are sorted by the order value.
            return OrderPosition.Value.CompareTo(other.OrderPosition);
        }
    }

    /// <summary>
    /// A settings entry whose metadata is supplied at runtime rather than through <see cref="SettingSourceAttribute"/>.
    /// </summary>
    public readonly record struct RuntimeSetting(LocalisableString Label, LocalisableString Description, object Current, IReadOnlyList<string>? Options = null);

    /// <summary>
    /// Implemented by objects which contribute runtime-defined settings to <see cref="SettingSourceExtensions.CreateSettingsControls"/>.
    /// </summary>
    public interface IRuntimeSettingSource
    {
        IEnumerable<RuntimeSetting> GetRuntimeSettings();
    }

    public static partial class SettingSourceExtensions
    {
        public static IEnumerable<Drawable> CreateSettingsControls(this object obj)
        {
            foreach (var entry in obj.GetSkinSettingEntries())
            {
                if (entry.Target is IScopedSkinSettings scoped && !scoped.IsSettingActive(entry.Property))
                    continue;

                var attr = entry.Attribute;
                var property = entry.Property;
                object value = property.GetValue(entry.Target)!;

                yield return createSettingsControl(attr, value, entry.Target, settingOptions: null);
            }

            if (obj is IRuntimeSettingSource runtimeSource)
            {
                foreach (var setting in runtimeSource.GetRuntimeSettings())
                    yield return createSettingsControl(new SettingSourceAttribute(setting.Label.ToString(), setting.Description.ToString()), setting.Current, obj, setting.Options);
            }
        }

        private static Drawable createSettingsControl(SettingSourceAttribute attr, object value, object settingSourceObject, IReadOnlyList<string>? settingOptions)
        {
            if (attr.SettingControlType != null)
            {
                var controlType = attr.SettingControlType;
                if (controlType.EnumerateBaseTypes().All(t => !t.IsGenericType || t.GetGenericTypeDefinition() != typeof(SettingsItem<>)))
                    throw new InvalidOperationException($"{nameof(SettingSourceAttribute)} had an unsupported custom control type ({controlType.ReadableName()})");

                var control = (Drawable)Activator.CreateInstance(controlType)!;
                controlType.GetProperty(nameof(SettingsItem<>.SettingSourceObject))?.SetValue(control, settingSourceObject);
                controlType.GetProperty(nameof(SettingsItem<>.LabelText))?.SetValue(control, attr.Label);
                controlType.GetProperty(nameof(SettingsItem<>.TooltipText))?.SetValue(control, attr.Description);
                controlType.GetProperty(nameof(SettingsItem<>.Current))?.SetValue(control, value);
                return control;
            }

            if (settingOptions is { Count: > 0 } && value is Bindable<string> stringBindable)
            {
                return new SettingsDropdown<string>
                {
                    LabelText = attr.Label,
                    TooltipText = attr.Description,
                    Items = settingOptions,
                    Current = stringBindable,
                };
            }

            switch (value)
            {
                case BindableNumber<float> bNumber:
                    return new SettingsSlider<float>
                    {
                        LabelText = attr.Label,
                        TooltipText = attr.Description,
                        Current = bNumber,
                        KeyboardStep = bNumber.Precision,
                    };

                case BindableNumber<double> bNumber:
                    return new SettingsSlider<double>
                    {
                        LabelText = attr.Label,
                        TooltipText = attr.Description,
                        Current = bNumber,
                        KeyboardStep = (float)bNumber.Precision,
                    };

                case BindableNumber<int> bNumber:
                    return new SettingsSlider<int>
                    {
                        LabelText = attr.Label,
                        TooltipText = attr.Description,
                        Current = bNumber,
                        KeyboardStep = bNumber.Precision,
                    };

                case Bindable<bool> bBool:
                    return new SettingsCheckbox
                    {
                        LabelText = attr.Label,
                        TooltipText = attr.Description,
                        Current = bBool
                    };

                case Bindable<string> bString:
                    return new SettingsTextBox
                    {
                        LabelText = attr.Label,
                        TooltipText = attr.Description,
                        Current = bString
                    };

                case BindableColour4 bColour:
                    return new SettingsColour
                    {
                        LabelText = attr.Label,
                        TooltipText = attr.Description,
                        Current = bColour
                    };

                case IBindable bindable:
                    var dropdownType = typeof(ModSettingsEnumDropdown<>).MakeGenericType(bindable.GetType().GetGenericArguments()[0]);
                    var dropdown = (Drawable)Activator.CreateInstance(dropdownType)!;
                    dropdownType.GetProperty(nameof(SettingsDropdown<>.LabelText))?.SetValue(dropdown, attr.Label);
                    dropdownType.GetProperty(nameof(SettingsDropdown<>.TooltipText))?.SetValue(dropdown, attr.Description);
                    dropdownType.GetProperty(nameof(SettingsDropdown<>.Current))?.SetValue(dropdown, bindable);
                    return dropdown;

                default:
                    throw new InvalidOperationException($"{nameof(SettingSourceAttribute)} was attached to an unsupported type ({value})");
            }
        }

        internal static List<string> BuildDropdownItems(IReadOnlyList<string>? sourceOptions, ref string currentValue)
        {
            string target = currentValue;
            var items = sourceOptions != null
                ? sourceOptions.Where(o => o != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                : new List<string>();

            int existing = items.FindIndex(i => string.Equals(i, target, StringComparison.OrdinalIgnoreCase));

            if (existing >= 0)
            {
                currentValue = items[existing];
                return items;
            }

            if (!string.IsNullOrEmpty(currentValue))
            {
                items.Insert(0, currentValue);
                return items;
            }

            if (items.Count == 0)
                items.Add(string.Empty);

            currentValue = items[0];
            return items;
        }

        private static readonly ConcurrentDictionary<Type, (SettingSourceAttribute, PropertyInfo)[]> property_info_cache = new ConcurrentDictionary<Type, (SettingSourceAttribute, PropertyInfo)[]>();

        /// <summary>
        /// Returns the underlying value of the given mod setting object.
        /// Can be used for serialization and equality comparison purposes.
        /// </summary>
        /// <param name="setting">A <see cref="SettingSourceAttribute"/> bindable.</param>
        public static object GetUnderlyingSettingValue(this object setting)
        {
            switch (setting)
            {
                case Bindable<double> d:
                    return d.Value;

                case Bindable<int> i:
                    return i.Value;

                case Bindable<float> f:
                    return f.Value;

                case Bindable<bool> b:
                    return b.Value;

                case BindableColour4 c:
                    return c.Value.ToHex();

                case IBindable u:
                    return BindableValueAccessor.GetValue(u);

                default:
                    // fall back for non-bindable cases.
                    return setting;
            }
        }

        public readonly struct SkinSettingEntry
        {
            public SettingSourceAttribute Attribute { get; }

            public PropertyInfo Property { get; }

            public object Target { get; }

            public string StorageName { get; }

            public SkinSettingEntry(SettingSourceAttribute attribute, PropertyInfo property, object target, string storageName)
            {
                Attribute = attribute;
                Property = property;
                Target = target;
                StorageName = storageName;
            }
        }

        public static IEnumerable<SkinSettingEntry> GetSkinSettingEntries(this object obj)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            bool hasHost = obj.GetType().GetProperties(flags).Any(p => p.GetCustomAttribute<EzBuiltinEffectSourceAttribute>(true) != null);

            if (!hasHost)
            {
                foreach (var (attr, property) in obj.GetOrderedSettingsSourceProperties())
                    yield return new SkinSettingEntry(attr, property, obj, property.Name);

                yield break;
            }

            foreach (var property in obj.GetType().GetProperties(flags))
            {
                var hostAttribute = property.GetCustomAttribute<EzBuiltinEffectSourceAttribute>(true);

                if (hostAttribute != null && property.GetValue(obj) is EzBuiltinEffectHost host)
                {
                    foreach (var (attr, hostProperty) in host.GetOrderedSettingsSourceProperties())
                    {
                        if (!host.ExposeSetting(hostProperty))
                            continue;

                        string storageName = hostProperty.Name == nameof(EzBuiltinEffectHost.EffectType) && hostAttribute.TypeStorageName != null
                            ? hostAttribute.TypeStorageName
                            : hostProperty.Name;

                        yield return new SkinSettingEntry(attr, hostProperty, host, storageName);
                    }

                    continue;
                }

                var setting = property.GetCustomAttribute<SettingSourceAttribute>(true);

                if (setting != null)
                    yield return new SkinSettingEntry(setting, property, obj, property.Name);
            }
        }

        public static IEnumerable<(SettingSourceAttribute, PropertyInfo)> GetSettingsSourceProperties(this object obj)
        {
            var type = obj.GetType();

            if (!property_info_cache.TryGetValue(type, out var properties))
                property_info_cache[type] = properties = getSettingsSourceProperties(type).ToArray();

            return properties;
        }

        private static IEnumerable<(SettingSourceAttribute, PropertyInfo)> getSettingsSourceProperties(Type type)
        {
            foreach (var property in type.GetProperties(BindingFlags.GetProperty | BindingFlags.Public | BindingFlags.Instance))
            {
                var attr = property.GetCustomAttribute<SettingSourceAttribute>(true);

                if (attr == null)
                    continue;

                yield return (attr, property);
            }
        }

        public static ICollection<(SettingSourceAttribute, PropertyInfo)> GetOrderedSettingsSourceProperties(this object obj)
            => obj.GetSettingsSourceProperties()
                  .OrderBy(attr => attr.Item1)
                  .ToArray();

        private partial class ModSettingsEnumDropdown<T> : SettingsEnumDropdown<T>
            where T : struct, Enum
        {
            protected override OsuDropdown<T> CreateDropdown() => new ModDropdownControl();

            private partial class ModDropdownControl : DropdownControl
            {
                // Set menu's max height low enough to workaround nested scroll issues (see https://github.com/ppy/osu-framework/issues/4536).
                protected override DropdownMenu CreateMenu() => base.CreateMenu().With(m => m.MaxHeight = 100);
            }
        }
    }
}
