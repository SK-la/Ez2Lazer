// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Platform;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Dedicated BMS song-select difficulty table popup: grouping toggle, key-mode table list, and per-level selection.
    /// </summary>
    internal partial class BmsDifficultyTableSettingsPopup : VisibilityContainer
    {
        private static readonly Colour4 overlay_colour = new Colour4(0f, 0f, 0f, 0.55f);
        private static readonly Colour4 panel_colour = new Colour4(0.05f, 0.05f, 0.05f, 0.98f);
        private static readonly Colour4 column_colour = new Colour4(0.10f, 0.09f, 0.05f, 0.96f);
        private static readonly Colour4 chip_idle = new Colour4(0.18f, 0.18f, 0.18f, 1f);
        private static readonly Colour4 chip_selected = new Colour4(0.28f, 0.26f, 0.18f, 1f);
        private static readonly Colour4 toolbar_colour = new Colour4(0.14f, 0.14f, 0.14f, 1f);
        private static readonly Colour4 toggle_on = new Colour4(0.93f, 0.78f, 0.12f, 1f);

        private BmsBarContext context;
        private IBmsDifficultyTableProvider tableProvider;
        private Action onGroupingChanged;
        private readonly FillFlowContainer tableColumn;
        private readonly FillFlowContainer levelColumn;
        private readonly TableDropdown tableDropdown;
        private readonly SelectAllButton selectAllButton;
        private readonly GroupingToggle groupingToggle;
        private readonly UrlPrompt urlPrompt;
        private BmsDifficultyTable? selectedTable;
        private ISystemFileSelector? fileSelector;
        private bool suppressing;
        private readonly Box classicBackground;
        private readonly EzMaterialPanelBackground materialBackground;

        [Resolved]
        private GameHost host { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notifications { get; set; }

        public BmsDifficultyTableSettingsPopup(BmsBarContext context, IBmsDifficultyTableProvider tableProvider, Action onGroupingChanged)
        {
            this.context = context;
            this.tableProvider = tableProvider;
            this.onGroupingChanged = onGroupingChanged;

            RelativeSizeAxes = Axes.Both;

            InternalChildren = new Drawable[]
            {
                new DimLayer(Hide),
                new PanelBlocker
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Size = new Vector2(0.78f, 0.86f),
                    Masking = true,
                    CornerRadius = EzUIStyleV1.CORNER_RADIUS_WEDGE,
                    Children = new Drawable[]
                    {
                        materialBackground = new EzMaterialPanelBackground(EzUIStyleV1.PanelVeil)
                        {
                            MaterialCornerRadius = EzUIStyleV1.CORNER_RADIUS_WEDGE,
                        },
                        classicBackground = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = panel_colour,
                        },
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            RowDimensions = new[]
                            {
                                new Dimension(GridSizeMode.Absolute, 48),
                                new Dimension(),
                            },
                            Content = new[]
                            {
                                new[] { createHeader() },
                                new Drawable[]
                                {
                                    new GridContainer
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Padding = new MarginPadding { Horizontal = 14, Bottom = 14 },
                                        ColumnDimensions = new[]
                                        {
                                            new Dimension(GridSizeMode.Absolute, 168),
                                            new Dimension(GridSizeMode.Absolute, 10),
                                            new Dimension(),
                                        },
                                        Content = new[]
                                        {
                                            new[]
                                            {
                                                new Container
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Masking = true,
                                                    CornerRadius = 2,
                                                    Children = new Drawable[]
                                                    {
                                                        new Box
                                                        {
                                                            RelativeSizeAxes = Axes.Both,
                                                            Colour = column_colour,
                                                        },
                                                        new BasicScrollContainer
                                                        {
                                                            RelativeSizeAxes = Axes.Both,
                                                            Child = tableColumn = new FillFlowContainer
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                AutoSizeAxes = Axes.Y,
                                                                Direction = FillDirection.Vertical,
                                                                Padding = new MarginPadding(8),
                                                                Spacing = new Vector2(0, 6),
                                                            },
                                                        },
                                                    },
                                                },
                                                Empty(),
                                                new GridContainer
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    RowDimensions = new[]
                                                    {
                                                        new Dimension(GridSizeMode.Absolute, 40),
                                                        new Dimension(GridSizeMode.Absolute, 8),
                                                        new Dimension(),
                                                    },
                                                    Content = new[]
                                                    {
                                                        new[] { createToolbar() },
                                                        new[] { Empty() },
                                                        new Drawable[]
                                                        {
                                                            new Container
                                                            {
                                                                RelativeSizeAxes = Axes.Both,
                                                                Masking = true,
                                                                CornerRadius = 2,
                                                                Children = new Drawable[]
                                                                {
                                                                    new Box
                                                                    {
                                                                        RelativeSizeAxes = Axes.Both,
                                                                        Colour = column_colour,
                                                                    },
                                                                    new GridContainer
                                                                    {
                                                                        RelativeSizeAxes = Axes.Both,
                                                                        RowDimensions = new[]
                                                                        {
                                                                            new Dimension(GridSizeMode.Absolute, 36),
                                                                            new Dimension(),
                                                                        },
                                                                        Content = new[]
                                                                        {
                                                                            new Drawable[] { selectAllButton = new SelectAllButton(toggleSelectAll) },
                                                                            new Drawable[]
                                                                            {
                                                                                new BasicScrollContainer
                                                                                {
                                                                                    RelativeSizeAxes = Axes.Both,
                                                                                    Child = levelColumn = new FillFlowContainer
                                                                                    {
                                                                                        RelativeSizeAxes = Axes.X,
                                                                                        AutoSizeAxes = Axes.Y,
                                                                                        Direction = FillDirection.Vertical,
                                                                                        Padding = new MarginPadding { Horizontal = 12, Bottom = 10 },
                                                                                        Spacing = new Vector2(0, 6),
                                                                                    },
                                                                                },
                                                                            },
                                                                        },
                                                                    },
                                                                },
                                                            },
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                        urlPrompt = new UrlPrompt(importUrl),
                    },
                },
            };

            groupingToggle = headerToggle;
            tableDropdown = toolbarDropdown;
            refreshContents();
        }

        private GroupingToggle headerToggle = null!;
        private TableDropdown toolbarDropdown = null!;

        public void Rebind(BmsBarContext newContext, IBmsDifficultyTableProvider newTableProvider, Action newOnGroupingChanged)
        {
            context = newContext;
            tableProvider = newTableProvider;
            onGroupingChanged = newOnGroupingChanged;
            refreshContents();
        }

        [BackgroundDependencyLoader]
        private void load(Ez2ConfigManager ezConfig)
        {
            EzMaterialOverlayAlpha.BindExclusive(classicBackground, materialBackground, ezConfig.GetBindable<EzMaterialUiMode>(Ez2Setting.MaterialUiMode));
        }

        protected override void PopIn()
        {
            refreshContents();
            materialBackground.MaterialCaptureVisible = true;
            this.FadeIn(120, Easing.OutQuint);
        }

        protected override void PopOut()
        {
            materialBackground.MaterialCaptureVisible = false;
            this.FadeOut(100, Easing.OutQuint);
        }

        /// <summary>Closes the URL prompt if it is open, otherwise closes this popup.</summary>
        internal void HidePromptOrSelf()
        {
            if (urlPrompt.IsVisible)
                urlPrompt.Hide();
            else
                Hide();
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Key == Key.Escape)
            {
                if (urlPrompt.IsVisible)
                {
                    urlPrompt.Hide();
                    return true;
                }

                Hide();
                return true;
            }

            return base.OnKeyDown(e);
        }

        private Drawable createHeader()
        {
            headerToggle = new GroupingToggle(toggleGrouping);

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    new TitleLabel(),
                    headerToggle,
                    new IconButton
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Icon = FontAwesome.Solid.Times,
                        Scale = new Vector2(0.8f),
                        Margin = new MarginPadding { Right = 10 },
                        Action = Hide,
                        TooltipText = BmsStrings.SONG_SELECT_TABLE_CLOSE_TOOLTIP,
                    },
                },
            };
        }

        private Drawable createToolbar()
        {
            toolbarDropdown = new TableDropdown(selectTable);

            return new FillFlowContainer
            {
                RelativeSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(8, 0),
                // The open table menu extends below this row. Later grid rows draw on top unless this row is in front.
                Depth = -1,
                Children = new Drawable[]
                {
                    new ToolbarIconButton(FontAwesome.Solid.Link, BmsStrings.SONG_SELECT_TABLE_ADD_URL_TOOLTIP, () => urlPrompt.Show()),
                    new ToolbarIconButton(FontAwesome.Solid.FolderOpen, BmsStrings.SONG_SELECT_TABLE_ADD_FILE_TOOLTIP, addFileTable),
                    toolbarDropdown,
                    new ToolbarIconButton(FontAwesome.Solid.Sync, BmsStrings.SONG_SELECT_TABLE_REFRESH_TOOLTIP, refreshSelectedTable),
                    new ToolbarIconButton(FontAwesome.Solid.Trash, BmsStrings.SONG_SELECT_TABLE_DELETE_TOOLTIP, deleteSelectedTable),
                },
            };
        }

        private void refreshContents()
        {
            suppressing = true;

            try
            {
                groupingToggle.SetEnabled(context.TableGrouping.Enabled);
                rebuildTableColumn();
                rebuildDropdown();
                rebuildLevels();
            }
            finally
            {
                suppressing = false;
            }
        }

        private void rebuildTableColumn()
        {
            tableColumn.Clear();
            var tables = tableProvider.GetTables().Select(bar => bar.Table).ToList();

            if (selectedTable != null)
            {
                selectedTable = tables.FirstOrDefault(table =>
                    string.Equals(BmsDifficultyTableGroupingState.GetTableKey(table), BmsDifficultyTableGroupingState.GetTableKey(selectedTable), StringComparison.OrdinalIgnoreCase));
            }

            selectedTable ??= tables.FirstOrDefault();

            var groupedByMode = tables.GroupBy(table => BmsDifficultyTableKeyModeResolver.Infer(table, context))
                                      .ToDictionary(group => group.Key, group => group.ToList());

            foreach (BmsDifficultyTableKeyMode mode in BmsDifficultyTableKeyModeResolver.DISPLAY_ORDER)
            {
                if (!groupedByMode.TryGetValue(mode, out List<BmsDifficultyTable>? grouped) || grouped.Count == 0)
                    continue;

                tableColumn.Add(new KeyModeHeader(mode));

                foreach (BmsDifficultyTable table in grouped)
                {
                    bool selected = selectedTable != null
                                    && string.Equals(BmsDifficultyTableGroupingState.GetTableKey(table), BmsDifficultyTableGroupingState.GetTableKey(selectedTable), StringComparison.OrdinalIgnoreCase);
                    tableColumn.Add(new TableChip(table, selected, () => selectTable(table)));
                }
            }
        }

        private void rebuildDropdown()
        {
            var tables = tableProvider.GetTables().Select(bar => bar.Table).ToList();
            tableDropdown.SetTables(tables, selectedTable);
        }

        private void rebuildLevels()
        {
            levelColumn.Clear();

            if (selectedTable == null)
            {
                selectAllButton.SetAllSelected(false);
                return;
            }

            selectAllButton.SetAllSelected(context.TableGrouping.AreAllLevelsSelected(selectedTable));

            foreach (BmsTableLevel level in selectedTable.Levels)
            {
                var checkbox = new LevelCheckbox(selectedTable, level, context.TableGrouping.IsLevelSelected(selectedTable, level.Name), onLevelToggled);
                levelColumn.Add(checkbox);
            }
        }

        private void selectTable(BmsDifficultyTable table)
        {
            selectedTable = table;
            refreshContents();
        }

        private void toggleGrouping()
        {
            if (suppressing)
                return;

            context.TableGrouping.SetEnabled(!context.TableGrouping.Enabled);

            if (!string.IsNullOrWhiteSpace(context.TableGroupingPath))
                context.TableGrouping.Save(context.TableGroupingPath);

            groupingToggle.SetEnabled(context.TableGrouping.Enabled);
            onGroupingChanged();
        }

        private void toggleSelectAll()
        {
            if (selectedTable == null)
                return;

            context.TableGrouping.ToggleAllLevels(selectedTable);
            persistAndNotify();
        }

        private void onLevelToggled(BmsDifficultyTable table, string levelName, bool selected)
        {
            context.TableGrouping.SetLevelSelected(table, levelName, selected);
            persistAndNotify();
        }

        private void persistAndNotify()
        {
            if (!string.IsNullOrWhiteSpace(context.TableGroupingPath))
                context.TableGrouping.Save(context.TableGroupingPath);

            refreshContents();
            onGroupingChanged();
        }

        private void addFileTable()
        {
            fileSelector ??= host.CreateSystemFileSelector(BmsFileExtensions.TABLE_EXTENSIONS.ToArray());

            if (fileSelector == null)
            {
                notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_FILE_SELECTOR_UNAVAILABLE });
                return;
            }

            fileSelector.Selected -= onFileSelected;
            fileSelector.Selected += onFileSelected;
            fileSelector.Present();
        }

        private void onFileSelected(FileInfo file) => Schedule(() =>
        {
            if (context.TableStore == null)
                return;

            var imported = context.TableStore.ImportLocalFile(file.FullName);

            if (imported == null)
            {
                notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_IMPORT_FAILED });
                return;
            }

            selectedTable = imported;
            notifications?.Post(new SimpleNotification { Text = BmsStrings.SongSelect_TableImported(imported.Name) });
            persistAndNotify();
        });

        private void importUrl(string url)
        {
            var store = context.TableStore;

            if (store == null || string.IsNullOrWhiteSpace(url))
                return;

            notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_IMPORTING });

            Task.Run(async () =>
            {
                BmsDifficultyTable? imported = null;

                try
                {
                    imported = await store.ImportFromUrlAsync(url).ConfigureAwait(false);
                }
                catch (Exception)
                {
                }

                Schedule(() =>
                {
                    if (imported == null)
                    {
                        notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_IMPORT_FAILED });
                        return;
                    }

                    selectedTable = imported;
                    notifications?.Post(new SimpleNotification { Text = BmsStrings.SongSelect_TableImported(imported.Name) });
                    persistAndNotify();
                });
            });
        }

        private void refreshSelectedTable()
        {
            var store = context.TableStore;

            if (store == null)
                return;

            if (selectedTable == null)
            {
                store.Invalidate();
                persistAndNotify();
                return;
            }

            notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_REFRESHING });
            var current = selectedTable;

            Task.Run(async () =>
            {
                BmsDifficultyTable? reloaded = null;
                bool failed = false;

                try
                {
                    reloaded = await store.ReloadTableAsync(current).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    failed = true;
                }

                Schedule(() =>
                {
                    if (failed || reloaded == null)
                    {
                        notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_REFRESH_FAILED });
                        return;
                    }

                    selectedTable = ResolveSelectedTableAfterRefresh(selectedTable, current, reloaded);
                    persistAndNotify();
                });
            });
        }

        internal static BmsDifficultyTable? ResolveSelectedTableAfterRefresh(
            BmsDifficultyTable? selectedTable,
            BmsDifficultyTable refreshTarget,
            BmsDifficultyTable? reloaded)
        {
            if (!ReferenceEquals(selectedTable, refreshTarget))
                return selectedTable;

            return reloaded ?? selectedTable;
        }

        private void deleteSelectedTable()
        {
            if (context.TableStore == null || selectedTable == null)
                return;

            if (!context.TableStore.DeleteTable(selectedTable))
            {
                notifications?.Post(new SimpleNotification { Text = BmsStrings.SONG_SELECT_TABLE_DELETE_FAILED });
                return;
            }

            notifications?.Post(new SimpleNotification { Text = BmsStrings.SongSelect_TableDeleted(selectedTable.Name) });
            selectedTable = null;
            persistAndNotify();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing && fileSelector != null)
            {
                fileSelector.Selected -= onFileSelected;
                fileSelector.Dispose();
            }

            base.Dispose(isDisposing);
        }

        private partial class PanelBlocker : Container
        {
            protected override bool OnClick(ClickEvent e) => true;
        }

        private partial class DimLayer : CompositeDrawable
        {
            private readonly Action onClose;

            public DimLayer(Action onClose)
            {
                this.onClose = onClose;
                RelativeSizeAxes = Axes.Both;
                InternalChild = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = overlay_colour,
                };
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClose();
                return true;
            }
        }

        private partial class TitleLabel : CompositeDrawable, IHasTooltip
        {
            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_POPUP_TITLE_TOOLTIP;

            public TitleLabel()
            {
                Anchor = Anchor.CentreLeft;
                Origin = Anchor.CentreLeft;
                AutoSizeAxes = Axes.Both;
                Margin = new MarginPadding { Left = 16 };
                InternalChild = new OsuSpriteText
                {
                    Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                    Colour = Colour4.White,
                    Text = BmsStrings.SONG_SELECT_TABLE_POPUP_TITLE,
                };
            }
        }

        private partial class GroupingToggle : CompositeDrawable, IHasTooltip
        {
            private readonly Box track;
            private readonly Circle nub;
            private readonly Action onToggle;
            private bool enabled = true;

            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_GROUPING_TOGGLE_TOOLTIP;

            public GroupingToggle(Action onToggle)
            {
                this.onToggle = onToggle;
                Anchor = Anchor.CentreLeft;
                Origin = Anchor.CentreLeft;
                X = 248;
                Size = new Vector2(46, 24);
                Masking = true;
                CornerRadius = 12;

                InternalChildren = new Drawable[]
                {
                    track = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = toggle_on,
                    },
                    nub = new Circle
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.Centre,
                        Size = new Vector2(18),
                        Position = new Vector2(-12, 0),
                        Colour = Colour4.Black,
                    },
                };
            }

            public void SetEnabled(bool isEnabled)
            {
                enabled = isEnabled;
                track.Colour = enabled ? toggle_on : chip_idle;
                nub.Anchor = enabled ? Anchor.CentreRight : Anchor.CentreLeft;
                nub.X = enabled ? -12 : 12;
            }

            protected override bool OnClick(ClickEvent e)
            {
                onToggle();
                return true;
            }
        }

        private partial class KeyModeHeader : CompositeDrawable, IHasTooltip
        {
            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_KEY_GROUP_TOOLTIP;

            public KeyModeHeader(BmsDifficultyTableKeyMode mode)
            {
                RelativeSizeAxes = Axes.X;
                Height = 28;
                Masking = true;
                CornerRadius = 2;
                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = new Colour4(0.16f, 0.14f, 0.08f, 1f),
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                        Colour = Colour4.White,
                        Text = BmsDifficultyTableKeyModeResolver.GetLabel(mode),
                    },
                };
            }
        }

        private partial class TableChip : CompositeDrawable, IHasTooltip
        {
            private readonly Action onClick;

            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_ITEM_TOOLTIP;

            public TableChip(BmsDifficultyTable table, bool selected, Action onClick)
            {
                this.onClick = onClick;
                RelativeSizeAxes = Axes.X;
                Height = 30;
                Masking = true;
                CornerRadius = 2;
                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = selected ? chip_selected : chip_idle,
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                        Colour = Colour4.White,
                        Text = string.IsNullOrWhiteSpace(table.Tag) ? table.Name : table.Tag,
                    },
                };
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClick();
                return true;
            }
        }

        private partial class ToolbarIconButton : CompositeDrawable, IHasTooltip
        {
            private readonly Action onClick;

            public LocalisableString TooltipText { get; }

            public ToolbarIconButton(IconUsage icon, LocalisableString tooltip, Action onClick)
            {
                this.onClick = onClick;
                TooltipText = tooltip;
                Size = new Vector2(40, 36);
                Masking = true;
                CornerRadius = 2;
                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = toolbar_colour,
                    },
                    new SpriteIcon
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(16),
                        Icon = icon,
                        Colour = Colour4.White,
                    },
                };
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClick();
                return true;
            }
        }

        private partial class TableDropdown : CompositeDrawable, IHasTooltip
        {
            private readonly OsuSpriteText label;
            private readonly FillFlowContainer menu;
            private readonly Action<BmsDifficultyTable> onSelected;
            private bool menuOpen;

            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_DROPDOWN_TOOLTIP;

            public TableDropdown(Action<BmsDifficultyTable> onSelected)
            {
                this.onSelected = onSelected;
                Size = new Vector2(280, 36);
                Masking = false;
                CornerRadius = 2;

                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = toolbar_colour,
                    },
                    label = new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Margin = new MarginPadding { Left = 10 },
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                        Colour = Colour4.White,
                    },
                    new SpriteIcon
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Margin = new MarginPadding { Right = 10 },
                        Size = new Vector2(10),
                        Icon = FontAwesome.Solid.ChevronDown,
                        Colour = Colour4.White,
                    },
                    menu = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Y = 38,
                        Alpha = 0,
                    },
                };
            }

            public void SetTables(IReadOnlyList<BmsDifficultyTable> tables, BmsDifficultyTable? selected)
            {
                label.Text = selected?.Name ?? BmsStrings.SONG_SELECT_TABLE_DROPDOWN_EMPTY.ToString();
                menu.Clear();

                foreach (BmsDifficultyTable table in tables)
                {
                    var captured = table;
                    menu.Add(new DropdownItem(table.Name, () =>
                    {
                        closeMenu();
                        onSelected(captured);
                    }));
                }
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (menuOpen)
                    closeMenu();
                else
                    openMenu();

                return true;
            }

            private void openMenu()
            {
                menuOpen = true;
                menu.FadeIn(80);
            }

            private void closeMenu()
            {
                menuOpen = false;
                menu.FadeOut(80);
            }

            private partial class DropdownItem : CompositeDrawable, IHasTooltip
            {
                private readonly Action onClick;

                public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_ITEM_TOOLTIP;

                public DropdownItem(string name, Action onClick)
                {
                    this.onClick = onClick;
                    RelativeSizeAxes = Axes.X;
                    Height = 26;
                    InternalChildren = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Colour4(0.08f, 0.08f, 0.08f, 0.98f),
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Margin = new MarginPadding { Left = 10 },
                            Font = OsuFont.GetFont(size: 12),
                            Colour = Colour4.White,
                            Text = name,
                        },
                    };
                }

                protected override bool OnClick(ClickEvent e)
                {
                    onClick();
                    return true;
                }
            }
        }

        private partial class SelectAllButton : CompositeDrawable, IHasTooltip
        {
            private readonly OsuSpriteText label;
            private readonly Action onToggle;
            private bool allSelected = true;

            public LocalisableString TooltipText => allSelected
                ? BmsStrings.SONG_SELECT_TABLE_DESELECT_ALL_TOOLTIP
                : BmsStrings.SONG_SELECT_TABLE_SELECT_ALL_TOOLTIP;

            public SelectAllButton(Action onToggle)
            {
                this.onToggle = onToggle;
                RelativeSizeAxes = Axes.X;
                Height = 36;
                InternalChild = label = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                    Colour = Colour4.White,
                };
            }

            public void SetAllSelected(bool selected)
            {
                allSelected = selected;
                label.Text = selected ? BmsStrings.SONG_SELECT_TABLE_DESELECT_ALL : BmsStrings.SONG_SELECT_TABLE_SELECT_ALL;
            }

            protected override bool OnClick(ClickEvent e)
            {
                onToggle();
                return true;
            }
        }

        private partial class LevelCheckbox : CompositeDrawable, IHasTooltip
        {
            public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_LEVEL_TOOLTIP;

            public LevelCheckbox(BmsDifficultyTable table, BmsTableLevel level, bool selected, Action<BmsDifficultyTable, string, bool> onToggled)
            {
                string levelName = level.Name;
                RelativeSizeAxes = Axes.X;
                Height = 28;

                var checkbox = new OsuCheckbox(nubOnRight: false)
                {
                    RelativeSizeAxes = Axes.X,
                    LabelText = level.Name,
                };
                InternalChild = checkbox;

                checkbox.Current.Value = selected;
                checkbox.Current.BindValueChanged(e => onToggled(table, levelName, e.NewValue));
            }
        }

        private partial class UrlPrompt : VisibilityContainer
        {
            public bool IsVisible => State.Value == Visibility.Visible;

            public UrlPrompt(Action<string> onSubmit)
            {
                RelativeSizeAxes = Axes.Both;

                var textBox = new OsuTextBox
                {
                    Position = new Vector2(16, 42),
                    Size = new Vector2(388, 32),
                    PlaceholderText = BmsStrings.SONG_SELECT_TABLE_URL_PLACEHOLDER,
                };

                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = overlay_colour,
                    },
                    new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(420, 120),
                        Masking = true,
                        CornerRadius = 2,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = panel_colour,
                            },
                            new OsuSpriteText
                            {
                                Position = new Vector2(16, 14),
                                Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                Colour = Colour4.White,
                                Text = BmsStrings.SONG_SELECT_TABLE_URL_PROMPT,
                            },
                            textBox,
                            new UrlConfirmButton(() =>
                            {
                                string url = textBox.Text.Trim();
                                Hide();
                                onSubmit(url);
                            }),
                        },
                    },
                };
            }

            protected override void PopIn() => this.FadeIn(80);

            protected override void PopOut() => this.FadeOut(80);

            protected override bool OnClick(ClickEvent e) => true;

            private partial class UrlConfirmButton : CompositeDrawable, IHasTooltip
            {
                private readonly Action onClick;

                public LocalisableString TooltipText => BmsStrings.SONG_SELECT_TABLE_URL_CONFIRM_TOOLTIP;

                public UrlConfirmButton(Action onClick)
                {
                    this.onClick = onClick;
                    Anchor = Anchor.BottomRight;
                    Origin = Anchor.BottomRight;
                    Size = new Vector2(88, 28);
                    Margin = new MarginPadding { Right = 16, Bottom = 12 };
                    Masking = true;
                    CornerRadius = 2;
                    InternalChildren = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = toggle_on,
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                            Colour = Colour4.Black,
                            Text = BmsStrings.SONG_SELECT_TABLE_URL_CONFIRM,
                        },
                    };
                }

                protected override bool OnClick(ClickEvent e)
                {
                    onClick();
                    return true;
                }
            }
        }
    }
}
