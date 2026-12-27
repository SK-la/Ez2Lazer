// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Screens.Select;
using osuTK;

namespace osu.Game.EzOsuGame.UserInterface
{
    public partial class EzKeyModeSelector : CompositeDrawable
    {
        private static readonly int[] all_items =
        {
            1, 2, 3,
            4, 5, 6, 7, 8, 9, 10,
            12, 14, 16, 18
        };

        public static List<int> GetModesForRuleset(int rulesetId)
        {
            if (rulesetId == 3)
                return all_items.Where(v => v >= 4).ToList();

            return all_items.Where(v => v <= 12).ToList();
        }

        public static IReadOnlyList<int> GetSelectedModeValues(int rulesetId, IEnumerable<string> selectedModeIds)
        {
            var selected = selectedModeIds as ICollection<string> ?? selectedModeIds.ToList();

            if (selected.Count == 0)
                return Array.Empty<int>();

            return GetModesForRuleset(rulesetId)
                   .Where(m => selected.Contains(m.ToString()))
                   .ToList();
        }

        public void ApplyToFilterCriteria(FilterCriteria criteria)
        {
            if (keyModeOverride != null)
            {
                if (SelectedModeIds.Count > 0)
                    keyModeOverride.Apply(criteria, SelectedModeIds);

                return;
            }

            int rulesetId = ruleset.Value.OnlineID;
            var modes = GetSelectedModeValues(rulesetId, SelectedModeIds);

            if (modes.Count == 0)
                return;

            if (rulesetId == 3)
            {
                criteria.OriginalManiaKeyCounts = modes.ToHashSet();
            }
            else
            {
                criteria.CircleSize = new FilterCriteria.OptionalRange<float>
                {
                    Min = modes.Min() - 0.5f,
                    Max = modes.Max() + 0.5f,
                    IsLowerInclusive = false,
                    IsUpperInclusive = false
                };
            }
        }

        public void ApplyOverride(FilterControlKeyModeOverride? overrideSpec)
        {
            keyModeOverride = overrideSpec;

            if (IsLoaded)
                applyCurrentFilter();
        }

        private readonly BindableBool isMultiSelectMode = new BindableBool(true);
        private Bindable<string> persistedSelections = null!;
        private readonly Bindable<string> currentSelection = new Bindable<string>();
        private Dictionary<int, HashSet<string>> selectionsByRuleset = new Dictionary<int, HashSet<string>>();
        private bool isWritingConfig;
        private FilterControlKeyModeOverride? keyModeOverride;

        private ShearedButton labelButton = null!;
        private ShearedCsModeTabControl tabControl = null!;

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        public IBindable<string> Current => currentSelection;

        public HashSet<string> SelectedModeIds { get; } = new HashSet<string>();

        public EzKeyModeSelector()
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            Shear = OsuGame.SHEAR;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            CornerRadius = EzUIStyleV1.CORNER_RADIUS_CHIP;
            Masking = true;

            InternalChildren = new Drawable[]
            {
                new GridContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                    ColumnDimensions = new[]
                    {
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            labelButton = new ShearedButton
                            {
                                Text = "Keys",
                                TextSize = 16,
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                AutoSizeAxes = Axes.X,
                                Height = 30f,
                                Shear = new Vector2(0),
                                TooltipText = EzSongSelectStrings.CLEAR_SELECTION,
                                Action = () => commitSelection(new HashSet<string>()),
                            },
                            tabControl = new ShearedCsModeTabControl
                            {
                                RelativeSizeAxes = Axes.X,
                                Shear = new Vector2(0),
                            },
                        }
                    }
                }
            };

            persistedSelections = ezConfig.GetBindable<string>(Ez2Setting.EzSelectCsMode);
            selectionsByRuleset = EzSelectCsModePersistence.Parse(persistedSelections.Value);

            tabControl.SelectionChanged = commitSelection;
            tabControl.IsMultiSelectMode = true;

            // Populate initial state on the load thread without subscribing yet;
            // concurrent update-thread bindable changes would otherwise mutate children while an ancestor is still loading.
            applyCurrentFilter();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            selectionsByRuleset = EzSelectCsModePersistence.Parse(persistedSelections.Value);
            persistedSelections.BindValueChanged(onPersistedSelectionsChanged);
            ruleset.BindValueChanged(onRulesetChanged, true);
            isMultiSelectMode.BindValueChanged(_ => commitSelection(copySelection()));
        }

        private void onRulesetChanged(ValueChangedEvent<RulesetInfo> e) => applyCurrentFilter();

        private void onPersistedSelectionsChanged(ValueChangedEvent<string> e)
        {
            if (isWritingConfig || keyModeOverride != null)
                return;

            selectionsByRuleset = EzSelectCsModePersistence.Parse(e.NewValue);
            applyCurrentFilter();
        }

        private void applyCurrentFilter()
        {
            if (keyModeOverride != null)
            {
                applyOverride();
                return;
            }

            applyRuleset(ruleset.Value.OnlineID);
        }

        private void applyOverride()
        {
            Show();
            labelButton.Text = keyModeOverride!.Label;

            var validIds = keyModeOverride.Items.Select(item => item.Id).ToHashSet();
            var stored = parseOverrideSelection(keyModeOverride.PersistedSelection?.Value);
            stored.IntersectWith(validIds);

            replaceSelection(stored);
            tabControl.UpdateItems(keyModeOverride.Items);
            tabControl.UpdateTabItemUI(SelectedModeIds);
            publishSelection();
        }

        private void applyRuleset(int rulesetId)
        {
            if (rulesetId == 1)
            {
                Hide();
                replaceSelection(new HashSet<string>());
                publishSelection();
                return;
            }

            Show();
            labelButton.Text = rulesetId == 3 ? "Keys" : "CS";

            var validIds = getValidModeIdSet(rulesetId);
            var stored = EzSelectCsModePersistence.GetSelection(selectionsByRuleset, rulesetId);
            stored.IntersectWith(validIds);

            replaceSelection(stored);
            tabControl.UpdateForRuleset(rulesetId);
            tabControl.UpdateTabItemUI(SelectedModeIds);
            publishSelection();
        }

        private void commitSelection(HashSet<string> modes)
        {
            replaceSelection(modes);

            if (keyModeOverride != null)
            {
                writeOverrideConfig();
                tabControl.UpdateTabItemUI(SelectedModeIds);
                publishSelection();
                return;
            }

            int rulesetId = ruleset.Value.OnlineID;

            if (rulesetId == 1)
                return;

            if (SelectedModeIds.Count == 0)
                selectionsByRuleset.Remove(rulesetId);
            else
            {
                selectionsByRuleset[rulesetId] = copySelection();
                selectionsByRuleset.Remove(EzSelectCsModePersistence.legacy_ruleset_key);
            }

            writeConfig();
            tabControl.UpdateTabItemUI(SelectedModeIds);
            publishSelection();
        }

        private void writeOverrideConfig()
        {
            if (keyModeOverride?.PersistedSelection == null)
                return;

            isWritingConfig = true;
            keyModeOverride.PersistedSelection.Value = string.Join(",", SelectedModeIds.OrderBy(x => x, StringComparer.Ordinal));
            isWritingConfig = false;
        }

        private void publishSelection()
        {
            currentSelection.Value = string.Join(",", SelectedModeIds.OrderBy(x => x, StringComparer.Ordinal));
        }

        private static HashSet<string> parseOverrideSelection(string? raw)
        {
            if (string.IsNullOrEmpty(raw))
                return new HashSet<string>();

            return raw.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        }

        private void writeConfig()
        {
            isWritingConfig = true;
            persistedSelections.Value = EzSelectCsModePersistence.Serialize(selectionsByRuleset);
            isWritingConfig = false;
        }

        private void replaceSelection(HashSet<string> modeIds)
        {
            SelectedModeIds.Clear();
            SelectedModeIds.UnionWith(modeIds);
        }

        private HashSet<string> copySelection() => new HashSet<string>(SelectedModeIds);

        private static HashSet<string> getValidModeIdSet(int rulesetId) =>
            GetModesForRuleset(rulesetId).Select(m => m.ToString()).ToHashSet();

        public partial class ShearedCsModeTabControl : OsuTabControl<string>
        {
            private HashSet<string> displayedSelection = new HashSet<string>();
            private int currentRulesetId = -1;
            private string? currentOverrideKey;
            private readonly Dictionary<string, string> labelsById = new Dictionary<string, string>();

            public bool IsMultiSelectMode { get; set; }

            public Action<HashSet<string>>? SelectionChanged;

            public ShearedCsModeTabControl()
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
                Shear = OsuGame.SHEAR;
                Masking = true;

                // 选中态完全由 UpdateTabItemUI 驱动；框架默认会点亮第一个 tab，会盖住记忆的选择。
                SelectFirstTabByDefault = false;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                TabContainer.Anchor = Anchor.CentreLeft;
                TabContainer.Origin = Anchor.CentreLeft;
                TabContainer.RelativeSizeAxes = Axes.X;
                TabContainer.AutoSizeAxes = Axes.Y;
                TabContainer.Spacing = new Vector2(0f);
            }

            public void UpdateForRuleset(int rulesetId)
            {
                if (currentRulesetId == rulesetId && currentOverrideKey == null && Items.Any())
                    return;

                currentRulesetId = rulesetId;
                currentOverrideKey = null;
                labelsById.Clear();

                var keyModes = GetModesForRuleset(rulesetId);
                UpdateItems(keyModes.Select(v => new FilterControlKeyModeItem(v.ToString(), v.ToString())).ToList(), force: true);
            }

            public void UpdateItems(IReadOnlyList<FilterControlKeyModeItem> items, bool force = false)
            {
                string itemsKey = string.Join(",", items.Select(item => item.Id));

                if (!force && currentOverrideKey == itemsKey && Items.Any())
                    return;

                currentOverrideKey = itemsKey;
                labelsById.Clear();

                foreach (var item in items)
                    labelsById[item.Id] = item.Label;

                TabContainer.Clear();
                Items = items.Select(item => item.Id).ToList();

                Schedule(() =>
                {
                    int count = items.Count;

                    if (count > 0)
                    {
                        float totalWidth = DrawWidth;
                        float itemWidth = (totalWidth - (count * 2f)) / count;
                        foreach (var tab in TabContainer.Children.Cast<ShearedCsModeTabItem>())
                            tab.Width = itemWidth;
                    }
                });

                UpdateTabItemUI(displayedSelection);
            }

            public void UpdateTabItemUI(HashSet<string> selectedModes)
            {
                displayedSelection = new HashSet<string>(selectedModes);

                foreach (var tabItem in TabContainer.Children.Cast<ShearedCsModeTabItem>())
                    tabItem.UpdateButton(selectedModes.Contains(tabItem.Value));
            }

            protected override Dropdown<string> CreateDropdown() => null!;

            protected override TabItem<string> CreateTabItem(string value)
            {
                string label = labelsById.GetValueOrDefault(value, value);
                var tabItem = new ShearedCsModeTabItem(value, label);
                tabItem.Clicked += onTabItemClicked;
                return tabItem;
            }

            private void onTabItemClicked(string mode)
            {
                var newSelection = new HashSet<string>(displayedSelection);

                if (!newSelection.Remove(mode))
                {
                    if (IsMultiSelectMode)
                        newSelection.Add(mode);
                    else
                    {
                        newSelection.Clear();
                        newSelection.Add(mode);
                    }
                }

                SelectionChanged?.Invoke(newSelection);
            }

            public partial class ShearedCsModeTabItem : TabItem<string>
            {
                private readonly OsuSpriteText text;
                private readonly Box background;
                private OverlayColourProvider colourProvider = null!;

                public event Action<string>? Clicked;

                public ShearedCsModeTabItem(string value, string label)
                    : base(value)
                {
                    CornerRadius = ShearedButton.CORNER_RADIUS;
                    Masking = true;
                    AutoSizeAxes = Axes.Y;

                    InternalChildren = new Drawable[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                        },
                        text = new OsuSpriteText
                        {
                            Text = label,
                            Margin = new MarginPadding
                                { Horizontal = 10f, Vertical = 7f },
                            Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Shear = -OsuGame.SHEAR,
                            Colour = Colour4.White,
                        },
                    };
                }

                [BackgroundDependencyLoader]
                private void load(OverlayColourProvider colourProvider)
                {
                    this.colourProvider = colourProvider;
                    background.Colour = colourProvider.Background5;
                }

                protected override void LoadComplete()
                {
                    base.LoadComplete();
                    if (Width > 48) Width = 48;
                }

                public void UpdateButton(bool isSelected)
                {
                    if (Active.Value != isSelected)
                    {
                        Active.Value = isSelected;
                        Schedule(updateColours);
                    }
                }

                private void updateColours()
                {
                    using (BeginDelayedSequence(0))
                    {
                        if (Active.Value)
                        {
                            background.FadeColour(colourProvider.Light4, 150, Easing.OutQuint);
                            text.FadeColour(Colour4.Black, 150, Easing.OutQuint);
                        }
                        else if (IsHovered)
                        {
                            background.FadeColour(colourProvider.Background4, 150, Easing.OutQuint);
                            text.FadeColour(Colour4.White, 150, Easing.OutQuint);
                        }
                        else
                        {
                            background.FadeColour(colourProvider.Background5, 150, Easing.OutQuint);
                            text.FadeColour(Colour4.White, 150, Easing.OutQuint);
                        }
                    }
                }

                protected override void OnActivated() => Schedule(updateColours);
                protected override void OnDeactivated() => Schedule(updateColours);

                protected override bool OnHover(HoverEvent e)
                {
                    Schedule(updateColours);
                    return base.OnHover(e);
                }

                protected override void OnHoverLost(HoverLostEvent e)
                {
                    Schedule(updateColours);
                    base.OnHoverLost(e);
                }

                protected override bool OnClick(ClickEvent e)
                {
                    Clicked?.Invoke(Value);
                    return true;
                }
            }
        }
    }
}
