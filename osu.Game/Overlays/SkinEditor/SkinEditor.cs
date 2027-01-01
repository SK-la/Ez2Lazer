// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Testing;
using osu.Game.Database;
using osu.Game.EzOsuGame;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Edit.Components;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Playback;
using osu.Game.EzOsuGame.Screens;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Notifications;
using osu.Game.Overlays.OSD;
using osu.Game.Overlays.Settings;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components;
using osu.Game.Screens.Edit.Components.Menus;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;
using Web = osu.Game.Resources.Localisation.Web;

namespace osu.Game.Overlays.SkinEditor
{
    [Cached(typeof(SkinEditor))]
    public partial class SkinEditor : VisibilityContainer, ICanAcceptFiles, IKeyBindingHandler<PlatformAction>, IKeyBindingHandler<GlobalAction>, IEditorChangeHandler
    {
        public const double TRANSITION_DURATION = 300;

        public const float MENU_HEIGHT = EzUIStyleV1.SCENE_BAR_HEIGHT;

        public readonly BindableList<ISerialisableDrawable> SelectedComponents = new BindableList<ISerialisableDrawable>();

        public bool ExternalEditInProgress => externalEditOperation != null && !externalEditOperation.IsCompleted;

        protected override bool StartHidden => true;

        protected Drawable? TargetScreen;

        private SkinEditorSceneLibrary sceneLibrary = null!;
        private EzPlaybackBar playbackBar = null!;
        private EzEditorSwitchModeButton modeButton = null!;

        private Bindable<Skin> currentSkin = null!;
        private Bindable<string> clipboardContent = null!;

        [Resolved]
        private EzPlaybackController playback { get; set; } = null!;

        [Resolved]
        private OsuGame? game { get; set; }

        [Resolved]
        private SkinManager skins { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private SkinEditorOverlay? skinEditorOverlay { get; set; }

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        protected readonly Bindable<GlobalSkinnableContainerLookup?> SelectedTarget = new Bindable<GlobalSkinnableContainerLookup?>();

        protected bool HasBegunMutating;

        private Container? content;

        private EzEditorComponentsSidebar componentsSidebar = null!;
        private EzEditorSettingsSidebar settingsSidebar = null!;

        private SkinEditorChangeHandler? changeHandler;
        private bool layoutDirty;
        private readonly IBindableList<ISerialisableDrawable> components = new BindableList<ISerialisableDrawable>();

        private EditorMenuItem undoMenuItem = null!;
        private EditorMenuItem redoMenuItem = null!;

        private EditorMenuItem cutMenuItem = null!;
        private EditorMenuItem copyMenuItem = null!;
        private EditorMenuItem cloneMenuItem = null!;
        private EditorMenuItem pasteMenuItem = null!;

        private readonly BindableWithCurrent<bool> canCut = new BindableWithCurrent<bool>();
        private readonly BindableWithCurrent<bool> canCopy = new BindableWithCurrent<bool>();
        private readonly BindableWithCurrent<bool> canPaste = new BindableWithCurrent<bool>();

        [Resolved]
        private OnScreenDisplay? onScreenDisplay { get; set; }

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        [Resolved]
        private ExternalEditOverlay? externalEditOverlay { get; set; }

        private Task? externalEditOperation;

        private EditorMenuItem editExternallyMenuItem = null!;
        private EditorMenuItem openScriptFolderMenuItem = null!;

        public SkinEditor()
        {
        }

        public SkinEditor(Drawable targetScreen)
        {
            UpdateTargetScreen(targetScreen);
        }

        [BackgroundDependencyLoader]
        private void load(EditorClipboard clipboard)
        {
            RelativeSizeAxes = Axes.Both;

            InternalChild = new OsuContextMenuContainer
            {
                RelativeSizeAxes = Axes.Both,
                Child = new PopoverContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        RowDimensions = new[]
                        {
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(),
                        },

                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new Container
                                {
                                    Name = @"Menu container",
                                    RelativeSizeAxes = Axes.X,
                                    Depth = float.MinValue,
                                    Height = MENU_HEIGHT,
                                    Children = new Drawable[]
                                    {
                                        new EditorMenuBar
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            RelativeSizeAxes = Axes.Both,
                                            Items = new[]
                                            {
                                                new MenuItem(CommonStrings.MenuBarFile)
                                                {
                                                    Items = new OsuMenuItem[]
                                                    {
                                                        new EditorMenuItem(Web.CommonStrings.ButtonsSave, MenuItemType.Standard, () => Save()) { Hotkey = new Hotkey(PlatformAction.Save) },
                                                        new EditorMenuItem(CommonStrings.Export, MenuItemType.Standard, () => skins.ExportCurrentSkin()) { Action = { Disabled = !RuntimeInfo.IsDesktop } },
                                                        editExternallyMenuItem = new EditorMenuItem(LocalisableString.Interpolate($@"{EditorStrings.EditExternally}..."), MenuItemType.Standard, () => _ = editExternally()) { Action = { Disabled = !RuntimeInfo.IsDesktop } },
                                                        openScriptFolderMenuItem = new EditorMenuItem("Open folder", MenuItemType.Standard, () => _ = openScriptedSkinFolder()) { Action = { Disabled = !RuntimeInfo.IsDesktop } },
                                                        new OsuMenuItemSpacer(),
                                                        new EditorMenuItem(CommonStrings.RevertToDefault, MenuItemType.Destructive, () => dialogOverlay?.Push(new RevertConfirmDialog(RevertToDefault))),
                                                        new OsuMenuItemSpacer(),
                                                        new EditorMenuItem(CommonStrings.Exit, MenuItemType.Standard, RequestClose),
                                                    },
                                                },
                                                new MenuItem(CommonStrings.MenuBarEdit)
                                                {
                                                    Items = new OsuMenuItem[]
                                                    {
                                                        undoMenuItem = new EditorMenuItem(CommonStrings.Undo, MenuItemType.Standard, Undo) { Hotkey = new Hotkey(PlatformAction.Undo) },
                                                        redoMenuItem = new EditorMenuItem(CommonStrings.Redo, MenuItemType.Standard, Redo) { Hotkey = new Hotkey(PlatformAction.Redo) },
                                                        new OsuMenuItemSpacer(),
                                                        cutMenuItem = new EditorMenuItem(CommonStrings.Cut, MenuItemType.Standard, Cut) { Hotkey = new Hotkey(PlatformAction.Cut) },
                                                        copyMenuItem = new EditorMenuItem(CommonStrings.Copy, MenuItemType.Standard, Copy) { Hotkey = new Hotkey(PlatformAction.Copy) },
                                                        pasteMenuItem = new EditorMenuItem(CommonStrings.Paste, MenuItemType.Standard, Paste) { Hotkey = new Hotkey(PlatformAction.Paste) },
                                                        cloneMenuItem = new EditorMenuItem(CommonStrings.Clone, MenuItemType.Standard, Clone) { Hotkey = new Hotkey(GlobalAction.EditorCloneSelection) },
                                                    }
                                                },
                                                createEzSettingsMenu(),
                                            }
                                        },
                                        new FillFlowContainer
                                        {
                                            Name = @"Header controls",
                                            Anchor = Anchor.CentreRight,
                                            Origin = Anchor.CentreRight,
                                            AutoSizeAxes = Axes.X,
                                            RelativeSizeAxes = Axes.Y,
                                            Direction = FillDirection.Horizontal,
                                            Spacing = new Vector2(8),
                                            Padding = new MarginPadding
                                            {
                                                Horizontal = 8,
                                                Vertical = EzUIStyleV1.SCENE_BAR_GAP,
                                            },
                                            Children = new Drawable[]
                                            {
                                                playbackBar = new EzPlaybackBar(playback),
                                                modeButton = new EzEditorSwitchModeButton
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    BeatmapPreviewRequested = ruleset => skinEditorOverlay?.PresentGameplayForRuleset(ruleset),
                                                },
                                                new SkinEditorSkinDropdown
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                            new Drawable[]
                            {
                                sceneLibrary = new SkinEditorSceneLibrary
                                {
                                    RelativeSizeAxes = Axes.X,
                                },
                            },
                            new Drawable[]
                            {
                                new GridContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(GridSizeMode.AutoSize),
                                        new Dimension(),
                                        new Dimension(GridSizeMode.AutoSize),
                                    },
                                    Content = new[]
                                    {
                                        new Drawable[]
                                        {
                                            componentsSidebar = new EzEditorComponentsSidebar(),
                                            content = new Container
                                            {
                                                Depth = float.MaxValue,
                                                RelativeSizeAxes = Axes.Both,
                                            },
                                            settingsSidebar = new EzEditorSettingsSidebar(),
                                        }
                                    }
                                }
                            },
                        }
                    }
                }
            };

            clipboardContent = clipboard.Content.GetBoundCopy();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            canCut.Current.BindValueChanged(cut => cutMenuItem.Action.Disabled = !cut.NewValue, true);
            canCopy.Current.BindValueChanged(copy =>
            {
                copyMenuItem.Action.Disabled = !copy.NewValue;
                cloneMenuItem.Action.Disabled = !copy.NewValue;
            }, true);
            canPaste.Current.BindValueChanged(paste => pasteMenuItem.Action.Disabled = !paste.NewValue, true);

            SelectedComponents.BindCollectionChanged((_, _) =>
            {
                canCopy.Value = canCut.Value = SelectedComponents.Any();
            }, true);

            clipboardContent.BindValueChanged(content => canPaste.Value = !string.IsNullOrEmpty(content.NewValue), true);

            Show();

            game?.RegisterImportHandler(this);

            // as long as the skin editor is loaded, let's make sure we can modify the current skin.
            currentSkin = skins.CurrentSkin.GetBoundCopy();

            // schedule ensures this only happens when the skin editor is visible.
            // also avoid some weird endless recursion / bindable feedback loop (something to do with tracking skins across three different bindable types).
            // probably something which will be factored out in a future database refactor so not too concerning for now.
            currentSkin.BindValueChanged(val =>
            {
                // Overlay can close while this component stays alive; ignore global skin changes then
                // (e.g. Ez editor switching to Ez2Pro would otherwise flush layout onto the previous legacy skin).
                if (State.Value != Visibility.Visible)
                    return;

                if (val.OldValue != null && HasUnsavedLayoutChanges())
                    TrySaveLayout(val.OldValue);

                HasBegunMutating = false;
                layoutDirty = false;
                Scheduler.AddOnce(OnSkinChanged);
            }, true);

            components.BindCollectionChanged((_, _) => Scheduler.AddOnce(reloadToolboxes), true);
            SelectedComponents.BindCollectionChanged((_, _) => Scheduler.AddOnce(populateSettings), true);

            SelectedTarget.BindValueChanged(targetChanged, true);

            sceneLibrary.HudLayerVisible.BindValueChanged(_ => applyHudLayerVisibility(), true);
            sceneLibrary.BindPaginatedTarget(resolvePaginatedTarget(TargetScreen));
        }

        private async Task editExternally()
        {
            if (!ScriptedSkinSupport.CanUseRealmExternalEdit(currentSkin.Value.SkinInfo))
                return;

            if (HasUnsavedLayoutChanges())
                Save();

            var skin = currentSkin.Value.SkinInfo.PerformRead(s => s.Detach());

            externalEditOperation = await externalEditOverlay!.Begin(skin).ConfigureAwait(false);
        }

        private async Task openScriptedSkinFolder()
        {
            var info = currentSkin.Value.SkinInfo;
            bool scripted = ScriptedSkinSupport.IsScriptedSkin(info);
            bool folder = info.PerformRead(s => EzLegacySkinFolders.TryGetDirectory(s, out _));

            if (!scripted && !folder)
                return;

            string? directory = scripted
                ? skins.GetScriptDirectory(info.Value)
                : info.PerformRead(s => EzLegacySkinFolders.TryGetDirectory(s, out string skinDirectory) ? skinDirectory : null);

            if (string.IsNullOrEmpty(directory))
                return;

            externalEditOperation = await externalEditOverlay!.BeginScripted(directory).ConfigureAwait(false);
        }

        private void updateExternalEditMenuState()
        {
            bool isScripted = ScriptedSkinSupport.IsScriptedSkin(currentSkin.Value.SkinInfo);
            bool isFolder = currentSkin.Value.SkinInfo.PerformRead(s => EzLegacySkinFolders.TryGetDirectory(s, out _));
            bool canRealmEdit = ScriptedSkinSupport.CanUseRealmExternalEdit(currentSkin.Value.SkinInfo);

            editExternallyMenuItem.Action.Disabled = !RuntimeInfo.IsDesktop || !canRealmEdit;
            openScriptFolderMenuItem.Action.Disabled = !RuntimeInfo.IsDesktop || !(isScripted || isFolder);
        }

        public bool OnPressed(KeyBindingPressEvent<PlatformAction> e)
        {
            switch (e.Action)
            {
                case PlatformAction.Cut:
                    Cut();
                    return true;

                case PlatformAction.Copy:
                    Copy();
                    return true;

                case PlatformAction.Paste:
                    Paste();
                    return true;

                case PlatformAction.Undo:
                    Undo();
                    return true;

                case PlatformAction.Redo:
                    Redo();
                    return true;

                case PlatformAction.Save:
                    if (e.Repeat)
                        return false;

                    Save();
                    return true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<PlatformAction> e)
        {
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Repeat)
                return false;

            switch (e.Action)
            {
                case GlobalAction.EditorCloneSelection:
                    Clone();
                    return true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        public bool HasUnsavedLayoutChanges() =>
            State.Value == Visibility.Visible && layoutDirty;

        /// <summary>
        /// Ends the session after optional save/discard confirmation (same contract as exiting to the menu).
        /// </summary>
        public void RequestEndSession(Action onContinued)
        {
            if (!HasUnsavedLayoutChanges())
            {
                onContinued();
                return;
            }

            if (dialogOverlay == null)
            {
                Save(true);
                HasBegunMutating = false;
                onContinued();
                return;
            }

            dialogOverlay.Push(new ConfirmDialog(EzEditorStrings.SWITCH_EDITOR_SAVE_OFFICIAL_LAYOUT, () =>
            {
                Save(true);
                HasBegunMutating = false;
                onContinued();
            }, () =>
            {
                layoutDirty = false;
                skins.CurrentSkinInfo.TriggerChange();
                HasBegunMutating = false;
                onContinued();
            }));
        }

        protected virtual void RequestClose() => RequestEndSession(() => skinEditorOverlay?.Hide());

        public void UpdateTargetScreen(Drawable targetScreen)
        {
            TargetScreen = targetScreen;

            if (LoadState >= LoadState.Ready)
                sceneLibrary.BindPaginatedTarget(resolvePaginatedTarget(targetScreen));

            changeHandler?.Dispose();

            // Immediately clear the previous blueprint container to ensure it doesn't try to interact with the old target.
            if (content?.Child is SkinBlueprintContainer)
                content.Clear();

            Scheduler.AddOnce(loadBlueprintContainer);
            Scheduler.AddOnce(populateSettings);

            void loadBlueprintContainer()
            {
                var previousTarget = SelectedTarget.Value;
                SelectedTarget.Default = GetFirstTarget()?.Lookup;

                if (!AvailableTargets.Any(t => t.Lookup.Equals(SelectedTarget.Value)))
                    SelectedTarget.SetDefault();

                // Switching between two screens that share the same lookup (such as standard song select and a
                // custom song select screen) leaves SelectedTarget.Value unchanged while TargetScreen changed.
                // Re-trigger targetChanged so blueprints, component listeners, and toolboxes rebind to the new screen.
                if (EqualityComparer<GlobalSkinnableContainerLookup?>.Default.Equals(previousTarget, SelectedTarget.Value))
                    SelectedTarget.TriggerChange();
            }
        }

        protected override void Update()
        {
            base.Update();

            bool active = playback.ActiveTarget.Value == EzPlaybackTarget.Gameplay;

            playbackBar.Alpha = active ? 1 : 0;
            modeButton.Active = active;
        }

        private void targetChanged(ValueChangedEvent<GlobalSkinnableContainerLookup?> target)
        {
            foreach (var toolbox in componentsSidebar.SelectSections.OfType<SkinComponentToolbox>())
                toolbox.Expire();

            componentsSidebar.Clear();
            SelectedComponents.Clear();

            Debug.Assert(content != null);

            var skinComponentsContainer = GetTarget(target.NewValue);

            if (target.NewValue == null || skinComponentsContainer == null)
            {
                content.Child = new NonSkinnableScreenPlaceholder();
                return;
            }

            if (skinComponentsContainer.ComponentsLoaded)
                bindSkinnableContainer(skinComponentsContainer);
            else
                skinComponentsContainer.OnComponentsLoaded += onComponentsLoaded;

            content.Child = new SkinBlueprintContainer(skinComponentsContainer);
            applyHudLayerVisibility();

            var selectSections = new List<EditorSidebarSection>
            {
                new EditorSidebarSection(SkinEditorStrings.CurrentWorkingLayer)
                {
                    Children = new Drawable[]
                    {
                        new WorkingLayerDropdown
                        {
                            Items = AvailableTargets.Select(t => t.Lookup).Distinct(),
                            Current = SelectedTarget,
                        }
                    }
                }
            };

            // If the new target has a ruleset, let's show ruleset-specific items at the top, and the rest below.
            if (target.NewValue.Ruleset != null)
            {
                selectSections.Add(new SkinComponentToolbox(skinComponentsContainer, target.NewValue.Ruleset)
                {
                    RequestPlacement = requestPlacement
                });
            }

            var customSongSelect = IEzCustomSongSelectHudScreen.From(TargetScreen);
            IReadOnlyList<Type>? customTypes = customSongSelect != null && ReferenceEquals(skinComponentsContainer, customSongSelect.SongSelectHudContainer)
                ? customSongSelect.SongSelectHudComponentTypes
                : null;

            // Remove the ruleset from the lookup to get base components.
            selectSections.Add(new SkinComponentToolbox(skinComponentsContainer, null, customTypes)
            {
                RequestPlacement = requestPlacement
            });

            componentsSidebar.SetSelectSections(selectSections);

            void onComponentsLoaded(Drawable d)
            {
                SkinnableContainer container = (SkinnableContainer)d;
                container.OnComponentsLoaded -= onComponentsLoaded;
                Schedule(() => bindSkinnableContainer(container));
            }

            void requestPlacement(Type type)
            {
                if (!(Activator.CreateInstance(type) is ISerialisableDrawable component))
                    throw new InvalidOperationException($"Attempted to instantiate a component for placement which was not an {typeof(ISerialisableDrawable)}.");

                SelectedComponents.Clear();
                placeComponent(component);
            }

            void bindSkinnableContainer(SkinnableContainer skinnableContainer)
            {
                changeHandler = new SkinEditorChangeHandler(skinnableContainer);
                changeHandler.CanUndo.BindValueChanged(v =>
                {
                    undoMenuItem.Action.Disabled = !v.NewValue;

                    if (v.NewValue)
                        layoutDirty = true;
                }, true);
                changeHandler.CanRedo.BindValueChanged(v => redoMenuItem.Action.Disabled = !v.NewValue, true);

                components.UnbindBindings();
                components.BindTo(skinnableContainer.Components);
            }
        }

        private void reloadToolboxes()
        {
            foreach (var toolbox in componentsSidebar.SelectSections.OfType<SkinComponentToolbox>())
                toolbox.ReloadComponents();
        }

        protected virtual void OnSkinChanged()
        {
            if (State.Value != Visibility.Visible)
                return;

            if (skins.EnsureMutableSkin())
                // Another skin changed event will arrive which will complete the process.
                return;

            updateExternalEditMenuState();

            changeHandler?.Dispose();
            changeHandler = null;

            components.UnbindBindings();

            // Schedule is required to ensure that all layout in `LoadComplete` methods has been completed
            // before storing an undo state.
            //
            // See https://github.com/ppy/osu/blob/8e6a4559e3ae8c9892866cf9cf8d4e8d1b72afd0/osu.Game/Skinning/SkinReloadableDrawable.cs#L76.
            Schedule(() =>
            {
                var targetContainer = GetTarget(SelectedTarget.Value);

                if (targetContainer != null)
                    changeHandler = new SkinEditorChangeHandler(targetContainer);

                // Reload sidebar components.
                SelectedTarget.TriggerChange();
            });
        }

        /// <summary>
        /// Attempt to place a given component in the current target. If successful, the new component will be added to <see cref="SelectedComponents"/>.
        /// </summary>
        /// <param name="component">The component to be placed.</param>
        /// <param name="applyDefaults">Whether to apply default anchor / origin / position values.</param>
        /// <returns>Whether placement succeeded. Could fail if no target is available, or if the current target has missing dependency requirements for the component.</returns>
        private bool placeComponent(ISerialisableDrawable component, bool applyDefaults = true)
        {
            var targetContainer = GetTarget(SelectedTarget.Value);

            if (targetContainer == null)
                return false;

            var drawableComponent = (Drawable)component;

            if (applyDefaults)
            {
                // give newly added components a sane starting location.
                drawableComponent.Origin = Anchor.TopCentre;
                drawableComponent.Anchor = Anchor.TopCentre;
                drawableComponent.Y = targetContainer.DrawSize.Y / 2;
            }

            try
            {
                targetContainer.Add(component);
            }
            catch
            {
                // May fail if dependencies are not available, for instance.
                return false;
            }

            SelectedComponents.Add(component);

            if (!component.UsesFixedAnchor)
                SkinSelectionHandler.ApplyClosestAnchorOrigin(drawableComponent);
            return true;
        }

        private void populateSettings()
        {
            //过滤选择组件
            settingsSidebar.PopulateSettings(content =>
            {
                foreach (var component in SelectedComponents.OfType<Drawable>())
                    content.Add(new SkinSettingsToolbox(component));
            });
        }

        protected virtual IEnumerable<SkinnableContainer> AvailableTargets =>
            TargetScreen?.ChildrenOfType<SkinnableContainer>() ?? Enumerable.Empty<SkinnableContainer>();

        private static ISkinEditorPaginatedTarget? resolvePaginatedTarget(Drawable? targetScreen)
        {
            if (targetScreen is ISkinEditorPaginatedTarget paginated)
                return paginated;

            return targetScreen?.ChildrenOfType<Drawable>().OfType<ISkinEditorPaginatedTarget>().FirstOrDefault();
        }

        protected SkinnableContainer? GetFirstTarget() => AvailableTargets.FirstOrDefault();

        internal IEnumerable<IEzHudThemeTarget> HudThemeTargets()
        {
            if (TargetScreen == null)
                return Enumerable.Empty<IEzHudThemeTarget>();

            return TargetScreen.ChildrenOfType<Drawable>().OfType<IEzHudThemeTarget>();
        }

        protected virtual SkinnableContainer? GetTarget(GlobalSkinnableContainerLookup? target)
        {
            return AvailableTargets.FirstOrDefault(c => c.Lookup.Equals(target));
        }

        private void applyHudLayerVisibility()
        {
            float alpha = sceneLibrary.HudLayerVisible.Value ? 1 : 0;

            foreach (var target in AvailableTargets)
                target.FadeTo(alpha, 200, Easing.OutQuint);

            content?.FadeTo(alpha, 200, Easing.OutQuint);
        }

        protected virtual void RevertToDefault()
        {
            SkinnableContainer[] targetContainers = AvailableTargets.ToArray();

            foreach (var t in targetContainers)
            {
                if (t is EzLayoutContainer ezLayout)
                {
                    // Reset only this container's own layout file, never the skin area it reports as lookup.
                    ezLayout.Store.Reset(ezLayout.LayoutFile, ezLayout.Ruleset);
                    ezLayout.LoadFromStore();
                    continue;
                }

                currentSkin.Value.ResetDrawableTarget(t);

                // add back default components
                GetTarget(t.Lookup)?.Reload();
            }
        }

        protected void Cut()
        {
            Copy();
            DeleteItems(SelectedComponents.ToArray());
        }

        protected void Copy()
        {
            clipboardContent.Value = JsonConvert.SerializeObject(SelectedComponents.Cast<Drawable>().Select(s => s.CreateSerialisedInfo()).ToArray());
        }

        protected void Clone()
        {
            // Avoid attempting to clone if copying is not available (as it may result in pasting something unexpected).
            if (!canCopy.Value)
                return;

            Copy();
            Paste();
        }

        protected void Paste()
        {
            if (!canPaste.Value)
                return;

            changeHandler?.BeginChange();

            var drawableInfo = JsonConvert.DeserializeObject<SerialisedDrawableInfo[]>(clipboardContent.Value);

            if (drawableInfo == null)
                return;

            var instances = drawableInfo.Select(d => d.CreateInstance())
                                        .OfType<ISerialisableDrawable>()
                                        .ToArray();

            SelectedComponents.Clear();

            foreach (var i in instances)
                placeComponent(i, false);

            changeHandler?.EndChange();
        }

        protected void Undo() => changeHandler?.RestoreState(-1);

        protected void Redo() => changeHandler?.RestoreState(1);

        void IEditorChangeHandler.RestoreState(int direction) => changeHandler?.RestoreState(direction);

        public void PostLayoutNotice(LocalisableString text) =>
            notifications?.Post(new SimpleNotification { Text = text });

        public void Save(bool userTriggered = true)
        {
            if (currentSkin.IsNotNull())
                TrySaveLayout(currentSkin.Value, userTriggered);
        }

        /// <summary>
        /// Whether a layout save was attempted during the last <see cref="TrySaveLayout"/> call.
        /// </summary>
        public bool LastLayoutSaveAttempted { get; private set; }

        /// <summary>
        /// Whether the last <see cref="TrySaveLayout"/> call wrote skin layout files.
        /// </summary>
        public bool LastLayoutSaveSucceeded { get; private set; }

        /// <summary>
        /// Persists in-memory layout from loaded containers into <paramref name="skin"/> without writing to disk.
        /// </summary>
        protected void PersistInMemoryLayout(Skin skin)
        {
            foreach (var target in AvailableTargets)
            {
                if (!target.ComponentsLoaded)
                    continue;

                // Ez layout containers (including a custom song select HUD) are stored in their own layout
                // JSON. Their lookup can equal the solo song select skin area, so writing them into the skin
                // would leak that layout into solo song select.
                if (target is EzLayoutContainer ezLayout)
                {
                    ezLayout.Store.Capture(ezLayout);
                    ezLayout.Store.FlushPending(ezLayout.LayoutFile);
                }
                else
                    skin.UpdateDrawableTarget(target);
            }
        }

        /// <returns>Whether layout files were written.</returns>
        protected bool TrySaveLayout(Skin skin, bool userTriggered = false)
        {
            LastLayoutSaveAttempted = false;
            LastLayoutSaveSucceeded = false;

            if (!EzSkinEditorHostScope.CanWriteSkinLayout)
                return false;

            if (!userTriggered && !HasUnsavedLayoutChanges())
                return false;

            if (TargetScreen?.IsLoaded != true)
                return false;

            SkinnableContainer? target = GetTarget(SelectedTarget.Value) ?? GetFirstTarget();

            if (target == null)
                return false;

            if (!target.ComponentsLoaded)
            {
                if (userTriggered)
                    Logger.Log(EzEditorStrings.NOTIFY_SKIN_LAYOUT_SAVE_CONTAINERS_LOADING, LoggingTarget.Runtime, LogLevel.Important);

                return false;
            }

            LastLayoutSaveAttempted = true;
            PersistInMemoryLayout(skin);

            bool saved = skins.Save(skin);
            LastLayoutSaveSucceeded = saved;

            if (saved)
                layoutDirty = false;

            if (saved || userTriggered)
                onScreenDisplay?.Display(new SkinEditorToast(ToastStrings.SkinSaved, skin.SkinInfo.ToString() ?? "Unknown"));

            return saved;
        }

        protected override bool OnHover(HoverEvent e) => true;

        protected override bool OnMouseDown(MouseDownEvent e) => true;

        public override void Hide()
        {
            base.Hide();
            SelectedComponents.Clear();
            HasBegunMutating = false;
        }

        protected override void PopIn()
        {
            this.FadeIn(TRANSITION_DURATION, Easing.OutQuint);
        }

        protected override void PopOut()
        {
            this.FadeOut(TRANSITION_DURATION, Easing.OutQuint);
        }

        public void DeleteItems(ISerialisableDrawable[] items)
        {
            changeHandler?.BeginChange();

            foreach (var item in items)
                AvailableTargets.FirstOrDefault(t => t.Components.Contains(item))?.Remove(item, true);

            changeHandler?.EndChange();
        }

        public void BringSelectionToFront()
        {
            if (GetTarget(SelectedTarget.Value) is not SkinnableContainer target)
                return;

            changeHandler?.BeginChange();

            // Iterating by target components order ensures we maintain the same order across selected components, regardless
            // of the order they were selected in.
            foreach (var d in target.Components.ToArray())
            {
                if (!SelectedComponents.Contains(d))
                    continue;

                target.Remove(d, false);

                // Selection would be reset by the remove.
                SelectedComponents.Add(d);
                target.Add(d);
            }

            changeHandler?.EndChange();
        }

        public void SendSelectionToBack()
        {
            if (GetTarget(SelectedTarget.Value) is not SkinnableContainer target)
                return;

            changeHandler?.BeginChange();

            foreach (var d in target.Components.ToArray())
            {
                if (SelectedComponents.Contains(d))
                    continue;

                target.Remove(d, false);
                target.Add(d);
            }

            changeHandler?.EndChange();
        }

        #region Drag & drop import handling

        public Task Import(params string[] paths)
        {
            Schedule(() =>
            {
                var file = new FileInfo(paths.First());

                // import to skin
                currentSkin.Value.SkinInfo.PerformWrite(skinInfo =>
                {
                    using (var contents = file.OpenRead())
                        skins.AddFile(skinInfo, contents, file.Name);
                });

                // Even though we are 100% on an update thread, we need to wait for realm callbacks to fire (to correctly invalidate caches in RealmBackedResourceStore).
                // See https://github.com/realm/realm-dotnet/discussions/2634#discussioncomment-2483573 for further discussion.
                // This is the best we can do for now.
                realm.Run(r => r.Refresh());

                var skinnableTarget = GetFirstTarget();

                // Import still should happen for now, even if not placeable (as it allows a user to import skin resources that would apply to legacy gameplay skins).
                if (skinnableTarget == null)
                    return;

                // place component
                var sprite = new SkinnableSprite
                {
                    SpriteName = { Value = file.Name },
                    Origin = Anchor.Centre,
                    Position = skinnableTarget.ToLocalSpace(GetContainingInputManager()!.CurrentState.Mouse.Position),
                };

                SelectedComponents.Clear();
                placeComponent(sprite, false);
            });

            return Task.CompletedTask;
        }

        Task ICanAcceptFiles.Import(ImportTask[] tasks, ImportParameters parameters) => throw new NotImplementedException();

        public IEnumerable<string> HandledExtensions => SupportedExtensions.IMAGE_EXTENSIONS;

        #endregion

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            game?.UnregisterImportHandler(this);
        }

        public partial class SkinEditorToast : Toast
        {
            public SkinEditorToast(LocalisableString value, string skinDisplayName)
                : base(SkinSettingsStrings.SkinLayoutEditor, value)
            {
                ExtraText = skinDisplayName;
            }
        }

        public partial class RevertConfirmDialog : DangerousActionDialog
        {
            public RevertConfirmDialog(Action revert)
            {
                HeaderText = CommonStrings.RevertToDefault;
                BodyText = SkinEditorStrings.RevertToDefaultDescription;
                DangerousAction = revert;
            }
        }

        public partial class WorkingLayerDropdown : SettingsDropdown<GlobalSkinnableContainerLookup?>
        {
            protected override OsuDropdown<GlobalSkinnableContainerLookup?> CreateDropdown() => new LocalisedDropdownControl();

            protected partial class LocalisedDropdownControl : DropdownControl
            {
                protected override LocalisableString GenerateItemText(GlobalSkinnableContainerLookup? item)
                {
                    if (item == null)
                        return base.GenerateItemText(item);

                    return item.GetWorkingLayerDescription();
                }
            }
        }

        #region Delegation of IEditorChangeHandler

        public event Action? OnStateChange;

        private IEditorChangeHandler? beginChangeHandler;

        public void BeginChange()
        {
            // Change handler may change between begin and end, which can cause unbalanced operations.
            // Let's track the one that was used when beginning the change so we can call EndChange on it specifically.
            (beginChangeHandler = changeHandler)?.BeginChange();

            if (beginChangeHandler != null)
                beginChangeHandler.OnStateChange += OnStateChange;
        }

        public void EndChange() => beginChangeHandler?.EndChange();
        public void SaveState() => changeHandler?.SaveState();

        #endregion
    }
}
