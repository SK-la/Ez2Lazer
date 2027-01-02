// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.ScriptedSkin
{
    public enum ScriptedHudLayoutSource
    {
        Any,
        Ez,
        Skin,
    }

    /// <summary>
    /// Describes an editable HUD region exposed by a scripted skin (<c>.csx</c>) to the Ez HUD editor.
    /// </summary>
    public readonly record struct ScriptedHudComponentDescriptor(
        string Id,
        string DisplayName,
        Vector2 DefaultPosition,
        Vector2 DefaultSize,
        GlobalSkinnableContainers Target = GlobalSkinnableContainers.SongSelect,
        string? RulesetShortName = null,
        string? LayoutFile = null,
        ScriptedHudLayoutSource Source = ScriptedHudLayoutSource.Any);

    /// <summary>
    /// Live transform and property snapshot pushed from a <see cref="ScriptedHudComponentHost"/>
    /// to its backing <see cref="IScriptedHudProvider"/>.
    /// </summary>
    public readonly record struct ScriptedHudComponentTransform(
        Vector2 Position,
        Vector2 Scale,
        float Rotation,
        float Alpha,
        bool Visible,
        string CustomPropsJson,
        Anchor Origin = Anchor.TopLeft)
    {
        /// <summary>
        /// Legacy compatibility value. New hosts persist only <see cref="Position"/>.
        /// </summary>
        public Vector2? NormalizedOffset { get; init; }
    }

    /// <summary>
    /// Describes a dynamic configurable property exposed by a scripted HUD component inside the Ez HUD editor.
    /// When <see cref="Options"/> is non-empty, the editor renders a native dropdown instead of a text box.
    /// </summary>
    public readonly record struct ScriptedHudPropertyDescriptor(
        string Key,
        string Label,
        string Description,
        object DefaultValue,
        IReadOnlyList<string>? Options = null);

    /// <summary>
    /// Optional interface implemented by scripted skin components (<c>.csx</c>) so their internal HUD regions
    /// can be discovered, moved, scaled, rotated, hidden, and configured in the built-in Ez HUD editor
    /// with stable cross-restart JSON persistence.
    /// </summary>
    public interface IScriptedHudProvider : IHasSubRegionBlueprints
    {
        /// <summary>
        /// Optional logical design canvas size (for example <c>1920x1080</c>).
        /// When specified, the host wraps both the script drawable and its <see cref="ScriptedHudComponentHost"/>
        /// proxies inside a centred aspect-fit <see cref="ScriptedHudFitContainer"/> so saved coordinates
        /// remain invariant across window aspect ratios and editor viewport sizes.
        /// </summary>
        Vector2? DesignCanvasSize => null;

        bool IHasSubRegionBlueprints.SuppressSelfBlueprint => GetEditableHudComponents().Count > 0;

        IReadOnlyList<ScriptedHudComponentDescriptor> GetEditableHudComponents();

        void ApplyHudHostTransform(string componentId, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source, ScriptedHudComponentTransform transform);

        void ResetHudHostTransform(string componentId, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source);

        IReadOnlyList<ScriptedHudPropertyDescriptor> GetHudComponentProperties(string componentId, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source)
            => Array.Empty<ScriptedHudPropertyDescriptor>();
    }

    /// <summary>
    /// Centred aspect-fit logical canvas container locking children to a fixed design resolution (e.g. 1920:1080).
    /// Letterboxes/pillarboxes automatically when the parent aspect ratio differs.
    /// </summary>
    public partial class ScriptedHudFitContainer : Container
    {
        public Vector2 DesignSize { get; }

        private Vector2 lastParentSize = new Vector2(-1);

        public ScriptedHudFitContainer(Vector2 designSize)
        {
            DesignSize = designSize;
            Size = designSize;
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        protected override void Update()
        {
            base.Update();

            Vector2 parentSize = Parent?.DrawSize ?? Vector2.Zero;
            if (parentSize.X <= 0 || parentSize.Y <= 0 || DesignSize.X <= 0 || DesignSize.Y <= 0)
                return;

            if (parentSize == lastParentSize)
                return;

            lastParentSize = parentSize;
            float scale = MathF.Min(parentSize.X / DesignSize.X, parentSize.Y / DesignSize.Y);
            Scale = new Vector2(scale);
        }
    }

    /// <summary>
    /// Weak-referenced fallback registry connecting live <see cref="IScriptedHudProvider"/> instances (compiled from <c>.csx</c>)
    /// to stable <see cref="ScriptedHudComponentHost"/> proxies when the provider is not a direct sibling in the same container.
    /// </summary>
    public static class ScriptedHudComponentRegistry
    {
        private static readonly object sync_lock = new object();
        private static readonly List<WeakReference<IScriptedHudProvider>> providers = new List<WeakReference<IScriptedHudProvider>>();

        public static event Action? Changed;

        public static void Register(IScriptedHudProvider provider)
        {
            ArgumentNullException.ThrowIfNull(provider);

            bool added = false;
            lock (sync_lock)
            {
                pruneDeadLocked();

                bool exists = false;
                for (int i = 0; i < providers.Count; i++)
                {
                    if (providers[i].TryGetTarget(out var existing) && ReferenceEquals(existing, provider))
                    {
                        exists = true;
                        break;
                    }
                }

                if (!exists)
                {
                    providers.Add(new WeakReference<IScriptedHudProvider>(provider));
                    added = true;
                }
            }

            if (added)
                Changed?.Invoke();
        }

        public static void Unregister(IScriptedHudProvider provider)
        {
            bool removed = false;
            lock (sync_lock)
            {
                for (int i = providers.Count - 1; i >= 0; i--)
                {
                    if (!providers[i].TryGetTarget(out var existing) || ReferenceEquals(existing, provider))
                    {
                        if (existing != null && ReferenceEquals(existing, provider))
                            removed = true;
                        providers.RemoveAt(i);
                    }
                }
            }

            if (removed)
                Changed?.Invoke();
        }

        public static void Clear()
        {
            bool hadAny;
            lock (sync_lock)
            {
                hadAny = providers.Count > 0;
                providers.Clear();
            }

            if (hadAny)
                Changed?.Invoke();
        }

        public static IReadOnlyList<ScriptedHudComponentDescriptor> GetDescriptors(GlobalSkinnableContainerLookup lookup, string? layoutFile = null, ScriptedHudLayoutSource source = ScriptedHudLayoutSource.Any)
        {
            var result = new List<ScriptedHudComponentDescriptor>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            lock (sync_lock)
            {
                pruneDeadLocked();

                for (int i = providers.Count - 1; i >= 0; i--)
                {
                    if (!providers[i].TryGetTarget(out var candidate))
                        continue;

                    collectMatchingDescriptors(candidate, lookup.Lookup, lookup.Ruleset?.ShortName, layoutFile, source, seen, result);
                }
            }

            return result;
        }

        public static bool TryGetDescriptor(string componentId, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source, out ScriptedHudComponentDescriptor descriptor)
        {
            if (string.IsNullOrWhiteSpace(componentId))
            {
                descriptor = default;
                return false;
            }

            lock (sync_lock)
            {
                pruneDeadLocked();

                for (int i = providers.Count - 1; i >= 0; i--)
                {
                    if (!providers[i].TryGetTarget(out var candidate))
                        continue;

                    if (tryGetDescriptorFromProvider(candidate, componentId, target, rulesetShortName, layoutFile, source, out descriptor))
                        return true;
                }
            }

            descriptor = default;
            return false;
        }

        public static bool TryGetActiveProvider(string componentId, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source, out IScriptedHudProvider? provider)
        {
            if (string.IsNullOrWhiteSpace(componentId))
            {
                provider = null;
                return false;
            }

            lock (sync_lock)
            {
                pruneDeadLocked();

                for (int i = providers.Count - 1; i >= 0; i--)
                {
                    if (!providers[i].TryGetTarget(out var candidate))
                        continue;

                    if (tryGetDescriptorFromProvider(candidate, componentId, target, rulesetShortName, layoutFile, source, out _))
                    {
                        provider = candidate;
                        return true;
                    }
                }
            }

            provider = null;
            return false;
        }

        internal static bool TryFindProviderInContainer(Container? parent, string componentId, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source, out IScriptedHudProvider? provider)
        {
            if (parent == null || string.IsNullOrWhiteSpace(componentId))
            {
                provider = null;
                return false;
            }

            for (int i = parent.Children.Count - 1; i >= 0; i--)
            {
                if (parent.Children[i] is IScriptedHudProvider candidate
                    && tryGetDescriptorFromProvider(candidate, componentId, target, rulesetShortName, layoutFile, source, out _))
                {
                    provider = candidate;
                    return true;
                }
            }

            provider = null;
            return false;
        }

        internal static void NotifyTransform(string componentId, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source, ScriptedHudComponentTransform transform)
        {
            if (TryGetActiveProvider(componentId, target, rulesetShortName, layoutFile, source, out var provider) && provider != null)
            {
                try
                {
                    provider.ApplyHudHostTransform(componentId, target, rulesetShortName, layoutFile, source, transform);
                }
                catch
                {
                }
            }
        }

        internal static void NotifyReset(string componentId, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source)
        {
            if (TryGetActiveProvider(componentId, target, rulesetShortName, layoutFile, source, out var provider) && provider != null)
            {
                try
                {
                    provider.ResetHudHostTransform(componentId, target, rulesetShortName, layoutFile, source);
                }
                catch
                {
                }
            }
        }

        private static void pruneDeadLocked()
        {
            for (int i = providers.Count - 1; i >= 0; i--)
            {
                if (!providers[i].TryGetTarget(out _))
                    providers.RemoveAt(i);
            }
        }

        private static void collectMatchingDescriptors(
            IScriptedHudProvider provider,
            GlobalSkinnableContainers target,
            string? rulesetShortName,
            string? layoutFile,
            ScriptedHudLayoutSource source,
            HashSet<string> seen,
            List<ScriptedHudComponentDescriptor> result)
        {
            IReadOnlyList<ScriptedHudComponentDescriptor> list;
            try
            {
                list = provider.GetEditableHudComponents();
            }
            catch
            {
                return;
            }

            for (int j = 0; j < list.Count; j++)
            {
                var desc = list[j];
                if (!matches(desc, target, rulesetShortName, layoutFile, source) || string.IsNullOrWhiteSpace(desc.Id))
                    continue;

                if (seen.Add(desc.Id))
                    result.Add(desc);
            }
        }

        internal static bool TryGetDescriptorFromProvider(
            IScriptedHudProvider provider,
            string componentId,
            GlobalSkinnableContainers target,
            string? rulesetShortName,
            string? layoutFile,
            ScriptedHudLayoutSource source,
            out ScriptedHudComponentDescriptor descriptor)
            => tryGetDescriptorFromProvider(provider, componentId, target, rulesetShortName, layoutFile, source, out descriptor);

        private static bool tryGetDescriptorFromProvider(
            IScriptedHudProvider provider,
            string componentId,
            GlobalSkinnableContainers target,
            string? rulesetShortName,
            string? layoutFile,
            ScriptedHudLayoutSource source,
            out ScriptedHudComponentDescriptor descriptor)
        {
            try
            {
                var list = provider.GetEditableHudComponents();
                for (int j = 0; j < list.Count; j++)
                {
                    if (string.Equals(list[j].Id, componentId, StringComparison.OrdinalIgnoreCase)
                        && matches(list[j], target, rulesetShortName, layoutFile, source))
                    {
                        descriptor = list[j];
                        return true;
                    }
                }
            }
            catch
            {
            }

            descriptor = default;
            return false;
        }

        private static bool matches(ScriptedHudComponentDescriptor descriptor, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source)
            => descriptor.Target == target
               && string.Equals(normaliseRuleset(descriptor.RulesetShortName), normaliseRuleset(rulesetShortName), StringComparison.OrdinalIgnoreCase)
               && string.Equals(normaliseLayoutFile(descriptor.LayoutFile, target), normaliseLayoutFile(layoutFile, target), StringComparison.OrdinalIgnoreCase)
               && (descriptor.Source == ScriptedHudLayoutSource.Any || descriptor.Source == source);

        private static string? normaliseRuleset(string? shortName)
            => string.IsNullOrWhiteSpace(shortName) ? null : shortName.Trim();

        private static string? normaliseLayoutFile(string? layoutFile, GlobalSkinnableContainers target)
        {
            if (string.IsNullOrWhiteSpace(layoutFile))
                return null;

            string file = layoutFile.Trim();
            string? defaultFile = EzLayoutFiles.GetDefaultFile(target);
            return string.Equals(file, defaultFile, StringComparison.OrdinalIgnoreCase) ? null : file;
        }
    }

    /// <summary>
    /// Stable <see cref="osu.Game"/> proxy component representing a scripted (<c>.csx</c>) HUD region
    /// inside the built-in Ez HUD editor. Because this type lives in <c>osu.Game</c>, layouts remain
    /// fully serialisable across game restarts and script recompilations.
    /// </summary>
    [EzHudComponentFamily(EzHudComponentFamily.Ez)]
    public partial class ScriptedHudComponentHost : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent, IScopedSkinSettings, IRuntimeSettingSource, IDynamicSerialisableSettings
    {
        private const string custom_props_label = "Custom Props (JSON)";
        private const string custom_props_description = "Optional key-value JSON passed through to the scripted HUD component.";
        private const string dynamic_prop_prefix = "prop_";

        public bool UsesFixedAnchor { get; set; } = true;

        public GlobalSkinnableContainers LayoutTarget => Target.Value;

        public string? EditorDisplayName =>
            !string.IsNullOrWhiteSpace(DisplayName.Value)
                ? DisplayName.Value
                : (!string.IsNullOrWhiteSpace(ComponentId.Value) ? ComponentId.Value : null);

        public bool ShowBlueprintLabel => false;

        [SettingSource("Layout Target", "Native skin layout target containing this scripted HUD component.")]
        public Bindable<GlobalSkinnableContainers> Target { get; } = new Bindable<GlobalSkinnableContainers>(GlobalSkinnableContainers.SongSelect);

        [SettingSource("Ruleset Scope", "Optional ruleset scope for this scripted HUD component.")]
        public Bindable<string> RulesetShortName { get; } = new Bindable<string>(string.Empty);

        [SettingSource("Layout File", "Optional custom native layout file containing this component.")]
        public Bindable<string> LayoutFile { get; } = new Bindable<string>(string.Empty);

        [SettingSource("Layout Source", "Native layout store containing this component.")]
        public Bindable<ScriptedHudLayoutSource> LayoutSource { get; } = new Bindable<ScriptedHudLayoutSource>(ScriptedHudLayoutSource.Any);

        [SettingSource("Component ID", "Scripted HUD component identifier exposed by the active .csx skin.")]
        public Bindable<string> ComponentId { get; } = new Bindable<string>(string.Empty);

        [SettingSource("Display Name", "Optional label shown for this scripted HUD proxy.")]
        public Bindable<string> DisplayName { get; } = new Bindable<string>(string.Empty);

        [SettingSource("HUD Alpha", "Opacity applied to the linked scripted HUD component.")]
        public BindableFloat HudAlpha { get; } = new BindableFloat(1f)
        {
            MinValue = 0.05f,
            MaxValue = 1f,
            Precision = 0.01f,
        };

        [SettingSource("HUD Visible", "Whether the linked scripted HUD component is shown.")]
        public BindableBool HudVisible { get; } = new BindableBool(true);

        [SettingSource(custom_props_label, custom_props_description)]
        public Bindable<string> CustomPropsJson { get; } = new Bindable<string>(string.Empty);

        public bool IsLibraryPreview { get; internal set; }

        /// <summary>
        /// When true (for newly auto-placed default proxies on scripts without <see cref="IScriptedHudProvider.DesignCanvasSize"/>),
        /// re-aligns position and size to provider descriptors whenever the parent draw size changes until the user moves the host.
        /// </summary>
        internal bool TracksDescriptorDefaults { get; set; }

        private readonly Dictionary<string, IBindable> runtimeBindables = new Dictionary<string, IBindable>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, object> dynamicValues = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Action> scopeWatchers = new List<Action>();

        private bool syncingRuntimeBindables;
        private bool syncingCustomPropsJson;

        private OsuSpriteText? labelText;

        private Vector2 lastPosition;
        private Vector2 lastScale;
        private float lastRotation;
        private float lastAlpha;
        private bool lastVisible;
        private Anchor lastOrigin;
        private string lastProps = string.Empty;
        private string lastComponentId = string.Empty;
        private GlobalSkinnableContainers lastTarget;
        private string lastRulesetShortName = string.Empty;
        private string lastLayoutFile = string.Empty;
        private ScriptedHudLayoutSource lastLayoutSource;
        private IScriptedHudProvider? lastProvider;
        private Vector2 lastParentDrawSize = new Vector2(-1);
        private Vector2 lastAutoPosition;
        private bool hasPushed;

        public ScriptedHudComponentHost()
        {
            Size = new Vector2(240, 96);
        }

        public ScriptedHudComponentHost(ScriptedHudComponentDescriptor descriptor)
            : this()
        {
            ComponentId.Value = descriptor.Id;
            DisplayName.Value = descriptor.DisplayName;
            Target.Value = descriptor.Target;
            RulesetShortName.Value = descriptor.RulesetShortName ?? string.Empty;
            LayoutFile.Value = descriptor.LayoutFile ?? string.Empty;
            LayoutSource.Value = descriptor.Source;
            Position = descriptor.DefaultPosition;
            Size = descriptor.DefaultSize;
            Anchor = Anchor.TopLeft;
            Origin = Anchor.TopLeft;
            lastAutoPosition = Position;
        }

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents)
        {
            string id = ComponentId.Value?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(id))
                return false;

            return otherComponents.OfType<ScriptedHudComponentHost>()
                                  .All(other => !string.Equals(other.ComponentId.Value?.Trim(), id, StringComparison.OrdinalIgnoreCase));
        }

        public IDisposable WatchSettingsScope(Action onChange)
        {
            if (onChange == null)
                return new InvokeOnDisposal(() => { });

            Action entry = () => onChange();
            scopeWatchers.Add(entry);
            bool disposed = false;

            return new InvokeOnDisposal(() =>
            {
                if (disposed)
                    return;

                disposed = true;
                scopeWatchers.Remove(entry);
            });
        }

        public bool IsSettingActive(PropertyInfo property)
            => property.Name == nameof(HudAlpha) || property.Name == nameof(HudVisible);

        public void OnRemovedFromEditor() => NotifyExplicitRemoval();

        public void WriteDynamicSettings(IDictionary<string, object> settings)
        {
            foreach (var kv in dynamicValues)
                settings[dynamic_prop_prefix + kv.Key] = kv.Value;
        }

        public void ReadDynamicSettings(IReadOnlyDictionary<string, object> settings)
        {
            dynamicValues.Clear();

            if (!string.IsNullOrWhiteSpace(CustomPropsJson.Value))
            {
                foreach (var kv in parseCustomPropsDict(CustomPropsJson.Value))
                    dynamicValues[kv.Key] = kv.Value;
            }

            foreach (var kv in settings)
            {
                if (!kv.Key.StartsWith(dynamic_prop_prefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                string propKey = kv.Key.Substring(dynamic_prop_prefix.Length);
                if (!string.IsNullOrWhiteSpace(propKey) && kv.Value != null)
                    dynamicValues[propKey] = kv.Value;
            }

            syncCustomPropsJsonFromDynamicValues();
            syncLiveRuntimeBindablesFromDynamicValues();
            pushTransformIfChanged(force: true);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (IsLibraryPreview)
            {
                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = new Color4(90, 225, 255, 42),
                    },
                    labelText = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                        Colour = Color4.White,
                        Text = resolveLabel(),
                    },
                };
            }

            ComponentId.BindValueChanged(onComponentIdChanged, false);
            DisplayName.BindValueChanged(_ => updateLabel(), false);
            HudAlpha.BindValueChanged(_ => pushTransformIfChanged(force: true), false);
            HudVisible.BindValueChanged(_ => pushTransformIfChanged(force: true), false);
            CustomPropsJson.BindValueChanged(onCustomPropsJsonChanged, false);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            ScriptedHudComponentRegistry.Changed += onRegistryChanged;
            lastAutoPosition = Position;
            updateLabel();
            pushTransformIfChanged(force: true);
        }

        protected override void Update()
        {
            base.Update();

            if (IsLibraryPreview)
                return;

            if (TracksDescriptorDefaults)
                syncDefaultGeometryOnParentResize();

            pushTransformIfChanged(force: false);
        }

        private void syncDefaultGeometryOnParentResize()
        {
            if (Position != lastAutoPosition)
            {
                TracksDescriptorDefaults = false;
                return;
            }

            Vector2 parentSize = Parent?.DrawSize ?? Vector2.Zero;
            if (parentSize.X <= 0 || parentSize.Y <= 0 || parentSize == lastParentDrawSize)
                return;

            lastParentDrawSize = parentSize;

            string id = ComponentId.Value?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(id))
                return;

            if (!tryResolveDescriptor(id, out var descriptor))
                return;

            if (Position != descriptor.DefaultPosition)
                Position = descriptor.DefaultPosition;
            if (descriptor.DefaultSize.X > 1f && descriptor.DefaultSize.Y > 1f && Size != descriptor.DefaultSize)
                Size = descriptor.DefaultSize;

            lastAutoPosition = Position;
        }

        private void onRegistryChanged()
        {
            if (IsLibraryPreview || IsDisposed)
                return;

            Schedule(() =>
            {
                if (IsDisposed)
                    return;

                pushTransformIfChanged(force: true);
                foreach (var watcher in scopeWatchers.ToArray())
                {
                    if (scopeWatchers.Contains(watcher))
                        watcher.Invoke();
                }
            });
        }

        private void onComponentIdChanged(ValueChangedEvent<string> e)
        {
            if (!IsLibraryPreview && !string.IsNullOrEmpty(lastComponentId)
                && !string.Equals(lastComponentId, e.NewValue, StringComparison.OrdinalIgnoreCase))
            {
                resetProvider(lastProvider, lastComponentId, lastTarget, lastRulesetShortName, lastLayoutFile, lastLayoutSource);
                runtimeBindables.Clear();
                dynamicValues.Clear();
            }

            updateLabel();
            pushTransformIfChanged(force: true);
        }

        private void onCustomPropsJsonChanged(ValueChangedEvent<string> e)
        {
            if (syncingCustomPropsJson)
                return;

            dynamicValues.Clear();
            foreach (var kv in parseCustomPropsDict(e.NewValue))
                dynamicValues[kv.Key] = kv.Value;

            syncLiveRuntimeBindablesFromDynamicValues();
            pushTransformIfChanged(force: true);
        }

        private void updateLabel()
        {
            if (labelText == null)
                return;

            labelText.Text = resolveLabel();
        }

        private string resolveLabel()
        {
            if (!string.IsNullOrWhiteSpace(DisplayName.Value))
                return DisplayName.Value;

            if (!string.IsNullOrWhiteSpace(ComponentId.Value))
                return ComponentId.Value;

            return "Scripted HUD";
        }

        /// <summary>
        /// Immediately pushes current transform and properties to the active <see cref="IScriptedHudProvider"/>.
        /// </summary>
        public void SyncToProvider() => pushTransformIfChanged(force: true);

        internal void ApplyToProvider(IScriptedHudProvider provider)
        {
            string id = ComponentId.Value?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(id))
                return;

            lastProvider = provider;
            provider.ApplyHudHostTransform(id, Target.Value, RulesetShortName.Value, LayoutFile.Value, LayoutSource.Value, createTransform());
        }

        internal void NotifyExplicitRemoval()
        {
            string id = ComponentId.Value?.Trim() ?? string.Empty;
            if (IsLibraryPreview || string.IsNullOrEmpty(id))
                return;

            resetProvider(lastProvider, id, Target.Value, RulesetShortName.Value, LayoutFile.Value, LayoutSource.Value);
        }

        private void resetProvider(IScriptedHudProvider? preferredProvider, string id, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source)
        {
            if (preferredProvider != null && ScriptedHudComponentRegistry.TryGetDescriptorFromProvider(preferredProvider, id, target, rulesetShortName, layoutFile, source, out _))
            {
                try
                {
                    preferredProvider.ResetHudHostTransform(id, target, rulesetShortName, layoutFile, source);
                }
                catch
                {
                }

                return;
            }

            ScriptedHudComponentRegistry.NotifyReset(id, target, rulesetShortName, layoutFile, source);
        }

        private ScriptedHudComponentTransform createTransform()
            => new ScriptedHudComponentTransform(Position, Scale, Rotation, HudAlpha.Value, HudVisible.Value, CustomPropsJson.Value ?? string.Empty, Origin);

        /// <summary>
        /// Exposes provider-declared properties through the standard settings-control pipeline.
        /// When the provider declares no structured properties, falls back to editing the raw JSON.
        /// </summary>
        public IEnumerable<RuntimeSetting> GetRuntimeSettings()
        {
            string id = ComponentId.Value?.Trim() ?? string.Empty;

            if (!string.IsNullOrEmpty(id)
                && tryResolveProvider(id, out var provider)
                && provider != null)
            {
                IReadOnlyList<ScriptedHudPropertyDescriptor> props;
                try
                {
                    props = provider.GetHudComponentProperties(id, Target.Value, RulesetShortName.Value, LayoutFile.Value, LayoutSource.Value);
                }
                catch
                {
                    props = Array.Empty<ScriptedHudPropertyDescriptor>();
                }

                var legacyValues = parseCustomPropsDict(CustomPropsJson.Value);
                bool emittedAny = false;

                for (int i = 0; i < props.Count; i++)
                {
                    var prop = props[i];
                    if (string.IsNullOrWhiteSpace(prop.Key))
                        continue;

                    object? storedValue = null;
                    if (dynamicValues.TryGetValue(prop.Key, out var dynVal))
                        storedValue = dynVal;
                    else if (legacyValues.TryGetValue(prop.Key, out var legVal))
                        storedValue = legVal;

                    IBindable bindable = getOrCreateRuntimeBindable(prop.Key, prop.DefaultValue);
                    object initial = storedValue ?? prop.DefaultValue;

                    IReadOnlyList<string>? options = prop.Options;
                    if (options is { Count: > 0 } sourceOptions)
                    {
                        string currentStr = Convert.ToString(initial, CultureInfo.InvariantCulture) ?? string.Empty;
                        options = SettingSourceExtensions.BuildDropdownItems(sourceOptions, ref currentStr);
                        initial = currentStr;
                    }

                    syncingRuntimeBindables = true;
                    try
                    {
                        applyValueToBindable(bindable, initial, prop.DefaultValue);
                    }
                    finally
                    {
                        syncingRuntimeBindables = false;
                    }

                    emittedAny = true;
                    yield return new RuntimeSetting(prop.Label, prop.Description, bindable, options);
                }

                if (emittedAny)
                    yield break;
            }

            yield return new RuntimeSetting(custom_props_label, custom_props_description, CustomPropsJson);
        }

        private IBindable getOrCreateRuntimeBindable(string key, object defaultValue)
        {
            if (runtimeBindables.TryGetValue(key, out var existing))
                return existing;

            IBindable bindable = createRuntimeBindable(defaultValue);
            string capturedKey = key;
            bindRuntimeBindable(bindable, () =>
            {
                if (syncingRuntimeBindables)
                    return;

                updateCustomPropValue(capturedKey, bindable);
            });
            runtimeBindables[key] = bindable;
            return bindable;
        }

        private void applyValueToBindable(IBindable bindable, object value, object fallback)
        {
            try
            {
                ((ISerialisableDrawable)this).CopyAdjustedSetting(bindable, value);
            }
            catch
            {
                try
                {
                    ((ISerialisableDrawable)this).CopyAdjustedSetting(bindable, fallback);
                }
                catch
                {
                }
            }
        }

        private static IBindable createRuntimeBindable(object value)
        {
            return value switch
            {
                float f => new BindableFloat(f),
                double d => new BindableDouble(d),
                int i => new BindableInt(i),
                bool b => new BindableBool(b),
                Colour4 colour => new BindableColour4(colour),
                _ => new Bindable<string>(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty),
            };
        }

        private static void bindRuntimeBindable(IBindable bindable, Action changed)
        {
            switch (bindable)
            {
                case BindableNumber<float> f:
                    f.BindValueChanged(_ => changed());
                    break;
                case BindableNumber<double> d:
                    d.BindValueChanged(_ => changed());
                    break;
                case BindableNumber<int> i:
                    i.BindValueChanged(_ => changed());
                    break;
                case BindableColour4 colour:
                    colour.BindValueChanged(_ => changed());
                    break;
                case Bindable<bool> b:
                    b.BindValueChanged(_ => changed());
                    break;
                case Bindable<string> s:
                    s.BindValueChanged(_ => changed());
                    break;
            }
        }

        private static Dictionary<string, string> parseCustomPropsDict(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var parsed = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
                return parsed != null
                    ? new Dictionary<string, string>(parsed, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        private void syncCustomPropsJsonFromDynamicValues()
        {
            syncingCustomPropsJson = true;
            try
            {
                if (dynamicValues.Count == 0)
                {
                    CustomPropsJson.Value = string.Empty;
                    return;
                }

                var stringDict = new Dictionary<string, string>(dynamicValues.Count, StringComparer.OrdinalIgnoreCase);
                foreach (var kv in dynamicValues)
                {
                    stringDict[kv.Key] = kv.Value is Colour4 colour
                        ? colour.ToHex()
                        : Convert.ToString(kv.Value, CultureInfo.InvariantCulture) ?? string.Empty;
                }

                CustomPropsJson.Value = JsonConvert.SerializeObject(stringDict);
            }
            finally
            {
                syncingCustomPropsJson = false;
            }
        }

        private void syncLiveRuntimeBindablesFromDynamicValues()
        {
            if (runtimeBindables.Count == 0)
                return;

            syncingRuntimeBindables = true;
            try
            {
                foreach (var kv in runtimeBindables)
                {
                    if (dynamicValues.TryGetValue(kv.Key, out var value))
                        applyValueToBindable(kv.Value, value, value);
                }
            }
            finally
            {
                syncingRuntimeBindables = false;
            }
        }

        private void updateCustomPropValue(string key, IBindable bindable)
        {
            object value = SettingSourceExtensions.GetUnderlyingSettingValue(bindable);
            dynamicValues[key] = value;
            syncCustomPropsJsonFromDynamicValues();
            pushTransformIfChanged(force: true);
        }

        private bool tryResolveProvider(string id, out IScriptedHudProvider? provider)
        {
            if (ScriptedHudComponentRegistry.TryFindProviderInContainer(Parent as Container, id, Target.Value, RulesetShortName.Value, LayoutFile.Value, LayoutSource.Value, out provider))
                return true;

            return ScriptedHudComponentRegistry.TryGetActiveProvider(id, Target.Value, RulesetShortName.Value, LayoutFile.Value, LayoutSource.Value, out provider);
        }

        private bool tryResolveDescriptor(string id, out ScriptedHudComponentDescriptor descriptor)
        {
            if (Parent is Container container)
            {
                for (int i = container.Children.Count - 1; i >= 0; i--)
                {
                    if (container.Children[i] is IScriptedHudProvider candidate
                        && ScriptedHudComponentRegistry.TryGetDescriptorFromProvider(candidate, id, Target.Value, RulesetShortName.Value, LayoutFile.Value, LayoutSource.Value, out descriptor))
                    {
                        return true;
                    }
                }
            }

            return ScriptedHudComponentRegistry.TryGetDescriptor(id, Target.Value, RulesetShortName.Value, LayoutFile.Value, LayoutSource.Value, out descriptor);
        }

        private void pushTransformIfChanged(bool force)
        {
            if (IsLibraryPreview)
                return;

            string id = ComponentId.Value?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(id))
                return;

            tryResolveProvider(id, out var provider);
            bool providerChanged = !ReferenceEquals(provider, lastProvider);

            string props = CustomPropsJson.Value ?? string.Empty;
            bool changed = force
                           || !hasPushed
                           || providerChanged
                           || Target.Value != lastTarget
                           || !string.Equals(RulesetShortName.Value, lastRulesetShortName, StringComparison.OrdinalIgnoreCase)
                           || !string.Equals(LayoutFile.Value, lastLayoutFile, StringComparison.OrdinalIgnoreCase)
                           || LayoutSource.Value != lastLayoutSource
                           || !string.Equals(lastComponentId, id, StringComparison.OrdinalIgnoreCase)
                           || Position != lastPosition
                           || Scale != lastScale
                           || Rotation != lastRotation
                           || HudAlpha.Value != lastAlpha
                           || HudVisible.Value != lastVisible
                           || Origin != lastOrigin
                           || !string.Equals(lastProps, props, StringComparison.Ordinal);

            if (!changed)
                return;

            lastComponentId = id;
            lastTarget = Target.Value;
            lastRulesetShortName = RulesetShortName.Value ?? string.Empty;
            lastLayoutFile = LayoutFile.Value ?? string.Empty;
            lastLayoutSource = LayoutSource.Value;
            lastProvider = provider;
            lastPosition = Position;
            lastScale = Scale;
            lastRotation = Rotation;
            lastAlpha = HudAlpha.Value;
            lastVisible = HudVisible.Value;
            lastOrigin = Origin;
            lastProps = props;
            hasPushed = true;

            if (provider != null)
            {
                provider.ApplyHudHostTransform(id, Target.Value, RulesetShortName.Value, LayoutFile.Value, LayoutSource.Value, createTransform());

                // Re-query descriptor size after applying props (e.g. switching Mascot/QPro image)
                // so the editor selection box always hugs the real aspect-fitted image.
                if (ScriptedHudComponentRegistry.TryGetDescriptorFromProvider(provider, id, Target.Value, RulesetShortName.Value, LayoutFile.Value, LayoutSource.Value, out var updatedDesc)
                    && updatedDesc.DefaultSize.X > 1f
                    && updatedDesc.DefaultSize.Y > 1f
                    && (Math.Abs(Size.X - updatedDesc.DefaultSize.X) > 0.5f || Math.Abs(Size.Y - updatedDesc.DefaultSize.Y) > 0.5f))
                {
                    Size = updatedDesc.DefaultSize;
                    if (TracksDescriptorDefaults)
                        lastAutoPosition = Position;
                }
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            ScriptedHudComponentRegistry.Changed -= onRegistryChanged;
            scopeWatchers.Clear();
            base.Dispose(isDisposing);
        }
    }
}
