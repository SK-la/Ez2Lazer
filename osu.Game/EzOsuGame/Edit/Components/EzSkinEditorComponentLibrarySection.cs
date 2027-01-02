// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.EzOsuGame.Edit.Components
{
    /// <summary>
    /// Ez-style replacement for the official <see cref="osu.Game.Overlays.SkinEditor.SkinComponentToolbox"/>.
    /// Lists the components that can be placed into the active editing layer; clicking one places it,
    /// persists the layout, and selects it. Global and ruleset-specific libraries are separate
    /// instances, each split by <see cref="EzHudComponentFamily"/>.
    /// </summary>
    public partial class EzSkinEditorComponentLibrarySection : EzSkinEditorSettingsGroup
    {
        private readonly bool rulesetScoped;
        private readonly EzHudComponentFamily family;
        private FillFlowContainer? activeList;
        private bool hasPlaceable;

        [Resolved(canBeNull: true)]
        private EzSkinEditorHudLayer? hudLayer { get; set; }

        [Resolved(canBeNull: true)]
        private ISkinComponentToolboxFilter? typeFilter { get; set; }

        [Resolved]
        private EzSkinEditorSceneBar sceneBar { get; set; } = null!;

        public EzSkinEditorComponentLibrarySection(bool rulesetScoped, EzHudComponentFamily family)
            : base(
                EzEditorStrings.LibraryPanelTitle(family, rulesetScoped),
                EzEditorStrings.LibraryRailFamilyName(family),
                EzEditorStrings.LIBRARY_RAIL_COMPONENT)
        {
            this.rulesetScoped = rulesetScoped;
            this.family = family;
            Spacing = new Vector2(0, 8);
        }

        private RulesetInfo? resolvedRuleset => rulesetScoped ? hudLayer?.CurrentRuleset : null;

        [BackgroundDependencyLoader]
        private void load()
        {
            if (hudLayer == null)
            {
                showMessage(EzEditorStrings.LIBRARY_PLACEHOLDER);
                return;
            }

            rebuild();
            hudLayer.ActiveTargetChanged += rebuild;
            hudLayer.ActiveTargetComponentsChanged += rebuild;
            ScriptedHudComponentRegistry.Changed += onScriptedHudRegistryChanged;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            sceneBar.ActiveLayer.BindValueChanged(_ => syncSectionVisible(hasPlaceable), true);
        }

        private void rebuild()
        {
            Clear();
            activeList = null;

            if (hudLayer == null)
            {
                showMessage(EzEditorStrings.LIBRARY_PLACEHOLDER);
                hasPlaceable = false;
                syncSectionVisible(hasPlaceable);
                return;
            }

            Add(new OsuSpriteText
            {
                RelativeSizeAxes = Axes.X,
                Text = SectionTitle,
                Font = OsuFont.Default.With(size: 15, weight: FontWeight.SemiBold),
            });

            Add(new Box
            {
                RelativeSizeAxes = Axes.X,
                Height = 1,
                Colour = Colour4.White.Opacity(0.1f),
                Margin = new MarginPadding { Vertical = 2 },
            });

            var list = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(4),
            };

            activeList = list;
            Add(list);

            RulesetInfo? target = resolvedRuleset;

            if (rulesetScoped && target == null)
            {
                list.Add(emptyLabel());
                hasPlaceable = false;
                syncSectionVisible(hasPlaceable);
                return;
            }

            int placeableCount = 0;

            if (family == EzHudComponentFamily.Ez && hudLayer != null)
            {
                placeableCount += addScriptedHudComponents(list);
            }

            foreach (var type in availableTypes(target))
            {
                if (EzHudComponentFamilyResolver.Resolve(type) != family)
                    continue;

                if (!EzSkinEditorHudWhitelist.IsAllowed(sceneBar.CurrentScene.Value, type))
                    continue;

                if (attemptAddComponent(list, type))
                    placeableCount++;
            }

            if (placeableCount == 0)
                list.Add(emptyLabel());

            hasPlaceable = placeableCount > 0;
            syncSectionVisible(hasPlaceable);
        }

        /// <summary>
        /// Global components, plus the components a custom song select screen offers for its own song select HUD.
        /// </summary>
        private IEnumerable<Type> availableTypes(RulesetInfo? target)
        {
            var types = SerialisedDrawableInfo.GetAllAvailableDrawables(target).ToList();

            if (!rulesetScoped
                && sceneBar.CurrentScene.Value == EzEditorSceneType.SongSelectHud
                && hudLayer?.ActiveTarget is EzLayoutContainer active
                && hudLayer.CustomSongSelectComponentTypes is { Count: > 0 } customTypes
                && ReferenceEquals(active, hudLayer.CustomSongSelectContainer))
            {
                foreach (var type in customTypes)
                {
                    if (!types.Contains(type))
                        types.Add(type);
                }
            }

            return types.OrderBy(t => t.Name);
        }

        private void syncSectionVisible(bool hasPlaceable)
        {
            var layer = sceneBar.ActiveLayer.Value;

            bool layerAllows = rulesetScoped
                ? layer is EzHUDLayer.EzHudRuleset or EzHUDLayer.EzPlayfieldRuleset
                    or EzHUDLayer.SkinHudRuleset or EzHUDLayer.SkinPlayfieldRuleset
                : layer != EzHUDLayer.HudOff;

            SectionVisible.Value = layerAllows && hasPlaceable;
        }

        private OsuSpriteText emptyLabel() => new OsuSpriteText
        {
            RelativeSizeAxes = Axes.X,
            Text = EzEditorStrings.LIBRARY_EMPTY,
            Font = OsuFont.Default.With(size: 13),
        };

        private bool attemptAddComponent(FillFlowContainer list, Type type)
        {
            if (typeFilter?.IsExcluded(type) == true)
                return false;

            if (hudLayer == null)
                return false;

            ISerialisableDrawableContainer? target = hudLayer.ActiveComponentTarget;
            CompositeDrawable dependencySource = (CompositeDrawable?)hudLayer.ActiveTarget ?? hudLayer;

            try
            {
                Drawable instance = (Drawable)Activator.CreateInstance(type)!;

                if (instance is IEzSceneHudComponent sceneHud
                    && hudLayer.ActiveTarget?.Lookup is GlobalSkinnableContainerLookup global
                    && global.Lookup != sceneHud.LayoutTarget)
                {
                    instance.Dispose();
                    return false;
                }

                var serialisable = (ISerialisableDrawable)instance;

                bool placeable = target == null
                    ? serialisable.CanBeSelected
                    : serialisable.CanBePlaced(target.Components);

                if (!placeable)
                {
                    instance.Dispose();
                    return false;
                }

                ComponentPlaceButton? button = null;
                button = new ComponentPlaceButton(instance, dependencySource, () => onPreviewFailed(list, button!))
                {
                    Action = () => place(type),
                };

                list.Add(button);

                return true;
            }
            catch (DependencyNotRegisteredException)
            {
                return false;
            }
            catch (Exception e)
            {
                Logger.Error(e, $"Ez skin component {type} could not be listed in the library");
                return false;
            }
        }

        private void onPreviewFailed(FillFlowContainer list, ComponentPlaceButton button)
        {
            Schedule(() =>
            {
                if (!ReferenceEquals(list, activeList))
                    return;

                if (ReferenceEquals(button.Parent, list))
                    list.Remove(button, true);

                hasPlaceable = list.OfType<ComponentPlaceButton>().Any();

                if (!hasPlaceable && !list.OfType<OsuSpriteText>().Any())
                    list.Add(emptyLabel());

                syncSectionVisible(hasPlaceable);
            });
        }

        private void onScriptedHudRegistryChanged() => Schedule(rebuild);

        private int addScriptedHudComponents(FillFlowContainer list)
        {
            if (hudLayer == null)
                return 0;

            ISerialisableDrawableContainer? target = hudLayer.ActiveComponentTarget;
            CompositeDrawable dependencySource = (CompositeDrawable?)hudLayer.ActiveTarget ?? hudLayer;
            if (hudLayer.ActiveTarget is not { } activeTarget)
                return 0;

            string? layoutFile = (activeTarget as EzLayoutContainer)?.LayoutFile;
            ScriptedHudLayoutSource layoutSource = EzSkinEditorLayerOptions.UsesEzLayoutStore(sceneBar.ActiveLayer.Value) ? ScriptedHudLayoutSource.Ez : ScriptedHudLayoutSource.Skin;
            var descriptors = ScriptedHudComponentRegistry.GetDescriptors(activeTarget.Lookup, layoutFile, layoutSource);
            int added = 0;

            for (int i = 0; i < descriptors.Count; i++)
            {
                var descriptor = descriptors[i];
                var preview = new ScriptedHudComponentHost(descriptor) { IsLibraryPreview = true };
                preview.LayoutSource.Value = layoutSource;

                bool placeable = target == null || preview.CanBePlaced(target.Components);
                if (!placeable)
                {
                    preview.Dispose();
                    continue;
                }

                list.Add(new ComponentPlaceButton(preview, dependencySource, displayNameOverride: descriptor.DisplayName)
                {
                    Action = () =>
                    {
                        var placed = new ScriptedHudComponentHost(descriptor);
                        placed.LayoutSource.Value = layoutSource;
                        if (hudLayer?.TryPlaceComponent(placed, applyDefaults: false) != true)
                        {
                            placed.Dispose();
                            Logger.Log($"Could not place scripted HUD component '{descriptor.Id}'; the active layer rejected it.");
                        }
                    },
                });
                added++;
            }

            return added;
        }

        private void place(Type type)
        {
            if (hudLayer?.TryPlaceComponent(type) != true)
                Logger.Log($"Could not place Ez skin component {type.Name}; the active layer rejected it.");
        }

        private void showMessage(LocalisableString text)
        {
            Child = new OsuSpriteText
            {
                RelativeSizeAxes = Axes.X,
                Text = text,
                Font = OsuFont.Default.With(size: 14),
            };
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing && hudLayer != null)
            {
                hudLayer.ActiveTargetChanged -= rebuild;
                hudLayer.ActiveTargetComponentsChanged -= rebuild;
            }

            ScriptedHudComponentRegistry.Changed -= onScriptedHudRegistryChanged;

            base.Dispose(isDisposing);
        }

        private partial class ComponentPlaceButton : EzButton
        {
            private const float thumbnail_height = 72;

            private readonly Drawable component;

            private readonly DependencyBorrowingContainer innerContainer;

            public ComponentPlaceButton(Drawable component, CompositeDrawable dependencySource, Action? onPreviewFailed = null, string? displayNameOverride = null)
            {
                this.component = component;

                RelativeSizeAxes = Axes.X;
                Height = thumbnail_height + 24;

                Add(new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = thumbnail_height,
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Masking = true,
                    Padding = new MarginPadding(8),
                    Child = innerContainer = new DependencyBorrowingContainer(component, dependencySource, onPreviewFailed)
                    {
                        RelativeSizeAxes = Axes.Both,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                    },
                });

                Add(new OsuSpriteText
                {
                    Text = string.IsNullOrWhiteSpace(displayNameOverride) ? component.GetType().Name : displayNameOverride,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Font = OsuFont.Default.With(size: 12),
                });

                component.Anchor = Anchor.Centre;
                component.Origin = Anchor.Centre;
                component.Position = Vector2.Zero;
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                if (component.DrawWidth > 0 && component.DrawHeight > 0)
                {
                    float bestScale = Math.Min(
                        innerContainer.DrawWidth / component.DrawWidth,
                        innerContainer.DrawHeight / component.DrawHeight);

                    innerContainer.Scale = new Vector2(bestScale);
                }
            }

            protected override void Dispose(bool isDisposing)
            {
                if (isDisposing && component.Parent == null)
                    component.Dispose();

                base.Dispose(isDisposing);
            }
        }

        private partial class DependencyBorrowingContainer : Container
        {
            private readonly Drawable preview;

            private readonly CompositeDrawable? donor;
            private readonly Action? onPreviewFailed;

            public DependencyBorrowingContainer(Drawable preview, CompositeDrawable? donor, Action? onPreviewFailed = null)
            {
                this.preview = preview;
                this.donor = donor;
                this.onPreviewFailed = onPreviewFailed;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                if (donor == null)
                    return;

                try
                {
                    LoadComponent(preview);
                }
                catch (Exception e) when (SkinEditorPreviewDependencies.IsUnplaceable(e))
                {
                    preview.Dispose();
                    onPreviewFailed?.Invoke();
                    return;
                }
                catch (Exception e)
                {
                    Logger.Log($"Ez skin component {preview.GetType().Name} preview could not be loaded ({e.GetType().Name}).");
                    preview.Dispose();
                    onPreviewFailed?.Invoke();
                    return;
                }

                Child = preview;
            }

            protected override bool ShouldBeConsideredForInput(Drawable child) => false;

            public override bool PropagateNonPositionalInputSubTree => false;

            public override bool PropagatePositionalInputSubTree => false;

            protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            {
                var baseDependencies = base.CreateChildDependencies(parent);
                if (donor == null)
                    return baseDependencies;

                var dependencies = new DependencyContainer(donor.Dependencies);

                if (baseDependencies.TryGet<global::osu.Game.Overlays.SkinEditor.SkinEditor>(out var skinEditor))
                    dependencies.CacheAs(skinEditor);

                SkinEditorPreviewDependencies.ApplyFallbacks(dependencies, donor.Dependencies);

                return dependencies;
            }
        }
    }
}
