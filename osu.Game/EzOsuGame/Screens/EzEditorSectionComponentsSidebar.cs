// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.Overlays;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Overlays.Settings;
using osu.Game.Screens.Edit.Components;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.Screens
{
    public partial class EzEditorSectionComponentsSidebar : EditorSidebarSection
    {
        private const float item_width = 106;
        private const float item_height = 124;

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        [Resolved]
        private Storage storage { get; set; } = null!;

        [Resolved]
        private EzResourceStore resources { get; set; } = null!;

        /// <summary>
        /// Selects which resource category the card list shows. Exposed so a host that pins the
        /// selector outside the scroll container can still drive the list.
        /// </summary>
        public Bindable<EzEditorComponentType> ComponentType { get; } = new Bindable<EzEditorComponentType>(EzEditorComponentType.Note);

        /// <summary>
        /// Whether the card list is materialised. Hosts bind this to their open state; while false the list
        /// is emptied so preview textures can leave the pools.
        /// </summary>
        public BindableBool Displayed { get; } = new BindableBool(true);

        private readonly bool showComponentTypeSelector;
        private FillFlowContainer cardFlow = null!;

        /// <param name="showComponentTypeSelector">
        /// When true the selector is part of this section's own content; when false the host draws it
        /// outside the scroll container so only the card list scrolls.
        /// </param>
        public EzEditorSectionComponentsSidebar(bool showComponentTypeSelector = true)
            : base("Ez Pro Skin")
        {
            this.showComponentTypeSelector = showComponentTypeSelector;
        }

        private Bindable<string>? noteSetName;
        private Bindable<string>? stageName;
        private Bindable<string>? panelName;
        private Bindable<string>? gameThemeName;
        private Bindable<string>? columnLightName;
        private Bindable<string>? judgementLineName;
        private bool ezSkinBindingsBound;

        private readonly List<string> availableNoteSets = new List<string>();
        private readonly List<string> availableStageSets = new List<string>();
        private readonly List<string> availablePanels = new List<string>();
        private readonly List<string> availableJudgementLines = new List<string>();
        private readonly List<string> availableColumnLights = new List<string>();

        [BackgroundDependencyLoader]
        private void load()
        {
            ensureEzSkinBindings();
            refreshEzSkinOptions();

            var children = new List<Drawable>();

            if (showComponentTypeSelector)
            {
                children.Add(new SettingsEnumDropdown<EzEditorComponentType>
                {
                    LabelText = EzSkinStrings.COMPONENT_TYPE_LABEL,
                    Current = ComponentType,
                });
                children.Add(new Box
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 1,
                    Colour = new Color4(1f, 1f, 1f, 0.1f),
                    Margin = new MarginPadding { Vertical = 4 },
                });
            }

            children.Add(cardFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Full,
                Spacing = new Vector2(6),
            });

            InternalChild = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(10),
                Children = children,
            };

            noteSetName!.BindValueChanged(_ => rebuildIfDisplayed());
            stageName!.BindValueChanged(_ => rebuildIfDisplayed());
            panelName!.BindValueChanged(_ => rebuildIfDisplayed());
            gameThemeName!.BindValueChanged(_ => rebuildIfDisplayed());
            judgementLineName!.BindValueChanged(_ => rebuildIfDisplayed());
            columnLightName!.BindValueChanged(_ => rebuildIfDisplayed());
            ComponentType.BindValueChanged(_ => rebuildIfDisplayed());
            EzGameThemeCandidates.Refresh(storage);

            Displayed.BindValueChanged(v =>
            {
                if (v.NewValue)
                    rebuildVisualLists();
                else
                    cardFlow.Clear(true);
            }, true);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            EzGameThemeCandidates.Changed += onGameThemeCandidatesChanged;
        }

        protected override void Dispose(bool isDisposing)
        {
            EzGameThemeCandidates.Changed -= onGameThemeCandidatesChanged;
            base.Dispose(isDisposing);
        }

        private void onGameThemeCandidatesChanged() => Schedule(rebuildIfDisplayed);

        private void rebuildIfDisplayed()
        {
            if (Displayed.Value)
                rebuildVisualLists();
        }

        private void ensureEzSkinBindings()
        {
            noteSetName ??= ezConfig.GetBindable<string>(Ez2Setting.NoteSetName);
            stageName ??= ezConfig.GetBindable<string>(Ez2Setting.StageName);
            panelName ??= ezConfig.GetBindable<string>(Ez2Setting.StageBackground);
            gameThemeName ??= ezConfig.GetBindable<string>(Ez2Setting.GameThemeName);
            columnLightName ??= ezConfig.GetBindable<string>(Ez2Setting.ColumnLightName);
            judgementLineName ??= ezConfig.GetBindable<string>(Ez2Setting.JudgementLineName);

            if (ezSkinBindingsBound)
                return;

            noteSetName.BindValueChanged(v => ezConfig.SetValue(Ez2Setting.NoteSetName, v.NewValue));
            stageName.BindValueChanged(v => ezConfig.SetValue(Ez2Setting.StageName, v.NewValue));
            panelName.BindValueChanged(v => ezConfig.SetValue(Ez2Setting.StageBackground, v.NewValue));
            gameThemeName.BindValueChanged(v => ezConfig.SetValue(Ez2Setting.GameThemeName, v.NewValue));
            columnLightName.BindValueChanged(v => ezConfig.SetValue(Ez2Setting.ColumnLightName, v.NewValue));
            judgementLineName.BindValueChanged(v => ezConfig.SetValue(Ez2Setting.JudgementLineName, v.NewValue));
            ezSkinBindingsBound = true;
        }

        private void refreshEzSkinOptions()
        {
            availableNoteSets.Clear();
            availableStageSets.Clear();
            availablePanels.Clear();
            availableColumnLights.Clear();

            availableNoteSets.AddRange(listSubdirs(EzModifyPath.NOTE_PATH));
            availableStageSets.AddRange(listSubdirs(EzModifyPath.STAGE_PATH));
            availablePanels.AddRange(EzResourceDiscovery.ListPanelImages(storage));
            availableColumnLights.AddRange(EzResourceDiscovery.ListColumnSets(storage));

            // 空串代表「不覆盖」，与 EzSkinEditorTextureSettingsSection 的下拉口径一致。
            availableJudgementLines.Add(string.Empty);
            availableJudgementLines.AddRange(EzResourceDiscovery.ListJudgementLineCandidates(storage));

            if (!string.IsNullOrEmpty(judgementLineName!.Value) && !availableJudgementLines.Contains(judgementLineName.Value))
                availableJudgementLines.Add(judgementLineName.Value);
        }

        private IEnumerable<string> listSubdirs(string relativePath)
        {
            string fullPath = storage.GetFullPath(relativePath);

            if (!Directory.Exists(fullPath))
                return Array.Empty<string>();

            return Directory.GetDirectories(fullPath)
                            .Select(Path.GetFileName)
                            .Where(n => !string.IsNullOrEmpty(n))!;
        }

        private void rebuildVisualLists()
        {
            refreshEzSkinOptions();
            cardFlow.Clear(true);

            switch (ComponentType.Value)
            {
                case EzEditorComponentType.Stage:
                    populateStageCards();
                    break;

                case EzEditorComponentType.Panel:
                    populatePanelCards();
                    break;

                case EzEditorComponentType.EarlyLate:
                    populateThemeCards(EzHudThemeSlot.EarlyLate, theme => namedPreview($"GameTheme/{theme}/Early"), shownTheme(EzHudThemeSlot.EarlyLate));
                    break;

                case EzEditorComponentType.Judgement:
                    populateThemeCards(EzHudThemeSlot.Judgement, theme => namedPreview($"GameTheme/{theme}/judgement/Kool"), shownTheme(EzHudThemeSlot.Judgement));
                    break;

                case EzEditorComponentType.Combo:
                    populateThemeCards(EzHudThemeSlot.Combo, theme => namedPreview($"GameTheme/{theme}/combo/Title"), shownTheme(EzHudThemeSlot.Combo));
                    break;

                case EzEditorComponentType.JudgementLine:
                    populateJudgementLineCards();
                    break;

                case EzEditorComponentType.ColumnLight:
                    populateColumnLightCards();
                    break;

                default:
                    populateNoteCards();
                    break;
            }
        }

        private void populateNoteCards()
        {
            foreach (string noteSet in availableNoteSets)
            {
                cardFlow.Add(new VisualTextureItem(
                    noteSet,
                    () => createNotePreview(noteSet),
                    () => noteSetName!.Value = noteSet,
                    () => noteSetName!.Value == noteSet));
            }
        }

        private void populateStageCards()
        {
            foreach (string stageSet in availableStageSets)
            {
                cardFlow.Add(new VisualTextureItem(
                    stageSet,
                    () => createStagePreview(stageSet),
                    () => stageName!.Value = stageSet,
                    () => stageName!.Value == stageSet));
            }
        }

        private void populatePanelCards()
        {
            foreach (string panel in availablePanels)
            {
                cardFlow.Add(new VisualTextureItem(
                    panel,
                    () => resources.Get($"Panel/{panel}", EzTextureUsage.Thumbnail),
                    () => panelName!.Value = panel,
                    () => panelName!.Value == panel));
            }
        }

        private void populateThemeCards(EzHudThemeSlot slot, Func<string, Texture?> preview, string shown)
        {
            foreach (string theme in EzGameThemeCandidates.CreateCardItems(shown))
            {
                cardFlow.Add(new VisualTextureItem(
                    theme,
                    () => preview(theme),
                    () => applyHudTheme(slot, theme),
                    () => shown == theme));
            }
        }

        private string shownTheme(EzHudThemeSlot slot)
        {
            foreach (IEzHudThemeTarget target in hudThemeTargets())
            {
                if (target.Slot == slot)
                    return EzGameThemeNames.Normalize(target.Theme.Value);
            }

            return EzGameThemeNames.Normalize(gameThemeName!.Value);
        }

        private void applyHudTheme(EzHudThemeSlot slot, string theme)
        {
            foreach (IEzHudThemeTarget target in hudThemeTargets())
            {
                if (target.Slot == slot)
                    target.Theme.Value = theme;
            }

            rebuildVisualLists();
        }

        private IEnumerable<IEzHudThemeTarget> hudThemeTargets()
            => this.FindClosestParent<Game.Overlays.SkinEditor.SkinEditor>()?.HudThemeTargets() ?? Enumerable.Empty<IEzHudThemeTarget>();

        private void populateColumnLightCards()
        {
            foreach (string setName in availableColumnLights)
            {
                cardFlow.Add(new VisualTextureItem(
                    setName,
                    () => firstFolderImage($"ColumnLight/{setName}"),
                    () => columnLightName!.Value = setName,
                    () => columnLightName!.Value == setName));
            }
        }

        private void populateJudgementLineCards()
        {
            foreach (string name in availableJudgementLines)
            {
                cardFlow.Add(new VisualTextureItem(
                    string.IsNullOrEmpty(name) ? EzSkinStrings.JUDGEMENT_LINE_NONE : name,
                    () => createJudgementLinePreview(name),
                    () => judgementLineName!.Value = name,
                    () => judgementLineName!.Value == name));
            }
        }

        private Texture? createJudgementLinePreview(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;

            return resources.Get($"JudgementLine/{EzResourceDiscovery.JUDGEMENT_LINE_PREFIX}{name}", EzTextureUsage.Thumbnail)
                   ?? resources.Get($"JudgementLine/{name}", EzTextureUsage.Thumbnail);
        }

        private Texture? namedPreview(string path)
            => resources.Get(path, EzTextureUsage.Thumbnail) ?? firstFolderImage(path);

        private Texture? firstFolderImage(string directory)
        {
            foreach (string key in resources.ListImageKeys(directory))
            {
                Texture? texture = resources.Get(key, EzTextureUsage.Thumbnail);

                if (texture != null)
                    return texture;
            }

            foreach (string child in resources.ListSubdirectories(directory))
            {
                foreach (string key in resources.ListImageKeys($"{directory}/{child}"))
                {
                    Texture? texture = resources.Get(key, EzTextureUsage.Thumbnail);

                    if (texture != null)
                        return texture;
                }
            }

            return null;
        }

        private Texture? createNotePreview(string noteSet)
            => resources.Get($"note/{noteSet}/whitenote/000", EzTextureUsage.Thumbnail)
               ?? resources.Get($"note/{noteSet}/whitenote/001", EzTextureUsage.Thumbnail);

        private Texture? createStagePreview(string stageSet)
        {
            string basePath = $"Stage/{stageSet}/Stage";
            string? keyFolder = EzLocalTextureFactory.ResolveStageKeyFolder(resources.ListSubdirectories(basePath), EzLocalTextureFactory.MAX_STAGE_KEYS);

            if (keyFolder == null)
                return null;

            return resources.Get($"{basePath}/{keyFolder}/Body", EzTextureUsage.Thumbnail);
        }

        private partial class VisualTextureItem : CompositeDrawable
        {
            private const double time_before_load = 0;
            private const double time_before_unload = 1500;

            private readonly LocalisableString name;
            private readonly Func<Texture?> loadPreview;
            private readonly Action onClick;
            private readonly Func<bool> isSelected;

            private Box stateBox = null!;
            private OsuSpriteText nameText = null!;
            private OverlayColourProvider colourProvider = null!;
            private DelayedLoadUnloadWrapper? previewWrapper;

            private float? appliedStateAlpha;
            private Color4? appliedNameColour;

            public VisualTextureItem(LocalisableString name, Func<Texture?> loadPreview, Action onClick, Func<bool> isSelected)
            {
                this.name = name;
                this.loadPreview = loadPreview;
                this.onClick = onClick;
                this.isSelected = isSelected;

                Size = new Vector2(item_width, item_height);
                Masking = true;
                CornerRadius = EzUIStyleV1.CORNER_RADIUS_SHEARED;
                // Top-centre anchor/origin makes the fill-flow centre each wrapped row instead of
                // stacking rows flush left.
                Anchor = Anchor.TopCentre;
                Origin = Anchor.TopCentre;
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                this.colourProvider = colourProvider;

                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colourProvider.Background5,
                    },
                    // Hover / selected tint, same accent hue as the editor chrome.
                    stateBox = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colourProvider.Highlight1,
                        Alpha = 0,
                    },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 4),
                        Padding = new MarginPadding(6),
                        Children = new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 80,
                                Masking = true,
                                CornerRadius = EzUIStyleV1.CORNER_RADIUS_CHIP,
                                Children = new Drawable[]
                                {
                                    new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Colour = colourProvider.Background6,
                                    },
                                    previewWrapper = new DelayedLoadUnloadWrapper(
                                        () => new LazyThumbnailSprite(loadPreview, colourProvider),
                                        time_before_load,
                                        time_before_unload)
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                    },
                                }
                            },
                            new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Child = nameText = new TruncatingSpriteText
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                    MaxWidth = item_width - 12,
                                    Text = name,
                                    Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
                                }
                            }
                        }
                    }
                };

                updateState();
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                updateState();
            }

            protected override void Update()
            {
                base.Update();
                updateState();
            }

            protected override bool OnHover(HoverEvent e)
            {
                updateState();
                return true;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                updateState();
                base.OnHoverLost(e);
            }

            private void updateState()
            {
                bool selected = isSelected();
                bool hovered = IsHovered;

                // Selected outranks hover; both read as the editor accent so the state is obvious.
                float targetAlpha = selected ? (hovered ? 0.45f : 0.3f) : (hovered ? 0.15f : 0f);

                if (appliedStateAlpha != targetAlpha)
                {
                    appliedStateAlpha = targetAlpha;
                    stateBox.FadeTo(targetAlpha, 120, Easing.OutQuint);
                }

                Color4 targetColour = selected ? colourProvider.Highlight1 : colourProvider.Content1;

                if (!selected && hovered)
                    targetColour = colourProvider.Content1.Lighten(0.2f);

                if (appliedNameColour != targetColour)
                {
                    appliedNameColour = targetColour;
                    nameText.FadeColour(targetColour, 120, Easing.OutQuint);
                }
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClick();
                return true;
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                if (isDisposing)
                    previewWrapper?.Expire();
            }
        }

        private partial class LazyThumbnailSprite : CompositeDrawable
        {
            private readonly Texture? texture;

            public LazyThumbnailSprite(Func<Texture?> loadPreview, OverlayColourProvider colourProvider)
            {
                RelativeSizeAxes = Axes.Both;

                texture = loadPreview();

                if (texture != null)
                {
                    InternalChild = new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        FillMode = FillMode.Fit,
                        Texture = texture,
                    };
                }
                else
                {
                    InternalChild = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Text = "-",
                        Colour = colourProvider.Content1,
                    };
                }
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                // Thumbnail 池按引用计数回收：下树后主动释放，不等 GC。
                if (isDisposing)
                    texture?.Dispose();
            }
        }
    }
}
